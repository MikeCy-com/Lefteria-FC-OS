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

# Minimal runtime: no Go compiler, git, curl or package manager cache.
FROM alpine:3.25
# Refresh packages inherited from the base image, including BusyBox and its applets.
RUN apk upgrade --no-cache \
    && apk add --no-cache ca-certificates mailcap tzdata \
    && update-ca-certificates \
    && addgroup -S -g 1000 caddy \
    && adduser -S -D -H -u 1000 -G caddy caddy \
    && mkdir -p /etc/caddy /data /config /srv /licenses /usr/share/caddy \
    && chown -R 1000:1000 /data /config /srv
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
