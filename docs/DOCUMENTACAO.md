# Documentação técnica — Sensor Clima CMC

## 1. Visão geral

```
┌────────┐  MQTT 3.1.1   ┌──────────────────────────── RabbitMQ ───────────────────────────┐
│ ESP32  │──────────────▶│ amq.topic ──(sensors.readings.#)──▶ sensorclima.readings.ingest │
└────────┘ sensors/      └───────────────────────────────────────────────┬─────────────────┘
           readings/{t}                                                  │ AMQP (ack manual)
                                                                         ▼
┌──────────────────────────────── Worker ─────────────────────────────────────────────────┐
│ MqttIngestConsumer ──▶ InboxMessages (ON CONFLICT DO NOTHING) ──▶ ack                   │
│ InboxProcessingService ──▶ ProcessSensorMessageCommand  (1 transação)                   │
│        Sensor get-or-create · Reading · OutboxMessage · Inbox = Processed               │
│ OutboxPublishingService ──▶ sensorclima.events (rk reading.registered, publisher confirm)│
│ MessagingCleanupService ──▶ apaga Inbox/Outbox processadas além da retenção             │
└──────────────────────────────────────────────────────────────────────────────────────────┘
                                                                         │
┌─────────────── API ─────────────────┐                                  ▼
│ ReadingEventsSubscriber (fila excl.)│◀──────────── sensorclima.events (reading.#)
│   └▶ SignalR /hubs/readings         │──── ReadingRegistered ───▶ Web (RealtimeFeed)
│ Controllers ─MediatR─▶ Dapper ─▶ PG │◀─── HTTP (HttpClient tipado) ─── Web (páginas)
└─────────────────────────────────────┘
```

### Projetos

| Projeto | Responsabilidade | Depende de |
|---------|------------------|------------|
| `Domain` | Entidades (`Sensor`, `Reading`, `InboxMessage`, `OutboxMessage`), structs do firmware, enums, `Result`/`Error`, normalização | — |
| `Contracts` | DTOs e eventos compartilhados API ↔ Web | — |
| `Application` | Casos de uso CQRS (MediatR), validators, behaviors, interfaces de repositório, mapeamentos manuais, ingestão | Domain, Contracts |
| `Infrastructure` | Dapper/Npgsql, repositórios, Unit of Work, migrator, RabbitMQ | Application |
| `API` | Controllers REST, SignalR, health checks, ProblemDetails, Swagger | Infrastructure |
| `Worker` | Consumo da fila, processamento da Inbox, despacho da Outbox, limpeza | Infrastructure |
| `Web` | Painel Blazor (Interactive Server); fala só com a API | Contracts |
| `Simulator` | Publica no mesmo formato do ESP32 (testes sem hardware) | — |
| `Tests` | Unitários e integração (Testcontainers) | Infrastructure, API |

## 2. Contrato do firmware

Tópico `sensors/readings/{type}`; no RabbitMQ os `/` viram `.` (routing key `sensors.readings.{type}`).

```json
{"Description":"BME280 - ESCRITORIO","Type":1,"Value":25.45}
```

| Type | Grandeza | Unidade | Sensores |
|------|----------|---------|----------|
| 1 | Temperatura | °C | BME280, HDC1080 |
| 2 | Umidade relativa | % | BME280, HDC1080 |
| 3 | Pressão | hPa (firmware envia Pa) | BME280 |
| 4 | Altitude | m | BME280 |
| 6 | eCO2 | ppm | CCS811 |
| 7 | eTVOC | ppb | CCS811 |
| 8 | Basculadas (total acumulado) | — | Pluviômetro (`PLUVIOMETRO - <LOCAL>`) |

O Type 8 é um **contador**: só aceita inteiros (`1234` ou `1234.00`). A chuva em mm não é gravada. Ela é calculada
na consulta (`/api/rain/series`): soma dos incrementos entre relatos consecutivos (o último relato antes do período
serve de base) × `Sensors.RainMmPerTip` (padrão 0,25 mm). Queda do contador = ESP32 zerado → conta o novo valor inteiro.
Ver [PLUVIOMETRO.md](PLUVIOMETRO.md).

Regras do `SensorPayloadParser`:
- `Value` pode chegar como número ou string (`"25.45"`, formato antigo); `nan`/`inf` são rejeitados.
- Os campos são lidos sem diferenciar maiúsculas de minúsculas. Se faltar `Type`, ele vem do tópico; se os dois divergirem, a mensagem é rejeitada.
- A `Description` ("MODELO - LOCAL") identifica o sensor. Ele é criado na primeira leitura, com modelo e local extraídos do texto.
- Pressão acima de 2000 é tratada como Pa e convertida para hPa. O valor original fica em `Readings.RawValue`.
- Cada tipo tem uma faixa física válida (ex.: umidade de 0 a 100). Fora dela a leitura é rejeitada.
- O payload não traz horário, então vale o horário (UTC) de recebimento no Worker.

As structs C do firmware têm classes equivalentes em `Domain/Entities/Firmware`
(`Bme280Data`, `Hdc1080Data`, `Ccs811Data`, `RainGaugeData`, `SensorReading`). O endpoint `GET /api/sensors/{id}/snapshot`
devolve a última leitura de cada sensor nesse formato.

## 3. Confiabilidade da mensageria

| Garantia | Como |
|----------|------|
| Nada se perde se o banco cair | O consumer só dá **ack** depois de gravar na Inbox. Se a gravação falhar, faz **nack + requeue** e a mensagem continua na fila durável. |
| Idempotência | `InboxMessages.MessageId` é único (`ON CONFLICT DO NOTHING`), e `Readings.InboxMessageId` é único: reentregas não duplicam leituras. O MessageId é o `message-id` AMQP ou, na falta dele (caso do ESP32), um hash SHA-256 da routing key + payload + `timestamp_in_ms`, carimbado pelo RabbitMQ na entrada (`message_interceptors` em `rabbitmq.conf`) e preservado na reentrega. |
| Atomicidade | Sensor, leitura, evento da Outbox e o status da Inbox são gravados na **mesma transação**. |
| Concorrência | `FOR UPDATE SKIP LOCKED` ao reservar itens da Inbox e da Outbox, o que permite várias instâncias do Worker. |
| Retry | Uma exceção (falha transitória) agenda nova tentativa com backoff exponencial (`2s·2ⁿ`, teto de 5 min). Após `MaxAttempts`, a mensagem vai para **DeadLetter**. |
| Falha de negócio | Payload inválido vira **Failed** imediatamente, sem retry. Pode ser reprocessado em `/system` ou por `POST /api/system/inbox/{id}/retry`. |
| Entrega dos eventos | A Outbox publica com *publisher confirms* (at-least-once). O evento carrega `ReadingId`, então o consumidor consegue deduplicar. |
| Latência | `WorkSignal` acorda o processador logo que algo chega; o polling (250 ms) é só a rede de segurança. |

Status — Inbox: `0 Pending · 1 Processed · 2 Failed · 3 DeadLetter`. Outbox: `0 Pending · 1 Processed · 2 DeadLetter`.

## 4. Banco de dados

O script vigente é `database/Tabelas_novo.sql`; o original está em `database/legacy/Tabelas.sql`.

| Tabela/visão | Conteúdo |
|--------------|----------|
| `ReadingTypes` | Catálogo: nome, unidade, casas decimais, escala dos gauges e limites de alerta |
| `Sensors` | Nome único (sem diferenciar maiúsculas), modelo, local, ativo, última leitura |
| `Readings` | Valor normalizado, valor bruto, `RegisterDate TIMESTAMPTZ`, origem (`InboxMessageId`) |
| `InboxMessages` | Mensagens recebidas, status, tentativas, próximo retry, erro |
| `OutboxMessages` | Eventos a publicar (payload `jsonb`) |
| `vw_LatestReadings` | Última leitura por sensor e tipo (painel) |
| `__SchemaHistory` | Scripts aplicados pelo `DatabaseMigrator` |

Mudanças em relação ao script original:
- `TIMESTAMP` passou a `TIMESTAMPTZ`.
- O nome do sensor ficou único.
- Novo catálogo de tipos, ligado às leituras por FK.
- Novas tabelas de Inbox e Outbox, e rastreio de qual mensagem gerou cada leitura.
- Índices para o painel: `(SensorId, Type, RegisterDate DESC) INCLUDE (Value)`, mais um BRIN na data.
- Chaves `uuidv7()`, ordenadas no tempo.
- Índices redundantes do original foram removidos.

O script é idempotente e também migra um banco criado pelo script antigo.

**Migrações**: a API e o Worker aplicam na subida (sob `pg_advisory_lock`) os scripts embarcados:
`V0001__Tabelas_novo.sql` e qualquer `database/migrations/V0002__*.sql` em diante, em ordem.
Cada script roda uma única vez, com o checksum registrado em `__SchemaHistory`. Para desligar:
`Database__ApplyMigrationsOnStartup=false`.

## 5. API REST

Base `/api`. Os erros seguem **RFC 9457 (ProblemDetails)** com `code` e `traceId`;
erros de validação vêm com `errors` por campo. Todas as datas estão em UTC (ISO-8601).

| Método | Rota | Descrição |
|--------|------|-----------|
| GET | `/sensors?activeOnly=` | Lista sensores |
| GET | `/sensors/{id}` | Detalhe |
| POST | `/sensors` | Cria (`name`, `location?`) — 201 / 400 / 409 |
| PUT | `/sensors/{id}` | Atualiza `name`, `location`, `isActive` e, em pluviômetros, `rainMmPerTip` (calibração) |
| DELETE | `/sensors/{id}` | Remove o sensor e suas leituras |
| GET | `/sensors/{id}/snapshot` | Última leitura no formato das structs do firmware |
| GET | `/readings?sensorId=&type=&from=&to=&page=&pageSize=` | Histórico paginado (pageSize ≤ 500) |
| GET | `/readings/latest?sensorId=` | Última leitura por sensor/tipo |
| GET | `/readings/series?sensorId=&type=&from=&to=&bucketSeconds=` | Série agregada (avg/min/max por intervalo; sem `bucketSeconds`, gera cerca de 240 pontos) |
| GET | `/readings/stats?sensorId=&type=&from=&to=` | Mín/máx/média/contagem e último valor |
| GET | `/reading-types` | Catálogo de tipos |
| GET | `/rain/series?sensorId=&from=&to=&bucketSeconds=&origin=` | Chuva (mm) por intervalo, total, basculadas, intensidade dos últimos 15 min (mm/h), último relato. `origin` alinha os intervalos (ex.: meia-noite local) |
| GET | `/weather/now?location=` | Aba Tempo: valores combinados dos sensores (média ponderada pela exatidão, sem discrepantes), ponto de orvalho, sensação térmica, umidade absoluta, pressão ao nível do mar, tendência da pressão em 3 h |
| GET | `/weather/series?quantities=&from=&to=&bucketSeconds=&location=` | Séries combinadas (temperature, humidity, pressure, sealevelpressure, dewpoint, heatindex, absolutehumidity, eco2, etvoc) |
| GET | `/weather/forecast` | Condição do céu e previsão diária (Open-Meteo, em cache). 503 se a fonte cair sem cópia em cache |
| GET | `/weather/map` | Camadas do mapa (NASA GIBS) e instantes disponíveis da imagem de satélite |
| GET | `/dashboard` | Sensores, últimas leituras e catálogo numa só chamada |
| GET | `/system/messaging` | Contadores da Inbox/Outbox por status |
| GET | `/system/inbox/failed?limit=` | Mensagens rejeitadas ou esgotadas |
| POST | `/system/inbox/{id}/retry` | Reenfileira |
| GET | `/health` · `/health/live` | Saúde (PostgreSQL + RabbitMQ) · processo vivo |
| WS | `/hubs/readings` | SignalR; o método `ReadingRegistered` recebe um `ReadingRegisteredEvent` |

Swagger: `/swagger`. Cabeçalho `X-Correlation-Id`: é aceito ou gerado, e propagado nos logs.

## 6. Camada de aplicação

- **CQRS**: `ICommand`/`IQuery<T>` sobre MediatR. Cada caso de uso fica numa pasta `Features/<Feature>`.
- **Pipeline**: `LoggingBehavior` → `ValidationBehavior` (FluentValidation; devolve `Result` de validação em vez de lançar exceção) → `TransactionBehavior` (somente comandos; reaproveita a transação já aberta).
- **Result pattern**: falhas esperadas viram `Result.Failure(Error)`, e o tipo do erro define o HTTP (`Validation` 400, `NotFound` 404, `Conflict` 409, `Unavailable` 503, `Failure` 422). Exceções viram 500 no `GlobalExceptionHandler`.
- **Mapeamento manual**: Entity/ReadModel → DTO em `Application/Mappings`.
- **Tempo de vida na DI**: `NpgsqlDataSource`, a conexão RabbitMQ e o `RealtimeFeed` são Singleton. `DbSession`, os repositórios e os handlers são Scoped. Os validators são Transient.
- **Options** validadas na subida (`ValidateDataAnnotations().ValidateOnStart()`).
- **Chamadas externas** (aba Tempo): interfaces em `Application/Abstractions/External`, implementadas em `Infrastructure/External` com **Refit 18** (cliente gerado em compilação + `ExternalJsonContext`), `AddStandardResilienceHandler()` (retry, timeout, circuit breaker) e `IMemoryCache` (previsão: 15 min + cópia de reserva de 6 h servida como `stale` se a fonte cair). Detalhes em [TEMPO.md](TEMPO.md).

## 7. Front-end (Blazor)

- `SensorClimaApiClient`: HttpClient tipado. Os erros viram `ApiOutcome` com a mensagem do ProblemDetails.
- `RealtimeFeed` (Singleton + HostedService): conexão SignalR única com reconexão automática e buffer circular por sensor e tipo. As páginas assinam o evento e chamam `InvokeAsync(StateHasChanged)`.
- Componentes SVG em `Components/Gauges`: `RadialGauge` (faixas de alerta vindas de `ReadingTypes`), `Thermometer`, `Sparkline` e `LineChart` (faixa mín–máx; lacunas sem dados quebram a linha). Todos têm texto alternativo.
- **Aba Tempo** (`/weather`): `CardChart` (linhas no mesmo eixo com mínima e máxima rotuladas e dica por intervalo), `WeatherIcon` (ícones SVG próprios por código WMO) e `WeatherMap` (Leaflet 1.9.4 local em `wwwroot/lib/leaflet`, via JS interop com `wwwroot/js/weatherMap.js`, carregado só nesta página). As imagens do mapa vêm direto do NASA GIBS para o navegador. Ver [TEMPO.md](TEMPO.md).
- Estados distintos: **ao vivo**, **desatualizado** (sem leitura há mais de `Display:StaleAfterSeconds`), **sem dados** e **indisponível** (API fora).
- Horários exibidos no fuso `Display:TimeZone` (padrão `America/Sao_Paulo`). O banco guarda UTC.

## 8. Configuração

Toda chave pode ser sobrescrita por variável de ambiente (`Secao__Chave`).

| Chave | Padrão | Onde |
|-------|--------|------|
| `ConnectionStrings:Postgres` | — | API, Worker |
| `Database:ApplyMigrationsOnStartup` | `true` | API, Worker |
| `RabbitMq:HostName/Port/UserName/Password/VirtualHost` | localhost/5672/admin/—/`/` | API, Worker |
| `RabbitMq:IngestQueue` | `sensorclima.readings.ingest` | Worker |
| `RabbitMq:MqttRoutingKey` | `sensors.readings.#` | Worker |
| `RabbitMq:EventsExchange` | `sensorclima.events` | API, Worker |
| `RabbitMq:PrefetchCount` | 50 | Worker |
| `Messaging:MaxAttempts` | 8 | Worker |
| `Messaging:RetryBaseDelaySeconds` / `RetryMaxDelaySeconds` | 2 / 300 | Worker |
| `Messaging:RetentionDays` | 7 | Worker |
| `Cors:AllowedOrigins` | `http://localhost:5090` | API |
| `Api:BaseUrl` | `http://localhost:5080` | Web |
| `Display:TimeZone` / `StaleAfterSeconds` / `SparklineMinutes` | America/Sao_Paulo / 30 / 15 | Web |
| `Weather:Latitude` / `Longitude` / `LocationName` / `ElevationMeters` | −23.5505 / −46.6333 / Minha estação / vazio | API (`.env`: `WEATHER_*`) — **ajuste para a sua estação**, ver [TEMPO.md](TEMPO.md) §5 |
| `Weather:ForecastDays` / `ForecastCacheMinutes` / `StaleAfterMinutes` / `SatelliteHours` / `MapZoom` | 5 / 15 / 10 / 3 / 6 | API |

## 9. Testes

```bash
dotnet test --project SensorClimaCMC.Tests
```

- **Unitários**: entidades e normalização, parser do payload (incluindo 200 mensagens geradas com Bogus no formato do firmware), política de retry, handler de ingestão (NSubstitute), `InboxProcessor` (sucesso, falha de negócio, exceção), pipeline de validação e mapeamento Result → HTTP.
- **Aba Tempo**: fórmulas psicrométricas (valores de referência do NOAA e da tabela psicrométrica), fusão (pesos, descarte de discrepantes), códigos WMO, leitura do DescribeDomains do GIBS e da resposta do Open-Meteo, cópia de reserva da previsão, handler das séries e validador; integração: fusão sobre as médias por intervalo do PostgreSQL e "agora" filtrado por local.
- **Integração** (Testcontainers, `postgres:19`): migrator idempotente, deduplicação na Inbox, fluxo completo Inbox → leitura → Outbox → publicação, rejeição e reprocessamento, série e estatísticas.
