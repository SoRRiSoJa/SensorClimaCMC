# CLAUDE.md — Sensor Clima CMC (Central de Monitoramento e Controle)

Guia de contexto e **plano de implementação** para agentes e desenvolvedores que trabalham neste repositório.
A descrição original do pedido está em [`DescricaoInicial.md`](DescricaoInicial.md).

---

## 1. Objetivo

Sistema backend + frontend que **consome, persiste e exibe em tempo real** as leituras publicadas via MQTT
pelo firmware **RemoteSensor** (ESP32 — `~/dev/C/ESP32/RemoteSensor/Dev/sketch_jun24c/sketch_jun24c.ino`).

### Contrato do firmware (fonte da verdade)

| Item | Valor |
|------|-------|
| Broker | RabbitMQ com plugin MQTT, porta `1883`, usuário/senha do `config.json` do ESP32 |
| Tópico | `{base_topic}/{type}` → `sensors/readings/1` … `sensors/readings/7` |
| Payload | `{"Description":"BME280 - ESCRITORIO","Type":1,"Value":25.45}` |
| Intervalo | `reading_interval_ms` (2 s) — 8 mensagens por ciclo (~4 msg/s) |

`Value` é serializado como número cru (`serialized(String(v,2))`); versões antigas enviavam string (`"25.45"`)
e um sensor com falha pode enviar `nan` → o parser aceita número **ou** string e rejeita `nan/inf`.
O payload não traz timestamp nem `device_id`: o horário é o da recepção no broker/worker.

| Type | Grandeza | Unidade | Sensores |
|------|----------|---------|----------|
| 1 | Temperatura | °C | BME280, HDC1080 |
| 2 | Umidade relativa | % | BME280, HDC1080 |
| 3 | Pressão | hPa | BME280 (firmware envia **Pa** → normalizado para hPa) |
| 4 | Altitude | m | BME280 |
| 6 | eCO2 | ppm | CCS811 |
| 7 | eTVOC | ppb | CCS811 |
| 8 | Basculadas (total acumulado) | basculadas | Pluviômetro (`PLUVIOMETRO - <LOCAL>`) |

O tipo 5 não é usado pelo firmware atual (reservado).
Type 8 é um **contador acumulado** (NVS no ESP32, publicado quando muda e a cada 60 s): a chuva em mm é calculada na
central (`/api/rain/series`) pela soma dos incrementos × `Sensors.RainMmPerTip` (padrão 0,25 mm; queda do contador = reinício).
Detalhes de ligação e calibração: [`docs/PLUVIOMETRO.md`](docs/PLUVIOMETRO.md).

Structs C → classes de entidade (`SensorClimaCMC.Domain/Entities/Firmware`):
`BME280Data → Bme280Data`, `HDC1080Data → Hdc1080Data`, `CCS811Data → Ccs811Data`, `RainGaugeData → RainGaugeData`, `SensorReading → SensorReading`.

---

## 2. Ambiente (verificado em 2026-12-20)

| Item | Versão |
|------|--------|
| SO | Fedora 45, kernel 7.3.9-300.fc45.x86_64 |
| .NET SDK | 11.0.101 instalado em `~/.dotnet` (via `dotnet-install.sh`); `~/.bashrc.d/dotnet.sh` coloca-o à frente do `/usr/bin/dotnet` (8.0) |
| Docker / Compose | 29.10.1 / 5.8.1 |
| PostgreSQL | 19 (imagem `postgres:19`) |
| RabbitMQ | 4.4 (imagem `rabbitmq:4.4-management`) + plugins `rabbitmq_mqtt`, `rabbitmq_web_mqtt` |
| IDE | JetBrains Rider 2026.3.2 (**Flatpak**) — ver `docs/INSTALACAO.md` §Rider |

`global.json` fixa o SDK 11.0.100 com `rollForward: latestFeature`.

---

## 3. Arquitetura

```
ESP32 ──MQTT──▶ RabbitMQ (amq.topic, rk sensors.readings.#)
                   │  fila durável  sensorclima.readings.ingest
                   ▼
        Worker: MqttQueueConsumer ──▶ InboxMessages (idempotente, ON CONFLICT DO NOTHING) ──ack
        Worker: InboxProcessor ──MediatR──▶ ProcessSensorMessageCommand
                   └─ 1 transação: Sensor (get-or-create) + Reading + OutboxMessage + Inbox=Processed
        Worker: OutboxDispatcher ──▶ exchange sensorclima.events (topic, rk reading.registered)
                   ▼
        API: ReadingEventsSubscriber ──▶ SignalR /hubs/readings ──▶ Web (Blazor) atualiza gauges
        Web ──HTTP──▶ API REST (Controllers + MediatR + Dapper) ──▶ PostgreSQL
```

### Padrões
- **Clean Architecture**: Domain ← Application ← Infrastructure ← API/Worker. `Contracts` = DTOs/eventos compartilhados com o Web.
- **CQRS / Vertical Slices** (`Application/Features/<Feature>/<UseCase>`), MediatR 12.5 (última versão Apache-2.0; 13+ exige licença).
- **Result Pattern** (`Domain/Common/Result.cs`): falhas de negócio esperadas retornam `Result.Failure(Error)`; exceções só para falhas inesperadas/transitórias.
- **Inbox**: toda mensagem recebida é gravada antes do ack; `MessageId` único garante idempotência.
  Sem `message-id` AMQP (caso do ESP32), o id é o hash de routing key + payload + `timestamp_in_ms`
  carimbado pelo broker (`message_interceptors` em `rabbitmq.conf`) — estável em reentregas.
- **Outbox**: eventos de integração gravados na mesma transação da leitura; despachados com publisher confirms.
- **Retry**: backoff exponencial (`NextAttemptAt`) para falhas transitórias; após `MaxAttempts` → `DeadLetter`. Falha de validação → `Failed` sem retry.
- **Repository + Unit of Work** com Dapper (`IDbSession` scoped: conexão + transação).
- **Options Pattern** com `ValidateDataAnnotations().ValidateOnStart()`.
- **DI**: Scoped (sessão/repositórios/handlers), Singleton (NpgsqlDataSource, conexão RabbitMQ, feed realtime), Transient (validators).
- **Mapeamento manual** Entity ↔ DTO (`Application/Mappings/*.cs`) — **nunca AutoMapper**.
- **Chamadas externas**: Refit 18 (`AddRefitGeneratedClient` + `ExternalJsonContext`) + `AddStandardResilienceHandler()` + `IMemoryCache`;
  interfaces em `Application/Abstractions/External`, implementações em `Infrastructure/External`.
- **Serilog** estruturado (console + arquivo opcional), `RequestLogging` na API.

---

## 4. Estrutura da solução

```
SensorClimaCMC/
├── SensorClimaCMC.sln
├── global.json · Directory.Build.props · Directory.Packages.props (Central Package Management)
├── Dockerfile (único, parametrizado: PROJECT/RUNTIME) · docker-compose.yml · .env.example · .dockerignore
├── CLAUDE.md · README.md · DescricaoInicial.md
├── docs/            DOCUMENTACAO.md (arquitetura, API, fluxos) · INSTALACAO.md (dev, servidor, Rider) · PLUVIOMETRO.md · TEMPO.md
├── database/        Tabelas_novo.sql (script vigente) · legacy/Tabelas.sql (original) · migrations/ (V0002__*.sql em diante)
├── infra/rabbitmq/  rabbitmq.conf · enabled_plugins · definitions.json (fila, exchange, bindings)
├── .run/            configurações de execução do Rider (API + Worker + Web)
├── SensorClimaCMC.Domain/          Entidades, enums, Result, regras (sem dependências externas)
├── SensorClimaCMC.Contracts/       DTOs e eventos compartilhados API ↔ Web (sem dependências)
├── SensorClimaCMC.Application/     CQRS (MediatR), validators, interfaces de repositório, mapeamentos
├── SensorClimaCMC.Infrastructure/  Dapper/Npgsql, repositórios, migrator, RabbitMQ
├── SensorClimaCMC.API/             Controllers, middleware, Swagger, SignalR hub, composition root
├── SensorClimaCMC.Worker/          Consumer MQTT/AMQP, Inbox processor, Outbox dispatcher
├── SensorClimaCMC.Web/             Blazor Web App (Interactive Server) — painel com gauges
├── SensorClimaCMC.Simulator/       Publica leituras MQTT como o ESP32 (testes sem hardware)
└── SensorClimaCMC.Tests/           xUnit v3 + Bogus + NSubstitute (+ Testcontainers PostgreSQL)
```

---

## 5. Banco de dados (`database/Tabelas_novo.sql`)

Avaliação do `Tabelas.sql` original — **insuficiente**:
1. `TIMESTAMP` sem fuso → trocar por `TIMESTAMPTZ` (UTC).
2. `Sensors.Name` sem unicidade → necessário para get-or-create idempotente.
3. Sem catálogo de tipos (unidade, faixa para gauges) → `ReadingTypes` + FK.
4. Sem estrutura de Inbox/Outbox/retry → `InboxMessages`, `OutboxMessages`.
5. Sem rastreabilidade mensagem → leitura → `Readings.InboxMessageId`.
6. Consultas de painel (última leitura por sensor/tipo) → view `vw_LatestReadings` + índice `(SensorId, Type, RegisterDate DESC)`.
7. Série temporal grande (~350 mil linhas/dia) → índice BRIN em `RegisterDate`, chaves `uuidv7()` (ordenadas no tempo, PG18+).
8. Índices redundantes do original removidos (`IX_Sensors_Name_CreatedAt`, `IX_Readings_SensorId`).

O script é **idempotente** (`IF NOT EXISTS`, blocos `DO`) e também atualiza um banco criado pelo script antigo.
É executado (a) pelo `docker-entrypoint-initdb.d` na 1ª subida do container e (b) pelo `DatabaseMigrator`
(embedded resource, `pg_advisory_lock`, histórico em `__SchemaHistory`) na subida da API/Worker.
Cópia mantida também em `~/dev/pgsql/Script_Sensors/Tabelas_novo.sql`.

---

## 6. API REST (prefixo `/api`)

| Método | Rota | Descrição |
|--------|------|-----------|
| GET | `/sensors` | Lista sensores (filtro `activeOnly`) |
| GET | `/sensors/{id}` | Detalhe |
| POST | `/sensors` | Cria sensor |
| PUT | `/sensors/{id}` | Atualiza nome/local/ativo e calibração do pluviômetro (`rainMmPerTip`) |
| DELETE | `/sensors/{id}` | Remove sensor (cascata nas leituras) |
| GET | `/sensors/{id}/snapshot` | Última leitura no formato da struct do firmware (Bme280Data/Hdc1080Data/Ccs811Data) |
| GET | `/readings` | Histórico paginado (`sensorId`, `type`, `from`, `to`, `page`, `pageSize`) |
| GET | `/readings/latest` | Última leitura por sensor/tipo |
| GET | `/readings/series` | Série agregada (`sensorId`, `type`, `from`, `to`, `bucketSeconds`) avg/min/max |
| GET | `/readings/stats` | Estatísticas (min/max/avg/count) no período |
| GET | `/reading-types` | Catálogo de tipos (unidade, faixa, limites) |
| GET | `/rain/series` | Chuva em mm por intervalo (`sensorId`, `from`, `to`, `bucketSeconds`, `origin`), total, intensidade 15 min |
| GET | `/weather/now` | Aba Tempo: sensores combinados (média ponderada 1/σ², sem discrepantes) + orvalho, sensação, umidade absoluta, pressão nível do mar, tendência 3 h |
| GET | `/weather/series` | Séries combinadas (`quantities`=temperature,dewpoint,…) |
| GET | `/weather/forecast` | Open-Meteo via Refit (cache 15 min, reserva 6 h; 503 sem fonte e sem cache) |
| GET | `/weather/map` | Camadas NASA GIBS + quadros GOES-East GeoColor (DescribeDomains via Refit) |
| GET | `/dashboard` | Tudo que o painel precisa em 1 chamada |
| GET | `/system/messaging` | Contadores Inbox/Outbox por status |
| GET | `/system/inbox/failed` | Mensagens com falha / dead-letter |
| POST | `/system/inbox/{id}/retry` | Reenfileira mensagem com falha |
| WS | `/hubs/readings` | SignalR: `ReadingRegistered` em tempo real |
| GET | `/health` | Health check (PostgreSQL + RabbitMQ) |

Swagger em `/swagger`.

---

## 7. Frontend (`SensorClimaCMC.Web`)

Blazor Web App, render mode Interactive Server. Consome somente a API (HttpClient tipado + SignalR client).
- **Painel** (`/`): um bloco por sensor — termômetro SVG (temperatura), gauges radiais SVG (umidade, pressão, eCO2, eTVOC), altitude, sparkline dos últimos minutos, hora da última leitura e estado (ao vivo / desatualizado / sem dados).
- **Pluviômetro**: `RainPanel` (componente que carrega os próprios dados de `/api/rain/series`) no Painel e no Panorama (compacto); `RainBars` (barras; traço na base = 0 mm reportado, vazio = sem relato); calibração editável em Sensores.
- **Panorama** (`/overview`): KPIs resumidos; comparação entre sensores de temperatura/umidade (`MultiLineChart` com cor fixa por sensor `--series-N`, `RangeCompare` mín–méd–máx–atual, diferença maior−menor por intervalo); cartões compactos com variação ▲/▼ e mini-série; janela 1h/6h/24h/7d com buckets alinhados (`date_bin`).
- **Tempo** (`/weather`): layout de estação meteorológica — Agora (ícone WMO + previsão 5 dias), Temperaturas, mapa de nuvens
  (Leaflet local + NASA GIBS, animação de quadros de 10 min, marcador com os valores reais), Qualidade do ar (no lugar do vento),
  Pressão, Umidade, Chuva. `CardChart`, `WeatherIcon`, `WeatherMap`. Detalhes: [`docs/TEMPO.md`](docs/TEMPO.md).
- **Sensor** (`/sensors/{id}`): gráfico de linha por tipo com janela (1h, 6h, 24h, 7d), min/méd/máx.
- **Histórico** (`/readings`): tabela paginada com filtros.
- **Sensores** (`/sensors`): cadastro/edição.
- **Sistema** (`/system`): Inbox/Outbox, falhas e reprocessamento.

Diretrizes visuais (taste-skill, *dashboard*): começar dentro da tarefa; rótulo+valor+unidade juntos em tamanho de leitura;
numerais tabulares; distinguir pendente/desatualizado/indisponível/zero; hora da atualização visível; um acento de cor;
sem neon/roxo/glow/badges decorativos; gráficos com rótulo direto e acessíveis (texto/aria).

---

## 8. Git

- `main`: somente a estrutura de pastas (`.gitkeep`) + `.gitignore`/`.gitattributes`.
- `test` e `prd` criadas a partir de `main`. **Branch padrão do GitHub: `prd`** (a página do repositório mostra o README de produção).
- **Todo desenvolvimento é commitado em `test`**. `prd` só recebe merge/PR vindo de `test` — nunca commit direto.
- Repositório GitHub: `SoRRiSoJa/SensorClimaCMC` (privado por padrão).
- Nunca commitar `.env` (credenciais) — usar `.env.example`. Repositório **público**.
- Segredos de desenvolvimento só em user secrets (`UserSecretsId` compartilhado `sensorclima-cmc`), nunca em `appsettings*.json`.

---

## 9. Plano de implementação (checklist)

- [x] F0 — Ambiente: instalar .NET 11 SDK em `~/.dotnet`, PATH, imagens Docker; documentar ajuste do Rider Flatpak.
- [x] F1 — Git: `main` com estrutura; branches `test` e `prd`; trabalhar em `test`.
- [x] F2 — Solução: `.sln`, projetos, referências, CPM, `global.json`, `Directory.Build.props`.
- [x] F3 — Banco: `database/Tabelas_novo.sql` + migrator embarcado.
- [x] F4 — Domain: entidades, structs do firmware, enums, Result/Error, normalização.
- [x] F5 — Application: abstrações, slices CQRS, validators, behaviors, mapeamentos.
- [x] F6 — Infrastructure: Dapper, repositórios, UoW, RabbitMQ (topologia, publisher), DI.
- [x] F7 — Worker: consumer → inbox; inbox processor; outbox dispatcher; limpeza.
- [x] F8 — API: controllers, ProblemDetails, Swagger, SignalR hub + subscriber, health checks, CORS.
- [x] F9 — Web: cliente API, feed realtime, componentes SVG (gauge, termômetro, sparkline, gráfico), páginas.
- [x] F10 — Simulator MQTT.
- [x] F11 — Docker: Dockerfiles, `docker-compose.yml`, RabbitMQ conf/definitions, `.env.example`.
- [x] F12 — Testes: unitários (domínio, parser, validators, handlers) + integração (repositórios via Testcontainers).
- [x] F13 — Documentação: `README.md`, `docs/DOCUMENTACAO.md`, `docs/INSTALACAO.md`.
- [x] F14 — Validação ponta a ponta (compose + simulator) e publicação no GitHub.

---

### Lições registradas
- RabbitMQ 4.4: não usar `load_definitions` (impede criar o usuário padrão) → serviço `rabbitmq-init` importa `definitions.json` via HTTP.
- Nunca rodar `rabbitmq-diagnostics`/`rabbitmqctl` como root no container (corrompe `.erlang.cookie`) → `docker exec -u rabbitmq`.
- Dapper + records posicionais: colunas na ordem do construtor e com tipos exatos (`COUNT(*)::int`).
- Razor: `<text>` direto num `@foreach` dentro de SVG é interpretado como tag Razor → envolver em `<g>`.
- Firmware: `arduino-cli` vem dentro do Arduino IDE Flatpak (`/var/lib/flatpak/app/cc.arduino.IDE2/.../resources/arduino-cli`) → `compile --fqbn esp32:esp32:esp32 --build-path <tmp>` valida o sketch sem abrir a IDE.
- Refit 18 não tem mais `AddRefitClient`: usar `AddRefitGeneratedClient<T>(JsonSerializerContext)` e listar no contexto todo tipo lido/escrito.
- Basemaps CARTO passaram a exigir chave (tiles com "API KEY REQUIRED"); GIBS `Reference_*_15m` em EPSG:3857 vem vazio → usar `Reference_Features`/`Reference_Labels` (Level9).
- Coordenadas da estação (`Weather:*`) são dados pessoais: só em `.env`/user secrets, nunca em `appsettings.json` (repo público).
- Apps file-based (`dotnet run x.cs`) têm `PublishAot=true` por padrão: o cliente SignalR falha no binding por reflection → `#:property PublishAot=false`.

## 10. Comandos

```bash
curl -fsSL https://raw.githubusercontent.com/SoRRiSoJa/SensorClimaCMC/prd/sensorclima.sh | bash   # instala e sobe tudo
./sensorclima.sh dev                                  # infra + user secrets 'sensorclima-cmc' para Rider/dotnet run
./sensorclima.sh help
dotnet build SensorClimaCMC.sln
dotnet test --project SensorClimaCMC.Tests           # MTP (global.json); integração requer Docker (Testcontainers)
docker compose up -d --build                          # stack completa
docker compose --profile simulator up -d simulator    # gera leituras falsas
```

Convenções: identificadores em inglês, documentação em português; `Nullable` e `TreatWarningsAsErrors` ligados;
SQL sempre parametrizado (Dapper); datas sempre UTC (`DateTime.Kind=Utc` ↔ `TIMESTAMPTZ`).
