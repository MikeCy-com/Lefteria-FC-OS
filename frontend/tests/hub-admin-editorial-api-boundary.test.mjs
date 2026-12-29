import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read = (path) => readFileSync(new URL('../../' + path, import.meta.url), 'utf8');
const endpoint = read('backend/src/LefteriaFc.Api/Hub/AdminHubEndpoints.cs');
const migration = read('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261110183000_HubAdminDraftReader.cs');
const program = read('backend/src/LefteriaFc.Api/Program.cs');
const grants = read('ops/postgres/web-admin-auth-grants.sql');
const permissions = read('ops/postgres/web-admin-auth-permissions-check.sql');
const boundary = read('ops/postgres/admin-hub-editorial-boundary.sql');
const roles = read('backend/src/LefteriaFc.Domain/AdminAuth/AdminPermissions.cs');
const auth = read('backend/src/LefteriaFc.Api/WebAdmin/WebAdminServices.cs');
const school = read('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261228170000_PlayerXManager.cs');

test('school managers get exactly two school permissions and require an explicit endpoint opt-in', () => {
  assert.match(roles, /\["school_manager"\] = Permissions\("playerx:read", "playerx:write"\),/);
  assert.match(roles, /CanAccessSchoolEditorial\(string\? role, bool write = false\) =>\s*role == "school_manager" \? Has\(role, write \? "playerx:write" : "playerx:read"\)\s*: Has\(role, write \? "news:write" : "news:read"\);/);
  assert.match(roles, /CanManageSchoolContent\(string\? role\) =>\s*role is "super_admin" or "manager" or "school_manager" && CanAccessSchoolEditorial\(role, true\);/);
  assert.match(auth, /session\.User\.Role != "school_manager" \|\|\s*http\.GetEndpoint\(\)\?\.Metadata\.GetMetadata<PlayerXAdminAction>\(\) is not null/);
  assert.match(school, /strpos\(definition,'g\.organization_id=_owner'\)=0/);
  assert.match(school, /EXECUTE replace\(definition,anchor,anchor\|\|\$b\$,'school_manager'\$b\$\)/);
});

test('every school editorial action has its own owner check and exact read, write or review gate', () => {
  const reads = ['read_admin_editorial', 'read_admin_editorial_detail'];
  const writes = ['create_admin_draft', 'revise_admin_draft', 'submit_admin_draft_review',
    'quarantine_admin_image', 'request_admin_ai_education'];
  const reviews = ['review_admin_text', 'return_rejected_admin_draft', 'read_admin_quarantined_image',
    'reject_admin_hub_image', 'approve_admin_hub_visual', 'approve_admin_hub_content', 'publish_admin_hub_content'];
  const expected = [...reads, ...writes, ...reviews];
  const actions = endpoint.split(/endpoints\.Map(?:Post|Get)\("/).slice(1);
  const marked = actions.filter(action => action.includes('.WithMetadata(PlayerXAdminAction.Allowed)'));
  const routine = action => action.match(/SELECT hub\.(\w+)\(@digest,@owner/)?.[1];
  assert.deepEqual(marked.map(routine).sort(), expected.sort());
  for (const action of marked) {
    const name = routine(action);
    const gate = reads.includes(name) ? 'CanAccessSchoolEditorial(session.User.Role)'
      : writes.includes(name) ? 'CanAccessSchoolEditorial(session.User.Role, write: true)'
      : 'CanManageSchoolContent(session.User.Role)';
    assert.ok(action.includes('.RequireAuthorization(WebAdminServices.Policy)'), name);
    assert.ok(action.includes('admin.CurrentAsync(cookie, token)'), name);
    assert.ok(action.includes('context.Request.Query["organization_id"].Count != 1'), name);
    assert.ok(action.includes('!session.User.Organizations.Any(org => org.Id == organization_id)'), name);
    assert.ok(action.includes('!AdminPermissions.' + gate), name);
    assert.ok(school.includes("'hub." + name + "(text,text"), name);
  }
  const billing = actions.find(action => action.startsWith('/api/admin/hub/fan-subscriptions/overview"'));
  assert.match(billing, /session\.User\.Role != "super_admin"/);
  assert.match(billing, /!AdminPermissions\.Has\(session\.User\.Role, "finance:read"\)/);
  assert.doesNotMatch(billing, /PlayerXAdminAction/);
});

test('real HUB editorial GET API requires authenticated web-admin and fresh scope', () => {
  assert.match(endpoint, /MapGet\("\/api\/admin\/hub\/editorial"/);
  assert.match(endpoint, /RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(endpoint, /admin\.CurrentAsync\(cookie, token\)/);
  assert.match(endpoint, /session\.User\.Organizations\.Any\(org => org\.Id == organization_id\)/);
  assert.match(endpoint, /!AdminPermissions\.CanAccessSchoolEditorial\(session\.User\.Role\)/);
  assert.match(endpoint, /context\.Request\.Query\["organization_id"\]\.Count != 1/);
  assert.match(endpoint, /SELECT hub\.read_admin_editorial\(@digest,@owner\)::text/);
  assert.match(endpoint, /private, no-store/);
  assert.match(program, /app\.MapAdminHub\(\)/);
});

test('SQL rechecks admin session and current owner grant, limits metadata only', () => {
  assert.match(migration, /SECURITY DEFINER/);
  assert.match(migration, /SET search_path=pg_catalog,pg_temp/);
  assert.match(migration, /s\.token_digest=_digest AND s\.revoked_at IS NULL/);
  assert.match(migration, /s\.expires_at>clock_timestamp\(\)/);
  assert.match(migration, /g\.admin_account_id=a\.id AND g\.organization_id=_owner/);
  assert.match(migration, /v_role NOT IN \('manager','super_admin','editor'\)/);
  assert.match(migration, /WHERE c\.organization_id=_owner/);
  assert.match(migration, /LIMIT 100/);
  assert.doesNotMatch(migration, /body_text|media_assets|fan_subscriptions|provider_reference/);
  assert.match(migration, /REVOKE ALL ON FUNCTION hub\.read_admin_editorial/);
});

test('admin role may execute exactly the scoped function, never raw Hub tables', () => {
  assert.match(grants, /GRANT USAGE ON SCHEMA identity,club,audit,public_content,pos,hub/);
  assert.match(grants, /GRANT EXECUTE ON FUNCTION hub\.read_admin_editorial\(text,text\) TO :"admin_auth_role"/);
  assert.match(grants, /REVOKE ALL ON FUNCTION hub\.read_admin_editorial\(text,text\) FROM PUBLIC, :"app_role"/);
  assert.match(grants, /\\ir admin-hub-editorial-boundary.sql/);
  assert.match(permissions, /'hub\.read_admin_editorial\(text,text\)'::regprocedure/);
  assert.match(boundary, /routine\.prosecdef/);
  assert.match(boundary, /has_any_column_privilege\(auth_role/);
  assert.match(boundary, /has_any_column_privilege\(mobile_role/);
});
