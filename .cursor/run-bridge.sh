#!/usr/bin/env bash
# Same-origin /api bridge in front of the loopback workspace API.
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=cloud-env.sh
source "$HERE/cloud-env.sh"
cd "$LEFTERIA_CLOUD_REPO"
exec /opt/lefteria-venv/bin/uvicorn server:app \
  --app-dir "$LEFTERIA_CLOUD_REPO/backend" \
  --host 127.0.0.1 \
  --port 8001
