# Stay on PostgreSQL 18; do not alter the official entrypoint, user or PGDATA.
FROM postgres:18.7-alpine
RUN apk upgrade --no-cache \
    && postgres --version \
    && pg_dump --version \
    && pg_restore --version
