import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const load = (path) => readFileSync(new URL('../../' + path, import.meta.url), 'utf8');

test('public app info runtime grant is execute-only', () => {
  const grants = load('ops/postgres/identity-app-grants.sql');
  const appInfo = load('ops/postgres/public-app-info-grants.sql');
  assert.match(grants, /\\ir public-app-info-grants\.sql/);
  assert.match(appInfo, /GRANT EXECUTE ON FUNCTION public_content\.read_public_app_info\(\) TO :"app_role"/);
  assert.match(appInfo, /REVOKE ALL ON TABLE public_content\.android_app_packages FROM PUBLIC, :"app_role"/);
  assert.doesNotMatch(appInfo, /GRANT\s+(?:SELECT|INSERT|UPDATE|DELETE|TRUNCATE)/);
  assert.doesNotMatch(load('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261206120000_PublicAppInfo.cs'), /bytea/);
});
