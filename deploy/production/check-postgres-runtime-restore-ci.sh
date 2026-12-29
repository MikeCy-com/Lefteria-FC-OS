#!/usr/bin/env bash
# Disposable local image only. No live database, Docker host volumes, network
# credentials, provider operations, or production backup content.
set -euo pipefail
[[ "$#" == 1 && "$1" == lefteria-security-postgres:ci ]]
image="$1"
docker image inspect "$image" >/dev/null
fixture="lefteria-patched-postgres-ci-${GITHUB_RUN_ID:-local}-$$"
password="$(openssl rand -base64 32)"
cleanup() {
  docker rm -f -v "$fixture" >/dev/null 2>&1 || true
}
trap cleanup EXIT
# No network or published ports; a fresh anonymous data volume is removed
# with the container. Use the same capability exceptions as production.
docker run -d --name "$fixture" --network none \
  --read-only --cap-drop ALL --cap-add CHOWN --cap-add DAC_OVERRIDE \
  --cap-add FOWNER --cap-add SETGID --cap-add SETUID --security-opt no-new-privileges \
  --tmpfs /tmp:size=64m --tmpfs /var/run/postgresql:size=16m \
  --env POSTGRES_USER=lefteria_scan --env POSTGRES_DB=lefteria_scan \
  --env "POSTGRES_PASSWORD=$password" --env POSTGRES_INITDB_ARGS=--auth-host=scram-sha-256 \
  "$image" >/dev/null
unset password
ready=false
for attempt in {1..30}; do
  if docker exec "$fixture" pg_isready -h 127.0.0.1 -U lefteria_scan -d lefteria_scan >/dev/null 2>&1; then
    ready=true
    break
  fi
  sleep 1
done
[[ "$ready" == true ]]
docker exec "$fixture" sh -ec '
  psql -X -v ON_ERROR_STOP=1 -U lefteria_scan -d lefteria_scan \
    -c "CREATE TABLE backup_canary(id integer PRIMARY KEY,payload bytea NOT NULL); INSERT INTO backup_canary VALUES (1,decode('\''00010203ff'\'','\''hex'\''));" >/dev/null
  expected=$(psql -X -At -v ON_ERROR_STOP=1 -U lefteria_scan -d lefteria_scan \
    -c "SELECT id::text||'\''|'\''||encode(sha256(payload),'\''hex'\'') FROM backup_canary")
  pg_dump -U lefteria_scan -d lefteria_scan --format=custom --file=/tmp/candidate.backup
  test -s /tmp/candidate.backup
  pg_restore --list /tmp/candidate.backup >/dev/null
  createdb -U lefteria_scan lefteria_scan_restore
  pg_restore --exit-on-error -U lefteria_scan -d lefteria_scan_restore /tmp/candidate.backup
  restored=$(psql -X -At -v ON_ERROR_STOP=1 -U lefteria_scan -d lefteria_scan_restore \
    -c "SELECT id::text||'\''|'\''||encode(sha256(payload),'\''hex'\'') FROM backup_canary")
  test -n "$expected"
  test "$expected" = "$restored"
'
echo 'PASS patched PostgreSQL isolated custom-format backup, restore and payload hash'
