#!/usr/bin/env bash
# Loopback workspace API. Synthetic OTP only; no Twilio and no production database.
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=cloud-env.sh
source "$HERE/cloud-env.sh"
cd "$LEFTERIA_CLOUD_REPO"
set -a
# shellcheck disable=SC1091
source "$LEFTERIA_RUNTIME_DIR_OVERRIDE/workspace.env"
set +a
export LEFTERIA_TEST_FIXTURE="$LEFTERIA_RUNTIME_DIR_OVERRIDE/identity-db.json"
export LEFTERIA_WORKSPACE_STATE="$LEFTERIA_RUNTIME_DIR_OVERRIDE/state/demo-state.json"
export LEFTERIA_WORKSPACE_API_PORT=5080
export LEFTERIA_WORKSPACE_PUBLIC_ORIGIN="$LEFTERIA_PUBLIC_ORIGIN_OVERRIDE"
export LEFTERIA_WORKSPACE_KNOWN_PROXY=127.0.0.1
export LEFTERIA_PUBLIC_MEDIA_ROOT="$LEFTERIA_RUNTIME_DIR_OVERRIDE/public-media"
mkdir -p "$LEFTERIA_PUBLIC_MEDIA_ROOT"
exec "$DOTNET_ROOT/dotnet" \
  "$LEFTERIA_CLOUD_REPO/backend/tools/LefteriaFc.MobilePreview/bin/Release/net10.0/LefteriaFc.MobilePreview.dll" \
  --workspace serve
