# Rebuild the pinned Caddy v2.11.9 source with fixed Go and module dependencies.
# The upstream prebuilt binary embeds vulnerable Go 1.27.3 and old dependencies.
FROM golang:1.27.5-alpine3.25 AS build
RUN apk add --no-cache git
WORKDIR /src
RUN git clone --depth 1 --branch v2.11.9 https://github.com/caddyserver/caddy.git . \
    && test "$(git rev-parse HEAD)" = "0d98caea58f794f88e709b1bef2880996a471bca"
# Update only the vulnerable dependency chain, not every unrelated module.
RUN go get \
      github.com/smallstep/certificates@v0.31.0 \
      github.com/klauspost/compress@v1.20.3 \
      golang.org/x/net@v0.65.0 \
      github.com/go-jose/go-jose/v4@v4.1.9 \
    && go mod tidy \
    && go mod verify \
    && test "$(go list -m -f '{{.Version}}' github.com/smallstep/certificates)" = "v0.31.0" \
    && test "$(go list -m -f '{{.Version}}' github.com/klauspost/compress)" = "v1.20.3" \
    && test "$(go list -m -f '{{.Version}}' golang.org/x/net)" = "v0.65.0" \
    && test "$(go list -m -f '{{.Version}}' github.com/go-jose/go-jose/v4)" = "v4.1.9" \
    && if go list -m github.com/go-jose/go-jose/v3 >/dev/null 2>&1; then \
         echo 'Vulnerable go-jose/v3 remains in the Caddy module graph' >&2; \
         go mod why -m github.com/go-jose/go-jose/v3; exit 1; \
       fi
RUN go test -short ./...
RUN mkdir -p /out \
    && CGO_ENABLED=0 go build -trimpath -buildvcs=false -o /out/caddy ./cmd/caddy \
    && go version -m /out/caddy > /out/caddy.buildinfo \
    && grep -F 'go1.27.5' /out/caddy.buildinfo \
    && cat /out/caddy.buildinfo \
    && grep -E 'github.com/klauspost/compress[[:space:]]+v1\.20\.3' /out/caddy.buildinfo \
    && grep -E 'github.com/go-jose/go-jose/v4[[:space:]]+v4\.1\.9' /out/caddy.buildinfo \
    && ! grep -F 'github.com/go-jose/go-jose/v3' /out/caddy.buildinfo \
    && printf '%s\n' '0d98caea58f794f88e709b1bef2880996a471bca' > /out/source-commit

# Clean runtime root with a POSIX shell and standalone utilities. No
# BusyBox, dynamic TLS libraries, compiler, package manager or curl.
FROM alpine:3.25@sha256:deacde40308b959536d03736c06b3d40e090189155a25fe244ec5c606cf9dc2e AS packages
RUN mkdir -p /rootfs/etc/apk \
    && cp -r /etc/apk/keys /etc/apk/repositories /rootfs/etc/apk/ \
    && apk --root /rootfs --initdb --no-scripts --no-cache add \
       alpine-release alpine-baselayout-data ca-certificates-bundle mailcap tzdata \
       oils-for-unix-binsh uutils-coreutils grep '!busybox' '!libcrypto3' '!libssl3' \
    && addgroup -S -g 1000 caddy \
    && adduser -S -D -H -u 1000 -G caddy caddy \
    && cp /etc/passwd /etc/group /rootfs/etc/ \
    && mkdir -p /rootfs/etc/caddy /rootfs/data /rootfs/config /rootfs/srv /rootfs/tmp \
    && chmod 1777 /rootfs/tmp \
    && chown -R 1000:1000 /rootfs/data /rootfs/config

FROM scratch
COPY --from=packages /rootfs/ /
COPY --from=build /out/caddy /usr/bin/caddy
COPY --from=build /out/caddy.buildinfo /usr/share/caddy/buildinfo.txt
COPY --from=build /out/source-commit /usr/share/caddy/source-commit
COPY --from=build /src/LICENSE /licenses/Caddy-LICENSE
ENV XDG_CONFIG_HOME=/config \
    XDG_DATA_HOME=/data \
    XDG_CACHE_HOME=/data
WORKDIR /srv
VOLUME ["/data", "/config"]
EXPOSE 80 443 443/udp
USER 1000:1000
CMD ["caddy", "run", "--config", "/etc/caddy/Caddyfile", "--adapter", "caddyfile"]
