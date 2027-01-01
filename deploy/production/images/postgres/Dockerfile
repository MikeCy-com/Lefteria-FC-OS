# Keep the upstream PostgreSQL build, UID, entrypoint and storage layout.
FROM postgres:18.7-alpine3.25@sha256:8b91ad9fee480dd9c050dd82285299bd6922db2a7cf19afb00fdb936ec561ce5 AS packages
COPY --from=runtime-tools /assemble.sh /assemble.sh
RUN sh /assemble.sh postgres \
    && test "$(id -u postgres):$(id -g postgres)" = 70:70 \
    && mkdir -p /rootfs/docker-entrypoint-initdb.d /rootfs/run/postgresql /rootfs/var/lib/postgresql \
    && chown 70:70 /rootfs/run/postgresql /rootfs/var/lib/postgresql \
    && chmod 3777 /rootfs/run/postgresql \
    && chmod 1777 /rootfs/var/lib/postgresql

FROM scratch
COPY --from=packages /rootfs/ /
COPY --from=packages /usr/local/ /usr/local/
ENV LANG=en_US.utf8 PG_MAJOR=18 PG_VERSION=18.7 PGDATA=/var/lib/postgresql/18/docker
RUN postgres --version | grep -F 'PostgreSQL) 18.7' \
    && pg_dump --version && pg_restore --version && gosu postgres id
VOLUME ["/var/lib/postgresql"]
ENTRYPOINT ["docker-entrypoint.sh"]
STOPSIGNAL SIGINT
EXPOSE 5432
CMD ["postgres"]