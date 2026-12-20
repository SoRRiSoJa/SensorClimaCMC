#!/usr/bin/env bash
# =====================================================================================
#  Sensor Clima CMC — instalação e operação em uma linha
#
#    curl -fsSL https://raw.githubusercontent.com/SoRRiSoJa/SensorClimaCMC/prd/sensorclima.sh | bash
#
#  Dentro do repositório:  ./sensorclima.sh [comando]      (./sensorclima.sh help)
#
#  Variáveis opcionais: SENSORCLIMA_DIR (destino do clone, padrão ~/SensorClimaCMC),
#  SENSORCLIMA_BRANCH (padrão prd), SENSORCLIMA_YES=1 (responde "sim" a tudo),
#  POSTGRES_PASSWORD / RABBITMQ_USER / RABBITMQ_PASSWORD (usadas ao criar o .env).
# =====================================================================================
set -Eeuo pipefail

REPO_URL="https://github.com/SoRRiSoJa/SensorClimaCMC.git"
PROJECT="sensorclima"
SECRETS_ID="sensorclima-cmc"
STATE_DIR=".sensorclima"

# ── aparência ────────────────────────────────────────────────────────────────────────
if [[ -t 1 && -z "${NO_COLOR:-}" ]]; then
  B=$'\e[1m'; D=$'\e[2m'; R=$'\e[0m'; RED=$'\e[31m'; GRN=$'\e[32m'; YLW=$'\e[33m'; BLU=$'\e[34m'
else
  B=""; D=""; R=""; RED=""; GRN=""; YLW=""; BLU=""
fi
step() { printf '\n%s›%s %s%s%s\n' "$BLU" "$R" "$B" "$*" "$R"; }
ok()   { printf '  %s✓%s %s\n' "$GRN" "$R" "$*"; }
info() { printf '  %s·%s %s\n' "$D" "$R" "$*"; }
warn() { printf '  %s!%s %s\n' "$YLW" "$R" "$*"; }
die()  { printf '\n  %s✗ %s%s\n\n' "$RED" "$*" "$R" >&2; exit 1; }
trap 'die "Falhou na linha $LINENO: $BASH_COMMAND"' ERR

banner() {
  printf '\n%s  Sensor Clima%s %s— Central de Monitoramento e Controle%s\n' "$B" "$R" "$D" "$R"
}

# Há terminal utilizável? (/dev/tty pode existir sem terminal controlador: cron, CI)
tty_ok() { (: < /dev/tty) 2> /dev/null; }

# Pergunta sim/não lendo do terminal (funciona também em "curl | bash").
confirm() {
  local question="$1" default="${2:-s}" answer
  [[ "${SENSORCLIMA_YES:-}" == 1 ]] && return 0
  tty_ok || return 1   # sem terminal: conservador (use SENSORCLIMA_YES=1 para aceitar)
  local hint="[S/n]"; [[ "$default" == n ]] && hint="[s/N]"
  printf '  %s?%s %s %s ' "$YLW" "$R" "$question" "$hint" > /dev/tty
  read -r answer < /dev/tty || answer=""
  answer="${answer:-$default}"
  [[ "${answer,,}" == s* || "${answer,,}" == y* ]]
}

# Perguntas destrutivas: ignoram SENSORCLIMA_YES e, sem terminal, respondem "não".
confirm_danger() {
  tty_ok || return 1
  SENSORCLIMA_YES=0 confirm "$1" n
}

has() { command -v "$1" > /dev/null 2>&1; }

# ── bootstrap: rodando via "curl | bash" ou fora do repositório ──────────────────────
locate_root() {
  local src="${BASH_SOURCE[0]:-}"
  if [[ -n "$src" && -f "$src" ]]; then
    local dir; dir="$(cd "$(dirname "$src")" && pwd)"
    if [[ -f "$dir/docker-compose.yml" ]] && grep -q "^name: $PROJECT" "$dir/docker-compose.yml"; then
      echo "$dir"; return
    fi
  fi
  echo ""
}

bootstrap() {
  local dir="${SENSORCLIMA_DIR:-$HOME/SensorClimaCMC}" branch="${SENSORCLIMA_BRANCH:-prd}"
  banner
  step "Baixando o projeto"
  has git || die "git não encontrado. Instale (ex.: sudo dnf install git / sudo apt install git) e rode de novo."
  if [[ -d "$dir/.git" ]]; then
    git -C "$dir" fetch --quiet origin "$branch"
    git -C "$dir" checkout --quiet "$branch"
    git -C "$dir" pull --quiet --ff-only origin "$branch"
    ok "Atualizado em $dir ($branch)"
  else
    [[ -e "$dir" ]] && die "$dir já existe e não é um clone do projeto. Defina SENSORCLIMA_DIR=outro/caminho."
    git clone --quiet --branch "$branch" "$REPO_URL" "$dir"
    ok "Clonado em $dir ($branch)"
  fi
  chmod +x "$dir/sensorclima.sh"
  if tty_ok; then exec bash "$dir/sensorclima.sh" "$@" < /dev/tty; fi
  exec bash "$dir/sensorclima.sh" "$@"
}

# ── .env ─────────────────────────────────────────────────────────────────────────────
env_get() { grep -E "^$1=" .env 2> /dev/null | tail -1 | cut -d= -f2- || true; }
env_set() {
  if grep -qE "^$1=" .env; then sed -i "s|^$1=.*|$1=$2|" .env; else printf '%s=%s\n' "$1" "$2" >> .env; fi
}
gen_password() { (set +o pipefail; LC_ALL=C tr -dc 'A-Za-z0-9' < /dev/urandom | head -c 24); }

ENV_CREATED=0
ensure_env() {
  step "Configuração (.env)"
  if [[ -f .env ]]; then
    ok ".env existente preservado"
  else
    cp .env.example .env
    chmod 600 .env
    env_set POSTGRES_PASSWORD "${POSTGRES_PASSWORD:-$(gen_password)}"
    env_set RABBITMQ_USER "${RABBITMQ_USER:-admin}"
    env_set RABBITMQ_PASSWORD "${RABBITMQ_PASSWORD:-$(gen_password)}"
    ENV_CREATED=1
    ok ".env criado com senhas aleatórias (chmod 600)"
  fi
  local p
  for p in POSTGRES_PASSWORD RABBITMQ_PASSWORD; do
    [[ "$(env_get $p)" == "troque-esta-senha" || -z "$(env_get $p)" ]] && { env_set $p "$(gen_password)"; warn "$p era o valor de exemplo — gerada uma senha nova"; }
  done
  return 0
}

# Volumes antigos guardam as senhas da 1ª subida: um .env novo não casaria com eles.
check_stale_volumes() {
  [[ $ENV_CREATED == 1 ]] || return 0
  local vols; vols="$(docker volume ls -q --filter "label=com.docker.compose.project=$PROJECT")"
  [[ -z "$vols" ]] && return 0
  warn "Existem volumes de uma instalação anterior, criados com outras senhas:"
  printf '      %s\n' $vols
  if confirm_danger "Apagar esses volumes (os dados antigos serão perdidos)?"; then
    docker compose down -v --remove-orphans > /dev/null 2>&1 || true
    ok "Volumes antigos removidos"
  else
    rm -f .env
    die "Instalação interrompida. Restaure o .env anterior (as senhas dos volumes) e rode de novo."
  fi
}

# ── pré-requisitos ───────────────────────────────────────────────────────────────────
ensure_docker() {
  step "Pré-requisitos"
  if ! has docker; then
    warn "Docker não encontrado."
    if confirm "Instalar o Docker agora pelo script oficial (get.docker.com, requer sudo)?"; then
      has curl || die "curl não encontrado."
      curl -fsSL https://get.docker.com | sudo sh
      sudo systemctl enable --now docker
      sudo usermod -aG docker "$USER"
      ok "Docker instalado"
      die "Saia e entre de novo na sessão (grupo docker) e rode o comando outra vez."
    fi
    die "Instale o Docker: https://docs.docker.com/engine/install/"
  fi
  if ! docker info > /dev/null 2>&1; then
    if [[ -S /var/run/docker.sock ]] && ! [[ -w /var/run/docker.sock ]]; then
      die "Sem permissão no Docker. Rode: sudo usermod -aG docker $USER  (e entre de novo na sessão)"
    fi
    if has systemctl && confirm "O serviço do Docker está parado. Iniciar agora (sudo)?"; then
      sudo systemctl enable --now docker
    fi
    docker info > /dev/null 2>&1 || die "O Docker não está respondendo."
  fi
  docker compose version > /dev/null 2>&1 || die "Docker Compose v2 não encontrado (plugin 'docker compose')."
  has curl || die "curl não encontrado."
  ok "Docker $(docker version --format '{{.Server.Version}}'), Compose $(docker compose version --short)"
}

# ── portas ───────────────────────────────────────────────────────────────────────────
PORTS=(
  "MQTT_PORT:1883:MQTT (ESP32)"
  "POSTGRES_PORT:5432:PostgreSQL"
  "AMQP_PORT:5672:RabbitMQ AMQP"
  "RABBITMQ_UI_PORT:15672:RabbitMQ gestão"
  "WEB_MQTT_PORT:15675:MQTT WebSocket"
  "API_PORT:5080:API"
  "WEB_PORT:5090:Painel"
)

port_busy() {
  local p="$1"
  if has ss; then [[ -n "$(ss -Hltn "sport = :$p" 2> /dev/null)" ]]; return; fi
  (exec 3<> "/dev/tcp/127.0.0.1/$p") 2> /dev/null
}

# Container (de outro projeto) que publica a porta: "id|nome|projeto compose"
port_container() {
  docker ps --format '{{.ID}}|{{.Names}}|{{.Label "com.docker.compose.project"}}|{{.Ports}}' \
    | grep -E "(0\.0\.0\.0|\[::\]|127\.0\.0\.1):$1->" | head -1 | cut -d'|' -f1-3 || true
}

stop_foreign() {
  local cid="$1" name="$2" proj="$3" ids
  if [[ -n "$proj" ]]; then
    ids="$(docker ps -q --filter "label=com.docker.compose.project=$proj")"
  else
    ids="$cid"
  fi
  mkdir -p "$STATE_DIR"
  local id n
  for id in $ids; do
    n="$(docker inspect --format '{{.Name}}' "$id" | sed 's#^/##')"
    docker update --restart=no "$id" > /dev/null
    docker stop "$id" > /dev/null
    grep -qx "$n" "$STATE_DIR/stopped-containers" 2> /dev/null || echo "$n" >> "$STATE_DIR/stopped-containers"
    ok "Container '$n' parado e sem reinício automático (dados preservados)"
  done
}

resolve_ports() {
  step "Portas"
  local entry key def label port owner cid name proj next
  for entry in "${PORTS[@]}"; do
    IFS=: read -r key def label <<< "$entry"
    port="$(env_get "$key")"; port="${port:-$def}"
    if ! port_busy "$port"; then info "$label → $port"; continue; fi
    owner="$(port_container "$port")"
    if [[ -n "$owner" ]]; then
      IFS='|' read -r cid name proj <<< "$owner"
      if [[ "$proj" == "$PROJECT" ]]; then info "$label → $port (já é desta instalação)"; continue; fi
      warn "$label: a porta $port está com o container '$name'${proj:+ (projeto '$proj')}"
      if confirm "Parar '${proj:-$name}' para liberar a porta? (volumes e dados são mantidos)"; then
        stop_foreign "$cid" "$name" "$proj"
        sleep 1
        port_busy "$port" || { info "$label → $port"; continue; }
      fi
    else
      warn "$label: a porta $port está ocupada por um processo fora do Docker"
    fi
    next=$((port + 1)); while port_busy "$next"; do next=$((next + 1)); done
    env_set "$key" "$next"
    warn "$label → $next (porta alternativa gravada no .env)"
    [[ "$key" == MQTT_PORT ]] && warn "Configure o ESP32 com mqtt.port = $next"
  done
  return 0
}

# ── .NET SDK e user secrets (desenvolvimento local: Rider / dotnet run) ──────────────
use_local_dotnet() {
  if [[ -x "$HOME/.dotnet/dotnet" && ":$PATH:" != *":$HOME/.dotnet:"* ]]; then
    export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
  fi
}

has_sdk11() {
  use_local_dotnet
  local sdks=""; has dotnet && sdks="$(dotnet --list-sdks 2> /dev/null || true)"
  [[ "$sdks" =~ (^|$'\n')(1[1-9]|[2-9][0-9])\. ]]
}

ensure_sdk() {
  has_sdk11 && { ok ".NET SDK $(dotnet --version)"; return 0; }
  warn ".NET 11 SDK não encontrado"
  confirm "Instalar o .NET 11 SDK em ~/.dotnet (script oficial, sem sudo)?" || return 0
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$STATE_DIR/dotnet-install.sh"
  run_logged ".NET 11 SDK" bash "$STATE_DIR/dotnet-install.sh" --channel 11.0 --install-dir "$HOME/.dotnet"
  if [[ -d "$HOME/.bashrc.d" || -f "$HOME/.bashrc" ]] && ! grep -qs 'HOME/.dotnet' "$HOME/.bashrc" "$HOME"/.bashrc.d/* ; then
    mkdir -p "$HOME/.bashrc.d"
    printf 'export DOTNET_ROOT="$HOME/.dotnet"\nexport PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"\n' > "$HOME/.bashrc.d/dotnet.sh"
    grep -qs 'bashrc.d' "$HOME/.bashrc" || printf '\nfor f in ~/.bashrc.d/*; do [ -r "$f" ] && . "$f"; done\n' >> "$HOME/.bashrc"
    ok "PATH configurado em ~/.bashrc.d/dotnet.sh (abra um terminal novo)"
  fi
  use_local_dotnet
}

sync_secrets() {
  if ! has_sdk11; then
    info "SDK .NET 11 não encontrado — user secrets não configurados (só necessários para rodar fora do Docker)"
    return 0
  fi
  local user pass
  user="$(env_get RABBITMQ_USER)"; pass="$(env_get RABBITMQ_PASSWORD)"
  local -A s=(
    ["ConnectionStrings:Postgres"]="Host=localhost;Port=$(env_get POSTGRES_PORT);Database=$(env_get POSTGRES_DB);Username=$(env_get POSTGRES_USER);Password=$(env_get POSTGRES_PASSWORD)"
    ["RabbitMq:HostName"]="localhost"
    ["RabbitMq:Port"]="$(env_get AMQP_PORT)"
    ["RabbitMq:UserName"]="$user"
    ["RabbitMq:Password"]="$pass"
    ["RabbitMq:MqttPort"]="$(env_get MQTT_PORT)"
  )
  local k
  for k in "${!s[@]}"; do dotnet user-secrets set --id "$SECRETS_ID" "$k" "${s[$k]}" > /dev/null; done
  ok "User secrets '$SECRETS_ID' sincronizados com o .env (API, Worker e Simulator)"
}

# ── stack ────────────────────────────────────────────────────────────────────────────
compose() { docker compose "$@"; }

wait_for() {
  local what="$1" timeout="$2"; shift 2
  local start=$SECONDS
  printf '  %s…%s %s ' "$D" "$R" "$what"
  until "$@" > /dev/null 2>&1; do
    if (( SECONDS - start > timeout )); then printf '%s✗%s\n' "$RED" "$R"; return 1; fi
    printf '.'; sleep 2
  done
  printf '%s✓%s %s(%ss)%s\n' "$GRN" "$R" "$D" "$((SECONDS - start))" "$R"
}

# Roda um comando longo com indicador de progresso; em caso de erro mostra o fim do log.
run_logged() {
  local what="$1"; shift
  mkdir -p "$STATE_DIR"
  local log="$STATE_DIR/last-run.log" start=$SECONDS spin='⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏' i=0
  "$@" > "$log" 2>&1 &
  local pid=$!
  [[ -t 1 ]] || printf '  %s…%s %s\n' "$D" "$R" "$what"
  while [[ -t 1 ]] && kill -0 "$pid" 2> /dev/null; do
    printf '\r  %s%s%s %s %s(%ss)%s' "$BLU" "${spin:i++%${#spin}:1}" "$R" "$what" "$D" "$((SECONDS - start))" "$R"
    sleep 0.2
  done
  if wait "$pid"; then
    printf '\r  %s✓%s %s %s(%ss)%s\033[K\n' "$GRN" "$R" "$what" "$D" "$((SECONDS - start))" "$R"
  else
    printf '\r  %s✗%s %s\033[K\n\n' "$RED" "$R" "$what"
    tail -n 25 "$log" | sed 's/^/    /'
    die "Falhou. Log completo em $PWD/$log"
  fi
}

api_healthy() { [[ "$(curl -fsS "http://localhost:$(env_get API_PORT)/health" 2> /dev/null)" == *'"status":"Healthy"'* ]]; }
web_up()      { curl -fsS -o /dev/null "http://localhost:$(env_get WEB_PORT)/"; }
init_done()   { [[ "$(docker inspect -f '{{.State.Status}}:{{.State.ExitCode}}' "$(compose ps -aq rabbitmq-init)" 2> /dev/null)" == "exited:0" ]]; }

start_stack() {
  step "Construindo e subindo os containers"
  run_logged "Imagens e containers (a 1ª vez leva alguns minutos)" compose up -d --build --remove-orphans --quiet-pull
  wait_for "RabbitMQ: fila e exchanges" 180 init_done \
    || die "rabbitmq-init falhou. Veja: ./sensorclima.sh logs rabbitmq rabbitmq-init"
  wait_for "API saudável (PostgreSQL + RabbitMQ)" 240 api_healthy \
    || die "A API não ficou saudável. Veja: ./sensorclima.sh logs api worker"
  wait_for "Painel" 120 web_up || die "O painel não respondeu. Veja: ./sensorclima.sh logs web"
}

lan_ip() {
  ip -4 route get 1.1.1.1 2> /dev/null | awk '{for (i=1;i<=NF;i++) if ($i=="src") {print $(i+1); exit}}' \
    || hostname -I 2> /dev/null | awk '{print $1}'
}

summary() {
  local ip; ip="$(lan_ip)"; ip="${ip:-<ip-do-servidor>}"
  printf '\n%s  Pronto!%s\n\n' "$GRN$B" "$R"
  printf '  %-20s %shttp://localhost:%s%s\n' "Painel" "$B" "$(env_get WEB_PORT)" "$R"
  printf '  %-20s http://localhost:%s/swagger\n' "API (Swagger)" "$(env_get API_PORT)"
  printf '  %-20s http://localhost:%s   %s(%s)%s\n' "RabbitMQ" "$(env_get RABBITMQ_UI_PORT)" "$D" "$(env_get RABBITMQ_USER)" "$R"
  printf '\n  %sESP32%s — config.json → mqtt\n' "$B" "$R"
  printf '    server %s · port %s · username %s · password: %s./sensorclima.sh esp32%s\n' \
    "$ip" "$(env_get MQTT_PORT)" "$(env_get RABBITMQ_USER)" "$D" "$R"
  printf '\n  %sSem ESP32?%s  ./sensorclima.sh sim on      %sMais comandos:%s ./sensorclima.sh help\n\n' "$B" "$R" "$B" "$R"
}

# ── comandos ─────────────────────────────────────────────────────────────────────────
cmd_install() {
  banner
  ensure_docker
  ensure_env
  check_stale_volumes
  resolve_ports
  step "Desenvolvimento local"
  sync_secrets
  start_stack
  summary
}

cmd_dev() {
  banner
  ensure_docker
  ensure_env
  check_stale_volumes
  resolve_ports
  step "Infraestrutura para desenvolvimento (PostgreSQL + RabbitMQ)"
  compose stop api worker web simulator > /dev/null 2>&1 || true
  run_logged "PostgreSQL e RabbitMQ" compose up -d --remove-orphans --quiet-pull postgres rabbitmq rabbitmq-init
  wait_for "RabbitMQ: fila e exchanges" 180 init_done || die "rabbitmq-init falhou."
  step ".NET e user secrets"
  mkdir -p "$STATE_DIR"
  ensure_sdk
  sync_secrets
  printf '\n  Rode pelo Rider ("Sensor Clima (API + Worker + Web)") ou:\n'
  printf '    dotnet run --project SensorClimaCMC.API      %s# http://localhost:5080/swagger%s\n' "$D" "$R"
  printf '    dotnet run --project SensorClimaCMC.Worker\n'
  printf '    dotnet run --project SensorClimaCMC.Web      %s# http://localhost:5090%s\n' "$D" "$R"
  printf '    dotnet run --project SensorClimaCMC.Simulator\n\n'
}

cmd_sim() {
  case "${1:-on}" in
    on)  compose --profile simulator up -d --build simulator > /dev/null 2>&1; ok "Simulador ligado (leituras em ~10 s no painel)";;
    off) compose --profile simulator stop simulator > /dev/null 2>&1; ok "Simulador desligado";;
    *)   die "Use: ./sensorclima.sh sim on|off";;
  esac
}

cmd_esp32() {
  local ip; ip="$(lan_ip)"
  cat << EOF

  "mqtt": {
    "server": "${ip:-<ip-do-servidor>}",
    "port": $(env_get MQTT_PORT),
    "username": "$(env_get RABBITMQ_USER)",
    "password": "$(env_get RABBITMQ_PASSWORD)",
    "base_topic": "sensors/readings"
  }

EOF
}

cmd_status() {
  compose --profile simulator ps -a --format 'table {{.Service}}\t{{.State}}\t{{.Status}}'
  printf '\n'
  if api_healthy; then ok "API saudável"; else warn "API indisponível"; fi
  curl -fsS "http://localhost:$(env_get API_PORT)/api/system/messaging" 2> /dev/null \
    | sed -E 's/[{}"]//g; s/,/  /g; s/^/  /' || true
  printf '\n'
}

cmd_update() {
  step "Atualizando o código"
  git pull --ff-only
  cmd_install
}

cmd_uninstall() {
  banner
  local purge=0; [[ "${1:-}" == "--purge" ]] && purge=1
  step "Removendo a stack"
  if (( purge )); then
    confirm_danger "Apagar também os DADOS (volumes), imagens e user secrets?" || die "Cancelado."
    compose --profile simulator down -v --rmi local --remove-orphans
    has dotnet && dotnet user-secrets clear --id "$SECRETS_ID" > /dev/null 2>&1 || true
  else
    compose --profile simulator down --remove-orphans
    info "Dados preservados (volumes). Para apagar tudo: ./sensorclima.sh uninstall --purge"
  fi
  if [[ -s "$STATE_DIR/stopped-containers" ]] && confirm "Religar os containers que a instalação havia parado ($(paste -sd, "$STATE_DIR/stopped-containers"))?"; then
    local n
    while read -r n; do
      docker update --restart=unless-stopped "$n" > /dev/null 2>&1 && docker start "$n" > /dev/null 2>&1 && ok "'$n' religado" || warn "'$n' não pôde ser religado"
    done < "$STATE_DIR/stopped-containers"
    rm -f "$STATE_DIR/stopped-containers"
  fi
  ok "Concluído"
}

cmd_help() {
  banner
  cat << EOF

  ${B}Uso:${R} ./sensorclima.sh [comando]

    ${B}install${R}            (padrão) prepara .env, portas e user secrets; sobe tudo e espera ficar saudável
    ${B}dev${R}                só PostgreSQL + RabbitMQ, e user secrets para rodar pelo Rider / dotnet run
    ${B}up${R} | ${B}down${R} | ${B}restart${R}  controla a stack (down mantém os dados)
    ${B}status${R}             containers, saúde e contadores da mensageria
    ${B}logs${R} [serviço…]     acompanha os logs (api, worker, web, rabbitmq, postgres, simulator)
    ${B}sim${R} on|off         liga/desliga o simulador do ESP32
    ${B}esp32${R}              mostra o bloco "mqtt" para o config.json do ESP32
    ${B}secrets${R}            sincroniza os user secrets '$SECRETS_ID' com o .env
    ${B}update${R}             git pull + install
    ${B}uninstall${R} [--purge] remove a stack (--purge apaga dados, imagens e secrets)

EOF
}

main() {
  local root; root="$(locate_root)"
  [[ -z "$root" ]] && bootstrap "$@"
  cd "$root"
  local cmd="${1:-install}"; shift || true
  case "$cmd" in
    install)   cmd_install ;;
    dev)       cmd_dev ;;
    up)        ensure_docker > /dev/null; start_stack; summary ;;
    down)      compose --profile simulator stop; ok "Parado (dados preservados)" ;;
    restart)   compose restart; ok "Reiniciado" ;;
    status|ps) cmd_status ;;
    logs)      compose --profile simulator logs -f --tail 100 "$@" ;;
    sim)       cmd_sim "$@" ;;
    esp32)     cmd_esp32 ;;
    secrets)   sync_secrets ;;
    update)    cmd_update ;;
    uninstall) cmd_uninstall "$@" ;;
    help|-h|--help) cmd_help ;;
    *) cmd_help; die "Comando desconhecido: $cmd" ;;
  esac
}

main "$@"
