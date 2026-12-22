# Sensor Clima — Central de Monitoramento e Controle

**Monitore em tempo real a temperatura, a umidade, a pressão e a qualidade do ar medidas por um ESP32, em um painel web.**

O Sensor Clima CMC recebe as leituras que o firmware [RemoteSensor](#o-sensor-esp32) publica via MQTT
(sensores BME280, HDC1080 e CCS811). Ele grava tudo no PostgreSQL e mostra os valores num painel que se atualiza
sozinho, com termômetros, mostradores e gráficos de histórico.

![.NET 11](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL 19](https://img.shields.io/badge/PostgreSQL-19-4169E1?logo=postgresql&logoColor=white)
![RabbitMQ 4.4](https://img.shields.io/badge/RabbitMQ-4.4%20%2B%20MQTT-FF6600?logo=rabbitmq&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)
![Blazor](https://img.shields.io/badge/Blazor-Server-512BD4?logo=blazor&logoColor=white)

![Painel com os sensores em tempo real](docs/images/painel.png)

---

## Sumário

- [O que o sistema faz](#o-que-o-sistema-faz)
- [Instalação em uma linha](#instalação-em-uma-linha)
- [Primeiros passos](#primeiros-passos)
- [Telas](#telas)
- [Como funciona](#como-funciona)
- [API](#api)
- [Comandos do dia a dia](#comandos-do-dia-a-dia)
- [Desenvolvimento](#desenvolvimento)
- [Documentação](#documentação)

---

## O que o sistema faz

| | |
|---|---|
| **Painel ao vivo** | Um bloco por sensor: termômetro, mostradores de umidade, pressão, eCO2 e eTVOC, altitude e um mini-gráfico dos últimos 15 minutos. Os valores mudam assim que a leitura chega, sem recarregar a página. |
| **Panorama** | Visão geral em uma tela: indicadores-resumo (temperatura média e amplitude, umidade, tendência da pressão, qualidade do ar, sensores ao vivo), comparação entre os sensores de temperatura e de umidade (linhas sobrepostas, faixa mín–méd–máx de cada sensor e a diferença entre eles ao longo do tempo) e cartões compactos de todos os sensores com variação no período. Janelas de 1 h, 6 h, 24 h ou 7 dias. |
| **Tempo** | Painel de estação meteorológica: temperatura, umidade e pressão **combinadas** de todos os sensores (média ponderada pela exatidão de cada modelo, descartando o que destoa), sensação térmica, ponto de orvalho, tendência da pressão, qualidade do ar e chuva. A condição do céu e a previsão de 5 dias vêm do Open-Meteo. O **mapa de nuvens por satélite** (NASA GIBS, GOES-East, a cada 10 min) tem animação e o marcador da estação com os valores reais. Veja [docs/TEMPO.md](docs/TEMPO.md). |
| **Estado de cada sensor** | Distingue *ao vivo*, *desatualizado* (sem leitura há mais de 30 s), *sem dados* e *API indisponível*, e mostra a hora da última leitura. |
| **Resumo por ambiente** | Junta os sensores do mesmo local ("ESCRITORIO") numa frase: temperatura, umidade, pressão e qualidade do ar pelo eCO2 ("ar bom", "ar aceitável", "convém ventilar", "ventilar agora"). |
| **Pluviômetro** | Chuva hoje, na última hora e em 24 h, intensidade atual (mm/h, de fraca a muito forte) e barras por hora e por dia. O ESP32 envia o total de basculadas, então nenhuma chuva se perde se o Wi-Fi cair. A calibração (mm por basculada) é editável e vale para todo o histórico. Veja [docs/PLUVIOMETRO.md](docs/PLUVIOMETRO.md). |
| **Histórico** | Gráfico por grandeza em janelas de 1 h, 6 h, 24 h ou 7 dias, com mínima, média e máxima, e uma tabela filtrável e paginada de todas as leituras. |
| **Cadastro automático** | O sensor é criado na primeira leitura que chega; pelo painel dá para renomear, definir o local e desativar. |
| **Nada se perde** | Se o banco cair, as leituras esperam na fila e são gravadas quando ele voltar. Leituras repetidas não são duplicadas, e mensagens inválidas ficam visíveis para reprocessar. |
| **API REST** | Tudo o que o painel mostra está disponível via HTTP, documentado no Swagger, e por WebSocket (SignalR). |
| **Simulador** | Gera leituras realistas no mesmo formato do ESP32, para usar o sistema sem hardware. |

### Grandezas medidas

| Tipo | Grandeza | Unidade | Sensores |
|:---:|---|---|---|
| 1 | Temperatura | °C | BME280, HDC1080 |
| 2 | Umidade relativa | % | BME280, HDC1080 |
| 3 | Pressão atmosférica | hPa | BME280 |
| 4 | Altitude (estimada pela pressão) | m | BME280 |
| 6 | eCO2 (CO₂ equivalente) | ppm | CCS811 |
| 7 | eTVOC (compostos orgânicos voláteis) | ppb | CCS811 |
| 8 | Chuva (total de basculadas → mm na central) | mm | Pluviômetro de báscula |

---

## Instalação em uma linha

**Requisito:** Linux com Docker. Se o Docker não estiver instalado, o script oferece instalar.

```bash
curl -fsSL https://raw.githubusercontent.com/SoRRiSoJa/SensorClimaCMC/prd/sensorclima.sh | bash
```

O que o comando faz:

1. Baixa o projeto em `~/SensorClimaCMC`.
2. Cria o arquivo de configuração `.env` com senhas aleatórias.
3. Verifica as portas. Se alguma já estiver em uso (outro PostgreSQL ou RabbitMQ, por exemplo), pergunta se pode parar o container que a ocupa, sem apagar os dados dele, ou escolhe outra porta livre.
4. Sobe banco, broker MQTT, API, processador e painel, e espera tudo ficar saudável.
5. Mostra os endereços de acesso e o que configurar no ESP32.

```text
  Pronto!

  Painel               http://localhost:5090
  API (Swagger)        http://localhost:5080/swagger
  RabbitMQ             http://localhost:15672   (admin)

  ESP32 — config.json → mqtt
    server 192.168.0.10 · port 1883 · username admin · password: ./sensorclima.sh esp32
```

Rodar o comando de novo é seguro: ele mantém a configuração e os dados.

> Prefere fazer à mão? `git clone`, `cp .env.example .env` (defina as senhas) e `docker compose up -d --build`.
> Detalhes em [docs/INSTALACAO.md](docs/INSTALACAO.md).

---

## Primeiros passos

### 1. Abra o painel

```bash
xdg-open http://localhost:5090          # painel
xdg-open http://localhost:5080/swagger  # API
```

De outro computador ou celular na mesma rede, use o IP do servidor: `http://<ip-do-servidor>:5090`.

### 2. Veja dados chegando, mesmo sem ESP32

```bash
cd ~/SensorClimaCMC
./sensorclima.sh sim on     # liga o simulador; os sensores aparecem em ~10 s
./sensorclima.sh sim off    # desliga
```

### 3. Conecte o sensor ESP32

```bash
./sensorclima.sh esp32
```

O comando imprime o bloco pronto para o `config.json` do firmware:

```json
"mqtt": {
  "server": "192.168.0.10",
  "port": 1883,
  "username": "admin",
  "password": "…",
  "base_topic": "sensors/readings"
}
```

Grave o arquivo no ESP32 (Arduino IDE → *Upload LittleFS*) e reinicie a placa. Os sensores aparecem sozinhos no painel.

#### O sensor ESP32

O firmware RemoteSensor lê os sensores a cada 2 s e publica uma mensagem por grandeza no tópico
`sensors/readings/{tipo}`:

```json
{"Description":"BME280 - ESCRITORIO","Type":1,"Value":25.45}
```

A `Description` ("MODELO - LOCAL") identifica o sensor e o ambiente.

---

## Telas

**Tempo:** sensores combinados, previsão e nuvens por satélite em volta da estação.

![Aba Tempo](docs/images/tempo.png)

| Histórico de um sensor | Painel no celular |
|---|---|
| ![Gráficos de histórico com mínima, média e máxima](docs/images/sensor.png) | ![Painel no celular](docs/images/celular.png) |

**Sistema:** saúde da mensageria e reprocessamento de mensagens rejeitadas.

![Página Sistema](docs/images/sistema.png)

---

## Como funciona

```mermaid
flowchart LR
    ESP["ESP32<br/>BME280 · HDC1080 · CCS811"] -->|MQTT| MQ[("RabbitMQ<br/>fila durável")]
    MQ --> W["Worker .NET"]
    W -->|"Inbox → leitura → Outbox<br/>(uma transação)"| DB[("PostgreSQL")]
    W -->|"evento reading.registered"| MQ
    MQ --> API["API .NET<br/>REST + SignalR"]
    DB --> API
    API -->|"tempo real (SignalR)"| WEB["Painel Blazor"]
    WEB -->|HTTP| API
```

- **Worker:** consome a fila e grava cada mensagem numa *Inbox* antes de confirmar o recebimento. Depois processa: cria o sensor se for novo, converte a pressão de Pa para hPa, valida a faixa física e grava a leitura e o evento (*Outbox*) na mesma transação. Falhas temporárias são tentadas de novo, com intervalos crescentes.
- **API:** expõe os dados via REST e repassa cada nova leitura aos navegadores via SignalR.
- **Painel:** Blazor Server com mostradores e gráficos SVG próprios, acessíveis e legíveis à distância.

| Camada | Tecnologia |
|---|---|
| Linguagem / runtime | C# / .NET 11 — Clean Architecture, CQRS em *vertical slices* |
| Dados | PostgreSQL 19, Dapper (SQL explícito, sem ORM) |
| Mensageria | RabbitMQ 4.4 com plugin MQTT; padrões Inbox, Outbox, idempotência e retry |
| Aplicação | MediatR, FluentValidation, Result pattern, Options pattern, Serilog |
| Interface | ASP.NET Core (Controllers, Swagger, SignalR) e Blazor |
| Testes | xUnit v3, Bogus, NSubstitute, Shouldly, Testcontainers |
| Infraestrutura | Docker Compose; script `sensorclima.sh` |

---

## API

Documentação interativa em **http://localhost:5080/swagger**. Principais rotas:

| Método | Rota | Para quê |
|---|---|---|
| GET | `/api/dashboard` | Tudo o que o painel precisa, numa chamada |
| GET | `/api/sensors` · `/api/sensors/{id}` | Sensores cadastrados |
| POST · PUT · DELETE | `/api/sensors[/{id}]` | Cadastrar, editar e remover sensores |
| GET | `/api/sensors/{id}/snapshot` | Última leitura no formato das structs do firmware |
| GET | `/api/readings` | Histórico paginado (filtros: sensor, tipo, período) |
| GET | `/api/readings/latest` | Última leitura de cada sensor e grandeza |
| GET | `/api/readings/series` | Série agregada (média, mín, máx por intervalo) para gráficos |
| GET | `/api/readings/stats` | Mínima, máxima, média e contagem num período |
| GET | `/api/rain/series` | Chuva em mm por intervalo, total e intensidade atual |
| GET | `/api/weather/now` · `/api/weather/series` | Aba Tempo: valores combinados dos sensores e grandezas derivadas (agora e séries) |
| GET | `/api/weather/forecast` · `/api/weather/map` | Previsão (Open-Meteo) e camadas do mapa de nuvens (NASA GIBS) |
| GET | `/api/system/messaging` | Estado da Inbox e da Outbox |
| POST | `/api/system/inbox/{id}/retry` | Reprocessar uma mensagem rejeitada |
| GET | `/health` | Saúde (PostgreSQL + RabbitMQ) |
| WS | `/hubs/readings` | SignalR: evento `ReadingRegistered` a cada leitura |

```bash
curl -s "http://localhost:5080/api/readings/latest" | jq
```

Os erros seguem o padrão ProblemDetails (RFC 9457), e todas as datas estão em UTC.

---

## Comandos do dia a dia

Dentro da pasta do projeto (`~/SensorClimaCMC`):

| Comando | O que faz |
|---|---|
| `./sensorclima.sh` | Instala ou sobe tudo e espera ficar saudável |
| `./sensorclima.sh status` | Containers, saúde e contadores de mensagens |
| `./sensorclima.sh logs [api worker …]` | Acompanha os logs |
| `./sensorclima.sh sim on\|off` | Liga ou desliga o simulador |
| `./sensorclima.sh esp32` | Mostra a configuração MQTT para o ESP32 |
| `./sensorclima.sh down` / `up` | Para ou sobe a stack (os dados são mantidos) |
| `./sensorclima.sh update` | Baixa a versão nova e reinstala |
| `./sensorclima.sh uninstall [--purge]` | Remove; `--purge` apaga também os dados |
| `./sensorclima.sh help` | Lista completa |

---

## Desenvolvimento

```bash
git clone https://github.com/SoRRiSoJa/SensorClimaCMC.git && cd SensorClimaCMC
git checkout test
./sensorclima.sh dev          # PostgreSQL + RabbitMQ no Docker, user secrets, .NET 11 se faltar

dotnet run --project SensorClimaCMC.API        # http://localhost:5080/swagger
dotnet run --project SensorClimaCMC.Worker
dotnet run --project SensorClimaCMC.Web        # http://localhost:5090
dotnet run --project SensorClimaCMC.Simulator  # opcional

dotnet test --project SensorClimaCMC.Tests     # 71 testes; integração usa Docker
```

No **Rider**, a configuração *"Sensor Clima (API + Worker + Web)"* sobe os três projetos de uma vez.
Nenhuma senha fica no código: em desenvolvimento elas vêm dos *user secrets* (`sensorclima-cmc`), e em produção do `.env`.

```
SensorClimaCMC/
├── SensorClimaCMC.Domain/          entidades, structs do firmware, regras
├── SensorClimaCMC.Application/     casos de uso (CQRS), validações
├── SensorClimaCMC.Infrastructure/  PostgreSQL (Dapper), RabbitMQ, migrações
├── SensorClimaCMC.API/             REST, SignalR, health checks
├── SensorClimaCMC.Worker/          fila MQTT → Inbox → leituras → Outbox
├── SensorClimaCMC.Web/             painel Blazor
├── SensorClimaCMC.Simulator/       simulador do ESP32
├── SensorClimaCMC.Tests/           testes unitários e de integração
├── database/                       Tabelas_novo.sql e migrações
├── infra/rabbitmq/                 configuração do broker
├── docker-compose.yml · Dockerfile · sensorclima.sh
└── docs/                           documentação
```

**Branches:** `test` recebe o desenvolvimento; `prd` é produção e só recebe mudanças por pull request vindo de `test`.

---

## Documentação

| Documento | Conteúdo |
|---|---|
| [docs/INSTALACAO.md](docs/INSTALACAO.md) | Instalação detalhada: servidor, desenvolvimento, Rider, ESP32 e solução de problemas |
| [docs/PLUVIOMETRO.md](docs/PLUVIOMETRO.md) | Pluviômetro: ligação ao ESP32, firmware, teste de bancada e calibração |
| [docs/TEMPO.md](docs/TEMPO.md) | Aba Tempo: combinação dos sensores, fórmulas, fontes públicas (Open-Meteo, NASA GIBS), API e **coordenadas da estação** |
| [docs/DOCUMENTACAO.md](docs/DOCUMENTACAO.md) | Arquitetura, contrato do firmware, confiabilidade da mensageria, banco de dados, API e configuração |
| [CLAUDE.md](CLAUDE.md) | Plano de implementação e convenções do projeto |
| [database/Tabelas_novo.sql](database/Tabelas_novo.sql) | Script do banco de dados |
