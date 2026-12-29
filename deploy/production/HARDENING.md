# Production Compose container-hardening change

**Scope:** Production `compose.yaml` only; this change is not a deployment.
The separate locked-down preview and current live deployment are untouched.

## Configuration introduced

All five production services use an anchored security baseline: read-only root
filesystem, `no-new-privileges`, all default Linux capabilities dropped, an
init process, and rotated JSON logs (10 MiB × three files per service).
Temporary writable locations use size-bounded `tmpfs` mounts.

Caddy retains only `NET_BIND_SERVICE` while binding HTTP/HTTPS and persists
its ACME state through the existing `caddy_data`/`caddy_config` volumes.
Its production image rebuilds the Caddy v2.11.9 source at the pinned
commit with Go 1.27.5 and patched dependency versions; the final Alpine 3.25
runtime contains no Go toolchain, git or curl. The runtime keeps the expected
Caddy command, non-root UID 1000, MIME/CA/time-zone data and writable XDG
directories. The official PostgreSQL entrypoint retains
only `CHOWN`, `DAC_OVERRIDE`, `FOWNER`, `SETGID` and `SETUID`, with its
existing durable database volume and dedicated writable temporary directories.
The API and web run under their existing non-root Dockerfile users. The one-shot
migration remains opt-in under the `tools` profile and does **not** restart.

Only Caddy publishes host ports. The existing private application/data networks,
API outbound-provider network, explicit trusted-proxy address, and credential
bindings are unchanged.

## Suggested initial resource ceilings (tune to measured VPS capacity)

| Service | Memory | CPU cores | PID limit |
| --- | ---: | ---: | ---: |
| Caddy | 128 MiB | 0.5 | 96 |
| SvelteKit web | 512 MiB | 1.0 | 160 |
| ASP.NET API | 768 MiB | 1.0 | 160 |
| PostgreSQL | 768 MiB | 1.0 | 160 |
| One-shot migration tool | 512 MiB | 1.0 | 128 |

Each memory/CPU value can be adjusted without editing tracked Compose YAML:

- `LEFTERIA_PROXY_MEMORY_LIMIT`, `LEFTERIA_PROXY_CPUS`
- `LEFTERIA_WEB_MEMORY_LIMIT`, `LEFTERIA_WEB_CPUS`
- `LEFTERIA_API_MEMORY_LIMIT`, `LEFTERIA_API_CPUS`
- `LEFTERIA_POSTGRES_MEMORY_LIMIT`, `LEFTERIA_POSTGRES_CPUS`
- `LEFTERIA_MIGRATE_MEMORY_LIMIT`, `LEFTERIA_MIGRATE_CPUS`

The defaults are starting bounds **not validated against the Hostinger VPS**.
The running machine might be smaller or have other workloads. Review available
memory, CPU, concurrency, page-cache needs, and PostgreSQL maintenance operations
before release. A memory cap can result in an OOM restart; a low CPU cap may cause
latency. The limits intentionally do not assert guaranteed capacity.

## Edge response headers

The production Caddyfile retains `X-Content-Type-Options: nosniff`,
`Referrer-Policy: strict-origin-when-cross-origin` and
`X-Frame-Options: SAMEORIGIN`. The browser-security audit slice adds a
host-only, one-day HSTS policy on real HTTPS requests, a narrow enforced
CSP (frame ancestors and base URI), a broader report-only CSP candidate,
and removal of the Server header. Error responses retain their original
status and do not cache. Stricter upstream CSP headers are preserved.
The generated preview uses its existing stricter DENY framing policy;
HSTS is deliberately not set on the shared preview hostname at port 8443
because it would affect other ports on that host.

The report-only policy has no external report endpoint and is not an XSS
prevention claim. Do not promote it to enforced script/media policy or add
a restrictive Permissions-Policy until SvelteKit hydration, PWA, camera,
admin, payment and permitted external-provider flows are tested. Do not
extend HSTS duration or include subdomains/preload without validating all
affected production TLS hosts. See the [edge-security acceptance notes](BROWSER-EDGE-SECURITY.md).

## Verification and release gate

The existing GitHub Actions `Docker Compose build` job validates the fully
resolved production configuration, builds containers, checks migration and
runtime database roles, and runs API/web health probes. A new contract check
(`deploy/production/verify-compose-security.py`) rejects a Compose
configuration that loses a required hardening control, publishes private service
ports, or causes migrations to restart. It accepts only the explicitly retained
edge/PostgreSQL capabilities. This is build-time evidence, **not** a live VPS test.

Before a human-approved production deployment:

1. Record running container/image digests, existing volumes, credentials and
   database revision; confirm the exact correct Compose project and target host.
2. Run isolated restore/backup verification and confirm rollback procedures.
3. Check the VPS memory/CPU capacity and size-specific resource overrides.
4. Re-run Compose config validation in a protected environment without printing
   expanded credentials. Validate the Caddy config and all container startup,
   DNS, TLS, web, API, PostgreSQL, SMS and admin sessions.
5. Observe memory, CPU, restarts, log rotation and permissions under typical and
   burst traffic. Roll back the **application image/config** if needed; database
   rollback requires a separately verified plan.

Do **not** enable untested profiles, rotate credentials, modify the live source
database or switch the main domain automatically as part of this PR.

## Patched runtime-image candidate

The proxy build checks the source commit against the expected SHA before
rebuilding Caddy. It does not verify a tag signature. The Alpine runtime runs
the rebuilt binary as UID and GID 1000. PostgreSQL uses the official 18.7
Alpine image with build-time package upgrades and retains its entrypoint,
major version, data-volume layout and runtime permissions.

Before rollout, verify on a disposable restore that UID and GID 1000 can
read existing certificate state and write to the mounted `/data` and
`/config` directories. Image ownership applies only to fresh volumes.
If access fails, stop and plan a backed-up permissions migration and rollback.
No live volume has been inspected or migrated.

Explicitly build both local images using `docker compose --env-file <approved-env> build --pull --no-cache proxy postgres` before an independently authorized release; the local tags deliberately use pull_policy: never. Record upstream and built image digests, scan the exact candidate and verify restore/migration on disposable data before production. Existing isolated PostgreSQL 18.6 integration/restore coverage remains; the new scan workflow separately exercises backup/restore on the patched 18.7 candidate. Alpine upgrades cannot repair compiled Go dependencies in Caddy. High/critical scan results remain release blockers and must not be bypassed. The preview's distinct pinned Caddy/database images are unchanged.
