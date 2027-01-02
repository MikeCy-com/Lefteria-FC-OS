#!/usr/bin/env bash
# Build outside the VPS. The release bundle and runtime pins are managed separately.
set -euo pipefail
[[ "$#" == 0 || ( "$#" == 1 && "$1" == --archive ) ]]
[[ "$SOURCE_SHA" =~ ^[0-9a-f]{40}$ && "$(git rev-parse HEAD)" == "$SOURCE_SHA" ]]
[[ "$GITHUB_REPOSITORY" =~ ^[[:alnum:]_.-]+/[[:alnum:]_.-]+$ ]]
dir=ops/zev/local-agent
image="lf-zev-reader:kvm1-$SOURCE_SHA"
PREVIEW_ZEV_WEB_BRIDGE_TOKEN=validation-placeholder-only PREVIEW_ZEV_KVM1_REVISION="$SOURCE_SHA" \
  docker compose -f "$dir/compose.kvm1.yaml" config -q
docker build --platform linux/amd64 --tag "$image" \
  --label "org.opencontainers.image.source=https://github.com/$GITHUB_REPOSITORY" \
  --label "org.opencontainers.image.revision=$SOURCE_SHA" "$dir"
# Run in the real image with its unprivileged user, quota, process and memory limits.
docker run -i --rm --network none --read-only --cap-drop ALL --security-opt no-new-privileges \
  --memory 160m --memory-swap 160m --cpus .20 --pids-limit 16 \
  --tmpfs /tmp:size=16m,noexec,nosuid "$image" python -B - <<'PY'
from datetime import datetime, timedelta, timezone
from types import SimpleNamespace
import os
import bridge
from agent.scheduling import LoadSnapshot
from tools import research

assert os.geteuid() == 65534
server = SimpleNamespace()
bridge.configure_worker(server, "/tmp/test", {"ZEV_READER_MODE": "kvm1", "ZEV_WEB_ENABLED": "true",
                                            "ZEV_ACTIVITY_SOURCES": "api", "ZEV_PUBLIC_CYCLE": "true"})
assert not server.admission().allowed
def idle(*_):
    now = datetime.now(timezone.utc)
    return LoadSnapshot(now, now - timedelta(seconds=360), 0, 645 * 1024**2, 3915 * 1024**2, 10)
bridge.combined_snapshot = idle
assert server.cycle.tick()
state = server.cycle._load()
assert state.get("tested") and not state["failed"] and state["remaining"] == ["improvement"]
print("Reader passed packaged code checks while disconnected.")
PY
if [[ "${1:-}" == --archive ]]; then
  output="${RUNNER_TEMP:?}/zev-kvm1"
  mkdir -m 700 "$output"
  docker image inspect --format '{{.Id}}' "$image" > "$output/image-id"
  docker image save "$image" | gzip -1 > "$output/reader.tar.gz"
  (cd "$output" && sha256sum reader.tar.gz image-id | tee SHA256SUMS)
fi
