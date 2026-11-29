#!/usr/bin/env bash
# Idempotent Cloud Agent install: toolchains, locked dependencies, and a Release build.
# Does not start servers, migrate, or generate local secrets.
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=cloud-env.sh
source "$HERE/cloud-env.sh"
cd "$LEFTERIA_CLOUD_REPO"

log() { printf '[install %s] %s\n' "$(date -u +%H:%M:%S)" "$*"; }

if dpkg-query -W -f '${Status}' postgresql-common 2>/dev/null | grep -qv 'install ok installed'; then
  log "finishing an interrupted PostgreSQL package configuration"
  sudo -n env DEBIAN_FRONTEND=noninteractive UCF_FORCE_CONFFNEW=1 dpkg --configure postgresql-common
  if [ -f /etc/postgresql-common/createcluster.conf ] && grep -qs '^create_main_cluster' /etc/postgresql-common/createcluster.conf; then
    sudo -n sed -i 's/^#\?create_main_cluster.*/create_main_cluster = false/' /etc/postgresql-common/createcluster.conf
  fi
  sudo -n env DEBIAN_FRONTEND=noninteractive dpkg --configure -a
fi

export DEBIAN_FRONTEND=noninteractive

log "system packages"
sudo -n env DEBIAN_FRONTEND=noninteractive apt-get update -qq
sudo -n env DEBIAN_FRONTEND=noninteractive apt-get install -y -qq \
  ca-certificates curl gnupg xz-utils openssl build-essential python3 python3-venv python3-pip \
  apt-utils libnss3-tools libicu74 libgssapi-krb5-2 libssl3 zlib1g \
  >/dev/null

if ! /usr/local/bin/node -v 2>/dev/null | grep -qx 'v24.22.1'; then
  log "installing Node.js 24.22.1"
  tmp="$(mktemp)"
  curl -fsSL "https://nodejs.org/dist/v24.22.1/node-v24.22.1-linux-x64.tar.xz" -o "$tmp"
  sudo -n tar -xJf "$tmp" -C /usr/local --strip-components=1 --no-same-owner
  rm -f "$tmp"
fi
/usr/local/bin/node -v | grep -qx 'v24.22.1'

if ! /usr/local/share/dotnet/dotnet --list-sdks 2>/dev/null | grep -q '^10.0.402 '; then
  log "installing .NET SDK 10.0.402"
  tmp="$(mktemp)"
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$tmp"
  sudo -n bash "$tmp" --jsonfile "$LEFTERIA_CLOUD_REPO/global.json" --install-dir /usr/local/share/dotnet --no-path
  rm -f "$tmp"
fi
sudo -n mkdir -p /usr/local/lefteria
sudo -n ln -sfn /usr/local/share/dotnet /usr/local/lefteria/dotnet
sudo -n ln -sfn /usr/local/share/dotnet/dotnet /usr/local/bin/dotnet
/usr/local/share/dotnet/dotnet --list-sdks | grep -q '^10.0.402 '

postgres_configured() {
  [ -x /usr/lib/postgresql/18/bin/postgres ] &&
    dpkg-query -W -f '${Status}' postgresql-18 2>/dev/null | grep -qx 'install ok installed'
}
if ! postgres_configured; then
  log "installing PostgreSQL 18"
  . /etc/os-release
  sudo -n install -d /usr/share/postgresql-common/pgdg
  sudo -n curl -fsSL -o /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc \
    https://www.postgresql.org/media/keys/ACCC4CF8.asc
  echo "deb [signed-by=/usr/share/postgresql-common/pgdg/apt.postgresql.org.asc] https://apt.postgresql.org/pub/repos/apt ${VERSION_CODENAME}-pgdg main" \
    | sudo -n tee /etc/apt/sources.list.d/pgdg.list >/dev/null
  sudo -n env DEBIAN_FRONTEND=noninteractive apt-get update -qq
  # Configure the cluster manager before the server so apt does not create a cluster on 5432.
  sudo -n env DEBIAN_FRONTEND=noninteractive UCF_FORCE_CONFFNEW=1 \
    apt-get install -y -qq -o Dpkg::Options::=--force-confdef -o Dpkg::Options::=--force-confold \
    postgresql-common >/dev/null
  sudo -n mkdir -p /etc/postgresql-common
  if [ -f /etc/postgresql-common/createcluster.conf ] && grep -qs '^create_main_cluster' /etc/postgresql-common/createcluster.conf; then
    sudo -n sed -i 's/^#\?create_main_cluster.*/create_main_cluster = false/' /etc/postgresql-common/createcluster.conf
  else
    echo 'create_main_cluster = false' | sudo -n tee -a /etc/postgresql-common/createcluster.conf >/dev/null
  fi
  sudo -n env DEBIAN_FRONTEND=noninteractive UCF_FORCE_CONFFNEW=1 \
    apt-get install -y -qq -o Dpkg::Options::=--force-confdef -o Dpkg::Options::=--force-confold \
    postgresql-18 >/dev/null
fi
postgres_configured
id postgres >/dev/null

if ! [ -x /opt/lefteria-venv/bin/uvicorn ]; then
  log "creating the workspace bridge virtualenv"
  sudo -n python3 -m venv /opt/lefteria-venv
fi
sudo -n /opt/lefteria-venv/bin/pip install --disable-pip-version-check -q -r "$HERE/python-requirements.txt"
/opt/lefteria-venv/bin/python -c 'import uvicorn, starlette, httpx'

sudo -n tee /etc/profile.d/lefteria-dev.sh >/dev/null <<'EOF'
export PATH="/usr/local/bin:/usr/local/share/dotnet:${PATH}"
export DOTNET_ROOT=/usr/local/share/dotnet
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
export NUGET_PACKAGES="${NUGET_PACKAGES:-$HOME/.nuget/packages}"
EOF
sudo -n chmod 644 /etc/profile.d/lefteria-dev.sh

log "locked npm installs"
npm ci --prefix frontend --no-audit --no-fund
npm ci --prefix tools/api-client --no-audit --no-fund

# Keep Playwright outside frontend/node_modules. `npm ci` there would remove a no-save install.
if [ ! -x /opt/lefteria-playwright/node_modules/.bin/playwright ]; then
  log "installing Playwright 1.56.1"
  sudo -n mkdir -p /opt/lefteria-playwright
  sudo -n chown "$(id -un):$(id -gn)" /opt/lefteria-playwright
  npm init -y --prefix /opt/lefteria-playwright >/dev/null
  npm install --prefix /opt/lefteria-playwright --no-audit --no-fund playwright@1.56.1
fi
sudo -n env PATH="/usr/local/bin:${PATH}" /opt/lefteria-playwright/node_modules/.bin/playwright install-deps chromium
/opt/lefteria-playwright/node_modules/.bin/playwright install chromium

log "locked .NET restore and Release build"
dotnet restore backend/tools/LefteriaFc.MobilePreview/LefteriaFc.MobilePreview.csproj --locked-mode
dotnet build backend/tools/LefteriaFc.MobilePreview/LefteriaFc.MobilePreview.csproj --configuration Release --no-restore -nologo
dotnet restore backend/tests/LefteriaFc.PolicyChecks/LefteriaFc.PolicyChecks.csproj --locked-mode
dotnet build backend/tests/LefteriaFc.PolicyChecks/LefteriaFc.PolicyChecks.csproj --configuration Release --no-restore -nologo
dotnet restore backend/src/LefteriaFc.Api/LefteriaFc.Api.csproj --locked-mode
dotnet build backend/src/LefteriaFc.Api/LefteriaFc.Api.csproj --configuration Release --no-restore -nologo

if ! command -v docker >/dev/null 2>&1 || ! docker compose version >/dev/null 2>&1; then
  log "installing Docker Engine and Compose v2"
  sudo -n env DEBIAN_FRONTEND=noninteractive apt-get install -y -qq \
    -o Dpkg::Options::=--force-confdef -o Dpkg::Options::=--force-confold \
    docker.io docker-compose-v2 fuse-overlayfs iptables >/dev/null
fi
sudo -n mkdir -p /etc/docker
if [ ! -f /etc/docker/daemon.json ]; then
  echo '{"storage-driver":"fuse-overlayfs"}' | sudo -n tee /etc/docker/daemon.json >/dev/null
fi
if [ -x /usr/sbin/iptables-legacy ]; then
  sudo -n update-alternatives --set iptables /usr/sbin/iptables-legacy || true
  sudo -n update-alternatives --set ip6tables /usr/sbin/ip6tables-legacy || true
fi
docker compose version >/dev/null
sudo -n usermod -aG docker ubuntu || true

log "install complete"
