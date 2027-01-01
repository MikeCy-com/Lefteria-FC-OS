# Fresh volumes only. Existing Alpine clusters require a logical migration.
# Preserve the official PostgreSQL 18 entrypoint, PGDATA and volume layout.
FROM postgres:18.7-trixie
RUN apt-get -o Acquire::Retries=3 -o APT::Update::Error-Mode=any update \
    && DEBIAN_FRONTEND=noninteractive apt-get -y --no-install-recommends upgrade \
    && rm -rf /var/lib/apt/lists/* \
    && test "$(id -u postgres):$(id -g postgres)" = 999:999 \
    && test "$PGDATA" = /var/lib/postgresql/18/docker \
    && postgres --version | grep -E '^postgres \(PostgreSQL\) 18\.7( |$)' \
    && pg_dump --version \
    && pg_restore --version
