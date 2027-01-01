# Retain the official init flow and privilege drop, not the Alpine server or libc.
FROM postgres:18.7-alpine3.25@sha256:8b91ad9fee480dd9c050dd82285299bd6922db2a7cf19afb00fdb936ec561ce5 AS upstream

# Build-only parser tools absent from the Hummingbird repository.
FROM debian:trixie-slim@sha256:faa19aad47c2bab02ff384beff2e98af8a452d6a089015a639b502e123d48979 AS parsers
RUN apt-get update && apt-get install -y --no-install-recommends bison flex m4

FROM registry.access.redhat.com/hi/core-runtime:latest-builder@sha256:8f5dac7be11c036cec13a1c02ed1ac9e2f885e50b69060f1dec8329558b0f66e AS build
USER 0:0
RUN dnf -y --setopt=gpgcheck=1 --setopt=install_weak_deps=False install \
    gcc make gawk sed grep findutils perl-interpreter perl-lib perl-File-Find perl-FindBin perl-File-Compare perl-File-Copy perl-File-Path \
    perl-File-Temp perl-Data-Dumper perl-Getopt-Long perl-IPC-Open3 perl-File-Basename perl-Time-HiRes \
    perl-Memoize perl-Unicode-Normalize perl-JSON-PP perl-Text-ParseWords perl-File-stat perl-English perl-Text-Tabs+Wrap \
    curl tar bzip2 gzip pkgconf-pkg-config libicu-devel openssl-devel libxml2-devel libxslt-devel \
    libuuid-devel readline-devel libzstd-devel lz4-devel zlib-ng-compat-devel liburing-devel diffutils
COPY --from=parsers /usr/bin/bison /usr/bin/flex /usr/bin/m4 /usr/bin/
COPY --from=parsers /usr/share/bison/ /usr/share/bison/
WORKDIR /src
RUN curl --proto '=https' -fsSL --retry 3 https://ftp.postgresql.org/pub/source/v18.7/postgresql-18.7.tar.bz2 -o /tmp/postgres.tar.bz2 \
    && echo '441dfae4280cae3e0425e5f876f80559fb0731c140f1aae22b3e5a54d0411bfd  /tmp/postgres.tar.bz2' | sha256sum -c - \
    && tar -xjf /tmp/postgres.tar.bz2 --strip-components=1
# Match the official image's socket path in both libpq and the server.
RUN sed -i '/^#define DEFAULT_PGSOCKET_DIR/s|"/tmp"|"/var/run/postgresql"|' src/include/pg_config_manual.h \
    && grep -F '"/var/run/postgresql"' src/include/pg_config_manual.h \
    && ./configure --prefix=/usr/local --with-openssl --with-icu --with-lz4 --with-zstd \
    --with-libxml --with-libxslt --with-uuid=e2fs --with-liburing \
    --with-system-tzdata=/usr/share/zoneinfo --without-gssapi --without-ldap \
    && make -s -j3 world-bin \
    && make -s install-world-bin DESTDIR=/output \
    && sample=/output/usr/local/share/postgresql/postgresql.conf.sample \
    && sed -i "s/^#listen_addresses = .*/listen_addresses = '*'/" "$sample" \
    && grep -Fx "listen_addresses = '*'" "$sample" \
    && install -m 644 COPYRIGHT /output/usr/local/share/postgresql/

FROM registry.access.redhat.com/hi/core-runtime:latest-builder@sha256:8f5dac7be11c036cec13a1c02ed1ac9e2f885e50b69060f1dec8329558b0f66e AS packages
USER 0:0
COPY --from=runtime-tools /assemble.sh /assemble.sh
RUN bash /assemble.sh postgres \
    && ! grep -Eq '^(postgres:|[^:]*:[^:]*:70:)' /runtime/etc/passwd /runtime/etc/group \
    && echo 'postgres:x:70:70:PostgreSQL:/var/lib/postgresql:/bin/bash' >> /runtime/etc/passwd \
    && echo 'postgres:x:70:' >> /runtime/etc/group \
    && mkdir -p /runtime/docker-entrypoint-initdb.d /runtime/run/postgresql /runtime/var/lib/postgresql \
    && chown 70:70 /runtime/run/postgresql /runtime/var/lib/postgresql \
    && chmod 3777 /runtime/run/postgresql \
    && chmod 1777 /runtime/var/lib/postgresql

FROM scratch
COPY --from=packages /runtime/ /
COPY --from=build /output/usr/local/ /usr/local/
COPY --from=upstream /usr/local/bin/docker-entrypoint.sh /usr/local/bin/gosu /usr/local/bin/
COPY --chmod=755 guard.sh /usr/local/bin/guard.sh
COPY --chmod=755 mark.sh /docker-entrypoint-initdb.d/zz-lefteria-marker.sh
ENV LANG=en_US.utf8 PG_MAJOR=18 PG_VERSION=18.7 PGDATA=/var/lib/postgresql/18/docker
RUN postgres --version | grep -F 'PostgreSQL) 18.7' \
    && pg_dump --version && pg_restore --version \
    && getent passwd postgres && test "$(gosu postgres id -u)" = 70
VOLUME ["/var/lib/postgresql"]
ENTRYPOINT ["/usr/local/bin/guard.sh"]
STOPSIGNAL SIGINT
EXPOSE 5432
CMD ["postgres"]
