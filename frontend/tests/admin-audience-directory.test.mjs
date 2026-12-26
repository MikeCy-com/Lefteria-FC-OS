import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
const root=new URL('../../',import.meta.url);
const read=path=>readFileSync(new URL(path,root),'utf8');
const page=read('frontend/src/routes/admin/groups/+page.svelte');
const api=read('backend/src/LefteriaFc.Api/Audiences/AdminAudienceEndpoints.cs');
const sql=read('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261108120000_AdminAudienceDirectory.cs');
const grant=read('ops/postgres/web-admin-auth-grants.sql');
const border=read('ops/postgres/admin-audience-directory-boundary.sql');

test('canonical audiences use two roster owners and deduplicated live memberships',()=>{
  assert.match(sql,/club\.roster_import_state/);
  assert.match(sql,/FROM club\.teams/);
  assert.match(sql,/FROM club\.academy_groups/);
  assert.match(sql,/FROM club\.player_academy_groups/);
  assert.match(sql,/UNION\s+SELECT/);
  for(const state of ['p.is_active','NOT p.is_archived','NOT p.is_transferred'])
    assert.ok(sql.includes(state),state);
  assert.match(sql,/identity\.lock_admin_club_authority\(_digest,_owner\)/);
  assert.match(sql,/REVOKE ALL ON FUNCTION club\.read_admin_audiences\(text,text\) FROM PUBLIC/);
  assert.match(grant,/GRANT EXECUTE ON FUNCTION club\.read_admin_audiences\(text,text\)/);
  assert.match(border,/NOT has_function_privilege\(auth_name,f\.oid,'EXECUTE'\)/);
  assert.match(border,/has_any_column_privilege\(auth_name,c\.oid,'SELECT,INSERT,UPDATE,REFERENCES'\)/);
  assert.doesNotMatch(api,/MapPost\(|MapPut\(|MapDelete\(|notify|sendSms|push/i);
});

test('admin roster UI follows actual scoped server counts, not static or child-private records',()=>{
  assert.match(page,/data-testid="admin-live-audiences"/);
  assert.match(page,/hasAdminPermission\(\$auth\.session!\.user\.permissions, 'teams:read'\)/);
  assert.match(page,/hasAdminPermission\(\$auth\.session!\.user\.permissions, 'academy:read'\)/);
  assert.match(page,/fetch\('\/api\/admin\/football\/audiences\?'/);
  assert.match(page,/credentials:'same-origin', cache:'no-store'/);
  assert.match(page,/response\.status === 401/);
  assert.match(page,/response\.status === 403/);
  assert.match(page,/controller\.abort\(\)/);
  assert.match(page,/verifiedDirectory\(raw,owner\)/);
  assert.match(page,/group\.active_players/);
  assert.match(page,/directory\.unassigned_players/);
  assert.match(page,/\$auth\.session\?\.user\.role==='super_admin'/);
  assert.match(page,/testId="admin-audiences-unassigned"/);
  assert.match(page,/testId="admin-audiences-scoped"/);
  assert.match(page,/Μόνο ανατεθειμένα τμήματα/);
  assert.match(page,/admin-directory-metrics/);
  assert.match(page,/!focusedGroup&&directoryView==='groups'/);
  assert.doesNotMatch(page,/Ζωντανή εικόνα των ομάδων|Η αποστολή μηνυμάτων δεν έχει ενεργοποιηθεί/);
  assert.doesNotMatch(page,/\{@html|innerHTML|player\.name|phone|\/api\/admin\/messages\/.*(POST|send)/i);
});

test('Academy uses the canonical groups and CRM routes while First Team and mixed directories keep their switch',()=>{
  assert.match(page,/const showDirectorySwitch=\$derived\(canCreate&&!focusedGroup&&!player360Focused&&\s*\(organization==='lefteria_fc'\|\|\(routeOwner===null&&assignments.length>1\)\)\)/);
  assert.match(page,/\{#if showDirectorySwitch\}[\s\S]*?admin-directory-teams[\s\S]*?admin-directory-players[\s\S]*?\{\/if\}/);
  assert.match(page,/AdminCrmWorkspaceNav user=\{signedInUser\}/);
  assert.match(page,/if canCreate && directoryView==='players'\}\s*<AdminRosterPlayersPanel/);
});

test('overview tiles preserve membership counts and reserve the organization total for super admins',()=>{
  const section=page.slice(page.indexOf('class="admin-audiences-stats'),page.indexOf('{#if showDirectorySwitch}'));
  assert.match(section,/admin-directory-metrics admin-stat-grid/);
  assert.match(section,/label="Τμήματα" value=\{directory\.groups\.length\}/);
  assert.match(section,/label="Παίκτες" value=\{directory\.groups\.reduce\(\(n,g\) => n\+g\.active_players,0\)\}/);
  assert.match(section,/μία φορά ανά τμήμα/);
  assert.match(section,/role==='super_admin'\}\s*<AdminStatTile[^>]*value=\{directory\.unassigned_players\}[^>]*testId="admin-audiences-unassigned"\/>\s*\{:else\}\s*<AdminStatTile[^>]*testId="admin-audiences-scoped"/);
  assert.doesNotMatch(section.slice(section.indexOf('{:else}')),/unassigned_players/);
  assert.doesNotMatch(page,/\.admin-audiences-stats[>{ ]|\.admin-directory-metrics\s*>/);
  const overview=read('frontend/src/lib/admin/AdminClubMetrics.svelte');
  assert.match(overview,/\{#if user\.role==='super_admin'\}\s*<AdminStatTile[^>]*value=\{roster\?\.unassignedPlayers[^>]+\/>\s*\{\/if\}/);
  assert.equal(overview.match(/roster\?\.unassignedPlayers/g)?.length,1);
});

test('empty roster never lies about other locations or offers global onboarding to managers',()=>{
  assert.match(page,/data-testid="admin-audiences-unassigned-access"/);
  assert.match(page,/data-testid="admin-audiences-verify-scope"/);
  assert.match(page,/Δεν σημαίνει ότι ο οργανισμός δεν έχει ομάδες/);
  assert.match(page,/role==='super_admin'/);
  assert.match(page,/Η εποπτεία Super Admin περιλαμβάνει/);
  assert.match(page,/Προσθήκη τμήματος στην τοποθεσία μου/);
  assert.match(page,/if canCreate && organization==='lefteria_fc_academy'/);
  assert.match(page,/href=\{`\/admin\/territories\?organization_id=\$\{encodeURIComponent\(organization\?\?''\)\}`\}/);
  assert.doesNotMatch(page,/Συνολικά δεν υπάρχουν τμήματα/);
});
