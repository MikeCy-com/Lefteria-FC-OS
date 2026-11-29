# Host overrides for the committed preview defaults in workspace.conf.
# Cloud Agents export LEFTERIA_*_OVERRIDE before sourcing this file.
# Unset variables leave the preview defaults unchanged.

if [ -n "${LEFTERIA_REPO_OVERRIDE:-}" ]; then LEFTERIA_REPO="$LEFTERIA_REPO_OVERRIDE"; fi
if [ -n "${LEFTERIA_RUNTIME_DIR_OVERRIDE:-}" ]; then LEFTERIA_RUNTIME_DIR="$LEFTERIA_RUNTIME_DIR_OVERRIDE"; fi
if [ -n "${LEFTERIA_TOOLS_DIR_OVERRIDE:-}" ]; then LEFTERIA_TOOLS_DIR="$LEFTERIA_TOOLS_DIR_OVERRIDE"; fi
if [ -n "${LEFTERIA_PUBLIC_ORIGIN_OVERRIDE:-}" ]; then LEFTERIA_PUBLIC_ORIGIN="$LEFTERIA_PUBLIC_ORIGIN_OVERRIDE"; fi
if [ -n "${LEFTERIA_BRIDGE_ORIGIN_OVERRIDE:-}" ]; then LEFTERIA_BRIDGE_ORIGIN="$LEFTERIA_BRIDGE_ORIGIN_OVERRIDE"; fi
if [ -n "${LEFTERIA_WEB_EXTRA_ALLOWED_HOSTS_OVERRIDE+x}" ]; then
  LEFTERIA_WEB_EXTRA_ALLOWED_HOSTS="$LEFTERIA_WEB_EXTRA_ALLOWED_HOSTS_OVERRIDE"
fi

# The committed defaults target the preview host at /app. On any other machine,
# follow this checkout and the Cloud Agent runtime paths.
if [ ! -d "${LEFTERIA_REPO:-}" ] && [ -n "${HERE:-}" ] && [ -f "$HERE/../../global.json" ]; then
  LEFTERIA_REPO="$(cd "$HERE/../.." && pwd)"
fi
if [ ! -d /app ]; then
  if [ -z "${LEFTERIA_RUNTIME_DIR_OVERRIDE:-}" ]; then LEFTERIA_RUNTIME_DIR=/var/lib/lefteria-dev; fi
  if [ -z "${LEFTERIA_TOOLS_DIR_OVERRIDE:-}" ] && [ -d /usr/local/lefteria ]; then LEFTERIA_TOOLS_DIR=/usr/local/lefteria; fi
  if [ -z "${LEFTERIA_PUBLIC_ORIGIN_OVERRIDE:-}" ]; then LEFTERIA_PUBLIC_ORIGIN=https://127.0.0.1:3000; fi
  if [ -z "${LEFTERIA_BRIDGE_ORIGIN_OVERRIDE:-}" ]; then LEFTERIA_BRIDGE_ORIGIN=http://127.0.0.1:8001; fi
  if [ -z "${LEFTERIA_WEB_EXTRA_ALLOWED_HOSTS_OVERRIDE+x}" ]; then LEFTERIA_WEB_EXTRA_ALLOWED_HOSTS=; fi
fi

as_root() {
  if [ "$(id -u)" -eq 0 ]; then
    "$@"
  else
    sudo -n "$@"
  fi
}

as_postgres() {
  if [ "$(id -u)" -eq 0 ]; then
    runuser -u postgres -- "$@"
  else
    sudo -n -u postgres -- "$@"
  fi
}
