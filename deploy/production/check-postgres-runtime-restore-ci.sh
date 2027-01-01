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
  docker rm -f -v "$fixture" "$fixture-old" >/dev/null 2>&1 || true
}
trap cleanup EXIT
# A disposable, unmarked cluster must be refused without changing its mode or owner.
docker run --name "$fixture-old" --network none --entrypoint sh "$image" -ec '
  mkdir -p "$PGDATA"
  chmod 755 "$PGDATA"
  echo 18 > "$PGDATA/PG_VERSION"
'
rc=0
docker run --rm --network none --volumes-from "$fixture-old" "$image" || rc=$?
[[ "$rc" == 78 ]]
docker run --rm --network none --volumes-from "$fixture-old":ro --entrypoint sh "$image" -ec '
  test "$(stat -c %u:%a "$PGDATA")" = 0:755
  test "$(cat "$PGDATA/PG_VERSION")" = 18
  test ! -e "$PGDATA/.lefteria-pg18-hummingbird-v1"
'
echo 'PASS unmarked PostgreSQL volume refused before changes'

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
wait_ready() {
  for attempt in {1..30}; do
    if docker exec "$fixture" pg_isready -h 127.0.0.1 -U lefteria_scan -d lefteria_scan >/dev/null 2>&1; then
      return 0
    fi
    sleep 1
  done
  docker logs --tail 20 "$fixture" >&2
  return 1
}
wait_ready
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
docker restart "$fixture" >/dev/null
wait_ready
docker exec "$fixture" sh -ec '
  export PGPASSWORD="$POSTGRES_PASSWORD"
  test "$(psql -X -At -v ON_ERROR_STOP=1 -h 127.0.0.1 -U lefteria_scan -d lefteria_scan \
    -c "SHOW listen_addresses")" = "*"
  test "$(psql -X -At -v ON_ERROR_STOP=1 -h 127.0.0.1 -U lefteria_scan -d lefteria_scan_restore \
    -c "SELECT id FROM backup_canary")" = 1
'
echo 'PASS PostgreSQL restart and authenticated TCP query of the restored database'
