import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8');
const panel=read('frontend/src/lib/admin/AdminAcademyGroupPhotoPanel.svelte');
const profile=read('frontend/src/lib/admin/AdminAcademyGroupProfilePanel.svelte');
const api=read('backend/src/LefteriaFc.Api/Audiences/AdminAcademyGroupPhotoEndpoints.cs');
const delivery=read('backend/src/LefteriaFc.Api/PublicContent/PublicMediaEndpoints.cs');

test('private group photo picker stays independent of public banner and group visibility',()=>{
  assert.doesNotThrow(()=>compile(panel,{filename:'AdminAcademyGroupPhotoPanel.svelte',generate:'server'}));
  assert.doesNotThrow(()=>compile(profile,{filename:'AdminAcademyGroupProfilePanel.svelte',generate:'server'}));
  assert.match(profile,/\{#key JSON\.stringify\(\[actorId,group\.id\]\)\}/);
  assert.match(profile,/<AdminAcademyGroupPhotoPanel groupId=\{group\.id\}/);
  assert.match(panel,/<ImageFilePicker kind="academy-group"/);
  assert.match(read('frontend/src/lib/ui/image-recommendations.ts'),/'academy-group': \{width:1920,height:1080/);
  assert.match(panel,/Δεν εμφανίζεται στο δημόσιο προφίλ/);
  assert.match(panel,/managedWebsiteMediaUrl/);
  assert.match(panel,/referrerpolicy="no-referrer"/);
  assert.match(panel,/const photoAlt='Ομαδική φωτογραφία τμήματος'/);
  assert.doesNotMatch(panel,/validWebsiteMediaAlt|<input[^>]*maxlength="500"|banner_url|is_public|localStorage|sessionStorage|\{@html/);
});

test('photo requests bind exact group, actor and revision; retries preserve idempotency',()=>{
  assert.match(panel,/a\.groupId===groupId&&a\.actorId===actorId/);
  assert.match(panel,/a\.revision===photo\?\.revision/);
  assert.match(panel,/operation\?\.abort\(\)/);
  assert.match(panel,/'Idempotency-Key':a\.key/);
  assert.match(panel,/form\.append\('alt',a\.alt\);form\.append\('file',a\.file\)/);
  assert.match(panel,/expected_revision:revision,asset_id:asset\?\.asset_id\?\?null,variant:asset\?\.variant\?\?null/);
  assert.match(panel,/result\.revision!==revision\+1/);
  assert.match(panel,/response\.status===409/);
  assert.match(panel,/response\.status!==401&&response\.status!==403/);
  assert.match(api,/media\.save_academy_group_photo/);
  assert.match(api,/WebsitePageEndpoints\.Authorized\(context,Owner,"academy:write"/);
  assert.match(delivery,/media\.read_admin_academy_group_photo_asset/);
  assert.doesNotMatch(delivery,/media\.read_public_academy_group_photo/);
});

test('the three exact routes remain protected in the API contract',()=>{
  const {paths}=JSON.parse(read('contracts/openapi.json'));
  const root='/api/admin/football/academy-group-profiles/{groupId}';
  assert.deepEqual(Object.keys(paths[root+'/media']),['post']);
  assert.deepEqual(Object.keys(paths[root+'/photo']),['get','put']);
  for(const op of [paths[root+'/media'].post,paths[root+'/photo'].get,paths[root+'/photo'].put]){
    assert.deepEqual(op.security,[{WebAdmin:[]}]);
    const owner=op.parameters.find(p=>p.in==='query'&&p.name==='organization_id');
    assert.equal(owner.required,true);
    assert.deepEqual(owner.schema.enum,['lefteria_fc_academy']);
  }
});
