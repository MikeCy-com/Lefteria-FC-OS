#!/bin/sh
# CI ONLY. Exercises a fresh PostgreSQL custom-format backup and independent
# restore of an ephemeral test database. Not an operator backup command.
# Never point this script at a real user database or production host.
set -eu
umask 077

source_db='lefteria_rewrite_identity_tests'
restore_db='lefteria_ci_restore_only'
owner='lefteria_tests'
port='54329'

die() { printf '%s\n' "Refusing disposable restore drill: $*" >&2; exit 1; }

# Explicit double opt-in: a GitHub Actions-only environment flag and exact
# non-production cluster settings provisioned by the identity CI job.
[ "${LEFTERIA_DISPOSABLE_RESTORE_ACK:-}" = 'ci-only' ] ||
  die 'missing CI-only opt-in'
[ "${POSTGRES_DB:-}" = "$source_db" ] ||
  die 'unexpected source database'
[ "${POSTGRES_USER:-}" = "$owner" ] ||
  die 'unexpected test database owner'
[ "${POSTGRES_PASSWORD:-}" != '' ] ||
  die 'missing dedicated test database credentials'
[ "${DATABASE_APP_USER:-}" = 'lefteria_identity_tests_app' ] ||
  die 'unexpected mobile runtime role'
[ "${DATABASE_ADMIN_AUTH_USER:-}" = 'lefteria_admin_auth_tests' ] ||
  die 'unexpected admin-auth role'
[ "${DATABASE_APP_PASSWORD:-}" != '' ] ||
  die 'missing mobile runtime role credential'
[ "${DATABASE_ADMIN_AUTH_PASSWORD:-}" != '' ] ||
  die 'missing admin-auth role credential'
[ "${PGHOST:-127.0.0.1}" = '127.0.0.1' ] ||
  die 'only local loopback PostgreSQL is allowed'
[ "${PGPORT:-54329}" = "$port" ] ||
  die 'only the fixed CI PostgreSQL port is allowed'

psql_source() {
  PGPASSWORD="$POSTGRES_PASSWORD" psql -X -A -t -q -v ON_ERROR_STOP=1 -h 127.0.0.1 -p "$port" -U "$owner" -d "$source_db" "$@"
}
psql_restore() {
  PGPASSWORD="$POSTGRES_PASSWORD" psql -X -A -t -q -v ON_ERROR_STOP=1 -h 127.0.0.1 -p "$port" -U "$owner" -d "$restore_db" "$@"
}
psql_restore_as() {
  role="$1"
  password="$2"
  shift 2
  PGPASSWORD="$password" psql -X -A -t -q -v ON_ERROR_STOP=1 \
    -h 127.0.0.1 -p "$port" -U "$role" -d "$restore_db" "$@"
}
[ "$(psql_source -c 'SHOW listen_addresses')" = '127.0.0.1' ] ||
  die 'database is not explicitly loopback-bound'
[ "$(psql_source -c 'SHOW port')" = "$port" ] ||
  die 'database is not the dedicated CI instance'
[ "$(psql_source -c 'SELECT current_database()')" = "$source_db" ] ||
  die 'database identity mismatch'

# Do not overwrite or drop an unexpected existing database, even in CI.
[ "$(psql_source -c "SELECT count(*) FROM pg_database WHERE datname='$restore_db'")" = '0' ] ||
  die 'disposable restore database already exists'
[ "$(psql_source -c "SELECT count(*) FROM pg_class WHERE oid=to_regclass('public.lefteria_ci_restore_canary')")" = '0' ] ||
  die 'source contains a previous canary'

work_dir=$(mktemp -d /tmp/lefteria-disposable-restore.XXXXXX)
archive="$work_dir/isolated-ci.backup"
marker_created=0
restore_created=0

cleanup_source_marker() {
  # Only the synthetic actor, request and asset recorded in the source
  # marker may be removed. This runs inside the prevalidated CI database.
  psql_source <<'SQL' >/dev/null
BEGIN;
DO $cleanup$
DECLARE m public.lefteria_ci_restore_canary%ROWTYPE;
BEGIN
  SELECT * INTO STRICT m FROM public.lefteria_ci_restore_canary WHERE id=1;
  IF m.value<>'synthetic-ci-only' OR NOT EXISTS(
    SELECT 1 FROM media.assets a WHERE a.id=m.asset_id AND a.created_by_admin_id=m.actor_id
      AND a.organization_id='lefteria_fc' AND a.owner_kind='club' AND a.owner_id='ci-restore-media'
      AND a.idempotency_key=m.request_id AND a.lifecycle='ready' AND a.visibility='draft')
  THEN RAISE EXCEPTION 'Unexpected restore fixture identity'; END IF;
  IF media.tombstone_asset('lefteria_fc','club','ci-restore-media',m.actor_id,m.asset_id,1)
      IS DISTINCT FROM true THEN RAISE EXCEPTION 'Restore fixture tombstone failed'; END IF;
  IF (SELECT stored_bytes FROM media.organization_usage WHERE organization_id='lefteria_fc')
      IS DISTINCT FROM m.prior_usage THEN RAISE EXCEPTION 'Restore fixture quota cleanup mismatch'; END IF;
  DELETE FROM media.assets WHERE id=m.asset_id AND created_by_admin_id=m.actor_id
    AND lifecycle='tombstoned' AND owner_id='ci-restore-media';
  IF NOT FOUND THEN RAISE EXCEPTION 'Restore fixture tombstone missing'; END IF;
  IF NOT m.had_usage THEN
    DELETE FROM media.organization_usage WHERE organization_id='lefteria_fc' AND stored_bytes=0;
  END IF;
  DELETE FROM identity.admin_organization_grants WHERE admin_account_id=m.actor_id
    AND organization_id='lefteria_fc';
  DELETE FROM identity.admin_accounts WHERE id=m.actor_id
    AND username='ci_restore_'||left(replace(m.actor_id::text,'-',''),12);
  IF NOT FOUND THEN RAISE EXCEPTION 'Restore fixture actor mismatch'; END IF;
END $cleanup$;
DROP TABLE public.lefteria_ci_restore_canary;
COMMIT;
SQL
}

cleanup() {
  # Cleanup is scoped to the two exact, prevalidated disposable databases.
  # Never use a guessed, user-supplied or production database identifier.
  if [ "$marker_created" = 1 ]; then
    cleanup_source_marker || :
  fi
  if [ "$restore_created" = 1 ]; then
    dropdb --if-exists -h 127.0.0.1 -p "$port" -U "$owner" "$restore_db" >/dev/null || :
  fi
  rm -rf "$work_dir"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

# Synthetic raster bytes only: locally generated 2x1 JPEG and transparent
# PNG, independently decoded and hashed. The test actor is fictional.
psql_source <<'SQL' >/dev/null
BEGIN;
CREATE TABLE public.lefteria_ci_restore_canary (
  id integer PRIMARY KEY,
  value text NOT NULL CHECK (value='synthetic-ci-only'),
  asset_id uuid NOT NULL,
  actor_id uuid NOT NULL,
  request_id uuid NOT NULL,
  prior_usage bigint NOT NULL CHECK (prior_usage>=0),
  had_usage boolean NOT NULL
);
DO $fixture$
DECLARE
  v_actor uuid:=gen_random_uuid();
  v_request uuid:=gen_random_uuid();
  v_asset uuid;
  v_prior bigint;
  v_had_usage boolean;
  v_jpeg bytea:=decode('/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAUDBAQEAwUEBAQFBQUGBwwIBwcHBw8LCwkMEQ8SEhEPERETFhwXExQaFRERGCEYGh0dHx8fExciJCIeJBweHx7/2wBDAQUFBQcGBw4ICA4eFBEUHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh4eHh7/wAARCAABAAIDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAj/xAAbEAEAAAcAAAAAAAAAAAAAAAAAAgQGBzd1s//EABUBAQEAAAAAAAAAAAAAAAAAAAME/8QAGxEAAQQDAAAAAAAAAAAAAAAAAAECM3EDBLH/2gAMAwEAAhEDEQA/AJjupk+q91Od4wE+pAyk4Jmkdan/2Q==','base64');
  v_png bytea:=decode('iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAAEUlEQVR4nGP4ttviPwMDAwMAEyEC6bsqyK4AAAAASUVORK5CYII=','base64');
BEGIN
  SELECT stored_bytes INTO v_prior FROM media.organization_usage WHERE organization_id='lefteria_fc';
  v_had_usage:=FOUND;
  v_prior:=coalesce(v_prior,0);
  INSERT INTO identity.admin_accounts(id,username,display_name,role,is_active,invite_pending,otp2fa_enabled)
    VALUES(v_actor,'ci_restore_'||left(replace(v_actor::text,'-',''),12),'CI synthetic media restore actor',
      'manager',true,false,false);
  INSERT INTO identity.admin_organization_grants(admin_account_id,organization_id)
    VALUES(v_actor,'lefteria_fc');
  v_asset:=media.stage_asset('lefteria_fc','club','ci-restore-media',v_actor,v_request,'draft',
    'Synthetic restore fixture',NULL,ARRAY['original','small'],ARRAY['image/jpeg','image/png'],
    ARRAY[2,2],ARRAY[1,1],ARRAY[v_jpeg,v_png]);
  INSERT INTO public.lefteria_ci_restore_canary VALUES(1,'synthetic-ci-only',v_asset,v_actor,v_request,v_prior,v_had_usage);
END $fixture$;
COMMIT;
SQL
marker_created=1

# Schema+data manifest is only small aggregate counts; never emit rows,
# passwords or actual private table contents into GitHub Actions logs.
manifest_sql="
SELECT concat_ws(':',
  (SELECT count(*) FROM public.\"__EFMigrationsHistory\"),
  (SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
    WHERE n.nspname NOT LIKE 'pg_%' AND n.nspname NOT IN
      ('information_schema') AND c.relkind IN ('r','p','v','m','S','f')),
  (SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
    WHERE n.nspname NOT LIKE 'pg_%' AND n.nspname<>'information_schema'),
  (SELECT count(*) FROM pg_policy),
  (SELECT count(*) FROM pg_constraint c JOIN pg_namespace n
    ON n.oid=c.connamespace WHERE n.nspname NOT LIKE 'pg_%'
      AND n.nspname<>'information_schema'),
  (SELECT count(*) FROM club.staff),
  (SELECT count(*) FROM public.lefteria_ci_restore_canary)
)"
source_manifest=$(psql_source -c "$manifest_sql")
[ "$(printf '%s' "$source_manifest" | cut -d: -f1)" -gt 0 ] ||
  die 'migration history missing'
[ "$(printf '%s' "$source_manifest" | cut -d: -f4)" -gt 0 ] ||
  die 'security policies missing'

# Archive never leaves the container. Not a real backup: production needs
# independently encrypted off-host copies, retention and an operator restore.
pg_dump -h 127.0.0.1 -p "$port" -U "$owner" --format=custom   --compress=5 --no-owner --file="$archive" "$source_db"
[ -s "$archive" ] || die 'backup archive is empty'
pg_restore --list "$archive" >/dev/null || die 'backup format is invalid'

# Drop the source-only synthetic row after the dump so success must come
# from an actual restore, not from accidentally querying the source.
cleanup_source_marker
marker_created=0

createdb -h 127.0.0.1 -p "$port" -U "$owner"   --template=template0 --encoding=UTF8 "$restore_db"
restore_created=1
pg_restore --exit-on-error --no-owner -h 127.0.0.1   -p "$port" -U "$owner" -d "$restore_db" "$archive"
# Database-level ACLs are not part of pg_dump. Rebuild the same restricted
# connection-only grants used by the source database; schema/object ACLs and
# default privileges are preserved in the archive above.
psql_restore -c "REVOKE CREATE, TEMPORARY ON DATABASE \"$restore_db\" FROM PUBLIC;" >/dev/null
psql_restore -c "REVOKE ALL PRIVILEGES ON DATABASE \"$restore_db\" FROM \"$DATABASE_APP_USER\", \"$DATABASE_ADMIN_AUTH_USER\";" >/dev/null
psql_restore -c "GRANT CONNECT ON DATABASE \"$restore_db\" TO \"$DATABASE_APP_USER\", \"$DATABASE_ADMIN_AUTH_USER\";" >/dev/null

restored_manifest=$(psql_restore -c "$manifest_sql")
[ "$restored_manifest" = "$source_manifest" ] ||
  die 'restored schema, migrations, constraints, policies or row counts diverged'
[ "$(psql_restore -c "SELECT value FROM public.lefteria_ci_restore_canary WHERE id=1")" = 'synthetic-ci-only' ] ||
  die 'synthetic data did not survive independent restore'
[ "$(psql_restore -c "SELECT count(*) FROM pg_constraint WHERE conrelid='public.lefteria_ci_restore_canary'::regclass")" -ge 2 ] ||
  die 'synthetic row constraints were not restored'


# The restore must reconstruct both original binary payloads, ownership,
# generated integrity values, and the exact quota reservation, not merely
# the media table definitions. Return only a boolean; never print media bytes.
verify_media_sql="
SELECT (
  (SELECT count(*) FROM media.asset_objects o WHERE o.asset_id=m.asset_id)=2
  AND a.organization_id='lefteria_fc' AND a.owner_kind='club'
  AND a.owner_id='ci-restore-media' AND a.created_by_admin_id=m.actor_id
  AND a.idempotency_key=m.request_id AND a.lifecycle='ready' AND a.visibility='draft'
  AND a.version=1 AND a.deleted_at IS NULL
  AND u.stored_bytes=m.prior_usage+390
  AND EXISTS(SELECT 1 FROM media.asset_objects o WHERE o.asset_id=m.asset_id
    AND o.variant='original' AND o.content_type='image/jpeg' AND o.width=2 AND o.height=1
    AND o.byte_count=316 AND o.sha256='fce034d84ddfcd6287b1d56e2b6d4cf1cf72eb819baa3fdb198089ac0f300ef8'
    AND encode(pg_catalog.sha256(o.payload),'hex')=o.sha256)
  AND EXISTS(SELECT 1 FROM media.asset_objects o WHERE o.asset_id=m.asset_id
    AND o.variant='small' AND o.content_type='image/png' AND o.width=2 AND o.height=1
    AND o.byte_count=74 AND o.sha256='42d0b260bfe65e39c5d324b947248c2fcaafc26193f0df6e841ca19953461c8b'
    AND encode(pg_catalog.sha256(o.payload),'hex')=o.sha256)
)::text FROM public.lefteria_ci_restore_canary m
JOIN media.assets a ON a.id=m.asset_id
JOIN media.organization_usage u ON u.organization_id=a.organization_id WHERE m.id=1"
[ "$(psql_restore -c "$verify_media_sql")" = 'true' ] || die 'restored media bytes, ownership or quota mismatch'
printf '%s\n' 'PASS: PostgreSQL-native JPEG and transparent PNG payloads, hashes, metadata and usage survived independent restore.'

# The custom archive preserves ACLs and default privileges while omitting
# object ownership. PostgreSQL roles are cluster-wide and already exist in
# this disposable CI cluster. Verify effective permissions as each actual
# restricted runtime role after restoring the archived grants.
psql_restore_as "$DATABASE_APP_USER" "$DATABASE_APP_PASSWORD" \
  -f /opt/lefteria-postgres/identity-app-permissions-check.sql >/dev/null
psql_restore_as "$DATABASE_ADMIN_AUTH_USER" "$DATABASE_ADMIN_AUTH_PASSWORD" \
  -v app_role="$DATABASE_APP_USER" -v admin_auth_role="$DATABASE_ADMIN_AUTH_USER" \
  -f /opt/lefteria-postgres/web-admin-auth-permissions-check.sql >/dev/null
printf '%s\n' 'PASS: restored mobile and admin-auth roles retain the archived least-privilege ACLs and media registry denials.'
printf '%s\n' 'PASS: isolated PostgreSQL custom backup, separate database restore, schema, migration, RLS/policy counts and synthetic data checks.'
printf '%s\n' 'No production access, no off-host archive, no go-live approval.'
