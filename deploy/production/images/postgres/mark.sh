#!/bin/bash
# Runs as postgres during initialization of a fresh volume only.
set -euo pipefail
[[ "$(<"$PGDATA/PG_VERSION")" == 18 ]]
psql -X --no-password -U "$POSTGRES_USER" -d "$POSTGRES_DB" -v ON_ERROR_STOP=1 -c 'SELECT 1' >/dev/null
touch "$PGDATA/.lefteria-pg18-hummingbird-v1"
