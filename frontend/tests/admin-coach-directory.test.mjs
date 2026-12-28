import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
const base=new URL('../../',import.meta.url);
const read=p=>readFileSync(new URL(p,base),'utf8');
const sql=read('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261108160000_AdminCoachDirectory.cs');
const api=read('backend/src/LefteriaFc.Api/Audiences/AdminCoachDirectoryEndpoints.cs');
const ui=read('frontend/src/lib/admin/AdminCoachDirectoryPanel.svelte');
const parent=read('frontend/src/routes/admin/groups/+page.svelte');
const groupWorkspace=read('frontend/src/lib/admin/AdminGroupWorkspace.svelte');
const grants=read('ops/postgres/web-admin-auth-grants.sql');
const check=read('ops/postgres/admin-coach-directory-boundary.sql');
test('private coach projection is current, owner-locked and contains no contact details',()=>{
  assert.match(sql,/identity\.lock_admin_club_authority\(_digest,_owner\)/);
  assert.match(sql,/v_role NOT IN \('manager','super_admin'\)/);
  assert.match(sql,/migration\.staff_relationship_import_state/);
  assert.match(sql,/club\.staff_teams/);
  assert.match(sql,/club\.staff_academy_groups/);
  assert.match(sql,/club\.academy_group_coaches/);
  assert.match(sql,/s\.is_active AND NOT s\.is_archived/);
  assert.doesNotMatch(sql,/raw_value|contact_provenance|parent_phone|guardian/);
  assert.match(grants,/GRANT EXECUTE ON FUNCTION club\.read_admin_coaches/);
  assert.match(check,/has_any_column_privilege\(auth_name,c\.oid,'SELECT,INSERT,UPDATE,REFERENCES'\)/);
});
test('coach UI uses real scoped pages and invalidates stale owner reads',()=>{
  assert.match(api,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(api,/AdminPermissions\.Has\(session\.User\.Role,capability\)/);
  assert.match(ui,/data-testid="admin-coach-directory"/);
  assert.match(ui,/credentials:'same-origin',cache:'no-store'/);
  assert.match(ui,/controller\.abort\(\)/);
  assert.match(ui,/verified\(raw,selectedOwner,selectedOffset\)/);
  assert.match(ui,/response\.status===401/);
  assert.match(ui,/response\.status===403/);
  assert.match(parent,/AdminGroupWorkspace/);
  assert.match(groupWorkspace,/AdminCoachDirectoryPanel/);
  assert.doesNotMatch(ui,/@html|innerHTML|method:'POST'|mockCoaches/);
});

const photo=read('frontend/src/lib/admin/AdminAcademyCoachPhotoPanel.svelte');
const photoApi=read('backend/src/LefteriaFc.Api/Audiences/AdminAcademyCoachPhotoEndpoints.cs');
const territoryMigration=read('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261227180000_AcademyCoachPortraitTerritory.cs');
const photoMigration=read('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261227170000_AdminAcademyStaffPrivatePortraits.cs');
const requestGuards=read('backend/src/LefteriaFc.Api/WebAdmin/WebAdminRequestGuards.cs');
test('Academy coach portraits use the shared picker and remain private with exact revision and territory checks',()=>{
  assert.doesNotThrow(()=>compile(photo,{filename:'AdminAcademyCoachPhotoPanel.svelte',generate:'server'}));
  assert.match(ui,/AdminAcademyCoachPhotoPanel staffId=\{coach\.id\}/);
  assert.match(ui,/owner==='lefteria_fc_academy'/);
  assert.match(photo,/<ImageFilePicker kind="portrait"/);
  assert.match(photo,/If-Match/);
  assert.match(photo,/method:'DELETE'[\s\S]*?Content-Type':'application[/]json'[\s\S]*?body:JSON\.stringify\(\{\}\)/);
  assert.match(photo,/X-Photo-Revision/);
  assert.match(photo,/credentials:'same-origin',cache:'no-store'/);
  assert.match(photoApi,/club\.read_admin_academy_staff_portrait/);
  assert.match(photoApi,/club\.write_admin_academy_staff_portrait/);
  assert.match(photoApi,/ContentSecurityPolicy="sandbox"/);
  assert.match(requestGuards,/academyCoachPhotoUpload/);
  assert.match(requestGuards,/MobileAvatarLimits\.RequestBytes/);
  assert.doesNotMatch(photoApi,/Results\.Created|\/api\/uploads|media\.read_public/);
  assert.match(photoMigration,/admin\.academy\.staff\.portrait\.update/);
  assert.match(photoMigration,/academy_staff_portrait_sanitized_jpeg/);
});
test('fresh and corrective portrait migrations enforce the same complete territory',()=>{
  const authorization=sql=>sql.split('$authorize_staff_portrait$')[1];
  assert.match(territoryMigration,/CREATE OR REPLACE FUNCTION club\.authorize_admin_academy_staff_portrait/);
  assert.equal(authorization(photoMigration),authorization(territoryMigration));
  for(const sql of [photoMigration,territoryMigration]){
    const body=authorization(sql);
    assert.match(body,/FROM club\.staff st[^;]+FOR UPDATE;/);
    assert.match(body,/FROM club\.staff_academy_groups sg[^;]+?FOR SHARE\s*\), designated AS/);
    assert.match(body,/FROM club\.academy_group_coaches gc[^;]+?FOR SHARE\s*\)\s*SELECT group_id FROM assigned UNION SELECT group_id FROM designated ORDER BY group_id/);
    assert.match(body,/IF v_role IS DISTINCT FROM 'super_admin' THEN\s+IF v_role IS DISTINCT FROM 'manager' OR\s+club\.require_admin_group_profile_scope\(\s*_digest,'lefteria_fc_academy',v_group,_write\) IS DISTINCT FROM v_actor/);
    assert.match(body,/IF NOT v_assigned AND \(v_role IS DISTINCT FROM 'super_admin' OR v_team_type IS DISTINCT FROM 'Academy'\) THEN\s+RAISE EXCEPTION 'academy_staff_portrait_owner_denied'/);
  }
  const down=territoryMigration.split('protected override void Down')[1];
  assert.match(down,/LOCK TABLE club\.academy_staff_private_profiles IN ACCESS EXCLUSIVE MODE;\s+DO [^;]+IF EXISTS\(SELECT 1 FROM club\.academy_staff_private_profiles\) THEN\s+RAISE EXCEPTION 'academy_staff_portrait_territory_requires_forward_recovery'/);
  assert.doesNotMatch(down,/DROP FUNCTION|CREATE OR REPLACE FUNCTION/);
});
test('coach photo retry retains one file and cannot bypass removal or access guards',()=>{
  assert.match(photo,/\{#key selectedFile\?\?revision\}/);
  assert.match(photo,/selectedFile&&file!==selectedFile/);
  assert.match(photo,/if\(!selectedFile\)void upload\(file\)/);
  assert.match(photo,/disabled=\{busy\|\|loading\|\|!!selectedFile\|\|revision===null\}/);
  assert.match(photo,/revision===null\|\|selectedFile\|\|!photoUrl/);
  assert.match(photo,/previousRevision===nextRevision\?retryFile:null/);
});
