import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const load = (path) => readFileSync(new URL('../../' + path, import.meta.url), 'utf8');

test('public changelog runtime grant is execute-only', () => {
  const grants = load('ops/postgres/identity-app-grants.sql');
  const changelog = load('ops/postgres/public-changelog-grants.sql');
  assert.match(grants, /\\ir public-changelog-grants\.sql/);
  assert.match(changelog, /GRANT EXECUTE ON FUNCTION public_content\.read_public_changelog\(\) TO :"app_role"/);
  assert.match(changelog, /REVOKE ALL ON TABLE public_content\.changelog_entries FROM PUBLIC, :"app_role"/);
  assert.doesNotMatch(changelog, /GRANT\s+(?:SELECT|INSERT|UPDATE|DELETE|TRUNCATE)/);
});
