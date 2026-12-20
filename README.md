# Sensor Clima — Central de Monitoramento e Controle (CMC)

Recebe, grava e exibe **em tempo real** as leituras ambientais publicadas via MQTT pelo firmware
**RemoteSensor** (ESP32 + BME280, HDC1080 e CCS811).

```
ESP32 ──MQTT──▶ RabbitMQ ──▶ Worker (Inbox → PostgreSQL + Outbox) ──▶ API (REST + SignalR) ──▶ Painel Blazor
```

- **Painel**: termômetros, gauges de umidade, pressão, eCO2 e eTVOC, além de altitude e sparklines, atualizados ao vivo.
- **Histórico**: gráficos por sensor (1 h / 6 h / 24 h / 7 dias) com mín/méd/máx e tabela filtrável.
- **Sistema**: estado da Inbox/Outbox, mensagens rejeitadas e botão de reprocessamento.
- **API REST** documentada no Swagger, mais um hub SignalR para os eventos em tempo real.

## Stack

| Camada | Tecnologia |
|--------|------------|
| Runtime | .NET 11, C# (Clean Architecture, CQRS/Vertical Slices) |
| Banco | PostgreSQL 19, Dapper (sem EF Core), scripts SQL versionados |
| Mensageria | RabbitMQ 4.4 + plugin MQTT; padrões Inbox, Outbox, idempotência e retry |
| Aplicação | MediatR 12.5, FluentValidation, Result pattern, Options pattern, Serilog |
| API | ASP.NET Core Controllers, ProblemDetails, Swagger, SignalR, health checks |
| Front | Blazor Web App (Interactive Server), componentes SVG próprios |
| Testes | xUnit v3, Bogus, NSubstitute, Shouldly, Testcontainers |
| Infra | Docker / Docker Compose |

## Instalação em uma linha

```bash
curl -fsSL https://raw.githubusercontent.com/SoRRiSoJa/SensorClimaCMC/prd/sensorclima.sh | bash
```

Só precisa de Docker. O script cuida do resto:
- clona o projeto em `~/SensorClimaCMC`;
- gera o `.env` com senhas aleatórias;
- resolve conflitos de porta (oferece parar containers que já ocupam 1883, 5432…, sem apagar dados; se não puder, escolhe outra porta);
- configura os user secrets de desenvolvimento;
- sobe a stack e espera ficar saudável.

Se o Docker não estiver instalado, ele oferece instalar.

```bash
cd ~/SensorClimaCMC
./sensorclima.sh sim on      # leituras falsas, sem ESP32
./sensorclima.sh esp32       # bloco "mqtt" pronto para o config.json do ESP32
./sensorclima.sh status      # saúde e contadores
./sensorclima.sh help        # todos os comandos
```

| Serviço | URL |
|---------|-----|
| Painel | http://localhost:5090 |
| API / Swagger | http://localhost:5080/swagger |
| Health | http://localhost:5080/health |
| RabbitMQ (gestão) | http://localhost:15672 |
| MQTT (ESP32) | `tcp://<servidor>:1883`, tópico `sensors/readings/{tipo}` |

No `config.json` do ESP32, aponte `mqtt.server` para o IP do servidor e use em `mqtt.username` / `mqtt.password`
os mesmos valores de `RABBITMQ_USER` / `RABBITMQ_PASSWORD`.

## Desenvolvimento

```bash
./sensorclima.sh dev                         # PostgreSQL + RabbitMQ + user secrets (instala o .NET 11 se faltar)
dotnet run --project SensorClimaCMC.API      # http://localhost:5080
dotnet run --project SensorClimaCMC.Worker
dotnet run --project SensorClimaCMC.Web      # http://localhost:5090
dotnet test --project SensorClimaCMC.Tests   # integração precisa de Docker
```

No Rider, a configuração **"Sensor Clima (API + Worker + Web)"** (pasta `.run/`) sobe os três projetos.

## Documentação

- [docs/INSTALACAO.md](docs/INSTALACAO.md): ambiente de desenvolvimento (.NET 11, Rider), servidor e ESP32.
- [docs/DOCUMENTACAO.md](docs/DOCUMENTACAO.md): arquitetura, fluxo das mensagens, banco, API e front.
- [CLAUDE.md](CLAUDE.md): plano de implementação e convenções do projeto.

## Branches

- `main`: estrutura base.
- `test`: todo o desenvolvimento.
- `prd`: produção; recebe somente merge/PR vindo de `test`.
