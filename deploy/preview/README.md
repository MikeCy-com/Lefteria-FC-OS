# Isolated Hostinger preview

This deployment is a separate `lefteria-os-preview` Compose project. It must not
reuse the legacy project's containers, networks, database volumes, keys or
published ports. It serves a separate hostname on HTTPS port 8443; it does not
attach or redirect `lefteriafc.cy`.

`compose.yaml` uses verified prebuilt image IDs, separate owner/runtime database
credentials, fresh preview token/OTP keys, private application/data networks,
read-only application filesystems, dropped capabilities, process/memory/CPU
limits and rotated logs. Only the edge publishes a port. Its default bind is
loopback in both address families (`PREVIEW_BIND=127.0.0.1` and
`PREVIEW_BIND_IPV6=::1`) until TLS, authentication and private-service checks pass. The API has
no outbound provider network; SMS and the legacy token bridge are disabled.
The existing local test/preview host and its fixed OTP are never deployed here.

## Preview database startup

Ship `postgres-start.sh` with `compose.yaml`. The read-only check runs before
the standard PostgreSQL entrypoint. A new volume may be empty. An existing
cluster must be the sole cluster in `18/docker` with a readable `PG_VERSION`
of 18. The check never creates, renames or removes database files.

If startup refuses a volume, stop the preview and verify its mount and backup
before retrying with the matching image. Do not initialize a second cluster
or delete the volume. Reverting this change restores the prior 18.6 launcher.
A major upgrade requires a separate, tested migration and restore.

## Prepare an exact release

`.github/workflows/preview-images.yml` builds only a main push whose complete
`Rewrite build` workflow passed. It publishes API, web and owner-import image
archives, `manifest.json` and `SHA256SUMS` in a commit-specific prerelease. It
does not deploy. Existing tags/releases are refused rather than overwritten.

Download all five assets into a new private directory under
`/srv/lefteria-os-preview/bundles/<commit>`, verify every checksum and the expected
repository/commit, then load each image archive. Check each loaded image's ID,
platform and revision/source labels against the manifest. Do not build on the
live VPS or silently substitute a `latest` application image.

`prepare-environment.py` independently verifies the loaded image identities and
protected source/certificate paths before generating configuration. It writes a
new root-only configuration directory atomically, refuses an existing one, uses
independent secrets and preserves literal bcrypt dollar signs in single-quoted
Compose values. It emits no credentials. `client-access.json` contains only the
separate preview gate credentials; it is not an application login or OTP bypass.

```sh
python3 deploy/preview/prepare-environment.py \
  --source-sha <verified-main-commit> \
  --bundle-manifest /srv/lefteria-os-preview/bundles/<commit>/manifest.json \
  --output-directory /srv/lefteria-os-preview/config \
  --manifests-directory /srv/lefteria-os-preview/manifests/<verified-backup-stamp> \
  --certificate-directory /srv/lefteria-os-preview/tls
```

Keep configuration, certificates, backups and source manifests root-owned and
private. Do not print `.env`, run a verbose Compose config with real credentials,
commit data or mount source archives into the normal API/web containers.

## Upgrade an existing preview

`prepare-environment.py` is a fresh-install bootstrap, not an upgrade command.
It refuses an existing configuration directory. Do not rename that directory to
bypass the refusal: it generates new database passwords, mobile signing/OTP keys
and gate credentials, and resets the edge to loopback. A persistent PostgreSQL
volume does not change its existing role passwords when container environment
variables change.

Use the verified new release images/source and a guarded operator process for
this sequence. The operator must verify the exact Compose project, container
IDs, image provenance, private paths and existing configuration before changes.
Keep a private record of the original configuration, source/image IDs and
production container IDs/start times. Never source the dotenv file as a shell
script, put secrets in command arguments, or print resolved Compose configuration.

The commands below use these non-secret paths and exact project/database names:

```sh
PREVIEW_ROOT=/srv/lefteria-os-preview
PREVIEW_ENV="$PREVIEW_ROOT/config/.env"
PREVIEW_COMPOSE="$PREVIEW_ROOT/source/deploy/preview/compose.yaml"
preview_docker() {
  docker --host unix:///var/run/docker.sock "$@"
}
preview_compose() {
  preview_docker compose --project-name lefteria-os-preview --env-file "$PREVIEW_ENV" \
    --file "$PREVIEW_COMPOSE" "$@"
}
```

`PREVIEW_PG_ID` must be the verified full ID of the sole `postgres` service in
`lefteria-os-preview`, with its existing dedicated volume. Resolve and inspect
that ID before the commands below; it must never identify the legacy database.

1. Before migrating, make a root-only PostgreSQL backup of the **preview** using
   its owner role. Retain the old environment/access files and release metadata
   privately alongside the recovery evidence. For example, after setting the
   verified `PREVIEW_PG_ID`:

   ```sh
   : "${PREVIEW_PG_ID:?Set the verified full preview PostgreSQL container ID}"
   umask 077
   PREVIEW_DB_BACKUP="$PREVIEW_ROOT/backups/postgres-before-web-platform-$(date -u +%Y%m%dT%H%M%SZ)"
   mkdir -m 700 -- "$PREVIEW_DB_BACKUP"
   preview_docker exec "$PREVIEW_PG_ID" pg_dump --no-password \
     -U lefteria_os_preview_owner -d lefteria_os_preview --format=custom \
     > "$PREVIEW_DB_BACKUP/database.dump"
   test -s "$PREVIEW_DB_BACKUP/database.dump"
   preview_docker exec -i "$PREVIEW_PG_ID" pg_restore --list \
     < "$PREVIEW_DB_BACKUP/database.dump" > "$PREVIEW_DB_BACKUP/archive-list.txt"
   sha256sum "$PREVIEW_DB_BACKUP/database.dump" > "$PREVIEW_DB_BACKUP/SHA256SUMS"
   ```

   Stop on any command failure. Listing/checksumming an archive is not a restore
   test; verify recovery in a separate capped disposable PostgreSQL instance,
   never by overwriting either working database. Backup contents stay on the VPS.
2. Atomically extend the existing root-owned `0600` environment file within its
   `0700` directory. Preserve the exact five existing values
   `PREVIEW_OWNER_PASSWORD`, `PREVIEW_APP_PASSWORD`, `PREVIEW_SIGNING_KEY`,
   `PREVIEW_OTP_KEY`, `PREVIEW_GATE_HASH`, and the unchanged gate access file.
   Preserve the hostname, both published binds, TLS directory and original
   `PREVIEW_MANIFEST_DIRECTORY`. Append `PREVIEW_WEB_ADMIN_ENABLED='false'`,
   `PREVIEW_ADMIN_AUTH_PASSWORD` and `PREVIEW_ADMIN_THROTTLE_KEY`. Generate the
   two new secrets independently from 32 random bytes: URL-safe base64 without
   padding for the database password, standard base64 for the throttle key.
   They must differ from existing credentials/keys. If any new key already
   exists, inspect the prior upgrade state instead of replacing it. Update only
   the verified source SHA and immutable API/web/import image IDs as release
   metadata; retain a private before/after integrity record.
3. Validate Compose with `preview_compose config --quiet`, then run
   `preview_compose --profile tools run --rm --no-deps migrate`. The normal API
   never migrates on startup. Reapply the mobile/public projection grants as
   owner, then explicitly provision the separate admin-auth role:

   ```sh
   preview_docker exec "$PREVIEW_PG_ID" psql -X -v ON_ERROR_STOP=1 \
     -U lefteria_os_preview_owner -d lefteria_os_preview \
     -v app_role=lefteria_os_preview_app \
     -f /opt/lefteria-postgres/identity-app-grants.sql
   preview_docker exec --env DATABASE_ADMIN_AUTH_PASSWORD --env DATABASE_APP_PASSWORD \
     "$PREVIEW_PG_ID" psql -X -v ON_ERROR_STOP=1 \
     -U lefteria_os_preview_owner -d lefteria_os_preview \
     -v app_role=lefteria_os_preview_app \
     -v admin_auth_role=lefteria_os_preview_admin_auth \
     -f /opt/lefteria-postgres/create-web-admin-auth-role.sql
   ```

   For the second command, the operator supplies `DATABASE_ADMIN_AUTH_PASSWORD`
   from `PREVIEW_ADMIN_AUTH_PASSWORD` and `DATABASE_APP_PASSWORD` from the
   preserved `PREVIEW_APP_PASSWORD` only in the Docker client's subprocess
   environment. The flags intentionally contain names without values. These
   commands use the existing container's owner socket access; they do not
   recreate it. The mounted SQL files must match the verified new source.
   `WebAdmin__Username` in Compose is exactly
   `lefteria_os_preview_admin_auth`; its password is a database credential, not
   an imported administrator's application password. The role script refuses
   missing migrations and unsafe existing roles; it never rotates a role.
4. Run `identity-app-permissions-check.sql` as `lefteria_os_preview_app`, then
   `web-admin-auth-permissions-check.sql` as `lefteria_os_preview_admin_auth`,
   using `psql -X -v ON_ERROR_STOP=1 -h 127.0.0.1 -d lefteria_os_preview` inside
   the verified PostgreSQL container, with `-U` set to that probe's exact role
   and `-f /opt/lefteria-postgres/<probe-file>`. The admin probe also requires
   `-v app_role=lefteria_os_preview_app` and
   `-v admin_auth_role=lefteria_os_preview_admin_auth`. Supply the corresponding
   `PGPASSWORD` only through the operator's per-command subprocess environment
   and `preview_docker exec --env PGPASSWORD`; never echo it. All fictional
   probe writes roll back. Require both probes to pass: the mobile role must still be denied
   credential hashes/admin session state, and the admin-auth role must have no
   account/grant writes, mobile identities, source archives or DDL access.
5. Keep the original four-manifest directory unchanged. For the fifth manifest,
   set `PREVIEW_PUBLIC_MANIFEST` to its verified root-private absolute JSON path
   and `PREVIEW_PUBLIC_SHA256` to its exact verified digest. Add only this file
   to the one-off owner-import container:

   ```sh
   : "${PREVIEW_PUBLIC_MANIFEST:?Set the verified public-content manifest path}"
   : "${PREVIEW_PUBLIC_SHA256:?Set its verified SHA-256}"
   preview_compose --profile tools run --rm --no-deps \
     --volume "$PREVIEW_PUBLIC_MANIFEST:/public-content-manifest.json:ro" \
     import --kind public-content --input /public-content-manifest.json
   preview_compose --profile tools run --rm --no-deps \
     --volume "$PREVIEW_PUBLIC_MANIFEST:/public-content-manifest.json:ro" \
     import --kind public-content --input /public-content-manifest.json --apply \
     --expected-sha256 "$PREVIEW_PUBLIC_SHA256" \
     --expected-database lefteria_os_preview --environment staging
   ```

   Omission of `--apply` is the dry run; there is no `--dry-run` flag. Require
   validation to pass before apply, then repeat the exact apply command and
   require `same_snapshot_noop`. Retain counts/digest evidence privately. Do not
   mount any source manifest or private uploads into API/web/edge.
6. Only after migration, role probes and imports succeed, explicitly set
   `PREVIEW_WEB_ADMIN_ENABLED='true'` atomically, retaining both new secrets.
   Run `preview_compose up -d --no-deps api web`. Do not use an unscoped `up`,
   `down`, or recreate PostgreSQL to pick up its new environment variable;
   explicit role provisioning already supplied that secret to its one-off
   process. Validate the generated Caddyfile against the new contract and
   explicitly reload the verified preview edge if its content changed; a bind
   file update alone does not reload Caddy. Verify health, trusted TLS in both
   families, gate/header stripping, public projections and admin cookie/Origin
   boundaries. Existing imported active, non-invited accounts with supported
   bcrypt credentials can use their original username/password. Do not seed a
   default administrator or reset credentials to make a smoke check pass.
7. Twilio remains paused: keep its settings empty, provider egress closed and
   the legacy bridge disabled. Accounts requiring two-factor authentication
   must fail closed with `two_factor_unavailable`; no SMS bypass is enabled.
   For application rollback, disable admin auth and restore the recorded prior
   image/source configuration while refreshing only the preview application
   services. Retain the added schema, new keys and private source/evidence.
   The migration's `Down` refuses recovery once public content, admin sessions
   or admin audit evidence exists; use forward recovery instead of deleting
   those rows. Restoring an older backup discards later preview writes and
   requires a separate controlled recovery procedure. Never restore it into
   legacy production or alter its domain/services during this upgrade.


## ZEV application-only preview release controller (default off)

For separately approved application-only changes, the independently reviewed
`ops/zev/run-preview-release.mjs` helper may be installed by the infrastructure
operator on the isolated Linux preview host. This is **not** a fresh install,
a database migration, or a production deploy. The existing upgrade procedure
above remains mandatory when schema, grants, edge or imports change.

The protected root-owned directory `/srv/lefteria-os-preview/release-control`
(mode 0700) contains `host.json` (schema_version 1, exact SHA-256 pins
`compose_sha256`, `operator_sha256`, `monitor_sha256`), distinct reviewed public
keys `operator.der` and `monitor.der`, the signed `plan.json`, independently
signed fresh `observation.json`, a repository-restricted read-only
`github-read-token`, and the empty private `journal/` directory. All files
must be root-only. The signed plan uses the preview-only signature domain and
fixed target, names the exact candidate and previous locally loaded images and
same schema, and binds the raw candidate manifest digest. The independently
reviewed backup/restore and rollback evidence is still required. The helper
does not generate approvals or fabricate observations.

From trusted, independently installed code, the operator may explicitly run
`node ops/zev/run-preview-release.mjs --prepare`, then `--deploy` only within
the approved window. The root-only `enabled` file must contain exactly
`enabled` followed by a newline for any application-changing operation.
`--record` accepts a newer verified monitor sample and `--status` reads the
current journal; `--rollback` requires the existing preapproved failure
threshold, current signed failure evidence and a newer signed outbound-pause
confirmation. Opt-in monitor timer units are supplied below; they are not installed or enabled by this source change. The
helper invokes fixed preview-only Docker operations and never receives
arbitrary command arguments. Do not delegate it or the Docker socket to
the application, a model or untrusted code. Rehearse on an isolated host
with the real monitor and compatible images before enabling it. An interrupted
operation requires manual reconciliation; never delete journal/lock state to
force a retry. Preserve all environment secrets and the original import pin.


### Independent preview monitor

The monitor uses a distinct root-only P-256 private key `monitor-key.pem` whose
public DER matches the pinned `monitor.der`; never copy the operator signing
key to the host. A root-only `preview-gate-authorization` file contains the
existing preview Basic Authorization header. The monitor sends it only to
local port 8443 under the configured preview TLS hostname. A separate
`monitor-enabled` file must contain `enabled` plus newline. Before signing the
plan, provision `baseline-target.json` with the exact previous release_id,
source_sha and api/web image IDs and explicitly run
`node ops/zev/run-preview-monitor.mjs --baseline`. Review the signed evidence
and bind its payload SHA-256 and actual schema fingerprint into the plan.
The monitor preserves `baseline-observation.json` separately from
`observation.json`. A stale baseline requires a newly observed and signed plan.
The schema-only dump excludes grants and data; all backup/restore and
permission evidence remains mandatory.

`--once` publishes a new independently signed sample for the approved release
or fallback only. `--tick` records it and invokes the preapproved rollback
only under the existing verified failure threshold and separate execution
switch. The proposed opt-in units in `deploy/preview/zev-preview-monitor.*`
and `zev-preview-release-tick.*` assume independently reviewed code installed
at `/usr/local/lib/lefteria-zev` and Node at `/usr/bin/node`. Do not enable any
timer or give either role's credentials to the application. First rehearse
with isolated synthetic data, validate TLS and schema sampling time, confirm
the rollback and journal on the actual preview host, and independently review
the host-level permissions. These files are not installation or activation.

### Signed ZEV release dashboard (optional, default off)

Provision the dedicated NOINHERIT LOGIN
`lefteria_os_preview_zev_release_status` on the existing preview database only;
after the new migration, use `ops/postgres/zev-preview-release-status-grants.sql`
with `zev_preview_release_status_role=lefteria_os_preview_zev_release_status`.
Reapply the reviewed ZEV admin grants. The database role must have no direct
table access or other SECURITY DEFINER functions. Do not expose a database
port. The operator supplies a separately generated restricted password in
the root-only `release-status-db-password` file. A third P-256 key
`release-status-key.pem` is separate from the plan and monitor keys.
`release-status-host.json` contains schema_version 1 and status_sha256 (the
public DER SHA-256). Add the public key only to the API's reviewed configuration
(`PREVIEW_ZEV_RELEASE_STATUS_ENABLED=true`, `PREVIEW_ZEV_RELEASE_STATUS_PUBLIC_KEY`
in canonical base64 SPKI DER, `PREVIEW_ZEV_RELEASE_STATUS_SIGNER_SHA256`).
This new migration and Compose configuration must be separately reviewed and
provisioned before an application-only release; they are not applied by the
release adapter. A root-only `release-status-enabled` file containing enabled
plus newline explicitly opts in. Run
`node ops/zev/run-preview-status.mjs --once` from trusted installed tooling;
the proposed `zev-preview-status.service` and timer remain uninstalled.
The signed plan must still be in its validity window. Never reuse/reset
the sequence counter or delete journal/history to recover a failure.
The Admin Panel reads and verifies the latest report and transition history.
This does not authorize or execute deployment or rollback from the browser.

### Owner release requests and independent review (optional, default off)

The new migration creates a bounded preview-only request ledger. Reapply
reviewed admin grants and configure `PREVIEW_ZEV_RELEASE_REQUESTS_ENABLED=true`
only after isolated acceptance. The API needs the already pinned status
verification public key. An owner may request deployment, pause or rollback
against the exact verified report; one request remains pending at a time for
up to five minutes. It can be cancelled until reviewed. The state reviewed
only means independent acknowledgment; it does not mean execution.

Provision a separate NOINHERIT login `lefteria_os_preview_zev_release_review`
in the preview database with no ownership, direct table access, CREATE/TEMP
rights or other privileged functions. Use
`ops/postgres/zev-preview-release-review-grants.sql` as owner with
`zev_preview_release_review_role=lefteria_os_preview_zev_release_review`.
The private control directory contains its distinct
`release-review-db-password` and the already pinned status public DER
`release-status.der`. An explicit root-only `release-review-enabled` file
containing enabled plus newline allows local reviews. After checking the
exact request ID in the dashboard, the independent operator may run the
trusted installed helper `node ops/zev/run-preview-release-review.mjs
--inspect REQUEST_UUID`, followed by `--accept REQUEST_UUID` or
`--decline REQUEST_UUID` for the reviewed request. It cannot run any release
command. No timer is provided. If evidence, journal or requesting session
changes, the review is refused. Rehearse with disposable data and independently
review migration/grants, the UI and the host helper before enabling; keep all
existing production and host execution gates unchanged.

### Independent review evidence

After the additive review-evidence migration, the original owner request,
independent review decision and execution claim each retain the exact
signed status sequence and payload digest. Existing reviewed requests that
lack this receipt are refused by the executor; cancel and resubmit them
rather than inventing historical evidence. Fresh operational samples may
advance the sequence within the same eligible release/plan/revision/action;
the reviewed sequence is never overwritten. Changed revision, plan, target,
action, authorization, expiry or eligibility requires new evidence and
approval. Do not edit the history or manually recreate a missing receipt.

### Mandatory preview schema maintenance exclusion

Before taking a baseline or enabling the monitor/release controller, the
independent preview operator must exclude all concurrent schema migrations,
imports, restores, DDL and grant changes for the entire approved release
and rollback window. Reconcile any previously claimed or unconfirmed
operation first. Only the operator may establish the protected root-only
`release-control/schema-freeze` marker containing frozen plus newline.
The monitor and both application mutation boundaries now refuse execution
without this marker and independently re-read the actual bounded schema-only
pg_dump fingerprint. Remove the marker and disable execution/monitor before
any reviewed schema or privilege maintenance; refresh the baseline and signed
plan after maintenance. Do not remove it mid-operation to try to cancel an
effect. A marker is an explicit operator exclusion declaration, not a
database lock or proof that another owner did not perform DDL. The schema
snapshot cannot be made atomic with Docker, and grant evidence remains
separate because pg_dump excludes privileges. A drift or ambiguous mutation
requires independent reconciliation, never an automatic retry.

### Authorized preview execution bridge (optional, default off)

Provision the independent NOINHERIT login
`lefteria_os_preview_zev_release_execution` in the preview database only;
apply `ops/postgres/zev-preview-release-execution-grants.sql` as owner with
`zev_preview_release_execution_role=lefteria_os_preview_zev_release_execution`.
Keep its independent password in the root-only
`release-execution-db-password` file. No role memberships, ownership,
direct data grants or other privileged functions are permitted. After the
migrations and independent review, a separate root-only
`release-execution-bridge-enabled` file containing enabled plus newline
opts in; the existing execution switch and signed plan must also be active.

From independently reviewed installed tooling, use
`node ops/zev/run-preview-release-execution.mjs --inspect REQUEST_UUID`.
The explicit operator command is
`node ops/zev/run-preview-release-execution.mjs --execute REQUEST_UUID ACTION PLAN_SHA256`,
where ACTION is exactly deploy, pause or rollback and the full plan digest
comes from the inspected signed evidence. Only a current independently
reviewed, unclaimed request is eligible. Keep the existing deployment and
rollback approval gates. The helper is not a general shell or a model tool.
No timer invokes it. Never replay a claim or remove a journal, claim or
unconfirmed execution to force a retry. The dashboard distinguishes
execution receipts from verified runtime health. A pause disables only
future controller actions and cannot stop an in-flight operation; it does
not resume automatically. Independently rehearse on isolated disposable
data before enabling. No production authorization or credentials are added.

### ZEV private worker networks

The preview API connects to five internal bridges. It listens on the app
address `172.30.92.3` and loopback. Keep the existing app subnet and edge
address. Only edge, API and web belong on app. Only the API and PostgreSQL
belong on data outside maintenance. Optional workers join their own bridge
and never join app or data. No new public ports are needed.

| Bridge suffix | Expected service | Purpose |
| --- | --- | --- |
| `zev_reader` | `zev-reader` (alias `zev-web`) | Public web research and the private creations journal |
| `zev_repair` | `zev-code` (alias `zev-repair`) | Local compiler repair and independent second pass |
| `zev_voice` | `zev-private` | Private speech worker |
| `zev_pmc` | `zev-pmc` | Europe PMC TLS relay |
| `zev_github` | `zev-github` | Read-only engineering API transport |

1. Rehearse this topology separately before adopting it as the new preview
   baseline. A topology change is outside image-only promotion. Back up
   PostgreSQL, media and the local creations journal and verify restores
   first. Keep the Compose projects, volume names and existing data intact.
   Never run a volume prune or start a second writer on the journal.
2. Provision the reviewed preview Compose file first. Check that the five
   `lefteria-os-preview_` bridges exist and are internal. Use the matching
   reviewed worker Compose files under `ops/zev` only for enabled services.
   Verify DNS, API reachability from web and edge, loopback readiness,
   worker calls from the API and denial of direct worker access to app and
   data. Restrict researcher egress to public destinations at the host.
3. For repository access use `ops/zev/github` with its pinned HAProxy image
   and read-only configuration. Confirm TLS to `api.github.com:443` through
   `zev-github:8443` and rejection of other SNI values. Only after verification
   set `PREVIEW_ZEV_GITHUB_RELAY=true` with the separate engineering flags
   and read-only token on the API. The relay passes through TLS. Neither the
   model nor the proxy needs a GitHub token. The relay provides no web search.
4. In root-only `/srv/lefteria-os-preview/release-control`, install a
   root-owned 0600 `worker-pins.json` with compact JSON and one trailing LF.
   For no attached workers use `{"schema_version":1,"workers":{}}`. For
   each attached worker use its bridge suffix as the key and two fields
   `container_id` (64 lowercase hex) and `image_id` (`sha256:` plus 64
   lowercase hex). Verify the container, mounts, image and configuration
   against the reviewed deployment before pinning. Never learn these pins
   automatically from current network membership.
5. Recheck the Compose hash, runtime manifest, smoke tests and health
   observation before arming promotion. A missing, extra, stopped or
   replaced worker blocks the linked layout. Change pins only outside
   active release and rollback windows. The previous three-network
   configuration remains valid only with its original detached workers.

### Select and prepare the full-local ZEV profile

`PREVIEW_ZEV_DEPLOYMENT_PROFILE=manual` remains the default. Selecting
`full-local` records the intended capabilities; the selector alone does not
enable their individual settings. The explicit local-profile preparer writes
the existing API flags and worker environment needed for that selection. It
does not deploy, generate credentials, grant database access, unpause schedules,
download models, build images or run inference.

The profile selects private voice, web research, the idle public research cycle,
engineering/source/diagnostics, local repair, engineering cycles, Europe PMC
research and its scheduler, and the schema monitor. It writes
`PREVIEW_ZEV_BRAIN_ENABLED=false` and `PREVIEW_ZEV_AI_REVIEW_ENABLED=false`;
an already enabled hosted selection blocks preparation for operator review.
Local repair uses the existing fixed `RepairProvider=local` and requires no
hosted Brain key. Existing build, publication, release, signing and deployment
authorities are preserved. Selecting a capability cannot grant those powers.

Prepare this only after the isolated worker acceptance described above and in
the [local-agent](../../ops/zev/local-agent/README.md) and
[private-voice](../../ops/zev/private-voice/README.md) guides. The operator must
supply reviewed local images and model files, a real capacity measurement for
the selected stack, and existing restricted credentials. Missing inputs block
the preparation; there are no substitute model, image or capacity values.

#### Protected inputs

Run the reviewed installed tool as root on the isolated Linux preview host.
The existing environment and control files must be root-owned regular files
with one link and mode `0600`. Their parent directories must be root-owned,
protected against other writers and free of symlinks; `config` and
`release-control` are private directories. Do not copy their values to logs,
the repository, the browser or a support transcript.

| Fixed file | Required content |
| --- | --- |
| `/srv/lefteria-os-preview/config/.env` | Existing preview environment, exact source/API/web image pins, enabled admin configuration, separate bridge tokens and engineering read credential, two dedicated DB connections, and explicit activity source |
| `/srv/lefteria-os-preview/config/zev-workers.env` | Explicit native image/model/limit/alias, search image/configuration, expected activity sources, and any reviewed workload overrides |
| `/srv/lefteria-os-preview/release-control/local-profile.json` | Compact JSON with the exact fields below and one trailing LF |
| `/srv/lefteria-os-preview/release-control/local-capacity-evidence.json` | Private operator measurement record whose SHA-256 matches `capacity.evidence_sha256` |
| `/srv/lefteria-os-preview/release-control/worker-pins.json` | Existing separately reviewed identities for all five worker bridges; required by the installed preflight |

Keep the four reviewed worker directories beneath the explicit `worker_root`:
`local-agent`, `private-voice`, `pmc` and `github`. For example, an operator may
choose `/srv/lefteria-os-preview/workers/zev`. Keep their reviewed configuration
files and voice controller modules root-owned and non-writable by other users.
The private-voice `models` directory must contain the nine files pinned by its
reviewed `download.sh`; the helper checks those existing files without running
the downloader. It also checks installed `worker.py`, `speech_runtime.py`,
`arithmetic.py` and `reasoning.py` against the reviewed tooling source.

The API inputs are `PREVIEW_ZEV_WEB_BRIDGE_TOKEN` and
`PREVIEW_ZEV_REPAIR_BRIDGE_TOKEN` (distinct existing 32–128-character bridge
tokens), `PREVIEW_ZEV_ENGINEERING_TOKEN` (the existing read-only GitHub token),
`PREVIEW_ZEV_MONITOR_CONNECTION`, and
`PREVIEW_ZEV_RESEARCH_WORKER_CONNECTION`. The connections must name distinct
restricted roles and passwords, with neither an application, admin nor owner
identity. A role-name prefix is not required. Reuse an existing correctly
delegated role rather than renaming it for this profile.

For this fixed preview layout, the preparer accepts the deliberately narrow
unquoted Npgsql form
`Host=postgres;Database=lefteria_os_preview;Username=EXISTING_ROLE;Password=EXISTING_SECRET`,
optionally followed by `;Port=5432`. Keys may have different letter case.
Role names use 1–63 ASCII letters, digits, underscores, dots, dollar signs or
hyphens, beginning with a letter or underscore. Passwords are 1–128 printable
non-space ASCII characters, excluding semicolons, quotes and backslashes.
Other connection options, aliases and Npgsql quoted-value forms are outside
this helper's accepted syntax; a refusal does not establish that the database
credential itself is invalid. No password is generated or replaced. Apply and
verify the existing `zev-monitor-grants.sql` and
`zev-research-worker-grants.sql` through their authorized owner procedure.
The helper does not establish effective grants or current database scheduling
approval. The two workers retain their independent database pause controls.

Set `PREVIEW_ZEV_ACTIVITY_SOURCE` explicitly in the API environment, and set
`PREVIEW_ZEV_ACTIVITY_SOURCES` to that exact value in the worker environment.
This profile accepts the reviewed one-API topology only. The source must match
`^[a-z][a-z0-9-]{0,31}$`; it is not inferred from the default `api` value.
Adding replicas requires a separately reviewed identity/coverage configuration.
A missing or stale instance signal holds automatic work.

The worker inputs also require `ZEV_LLAMA_IMAGE` and `ZEV_SEARXNG_IMAGE` as
reviewed immutable references with `@sha256:` digests matching the preloaded
images' canonical repository digests; `ZEV_LLAMA_MODEL_FILE` and
`ZEV_SEARXNG_CONFIG` as absolute protected paths beneath the preview root;
`ZEV_LLAMA_MEMORY_LIMIT` as an explicit integer `m` or `g` value; and
`ZEV_LOCAL_MODEL` as an explicitly reviewed supported alias. The search path
contains the pinned `settings.yml`. Selecting an alias does not provision its
weights or establish their quality.

The JSON input has exactly this shape. Replace every placeholder with the
reviewed value, then serialize as compact JSON plus one LF; this displayed
template is not an accepted input or a measurement:

```json
{
  "schema_version": 1,
  "profile": "full-local",
  "source_sha": "<40 lowercase hex>",
  "worker_root": "/srv/lefteria-os-preview/workers/zev",
  "compose_sha256": {
    "preview": "<64 lowercase hex>",
    "reader": "<64 lowercase hex>",
    "voice": "<64 lowercase hex>",
    "pmc": "<64 lowercase hex>",
    "github": "<64 lowercase hex>"
  },
  "reader_image_id": "sha256:<64 lowercase hex>",
  "voice_image_id": "sha256:<64 lowercase hex>",
  "native_model_sha256": "<64 lowercase hex>",
  "search_config_sha256": "<64 lowercase hex>",
  "capacity": {
    "measured_at": "<UTC ISO timestamp with milliseconds>",
    "valid_until": "<UTC ISO timestamp with milliseconds>",
    "native_peak_mb": "<measured positive integer MiB, encoded as a number>",
    "background_start_reserve_mb": "<measured positive integer MiB, encoded as a number>",
    "evidence_sha256": "<SHA-256 of the private measurement record>"
  }
}
```

Measure the selected model, context, concurrency, command, CPU limit and full
stack on the intended host. Record those identities and conditions alongside
the native peak and startup reserve; account for API/database workload and the
independent voice LLM. The native peak must fit the supplied native memory cap.
The measurement input must not be future-dated or expired, and its validity
window is at most 24 hours. The helper validates the record's supplied digest
and input bounds; it does not certify the measurement methodology or measure
current host headroom. The running idle policy separately requires fresh host
signals and the measured startup reserve before admitting automatic work.

#### Prepare, review and install

```sh
node /srv/lefteria-os-preview/source/ops/zev/run-local-profile.mjs --prepare full-local
```

This checks the supplied files and writes a new private
`config/zev-full-local-candidate` directory containing `api.env`, `workers.env`
and `plan.json`. The environment candidates contain the actual flag changes;
the plan lists the following existing Compose selections. Images must already
be present; the helper never pulls or builds them.

| Project | Directory under `worker_root` | Selection |
| --- | --- | --- |
| `lf-zev-research-local` | `local-agent` | `repair` profile; `zev-reader`, `zev-code`, `zev-inference`, `zev-search` |
| `lf-zev-private` | `private-voice` | `model`, `zev-private` |
| `lf-zev-research` | `pmc` | `zev-pmc` |
| `lf-zev-github` | `github` | `zev-github` |

Review the candidate privately against the current files. Apply it only
through the existing approved configuration/topology deployment procedure:
the API candidate replaces the protected `.env`, the worker candidate replaces
the protected `zev-workers.env`, and the reviewed projects use that worker
environment and the indicated profiles. This is outside the image-only release
controller. Preserve all original volumes, secrets and operational authorities,
stop the old reader before replacing it, and verify the replacement identities
before updating worker pins. Do not leave an old model-manager container
resident beside the native server. Reconcile any existing DB schedule pause
through its separate authorized control; the profile does not unpause it.

The candidate directory is created exclusively and is never overwritten.
`plan.json` is written last. An interrupted or existing directory is not a
successful new preparation: inspect and archive it privately through the
operator procedure before preparing again. Changing only the selector to
`manual` does not undo individual flags or stop a worker; use their existing
disable/pause controls for containment.

#### Explicit installed preflight and model acceptance

After the reviewed configuration is installed, an operator may run:

```sh
node /srv/lefteria-os-preview/source/ops/zev/run-local-profile.mjs --preflight full-local
```

This invocation has a 120-second overall limit, at most ten seconds for each
Docker inspection, and one bounded local probe each for voice residency and
background admission. It validates the existing pinned preview topology and
images, actual selected API/worker settings, native command and CPU/memory
limits, exact checked voice model/module mounts, and stable container/network
identities before and after the probes. The native command comparison includes
context, parallelism and the idle-sleep argument. It does not start, restart,
load, wake or test a model, invoke a provider, change grants, or mutate Docker.
The fixed local probes use only `/health` and authenticated `/eligibility`.

The report's scope is configuration layout and local control-plane observation.
It binds its observations to the source, image/model/configuration digests and
observed deployment identities, with timestamps and a maximum ten-second
observation window. A replaced deployment, expired observation or unavailable
voice controller cannot become ready. A cold speech controller can report
`cold`; active users or resource pressure can report `paused`; missing required
configuration can report `blocked`; timeout, missing or stale evidence stays
`unknown`. A busy serial voice controller may time out without any model fault.
Every report keeps `deployment_ready=false`, model functionality, database
delegation and provider access unverified. It is an operator artifact, not
imported health proof for the ordinary UI self-check; those polls remain
zero-network and cannot wake models.

Real-model acceptance is separate and explicit. On the isolated acceptance
installation, keep the automatic public cycle disabled and DB schedules paused
while running the existing synthetic smokes. With the example `worker_root`
above and the reviewed environment, the commands are:

```sh
docker compose --project-name lf-zev-research-local \
  --project-directory /srv/lefteria-os-preview/workers/zev/local-agent \
  --env-file /srv/lefteria-os-preview/config/zev-workers.env \
  --file /srv/lefteria-os-preview/workers/zev/local-agent/compose.yaml \
  --profile repair exec -T zev-reader python native_smoke.py

docker compose --project-name lf-zev-private \
  --project-directory /srv/lefteria-os-preview/workers/zev/private-voice \
  --env-file /srv/lefteria-os-preview/config/zev-workers.env \
  --file /srv/lefteria-os-preview/workers/zev/private-voice/compose.yaml \
  exec -T zev-private python - --lifecycle \
  < /srv/lefteria-os-preview/workers/zev/private-voice/smoke.py
```

These commands really exercise the provisioned local models and may take the
configured idle interval plus cold-start time. Retain the actual result and
latency/memory evidence for the selected deployment; a failed or inconclusive
smoke blocks that runtime configuration. The speech smoke measures the speech
child's lifecycle, not total-stack memory savings. The separate voice LLM stays
resident under its existing limit. A passed configuration preflight or a
synthetic unit test is not a model-quality or capacity result.

### Disposable OS twin

For affected PRs, **ZEV disposable OS twin** builds base and head API/web
images on a GitHub-hosted runner. It needs no deployment credentials or
private club data. This is an app-only rehearsal. It migrates an empty
database with the previous image. A candidate requiring new migrations or
incompatible grants cannot pass this rehearsal. Use the separate schema
change process for those releases.

The twin runs on an internal Docker bridge with fresh credentials,
PostgreSQL storage, and no host mounts or published ports. It checks API
liveness, readiness, a protected endpoint and web responses. It writes a
random marker, archives the database, switches to the candidate, writes
another marker and stops the candidate API. Separate signed observations
exercise the rollback policy on an accelerated clock with temporary keys.
The prior applications must recover with both writes on the same disk
and an unchanged PostgreSQL schema digest.
The archive must retain its checksum and restore into a different database
with just the first write, matching migrations and a matching digest of
named database definitions. PostgreSQL can rewrite equivalent casts
during restore. An independent schema-only restore provides the reference
definitions before upgrade. The live disk still requires its original
schema dump digest. Both restored databases stay on the disposable volume.
Each write also creates a synthetic poll with two options, first for the
club and then for the academy. The rehearsal compares full row digests
before and after recovery. The backup must contain only the club poll.
At baseline, after upgrade and after rollback the isolated observer checks
the public home, install script, both organizations' public poll feeds and
the signed-out mobile and admin responses. It rejects redirects, oversized
bodies, unexpected authentication or caching behavior and journeys taking
6 seconds per request or 20 seconds overall. These are HTTP checks.
Signed-in workflows still need separate browser and authorization tests.
Cleanup checks ownership and removes only this run's disposable resources.
After interruption or ambiguous cleanup, reconcile exact objects by their
`cy.lefteria.zev.twin` label and IDs before another attempt. Never use a
global cleanup command.

The CI result cannot authorize a release. To rehearse the actual reviewed
preview images on a trusted host before approval, use the following steps.

1. Install the independently reviewed runner under
   `/usr/local/lib/lefteria-zev` with its `ops/zev`, `ops/release` dependencies
   and the matching `ops/postgres` grant SQL. Use Linux amd64, Node 24 and
   the local Docker daemon. Preload the pinned PostgreSQL image in
   `twin-docker.mjs` and both labelled API/web pairs. Check spare disk, RAM
   and CPU. Keep the Docker socket and control directory away from workers.
2. Install the optional `zev-twin.service` and `zev-twin.path` units. In the
   protected release-control directory provision `twin-enabled` containing
   `enabled` plus LF. Start the path watcher, then atomically rename a
   root-owned 0600 file to `twin.request`. Use compact JSON and one LF,
   replacing the placeholders with full Git SHAs and local image IDs.

   ```json
   {"previous":{"source_sha":"<40 hex>","images":{"api":"sha256:<64 hex>","web":"sha256:<64 hex>"}},"candidate":{"source_sha":"<40 hex>","images":{"api":"sha256:<64 hex>","web":"sha256:<64 hex>"}}}
   ```

3. The service runs `node ops/zev/run-twin.mjs --once`. Keep the request
   unchanged. Only a successful run and cleanup can write a protected
   `twin-<digest>.json`. Bind the exact report digest to
   `rollback_rehearsal_sha256` in the signed preview plan. The rehearsal
   must precede approval and be at most 24 hours old at promotion. The
   previous and candidate revisions and all four image IDs must match.
   This exercise does not test real traffic, uploaded files, the live
   backup, external integrations or arbitrary application writes. Keep
   the independent backup and restore checks in force.

### One-shot preview promotion

The optional `zev-preview-promotion.path` and `.service` units automate the
execution step after independent review and a separate, exact operator
authorization. They are disabled by default. Keep the review and execution
roles separate. A model, application process or test runner must never be
able to write to the control directory. Rehearse on disposable data first.

1. Use the existing signed plan, CI and backup/restore checks, schema and
   grant freeze, reviewed deploy request and execution bridge. Verify the
   operator's `--inspect` output. The signed plan must allow automatic
   rollback. Require a fresh healthy observation of the exact prior images,
   at least ten minutes left in the rollback window, and active monitor and
   release-tick timers. A running timer alone cannot prove recovery.
2. Verify the [worker networks](#zev-private-worker-networks) and
   [matching twin report](#disposable-os-twin) before issuing the ticket.
   Never detach workers or change pins to force a rollout.
3. After independent acceptance, the operator can opt into the path unit
   on the reviewed host by installing the units alongside the monitor,
   provisioning root-only `release-promotion-enabled` containing `enabled`
   and LF, and starting the path watcher before issuing a ticket.
   In the protected control directory atomically rename a root-owned 0600
   file to `promotion.ticket`. Its complete contents must be
   `deploy REQUEST_UUID PLAN_SHA256` followed by one LF, with the exact
   lowercase UUID and digest from inspection. Keep it unchanged until
   completion. No deployment polling timer or wildcard approval exists.
4. The service runs `--promote` once. It reserves
   `promotion-REQUEST_UUID.consumed` before remote reads, rechecks all
   execution gates and can replace only the API and web images. Never
   remove the reservation to retry. Reconcile any ambiguous outcome
   against the durable claim, journal, image identities and signed health.
   A dispatch receipt alone does not establish a healthy release.

The existing monitor can revert the app images after three confirmed
failures spanning at least a minute and a fresh outbound-pause confirmation.
Unknown health, expired authority or a mismatched runtime blocks automation.
No database, uploads, journal or volume is restored or replaced. Image
rollback cannot undo incorrect writes made by an application. Verify
separate recoverable backups and application compatibility before approval.

### Read-only end-to-end cycle lineage inspection (default off)

After independent review and migrations, provision the dedicated NOINHERIT
login `lefteria_os_preview_zev_cycle_lineage` with no ownership, direct data
access, other privileged functions, or CREATE/TEMP rights. Apply
`ops/postgres/zev-cycle-lineage-grants.sql` as owner with
`zev_cycle_lineage_role=lefteria_os_preview_zev_cycle_lineage`. Keep its
distinct password in root-only `cycle-lineage-db-password`. The control
directory also contains `cycle-runner.der` (the independently trusted
ordinary runner public key), `cycle-lineage-host.json` with schema_version 1,
runner_sha256 (the exact DER digest) and reviewer_id (the independently
selected GitHub human reviewer numeric account ID), and the root-only
`cycle-lineage-enabled` file containing enabled plus newline. Use the existing
read-only repository token, signed preview plan, candidate manifest and
independent monitor. Never share private host or repository credentials.

From independently reviewed installed tooling, run
`node ops/zev/run-cycle-lineage.mjs --inspect CYCLE_UUID REVISION` (revision
2 or 5). It only reads the exact scoped ordinary repair dossier, GitHub
evidence, host journal and verified monitor; it performs no host mutations.
It emits bounded stage/reason metadata. verified_preview requires current
main CI, exact independently reviewed merges, unchanged tested file, exact
image bundle and independently confirmed current healthy runtime.
recovered_previous is not candidate certification. Non-preserved merge
ancestry, missing reviewer/CI evidence, expired plans or stale health fail
closed. No automated merge or approval, production authorization or
deployment is created. This first profile does not certify stacked follow-up
repair publications or squash/rebase merges; those need separate evidence
handling. Run only on a provisioned isolated preview host with synthetic
acceptance first.

### Signed cycle history (optional, default off)

After independent review, apply migrations and reviewed WebAdmin grants.
Provision a separate NOINHERIT login `lefteria_os_preview_zev_cycle_history`
with no ownership, direct data access, CREATE/TEMP or other privileged
functions. Use `ops/postgres/zev-cycle-history-grants.sql` as owner with
`zev_cycle_history_role=lefteria_os_preview_zev_cycle_history`. Keep its
password in root-only `cycle-history-db-password`. Generate a distinct
P-256 history signing key, separate from runner, release operator, monitor
and release status keys. Its private PEM is `cycle-history-key.pem` in the
protected control directory. `cycle-history-host.json` contains
schema_version 1 and history_sha256, the public SPKI DER SHA-256 digest.
Configure the API with `PREVIEW_ZEV_CYCLE_HISTORY_ENABLED=true`,
`PREVIEW_ZEV_CYCLE_HISTORY_PUBLIC_KEY` (base64 SPKI DER) and
`PREVIEW_ZEV_CYCLE_HISTORY_SIGNER_SHA256` after isolated acceptance.
Never put the private key in API or browser configuration.

With the existing lineage inspector configured, a root-only
`cycle-history-enabled` file containing enabled plus newline permits
`node ops/zev/run-cycle-lineage.mjs --publish CYCLE_UUID REVISION` using
trusted installed tooling. This performs an actual inspection and signs
only its result; it cannot sign an arbitrary imported report. No timer
is provided. A blocked or waiting inspection may be stored even when the
command exits nonzero; reconcile the durable report before another attempt.
History is append-only, limited to 10,000 reports and 12 per cycle per hour.
The dashboard independently verifies the latest 50 reports for the
authenticated actor. It never asserts present availability or grants
deployment/production authority. Keep all existing approvals and isolated
host gates unchanged.

### Signed native source/archive observations (optional, default off)

The owner panel can display a separately signed host observation of an approved
source-contract packet, the actual retained Go package archive and the current
ordinary-repair dossier. This adds an authenticated read and append-only
evidence ledger, with no release request, browser publication or candidate
execution. See the complete
[native observation operator guide](../../ops/zev/native-engine/NATIVE_OBSERVATION.md)
for the exact file inventory, trust assumptions, status meanings and acceptance
record.

After independent review, apply migration
`20270101140000_ZevNativeEvidenceObservations`, reapply reviewed admin-auth
grants and run the restricted-role permission checker. Reuse the separately
provisioned `lefteria_os_preview_zev_cycle_lineage` reader. Provision a distinct
`NOINHERIT LOGIN` publisher, `lefteria_os_preview_zev_native_evidence`, without
ownership, membership, direct data, CREATE/TEMP or other privileged functions;
apply `ops/postgres/zev-native-evidence-grants.sql` as the authorized owner with
`zev_native_evidence_role=lefteria_os_preview_zev_native_evidence`.

In root-only `/srv/lefteria-os-preview/release-control`, keep the publisher
password in `native-evidence-db-password`, a distinct P-256 private key in
`native-evidence-key.pem`, and canonical `native-evidence-host.json` containing
exactly `schema_version: 1` and `observation_sha256` (the approved public SPKI
DER digest). Keep the existing reader password in `cycle-lineage-db-password`.
Place the approved input files in
`native-evidence/CYCLE_UUID/rREVISION/` beneath that control directory and the
immutable candidate clone at `/srv/lefteria-os-preview/native-evidence/source`.
Do not substitute candidate-supplied contexts or pins. Use protected root-owned
directories/files as specified in the guide.

Only after isolated acceptance, the control file `native-evidence-enabled`
containing `enabled` plus newline permits both
`node ops/zev/run-native-evidence-observation.mjs --inspect CYCLE_UUID REVISION`
and `--publish CYCLE_UUID REVISION` from reviewed installed tooling; revision
is `2` or `5`. Inspect signs only its in-process result without an append.
Publish repeats the inspection and rechecks the current dossier, authority and
deadline before inserting. No timer is provided. Reconcile an uncertain append
before retrying.

Configure the API through `PREVIEW_ZEV_NATIVE_EVIDENCE_ENABLED=true`,
`PREVIEW_ZEV_NATIVE_EVIDENCE_PUBLIC_KEY` (base64 public SPKI DER) and
`PREVIEW_ZEV_NATIVE_EVIDENCE_SIGNER_SHA256`. Never install the private key in the
API or browser. Refreshing the panel only rereads owner-scoped history. Its
fresh status means a current database binding within the signed evidence
window, capped by the original build's 24 hours and the observation's two
minutes; it does not establish current GitHub, CI, runtime or release status.

To contain an issue, remove the host opt-in and disable the API verifier as
needed while preserving records. History is capped at 10,000 reports and
12 per cycle per hour, with 50 rows per owner read. There is no delete/reset
operation. Migration `Down` succeeds only for an empty ledger; any populated
ledger requires reviewed forward recovery. These settings do not grant
production authority or replace installed-host acceptance.

## Training Hub acceptance (isolated preview only)

The `PREVIEW_TRAINING_HUB_*` environment entries are individually false by
default. They pass exact lower-case boolean values to API configuration.
They do not seed or approve database release rows. Never enable them in a
live environment as part of this procedure.

Before acceptance, verify the exact merged commit and image bundle, take and
restore-test the preview backup, run migrations, both runtime grant probes,
and regenerate and reload the preview edge from the same commit. Preserve all
existing secrets, role bindings and provider restrictions. Do not rerun
fresh-install configuration against the existing volume.

Use explicitly approved synthetic Academy fixtures in a disposable isolated
database (not imported child accounts). For a controlled preview acceptance,
require an authorized operator to review the database delivery and safeguarding
gates first, then opt in only to the API capabilities under test. For the
Academy learning/celebration journey the required flags are ENROLLMENT_ENABLED,
DELIVERY_ENABLED, EDUCATIONAL_ACHIEVEMENTS_ENABLED and
EDUCATIONAL_CELEBRATIONS_ENABLED (all prefixed PREVIEW_TRAINING_HUB_).
Football IQ requires the corresponding passing flags. Fan enrollment requires
a verified eligible subscription and age review; do not bypass either or
call a real payment provider. Guardian and adult export flags stay off until
the corresponding reviewed policy and individual authorization are in place.
The release admin writer is a separate optional flag.

After the preview edge is reloaded, run `python3 deploy/preview/check-training-hub-ingress.py` from the exact deployed source. It checks all eight educational Mobile/admin routes without credentials and rejects unexpected success, redirects, Basic challenges or missing private headers. This is a negative ingress smoke only, not authenticated acceptance or release approval.

Acceptance evidence:
- Confirm anonymous and wrong-role requests fail; check exact private routes
  through the preview edge, not just directly against the API.
- Verify earned educational badges, personalized celebration and durable
  acknowledgment after reloading and switching authorized devices.
- Verify the original guardian's opt-in and withdrawal, cross-child denial,
  locked badge denial, and emergency release stop. Verify adult sharing
  requires current adult review. No child's account self-shares.
- Verify local 1080 x 1920 and 1080 x 1080 exports, no private data in
  the artwork or caption, and explicit download/copy fallback. Exercise
  the native share sheet on supported Android and iOS devices without
  publishing to an external account. Record actual browser/device versions.
- Turn feature flags back off when acceptance is complete; preserve
  consent and audit evidence. Never claim real-device or staging success
  from synthetic browser CI alone.

## Backup and derived import

Back up the original database through read-only operations. Record the exact
source container/image, database, collection counts and archive checksum. Restore
the archive into a capped temporary Mongo container with its own internal
network/volumes and no published ports or production mounts. Validate every
collection and reconcile counts and logical BSON sizes. Disable TTL only in the
temporary clone while verifying/exporting so backed-up expired records remain
available. Preserve the original archive and all restore evidence.

A standalone source has no oplog. A live logical dump on that topology does not
provide a single global point-in-time snapshot, even when before/after counts
match. Do not lock or pause the live application to hide this limitation. Keep
this explicit in backup metadata and later reconciliation.

`export-source-manifests.js` runs only inside the verified isolated clone. Its
environment assertions supplement the operator's actual Docker isolation/hash
checks. Redirect its sole JSON bundle directly into a protected host file; never
display it in a terminal or download production data into the repository. It
retains whole objects in four bounded manifests with chained hashes. Original
BSON types remain recoverable from the retained archive; JSON exports preserve
canonical EJSON wrappers except safely represented numeric values.

The export covers roster, staff, accounts and the six calendar collections.
The full archive retains every other collection. This is not a claim that the
remaining business modules or all legacy APIs have been ported.

## Start and verify

Use this file explicitly with its own protected environment; never execute a
global Docker prune, `down --volumes`, or commands against the legacy project.
Record the three production container IDs, image IDs and start times before
and after staging work. Stop the temporary source clone after verified export
to release memory before starting the preview application.

1. Validate the generated edge, certificate pair and Compose configuration.
2. Start only the new PostgreSQL service and apply migrations through `migrate`.
3. Provision the restricted application role using the mounted PostgreSQL
   scripts, then run its permission probes.
4. Run each import tool dry-run, exact-digest owner apply and replay against
   `lefteria_os_preview`, in roster/staff/accounts/calendar order. Retain safe
   count/issue summaries; source objects and credentials stay private.
5. Investigate refusals/quarantine while preserving the original manifests.
   Never remove source rows, grant extra access, or force readiness to obtain an
   apparently successful preview.
6. Start API/web/edge on loopback, verify health and the Basic/Bearer route
   matrix, then publish only the separate HTTPS edge port. Verify from outside
   the VPS with normal certificate validation.

Public publication is an explicit operator change for each address family:
`PREVIEW_BIND=0.0.0.0` enables IPv4 and `PREVIEW_BIND_IPV6=::` enables IPv6
(specific approved addresses may also be used). Keep both generated defaults
on loopback during preparation. If the preview hostname advertises both A and
AAAA records, verify HTTPS on both families before handing over the URL; an
IPv4-only listener can cause slow IPv6 connection fallback. These bindings do
not change the production project's ports, DNS or domain configuration.

Inspect the host/cloud firewall too. An IPv6 Docker publication may use a host
proxy and require an INPUT allow rule even when the IPv4 Docker mapping works.
On the verified UFW host, the narrowly scoped rule was
`ufw allow proto tcp from ::/0 to any port 8443 comment lefteria-os-preview-https`.
Review the rule with `--dry-run` before applying it, preserve existing rules,
and verify external trusted TLS afterward. Do not disable the firewall or open
database/upstream ports to solve preview reachability.

The [edge and certificate guide](EDGE-AND-TLS.md) describes the authorization
boundary and guarded renewal. Basic credentials must never reach either
upstream. Application Bearer tokens bypass the edge gate only for exact protected
method/path contracts; ASP.NET still enforces signature, expiry and current
record/organization ownership.

Real OTP delivery needs a separately prepared staging provider configuration
and a verified allowed test destination. There is no fixed-code product mode.
No payments, publishing, background notifications or other live providers run
merely because their source data was copied. Backups, provider checks, remaining
module/API/PWA compatibility and a reviewed recovery procedure remain production
cutover gates. A preview deployment does not authorize production cutover.


### Preview SMS configuration

The preview API accepts only the distinct `PREVIEW_TWILIO_ACCOUNT_SID`, `PREVIEW_TWILIO_AUTH_TOKEN` and `PREVIEW_TWILIO_FROM_NUMBER` variables. They default to empty and must not be copied from production. Configure a separate approved preview account and verified test recipients before any external test; keep values in the protected server configuration, never Git. The Super Admin diagnostics now apply the actual adapter's credential and sender checks, including invalid nonblank role overrides. A configured status is not a delivery receipt. OTP transport disallows redirects and cookies and suppresses request logging. No SMS is sent by configuration alone. Existing OTP request throttles and authorization remain authoritative. Admin-side credential editing remains a separate secure storage implementation.


### Optional Training Hub cohort scheduler (default off)

The scheduler is an isolated preview-only draft-queue evaluator, not a publisher.
Leave `PREVIEW_TRAINING_HUB_COHORT_SCHEDULER_ENABLED=false` and
leave `PREVIEW_COHORT_SCHEDULER_CONNECTION` unset during normal preview upgrades.
Only after migrations and a reviewed safeguarding/delivery/cohort release:
provision a fresh non-inheriting login named `lefteria_os_preview_cohort_scheduler`
in `lefteria_os_preview`, with no memberships, ownership, direct data grants
or schema creation rights. Apply `ops/postgres/hub-cohort-scheduler-grants.sql`
as the database owner with `cohort_scheduler_role` set to that login.
Store the dedicated connection securely in the preview environment, using
host `postgres`, database `lefteria_os_preview`, and the dedicated login;
never substitute a database owner, API or AI provider worker account.
An independent scheduling approval for the current cohort release revision
is required before the worker can enqueue anything. A 15-minute polling
interval retries failures; PostgreSQL permits one successful evaluation
per Cyprus-local day and deduplicates drafts within each week.
Before each evaluation attempt, the same isolated runtime attempts to expire up to 1,000 signals from previous Cyprus-local weeks in a separate transaction, even if scheduling approval has been withdrawn. Concurrently locked rows and remaining batches are retried on subsequent polls; acknowledgement is not proof that every expired row was removed. Current-week signals and immutable approval, brief and run history are preserved. Reapply the scheduler grants after this migration before enabling the runtime. If the runtime is switched off, periodic expiration also stops; keep it enabled in an approved preview to enforce periodic retention, with generation approval revoked if evaluation must stop.
The AI provider worker remains independently disabled. No automatic publication.
For rollback or investigation, switch the scheduler flag off and remove its
dedicated connection from the preview configuration; preserve the immutable
approval/run ledger. Do not copy these settings into production.
