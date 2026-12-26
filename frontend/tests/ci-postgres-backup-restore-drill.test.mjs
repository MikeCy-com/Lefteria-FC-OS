import test from 'node:test';
import assert from 'node:assert/strict';
import {existsSync,readFileSync} from 'node:fs';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
const base=new URL('../../',import.meta.url);
const scriptUrl=new URL('ops/postgres/disposable-backup-restore-drill.sh',base);
const script=readFileSync(scriptUrl,'utf8');
const workflow=readFileSync(new URL('.github/workflows/rewrite-build.yml',base),'utf8');
const mediaMigration=readFileSync(new URL('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261226190000_PostgresMediaFoundation.cs',base),'utf8');
const scriptPath=fileURLToPath(scriptUrl);
const shell=process.platform==='win32'&&existsSync('C:/Program Files/Git/bin/sh.exe')
  ?'C:/Program Files/Git/bin/sh.exe':'sh';

test('restore drill refuses runs without explicit ephemeral CI acknowledgement',()=>{
  const failed=spawnSync(shell,[scriptPath],{
    encoding:'utf8',timeout:4000,
    env:{PATH:process.env.PATH,POSTGRES_DB:'lefteria_rewrite_identity_tests',
      POSTGRES_USER:'lefteria_tests',POSTGRES_PASSWORD:'synthetic-only',
      DATABASE_APP_USER:'lefteria_identity_tests_app',DATABASE_APP_PASSWORD:'synthetic-app-only',
      DATABASE_ADMIN_AUTH_USER:'lefteria_admin_auth_tests',DATABASE_ADMIN_AUTH_PASSWORD:'synthetic-admin-only'}
  });
  assert.equal(failed.status,1);
  assert.match(failed.stderr,/missing CI-only opt-in/);
  assert.doesNotMatch(failed.stdout,/PASS:/);
});

test('restore drill rejects a production-like database before any SQL command',()=>{
  const failed=spawnSync(shell,[scriptPath],{
    encoding:'utf8',timeout:4000,
    env:{PATH:process.env.PATH,LEFTERIA_DISPOSABLE_RESTORE_ACK:'ci-only',
      POSTGRES_DB:'production',POSTGRES_USER:'lefteria_tests',POSTGRES_PASSWORD:'synthetic-only',
      DATABASE_APP_USER:'lefteria_identity_tests_app',DATABASE_APP_PASSWORD:'synthetic-app-only',
      DATABASE_ADMIN_AUTH_USER:'lefteria_admin_auth_tests',DATABASE_ADMIN_AUTH_PASSWORD:'synthetic-admin-only'}
  });
  assert.equal(failed.status,1);
  assert.match(failed.stderr,/unexpected source database/);
});

test('restore drill rejects external hosts and non-ephemeral ports before connecting',()=>{
  for(const env of [
    {PGHOST:'db.example.org'},
    {PGPORT:'5432'}
  ]){
    const failed=spawnSync(shell,[scriptPath],{
      encoding:'utf8',timeout:4000,
      env:{PATH:process.env.PATH,LEFTERIA_DISPOSABLE_RESTORE_ACK:'ci-only',
        POSTGRES_DB:'lefteria_rewrite_identity_tests',POSTGRES_USER:'lefteria_tests',
        POSTGRES_PASSWORD:'synthetic-only',
        DATABASE_APP_USER:'lefteria_identity_tests_app',DATABASE_APP_PASSWORD:'synthetic-app-only',
        DATABASE_ADMIN_AUTH_USER:'lefteria_admin_auth_tests',DATABASE_ADMIN_AUTH_PASSWORD:'synthetic-admin-only',...env}
    });
    assert.equal(failed.status,1);
    assert.match(failed.stderr,/only (local loopback PostgreSQL|the fixed CI PostgreSQL port) is allowed/);
  }
});

test('actual restore is independent, format-checked and cleans its test archive',()=>{
  assert.match(script,/pg_dump/);
  assert.match(script,/--format=custom/);
  assert.match(script,/--no-owner/);
  assert.doesNotMatch(script,/--no-acl/);
  assert.match(script,/REVOKE CREATE, TEMPORARY ON DATABASE/);
  assert.match(script,/REVOKE ALL PRIVILEGES ON DATABASE/);
  assert.match(script,/GRANT CONNECT ON DATABASE/);
  assert.match(script,/PGPASSWORD="\$POSTGRES_PASSWORD" psql/);
  assert.match(script,/PGPASSWORD="\$password" psql/);
  assert.match(script,/identity-app-permissions-check\.sql/);
  assert.match(script,/web-admin-auth-permissions-check\.sql/);
  assert.match(script,/psql_restore_as \"\$DATABASE_APP_USER\" \"\$DATABASE_APP_PASSWORD\"/);
  assert.match(script,/psql_restore_as \"\$DATABASE_ADMIN_AUTH_USER\" \"\$DATABASE_ADMIN_AUTH_PASSWORD\"/);
  assert.match(script,/restored mobile and admin-auth roles retain the archived least-privilege ACLs/);
  assert.match(script,/pg_restore --list/);
  assert.match(script,/pg_restore --exit-on-error/);
  assert.match(script,/createdb/);
  assert.match(script,/--template=template0/);
  assert.match(script,/source_manifest/);
  assert.match(script,/restored_manifest/);
  assert.match(script,/pg_policy/);
  assert.match(script,/pg_constraint/);
  assert.match(script,/__EFMigrationsHistory/);
  assert.match(script,/synthetic-ci-only/);
  assert.match(script,/DROP TABLE public\.lefteria_ci_restore_canary/);
  assert.match(script,/trap cleanup EXIT/);
  assert.match(script,/dropdb --if-exists/);
  assert.match(script,/rm -rf "\$work_dir"/);
  assert.doesNotMatch(script,/aws s3|scp |rclone|curl |rsync|docker login|pg_dumpall/);
});

test('full PostgreSQL restore drill runs after isolated forward-only recovery in the CI identity job',()=>{
  const migrated=workflow.indexOf('name: Migration apply, idempotent replay and isolated forward recovery');
  const roleProvisioned=workflow.indexOf('name: Provision and check restricted runtime role');
  const restore=workflow.indexOf('name: Prove isolated PostgreSQL backup and restore');
  const later=workflow.indexOf('name: Verify Payabl finance schema');
  assert.ok(migrated>=0&&roleProvisioned>migrated&&restore>roleProvisioned&&later>restore);
  assert.match(workflow,/docker exec -e LEFTERIA_DISPOSABLE_RESTORE_ACK=ci-only/);
  assert.match(workflow,/lefteria_identity_forward_probe/);
  assert.match(workflow,/primary_count.*probe_count/);
  assert.doesNotMatch(workflow,/dotnet ef database update 0/);
  assert.match(workflow,/identity-postgres/);
  assert.ok(workflow.includes('sh /opt/lefteria-postgres/disposable-backup-restore-drill.sh'));
  assert.ok(workflow.includes('media-registry-downgrade-checks.sql'));
  assert.ok(workflow.includes('media_previous=20261225120000_AdminDashboardCalendar'));
  assert.ok(workflow.includes('media_exact=20261226190000_PostgresMediaFoundation'));
  assert.match(workflow,/media_snapshot/);
  assert.ok(mediaMigration.includes('LOCK TABLE media.organization_usage, media.assets, media.asset_objects IN ACCESS EXCLUSIVE MODE;'));
  assert.ok(mediaMigration.includes('Preserve media assets, payloads and tombstones; use audited forward recovery.'));
  assert.match(workflow,/media-downgrade\.log/);
  assert.match(workflow,/Preserve media assets, payloads and tombstones/);
  assert.match(workflow,/empty media downgrade\/reapply and nonempty\/tombstone downgrade refusal/);
  assert.match(workflow,/postgres:18\.6-alpine -c listen_addresses=127\.0\.0\.1 -p 54329/);
});
