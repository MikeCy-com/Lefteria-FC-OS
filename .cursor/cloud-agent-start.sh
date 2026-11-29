#!/usr/bin/env bash
# Boot the isolated workspace: PostgreSQL, synthetic seed, API, bridge, and SvelteKit.
# Safe to rerun. The web server stays in the foreground on the first boot.
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=cloud-env.sh
source "$HERE/cloud-env.sh"
cd "$LEFTERIA_CLOUD_REPO"

log() { printf '[start %s] %s\n' "$(date -u +%H:%M:%S)" "$*"; }

RT="$LEFTERIA_RUNTIME_DIR_OVERRIDE"
PGBIN=/usr/lib/postgresql/18/bin
PGPORT=54329
TMUX=(tmux)
if [ -f /exec-daemon/tmux.portal.conf ]; then
  TMUX=(tmux -f /exec-daemon/tmux.portal.conf)
fi

if [ ! -d "$RT" ] || [ ! -w "$RT" ]; then
  sudo -n mkdir -p "$RT"
  sudo -n chown "$(id -un):$(id -gn)" "$RT"
fi
mkdir -p "$RT/logs" "$RT/run/pg" "$RT/state" "$RT/public-media"
chmod 755 "$RT" "$RT/logs" "$RT/run"

if command -v docker >/dev/null 2>&1 && ! sudo -n docker info >/dev/null 2>&1; then
  log "starting Docker"
  if ! pgrep -x dockerd >/dev/null 2>&1; then
    sudo -n bash -c 'nohup dockerd >>/var/log/dockerd.log 2>&1 &'
  fi
  for _ in $(seq 1 30); do
    if sudo -n docker info >/dev/null 2>&1; then break; fi
    sleep 1
  done
fi

mkdir -p "$RT/tls"
if [ ! -s "$RT/tls/dev.crt" ] || [ ! -s "$RT/tls/dev.key" ]; then
  log "creating the local HTTPS certificate for 127.0.0.1"
  openssl req -x509 -newkey rsa:2048 -sha256 -days 825 -nodes \
    -keyout "$RT/tls/dev.key" -out "$RT/tls/dev.crt" \
    -subj "/CN=Lefteria local development" \
    -addext "basicConstraints=critical,CA:TRUE" \
    -addext "subjectAltName=IP:127.0.0.1,DNS:localhost" \
    -addext "keyUsage=critical,digitalSignature,keyEncipherment,keyCertSign" \
    -addext "extendedKeyUsage=serverAuth" >/dev/null 2>&1
  chmod 600 "$RT/tls/dev.key"
fi
sudo -n cp "$RT/tls/dev.crt" /usr/local/share/ca-certificates/lefteria-dev.crt
sudo -n update-ca-certificates >/dev/null
if command -v certutil >/dev/null 2>&1; then
  mkdir -p "$HOME/.pki/nssdb"
  certutil -d "sql:$HOME/.pki/nssdb" -L -n lefteria-dev >/dev/null 2>&1 ||
    certutil -d "sql:$HOME/.pki/nssdb" -A -t "C,," -n lefteria-dev -i "$RT/tls/dev.crt"
fi
export LEFTERIA_DEV_TLS_CERT="$RT/tls/dev.crt"
export LEFTERIA_DEV_TLS_KEY="$RT/tls/dev.key"

log "preparing toolchains, local secrets and the disposable cluster"
bash "$LEFTERIA_CLOUD_REPO/scripts/workspace/bootstrap.sh" prepare

if ! "$PGBIN/pg_isready" -q -h 127.0.0.1 -p "$PGPORT"; then
  log "starting PostgreSQL on 127.0.0.1:$PGPORT"
  sudo -n touch "$RT/logs/postgres.log"
  sudo -n chown postgres:postgres "$RT/logs/postgres.log" "$RT/run/pg"
  sudo -n -u postgres "$PGBIN/pg_ctl" -D "$RT/pgdata" -l "$RT/logs/postgres.log" -w start \
    -o "-p $PGPORT -c listen_addresses=127.0.0.1 -c unix_socket_directories=$RT/run/pg"
fi
"$PGBIN/pg_isready" -q -h 127.0.0.1 -p "$PGPORT"

log "migrating and provisioning restricted roles"
bash "$LEFTERIA_CLOUD_REPO/scripts/workspace/bootstrap.sh" provision

start_session() {
  local name="$1" script="$2" logfile="$3"
  if "${TMUX[@]}" has-session -t "$name" 2>/dev/null; then
    "${TMUX[@]}" kill-session -t "$name"
  fi
  "${TMUX[@]}" new-session -d -s "$name" "bash '$script' >> '$logfile' 2>&1"
}

if ! curl -sf --max-time 2 http://127.0.0.1:5080/api/health/ready >/dev/null; then
  log "starting the workspace API"
  start_session lefteria-api "$HERE/run-api.sh" "$RT/logs/api.log"
fi
if ! curl -sf --max-time 2 http://127.0.0.1:8001/api/health/ready >/dev/null; then
  log "starting the API bridge"
  start_session lefteria-bridge "$HERE/run-bridge.sh" "$RT/logs/bridge.log"
fi

log "waiting for API readiness"
ready=0
for _ in $(seq 1 180); do
  if curl -sf --max-time 2 http://127.0.0.1:8001/api/health/ready >/dev/null; then
    ready=1
    break
  fi
  sleep 2
done
if [ "$ready" != 1 ]; then
  log "API did not become ready; see $RT/logs/api.log and $RT/logs/bridge.log"
  exit 1
fi

log "seeding synthetic founding owner and management role"
python3 "$HERE/seed-dev-accounts.py"

if curl -sf --max-time 2 --cacert "$RT/tls/dev.crt" https://127.0.0.1:3000/ >/dev/null; then
  log "web already listening on https://127.0.0.1:3000"
  exit 0
fi

log "starting SvelteKit on $LEFTERIA_PUBLIC_ORIGIN_OVERRIDE"
exec node "$LEFTERIA_CLOUD_REPO/scripts/workspace/web-start.mjs"
