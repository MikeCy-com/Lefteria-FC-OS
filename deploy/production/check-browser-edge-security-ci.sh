#!/usr/bin/env bash
# Disposable runner only. Never connect to a real application, database,
# provider or deployed origin. Actual production and generated preview
# Caddyfiles proxy to synthetic in-network HTTP fixtures.
set -Eeuo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$root"
work="$(mktemp -d)"
suffix="edge-ci-${GITHUB_RUN_ID:-local}-$$"
network="$suffix"
upstream="$suffix-upstream"
plain="$suffix-http"
secure="$suffix-https"
preview="$suffix-preview"
image="lefteria-fc-os-proxy:edge-ci"
cleanup() {
  docker rm -f "$preview" "$secure" "$plain" "$upstream" >/dev/null 2>&1 || true
  docker network rm "$network" >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap cleanup EXIT
phase='setup'
# Only synthetic Caddy containers are named here. Never dump a real
# application's configuration, credentials or response body.
diagnose() {
  local status="$1" line="$2"
  trap - ERR
  echo "Disposable browser edge check failed: phase=$phase line=$line status=$status" >&2
  for fixture in "$plain" "$secure" "$preview" "$upstream"; do
    if docker inspect "$fixture" >/dev/null 2>&1; then
      docker inspect --format '{{.Name}} {{.State.Status}} {{.State.ExitCode}}' "$fixture" >&2 || true
      docker logs --tail 40 "$fixture" >&2 || true
    fi
  done
  if [[ -s "$work/clean" ]]; then
    # Print only security-policy/status fields from the synthetic response.
    grep -Ei '^(HTTP/|strict-transport-security:|content-security-policy(-report-only)?:|cache-control:|x-content-type-options:|referrer-policy:|x-frame-options:|x-robots-tag:|server:)' \
      "$work/clean" >&2 || true
  fi
  exit "$status"
}
trap 'diagnose "$?" "$LINENO"' ERR

# This test deliberately binds only ephemeral loopback ports. Do not use
# host networking, persistent volumes, production certificates or secrets.
docker network create "$network" >/dev/null
docker buildx build --load --allow=network.host --network host --pull --no-cache --tag "$image" "$root/deploy/production/images/proxy" >/dev/null
cat > "$work/upstream" <<'CADDY'
{
  auto_https off
  admin off
}
:3000 {
  header Content-Security-Policy "default-src 'none'"
  header Cache-Control "public, max-age=60"
  redir /fixture-redirect / 302
  respond /fixture-missing "fixture" 404
  respond "fixture" 200
}
:8080 {
  header Cache-Control "public, max-age=60"
  header /api/admin/auth/me WWW-Authenticate "FixtureRealm"
  respond /api/admin/auth/me "{}" 401
  respond "{}" 200
}
CADDY
chmod 0644 "$work/upstream"
docker run -d --name "$upstream" --network "$network" --network-alias web --network-alias api \
  --mount "type=bind,source=$work/upstream,target=/etc/caddy/Caddyfile,readonly" \
  "$image" caddy run --config /etc/caddy/Caddyfile --adapter caddyfile >/dev/null

start_production() {
  local name="$1" site="$2" port="$3" config="$root/deploy/Caddyfile"
  local -a certificate_mount=()
  if [[ "$port" == 443 ]]; then
    config="$work/production-tls-Caddyfile"
    certificate_mount=(--mount "type=bind,source=$work/production-certificates,target=/fixture-certificates,readonly")
  fi
  docker run -d --name "$name" --network "$network" \
    --publish "127.0.0.1::$port/tcp" --env "SITE_ADDRESS=$site" \
    --read-only --cap-drop ALL --cap-add NET_BIND_SERVICE --security-opt no-new-privileges \
    --tmpfs /tmp --tmpfs /data --tmpfs /config \
    --mount "type=bind,source=$config,target=/etc/caddy/Caddyfile,readonly" \
    "${certificate_mount[@]}" \
    "$image" caddy run --config /etc/caddy/Caddyfile --adapter caddyfile >/dev/null
}
port_for() {
  local mapping
  mapping="$(docker port "$1" "$2/tcp")"
  [[ "$mapping" =~ ^127\.0\.0\.1:([1-9][0-9]{0,4})$ ]]
  (( BASH_REMATCH[1] <= 65535 ))
  printf '%s' "${BASH_REMATCH[1]}"
}
wait_http() {
  local origin="$1" mapping="$2"
  shift 2
  for _ in {1..30}; do
    if curl --noproxy '*' --connect-to "$mapping" --max-time 3 \
      --fail --silent --output /dev/null "$@" "$origin/"; then return 0; fi
    sleep 1
  done
  echo 'Disposable edge did not become ready' >&2
  return 1
}
assert_response() {
  local origin="$1" mapping="$2" path="$3" expected="$4"
  shift 4
  local code
  code="$(curl --noproxy '*' --connect-to "$mapping" --max-time 8 \
    --silent --show-error --dump-header "$work/headers" --output /dev/null \
    --write-out '%{http_code}' "$@" "$origin$path")"
  [[ "$code" == "$expected" ]] || { echo "Unexpected status on fixture $path: $code" >&2; return 1; }
  tr -d '\r' < "$work/headers" > "$work/clean"
  grep -Eqi '^x-content-type-options: nosniff$' "$work/clean"
  grep -Eqi '^content-security-policy-report-only: .*script-src' "$work/clean"
  if grep -Eqi '^server:|^content-security-policy-report-only:.*(report-uri|report-to)' "$work/clean"; then
    echo 'Unexpected Server or external CSP reporting header' >&2; return 1
  fi
}
assert_hsts() {
  grep -Eqi '^strict-transport-security: max-age=86400$' "$work/clean"
  [[ "$(grep -Eic '^strict-transport-security:' "$work/clean")" == 1 ]]
}
assert_no_hsts() {
  if grep -Eqi '^strict-transport-security:' "$work/clean"; then
    echo 'Unexpected HSTS outside reviewed production TLS' >&2; return 1
  fi
}
assert_production() {
  grep -Eqi '^x-frame-options: SAMEORIGIN$' "$work/clean"
  grep -Eqi '^referrer-policy: strict-origin-when-cross-origin$' "$work/clean"
  grep -Fqi "frame-ancestors 'self'; base-uri 'self'" "$work/clean"
}
assert_private() {
  grep -Eqi '^cache-control: private, no-store$' "$work/clean"
  grep -Eqi '^x-robots-tag: noindex, nofollow, noarchive$' "$work/clean"
  [[ "$(grep -Eic '^cache-control:' "$work/clean")" == 1 ]]
}
phase='production HTTP'
start_production "$plain" ':80' 80
plain_map="localhost:80:127.0.0.1:$(port_for "$plain" 80)"
wait_http 'http://localhost' "$plain_map"
assert_response 'http://localhost' "$plain_map" / 200 --header 'X-Forwarded-Proto: https'
assert_production
assert_no_hsts
# The upstream policy must still be present, not silently weakened.
grep -Fqi "default-src 'none'" "$work/clean"
assert_response 'http://localhost' "$plain_map" /api/admin/auth/me 401
assert_production
assert_no_hsts
assert_private
grep -Eqi '^www-authenticate: FixtureRealm$' "$work/clean"

# The sole fixture adaptation is a manual TLS certificate directive.
# This avoids relying on the container's local-CA generation/trust-store
# side effects on a read-only filesystem. All actual security directives
# are copied byte-for-byte; no TLS verification is disabled.
phase='production TLS'
mkdir -p "$work/production-certificates"
openssl req -x509 -newkey rsa:2048 -nodes -days 1 \
  -subj '/CN=localhost' -addext 'subjectAltName=DNS:localhost' \
  -keyout "$work/production-certificates/privkey.pem" \
  -out "$work/production-certificates/fullchain.pem" 2>/dev/null
chmod 0644 "$work/production-certificates/"*.pem
python3 - "$root/deploy/Caddyfile" "$work/production-tls-Caddyfile" <<'PY'
import sys
from pathlib import Path
src = Path(sys.argv[1]).read_text()
anchor = '{$SITE_ADDRESS:localhost} {\n'
assert src.count(anchor) == 1, 'Expected exactly one production site block'
directive = '  tls /fixture-certificates/fullchain.pem /fixture-certificates/privkey.pem\n'
adapted = src.replace(anchor, anchor + directive, 1)
assert adapted.replace(directive, '', 1) == src
Path(sys.argv[2]).write_text(adapted)
PY
chmod 0644 "$work/production-tls-Caddyfile"
cp "$work/production-certificates/fullchain.pem" "$work/ca.crt"
start_production "$secure" 'https://localhost' 443
tls_map="localhost:443:127.0.0.1:$(port_for "$secure" 443)"
wait_http 'https://localhost' "$tls_map" --cacert "$work/ca.crt"
for pair in '/ 200' '/fixture-redirect 302' '/fixture-missing 404' '/admin/login 200' '/api/admin/auth/me 401'; do
  read -r path code <<< "$pair"
  assert_response 'https://localhost' "$tls_map" "$path" "$code" --cacert "$work/ca.crt"
  assert_production
  assert_hsts
  if [[ "$path" == / || "$path" == /admin/login ]]; then grep -Fqi "default-src 'none'" "$work/clean"; fi
  if [[ "$path" == /admin/login || "$path" == /api/admin/auth/me ]]; then assert_private; fi
done

# Exercise the generated preview, not a mock of its security directives.
phase='preview TLS'
preview_host=srv1649602.hstgr.cloud
mkdir -p "$work/certificates/current"
openssl req -x509 -newkey rsa:2048 -nodes -days 1 \
  -subj "/CN=$preview_host" -addext "subjectAltName=DNS:$preview_host" \
  -keyout "$work/certificates/current/privkey.pem" \
  -out "$work/certificates/current/fullchain.pem" 2>/dev/null
chmod 0644 "$work/certificates/current/"*.pem
node deploy/preview/generate-edge.mjs --contract contracts/openapi.json \
  --host "$preview_host" --output "$work/preview-Caddyfile"
chmod 0644 "$work/preview-Caddyfile"
# The preview's source uses a pinned Caddy image. Keep the fixture tied to
# that exact reference and fail if it stops being an explicit digest.
preview_image="$(awk '$1=="image:" && $2 ~ /^caddy@sha256:/ {print $2}' deploy/preview/compose.yaml)"
[[ "$preview_image" =~ ^caddy@sha256:[0-9a-f]{64}$ ]]
docker pull "$preview_image" >/dev/null
docker run -d --name "$preview" --network "$network" --publish 127.0.0.1::8443/tcp \
  --read-only --cap-drop ALL --cap-add NET_BIND_SERVICE --security-opt no-new-privileges \
  --tmpfs /tmp --tmpfs /data --tmpfs /config \
  --mount "type=bind,source=$work/preview-Caddyfile,target=/etc/caddy/Caddyfile,readonly" \
  --mount "type=bind,source=$work/certificates,target=/certificates,readonly" \
  "$preview_image" caddy run --config /etc/caddy/Caddyfile --adapter caddyfile >/dev/null
preview_origin="https://$preview_host:8443"
preview_map="$preview_host:8443:127.0.0.1:$(port_for "$preview" 8443)"
preview_ca="$work/certificates/current/fullchain.pem"
wait_http "$preview_origin" "$preview_map" --cacert "$preview_ca"
for pair in '/ 200' '/api/admin/auth/me 401' '/api/unreviewed-edge-ci 404'; do
  read -r path code <<< "$pair"
  assert_response "$preview_origin" "$preview_map" "$path" "$code" --cacert "$preview_ca"
  grep -Eqi '^x-frame-options: DENY$' "$work/clean"
  grep -Eqi '^referrer-policy: no-referrer$' "$work/clean"
  grep -Fqi "frame-ancestors 'none'; base-uri 'self'" "$work/clean"
  grep -Eqi '^cache-control: no-store$' "$work/clean"
  assert_no_hsts
done

# Actual reverse-proxy failure, including the explicit error handler.
phase='proxy failure'
docker stop "$upstream" >/dev/null
assert_response 'https://localhost' "$tls_map" / 502 --cacert "$work/ca.crt"
assert_production
assert_hsts
assert_private
assert_response "$preview_origin" "$preview_map" / 502 --cacert "$preview_ca"
grep -Fqi "frame-ancestors 'none'; base-uri 'self'" "$work/clean"
assert_no_hsts
echo 'PASS disposable HTTP, TLS, upstream CSP preservation, private denials, redirects and edge error headers'
