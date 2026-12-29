# Private reconstruction worker

The pilot is off by default. Apply the anchor migration before updating the worker. Follow the [location gates and downgrade sequence](../../native/footvers/world/README.md#isolated-validation-and-recovery) for live captures. Each job needs a new, explicit `reconstruct: true` submission from an eligible, reviewed adult. Storage consent alone leaves the scan outside the queue. A retry must retain its original decision. A separate consent on live scans permits a private map fit inside PostgreSQL. The worker never receives GPS measurements. No map publication, cross-member access or billing occurs.

## Database setup

Apply the normal schema migrations through `20261228213000_FootVersScanAnchors` as the migration owner. Apply the existing FootVers grants before the new worker grants. The worker needs its own login, separate from the application, staff, migration and payment accounts. For example, the database administrator can provision the following login on the private database and set its credential through the approved secret store.

```sql
CREATE ROLE footvers_reconstruction_worker LOGIN NOINHERIT NOSUPERUSER
  NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS CONNECTION LIMIT 1;
```

Allow only the private database connection. The role must have no memberships, object ownership, application schema access, table privileges, or database CREATE or TEMP privileges, including inherited PUBLIC privileges. The grant check accepts a connection limit of one or two. Use the existing restricted database baseline. Do not expand existing access to make this check pass.

From the repository root, use an owner connection selected through the PostgreSQL client environment. Supply the actual application and staff login names in `APP_ROLE` and `ADMIN_AUTH_ROLE`. These commands contain no passwords.

```sh
psql -X -v ON_ERROR_STOP=1 -v app_role="$APP_ROLE" -v admin_auth_role="$ADMIN_AUTH_ROLE" \
  -f ops/postgres/footvers-profile-grants.sql
psql -X -v ON_ERROR_STOP=1 -v app_role="$APP_ROLE" -v admin_auth_role="$ADMIN_AUTH_ROLE" \
  -v worker_role=footvers_reconstruction_worker -f ops/postgres/footvers-reconstruction-grants.sql
```

The second script grants only schema usage and execution of `footvers_worker.claim(text)` and `footvers_worker.finish(text,uuid,text,jsonb)`. It rejects overlapping login grants. Keep the database and service private. Disable SQL bind-value logging including error parameters, HTTP body logging, packet tracing, and crash dumps for this path.

## Explicit activation

1. Keep the existing approved site setting `FootVers__WorldScans__Site=limassol-tsirion` and set `FootVers__WorldScans__Reconstruction=true` on the API. Restart the API to pick up configuration changes.
2. Provide the separate worker with `FOOTVERS_RECONSTRUCTION_ENABLED=true`, `FOOTVERS_RECONSTRUCTION_SITE=limassol-tsirion`, and `FOOTVERS_RECONSTRUCTION_DSN` from the worker credential store. Use a private, authenticated PostgreSQL endpoint. Neither the application nor the geometry subprocess needs this credential.
3. After the site and processing pilot are approved, the database owner can enable both gates in one statement.

```sql
UPDATE footvers.world_scan_pilot
SET enabled=true, reconstruction_enabled=true
WHERE site='limassol-tsirion';
```

Run the separately built worker as a non-root process with a read-only filesystem, no published ports, and network access restricted to its private database. Set container CPU, process and memory limits. The worker starts no listener. Its default image command processes at most one lease and exits. A scheduler may invoke it repeatedly. Running `python -I -B worker.py` without `--once` polls every five seconds when idle and backs off after database errors.

The geometry child receives only three length-prefixed JPEGs on stdin. The worker strips the environment down to single-thread settings and closes database connections before spawning the child. It enforces 90 CPU seconds, 120 wall seconds, a 2 GiB virtual address limit, a 1 MiB output limit and no regular file writes. Its one-time lease expires after three minutes or at scan expiry, whichever comes first. Interrupted jobs can be claimed once more. A decoder error is terminal. Valid geometry contains 32–4096 relative XYZ and RGB samples. The worker discards the result after attempting the one-use completion call. No image, owner, lease, credential or point data belongs in logs.

## Revocation, expiry and recovery

To halt processing immediately, use the database gate first. This invalidates active leases and marks waiting and processing jobs failed. Stopping the worker also ends any local computation. Changing the API flag alone stops new opt-ins and does not invalidate existing jobs.

```sql
UPDATE footvers.world_scan_pilot
SET reconstruction_enabled=false
WHERE site='limassol-tsirion';
```

The owner may withdraw even after the gate closes. Withdrawal removes the frames, lease and private output immediately. The original quota record expires on the existing schedule. The owner can see processing status, point count and, for located scans, capture cell and placement status. Scan visibility ends at 24 hours and the existing hourly purge deletes expired rows, including derived outputs. During API downtime the maintenance owner can invoke `SELECT club.footvers_purge_scans();` without opening the site. Include physical replicas, database logs and backups in the approved retention policy.

For rollback, disable reconstruction, stop the worker and confirm `SELECT count(*) FROM footvers.world_reconstructions;` returns zero after withdrawals or normal expiry and purge. Stop the new worker before reversing the migration. Restore the previous worker and API with the matching grants. Only start a worker once its expected database schema is available. Rollback refuses to remove pending or completed processing records. Reapply the matching version's grants. A fresh upgrade leaves processing disabled and never queues legacy images.

## Local checks

Use the isolated Python environment containing the pinned dependencies. From this directory run `python -B -m unittest test_worker test_geometry`. Run the .NET integration test executable with `--footvers-scan-policy` and then `--footvers-scan-fixture <disposable-fixture.json>` on a freshly migrated private test database. Use synthetic fixtures only.
