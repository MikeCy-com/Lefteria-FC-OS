#!/bin/bash
# Refuse unmarked clusters before the upstream entrypoint can chmod or chown.
set -euo pipefail
shopt -s dotglob nullglob
root=/var/lib/postgresql
reject() {
    echo 'Refusing incompatible PostgreSQL storage. Restore a logical backup into a fresh volume.' >&2
    exit 78
}
[[ "$PGDATA" == "$root/18/docker" ]] || reject
entries=("$root"/*)
if (( ${#entries[@]} )); then
    marker="$PGDATA/.lefteria-pg18-hummingbird-v1"
    [[ ! -L "$root/18" && ! -L "$PGDATA" && -f "$marker" && ! -L "$marker" &&
       -f "$PGDATA/PG_VERSION" && ! -L "$PGDATA/PG_VERSION" &&
       "$(<"$PGDATA/PG_VERSION")" == 18 ]] || reject
fi
exec /usr/local/bin/docker-entrypoint.sh "$@"
