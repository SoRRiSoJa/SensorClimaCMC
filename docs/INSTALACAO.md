# Instalação — Sensor Clima CMC

## 0. Caminho rápido

```bash
curl -fsSL https://raw.githubusercontent.com/SoRRiSoJa/SensorClimaCMC/prd/sensorclima.sh | bash
```

O `sensorclima.sh` instala e opera o projeto. Rodar de novo é seguro: ele preserva o `.env` e os dados.

| Comando | O que faz |
|---------|-----------|
| `./sensorclima.sh` (`install`) | Verifica o Docker, cria o `.env` com senhas aleatórias, resolve portas, sincroniza os user secrets, sobe tudo e espera a API e o painel ficarem saudáveis |
| `./sensorclima.sh dev` | Sobe só PostgreSQL + RabbitMQ, instala o .NET 11 em `~/.dotnet` se faltar e grava os user secrets, para rodar pelo Rider |
| `./sensorclima.sh sim on\|off` | Liga ou desliga o simulador do ESP32 |
| `./sensorclima.sh esp32` | Imprime o bloco `mqtt` do `config.json` com IP, porta, usuário e senha |
| `./sensorclima.sh status` · `logs [serviço]` | Estado, saúde, contadores e logs |
| `./sensorclima.sh update` | `git pull` + install |
| `./sensorclima.sh uninstall [--purge]` | Remove a stack e oferece religar os containers que tinha parado. `--purge` apaga dados, imagens e secrets |

**Conflitos de porta:** se outro container já usa uma porta (por exemplo, um RabbitMQ antigo na 1883), o script pergunta se pode
parar o projeto compose dele. Os volumes são preservados e o reinício automático é desligado; o `uninstall` religa.
Se você recusar, ou se a porta for de um processo fora do Docker, ele grava uma porta livre no `.env`.
Para responder "sim" a tudo: `SENSORCLIMA_YES=1`.

## 1. Pré-requisitos

| Ferramenta | Versão | Observação |
|------------|--------|------------|
| .NET SDK | 11.0.100 ou superior | `global.json` fixa 11.0.100 com `rollForward: latestFeature` |
| Docker + Compose | Docker 24+ / Compose v2 | Necessário para a infraestrutura e os testes de integração |
| Git | qualquer | |
| (opcional) JetBrains Rider | 2026.3+ | ou VS Code / Visual Studio |

## 2. .NET 11 SDK (Linux, sem pacote da distro)

No Fedora o pacote `dotnet-sdk` costuma ficar atrás. O script oficial instala o SDK no diretório do usuário,
sem `sudo` e sem conflitar com o `/usr/bin/dotnet`:

```bash
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
bash /tmp/dotnet-install.sh --channel 11.0 --install-dir "$HOME/.dotnet"

# coloca ~/.dotnet à frente do /usr/bin/dotnet em todo shell novo
mkdir -p ~/.bashrc.d
cat > ~/.bashrc.d/dotnet.sh <<'SH'
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
SH
source ~/.bashrc.d/dotnet.sh
dotnet --list-sdks     # deve listar 11.0.1xx
```

Os SDKs antigos (8, 9, 10) podem continuar instalados em paralelo: o `global.json` escolhe o certo.

## 3. Rider (Flatpak)

O Rider do Flathub (`com.jetbrains.Rider`) já tem `filesystems=host`, então enxerga `~/.dotnet`.
Ele também tem *shims* para o `docker` do host (`FLATPAK_SHIMS_PRECONFIGURED`).

1. Abra `SensorClimaCMC.sln`.
2. **Settings → Build, Execution, Deployment → Toolset and Build**:
   - *.NET CLI executable path*: `/home/<usuario>/.dotnet/dotnet`
   - *Use MSBuild version*: a do SDK 11 (`~/.dotnet/sdk/11.0.xxx/MSBuild.dll`)

   Normalmente o Rider detecta isso sozinho, porque o `global.json` pede o SDK 11. Só ajuste se a
   solução reclamar de *"SDK 11.0.100 not found"*.
3. Se o Rider não achar o SDK por falta de variável de ambiente:
   ```bash
   flatpak override --user --env=DOTNET_ROOT=$HOME/.dotnet com.jetbrains.Rider
   ```
   Reinicie o Rider depois disso.
4. As configurações de execução versionadas em `.run/` aparecem sozinhas:
   - **Infra (postgres + rabbitmq)**: sobe só a infraestrutura pelo compose.
   - **Sensor Clima (API + Worker + Web)**: sobe os três projetos juntos (perfis `http` do `launchSettings.json`).
5. Testes: o *Unit Tests* do Rider roda xUnit v3 (Microsoft.Testing.Platform). Os testes de integração
   precisam do Docker acessível. Se o shim não for usado, libere o socket com
   `flatpak override --user --filesystem=/run/docker.sock com.jetbrains.Rider`.

## 4. Ambiente de desenvolvimento

```bash
git clone https://github.com/SoRRiSoJa/SensorClimaCMC.git
cd SensorClimaCMC
git checkout test                      # todo desenvolvimento acontece em test

./sensorclima.sh dev                   # infraestrutura + user secrets (cria o .env se faltar)
dotnet build
dotnet run --project SensorClimaCMC.API       # http://localhost:5080/swagger
dotnet run --project SensorClimaCMC.Worker
dotnet run --project SensorClimaCMC.Web       # http://localhost:5090
dotnet run --project SensorClimaCMC.Simulator # leituras falsas (opcional)
```

### Segredos (user secrets)

Nenhuma senha fica no repositório. Em desenvolvimento, API, Worker e Simulator compartilham o mesmo
`UserSecretsId` (`sensorclima-cmc`), que o `./sensorclima.sh dev` (ou `./sensorclima.sh secrets`) preenche a partir do `.env`:

| Chave | Exemplo |
|-------|---------|
| `ConnectionStrings:Postgres` | `Host=localhost;Port=5432;Database=sensorclima;Username=sensorclima;Password=…` |
| `RabbitMq:HostName` / `Port` / `UserName` / `Password` | `localhost` / `5672` / `admin` / `…` |
| `RabbitMq:MqttPort` | `1883` (usado pelo Simulator) |

Manualmente: `dotnet user-secrets set --id sensorclima-cmc "RabbitMq:Password" "…"`.
Sem os secrets, a API e o Worker param na subida com uma mensagem dizendo o que configurar.
Em containers, os valores vêm do `.env` (variáveis de ambiente).

### Conflito de portas com containers existentes

Se já houver outro PostgreSQL (5432) ou RabbitMQ (1883/5672/15672/15675) rodando na máquina, há duas saídas:
- pare os containers antigos (`docker stop <nome>`), ou
- mude as portas no `.env` (`POSTGRES_PORT=5433`, `MQTT_PORT=1884`…) e aponte a aplicação para elas
  (`ConnectionStrings__Postgres="Host=localhost;Port=5433;…"`, `RabbitMq__Port=5673`).

### Testes

```bash
dotnet test --project SensorClimaCMC.Tests
```

Os testes de integração sobem um `postgres:19` via Testcontainers, então o Docker precisa estar rodando.

## 5. Servidor (produção)

```bash
SENSORCLIMA_DIR=/opt/sensorclima bash -c "$(curl -fsSL https://raw.githubusercontent.com/SoRRiSoJa/SensorClimaCMC/prd/sensorclima.sh)"
cd /opt/sensorclima && ./sensorclima.sh status
```

O que o compose resolve sozinho:
- **postgres**: na 1ª subida executa `database/Tabelas_novo.sql`. Em toda subida, a API e o Worker aplicam scripts novos de `database/migrations` (com lock, cada um uma vez só).
- **rabbitmq**: liga os plugins MQTT, Web-MQTT e management e cria o usuário do `.env`.
- **rabbitmq-init**: importa a fila durável `sensorclima.readings.ingest`, o exchange `sensorclima.events` e o binding `amq.topic → sensors.readings.#`. Ele termina com código 0.
- **api / worker / web**: sobem quando o banco está saudável e a topologia foi importada. `restart: unless-stopped`.
- Os volumes nomeados `pgdata` e `rabbitmq-data` mantêm os dados entre atualizações.

**Coordenadas da estação** (aba Tempo: previsão e centro do mapa de nuvens). O padrão é o centro de São Paulo. Ajuste no `.env`
(`WEATHER_LATITUDE`, `WEATHER_LONGITUDE`, `WEATHER_LOCATION_NAME`, `WEATHER_ELEVATION_M`) e rode `docker compose up -d api`.
Em desenvolvimento, use `dotnet user-secrets --id sensorclima-cmc set "Weather:Latitude" "<lat>"` (e `Longitude`).
O repositório é público: não grave a sua localização em `appsettings.json`. Veja [TEMPO.md](TEMPO.md) §5.
Para simular uma estação no seu local, use `SIMULATOR_LOCATION` (ex.: o nome da cidade) e deixe `SIMULATOR_ELEVATION_M` vazio:
o simulador usa `WEATHER_ELEVATION_M` e envia a pressão da estação, como o BME280 real.
A API precisa de saída para `api.open-meteo.com` e `gibs.earthdata.nasa.gov`, e o navegador de quem abre o painel precisa de
acesso a `gibs.earthdata.nasa.gov` (imagens do mapa).

Atualizar: `./sensorclima.sh update`.
Backup do banco: `docker compose exec postgres pg_dump -U sensorclima sensorclima > backup.sql`.

Portas que precisam estar abertas no firewall: **1883** (ESP32) e **5090** (painel). Opcionais: 5080 (API) e 15672 (gestão do RabbitMQ).
Em produção, ponha o painel atrás de um proxy reverso com TLS (nginx/Caddy). O SignalR usa WebSocket em `/_blazor`.

## 6. ESP32 (RemoteSensor)

No `config.json` do firmware:

```json
{
  "mqtt": {
    "server": "<IP do servidor>",
    "port": 1883,
    "username": "<RABBITMQ_USER>",
    "password": "<RABBITMQ_PASSWORD>",
    "base_topic": "sensors/readings"
  }
}
```

Os demais campos (`wifi`, `i2c`, `sensors.*.location`, `reading_interval_ms`) continuam como estão.
O `location` de cada sensor vira o local exibido no painel (`"BME280 - ESCRITORIO"`).

Os sensores aparecem sozinhos no painel na primeira leitura.

## 7. Problemas conhecidos

| Sintoma | Causa / solução |
|---------|-----------------|
| RabbitMQ reinicia com `eacces` no `.erlang.cookie` | Algum comando rodou como root dentro do container (ex.: `docker exec rabbitmq rabbitmq-diagnostics`). Use `docker exec -u rabbitmq …`. O healthcheck do compose usa checagem TCP justamente por isso. |
| `rabbitmq-init` sai com erro | O usuário ou senha do `.env` difere do volume existente (o usuário padrão só é criado na 1ª subida). Corrija o `.env` ou recrie o volume `rabbitmq-data`. |
| Painel mostra "indisponível" | A API está fora ou `Api__BaseUrl` está errado. Veja `docker compose logs api web`. |
| Painel mostra "desatualizado" | Nenhuma leitura há mais de 30 s. Veja o ESP32, a fila em http://localhost:15672 e `docker compose logs worker`. |
| Aba Tempo: "Previsão indisponível" ou mapa sem nuvens | A API ou o navegador não alcançam `api.open-meteo.com` / `gibs.earthdata.nasa.gov` (firewall, proxy, sem internet). As medições dos sensores continuam funcionando. Veja `docker compose logs api \| grep -i "open-meteo\|gibs"`. |
| Aba Tempo: pressão ao nível do mar "—" | O sensor já envia pressão ao nível do mar (caso do simulador) ou `WEATHER_ELEVATION_M` está errado. Ver [TEMPO.md](TEMPO.md) §2. |
| Mensagens em "Rejeitadas" na página Sistema | Payload inválido (ex.: `nan` de sensor com falha). Depois de corrigir a causa, use "Reprocessar". |

## 8. (Opcional) taste-skill para o Claude Code

As diretrizes visuais do painel seguem a [taste-skill](https://github.com/Leonxlnx/taste-skill).
Para instalá-la no Claude Code (precisa do Node 22+):

```bash
sudo dnf install nodejs        # ou nvm
npx skills add Leonxlnx/taste-skill --skill design-taste-frontend
```
