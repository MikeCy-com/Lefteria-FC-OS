# Shared Cloud Agent paths. Source this; do not execute it.
# Resolves the checkout whether the script runs from /workspace or /agent/repos/lefteria-fc-os.

_cloud_env_here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
if [ -f "$_cloud_env_here/../global.json" ]; then
  LEFTERIA_CLOUD_REPO="$(cd "$_cloud_env_here/.." && pwd)"
elif [ -d /agent/repos/lefteria-fc-os ] && [ -f /agent/repos/lefteria-fc-os/global.json ]; then
  LEFTERIA_CLOUD_REPO=/agent/repos/lefteria-fc-os
elif [ -d /workspace ] && [ -f /workspace/global.json ]; then
  LEFTERIA_CLOUD_REPO=/workspace
else
  echo "Lefteria FC OS checkout not found" >&2
  return 1 2>/dev/null || exit 1
fi
unset _cloud_env_here

export PATH="/usr/local/bin:/usr/local/share/dotnet:${PATH}"
export DOTNET_ROOT=/usr/local/share/dotnet
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export MSBUILDDISABLENODEREUSE=1
export DOTNET_CLI_USE_MSBUILD_SERVER=0
export NUGET_PACKAGES="${NUGET_PACKAGES:-${HOME}/.nuget/packages}"

export LEFTERIA_REPO_OVERRIDE="$LEFTERIA_CLOUD_REPO"
export LEFTERIA_RUNTIME_DIR_OVERRIDE=/var/lib/lefteria-dev
export LEFTERIA_TOOLS_DIR_OVERRIDE=/usr/local/lefteria
export LEFTERIA_PUBLIC_ORIGIN_OVERRIDE=https://127.0.0.1:3000
export LEFTERIA_BRIDGE_ORIGIN_OVERRIDE=http://127.0.0.1:8001
export LEFTERIA_WEB_EXTRA_ALLOWED_HOSTS_OVERRIDE=
# The Python bridge must not start a second PostgreSQL or API supervisor.
export LEFTERIA_RUNTIME_EXTERNAL=1
