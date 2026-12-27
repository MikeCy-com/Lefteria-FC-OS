# Official Caddy release; retain entrypoint, capabilities and certificates.
# Refresh signed distro packages and remove the unused CLI, not a scanner exception.
FROM caddy:2.11.9-alpine
RUN apk del curl \
    && apk upgrade --no-cache \
    && caddy version \
    && ! command -v curl
