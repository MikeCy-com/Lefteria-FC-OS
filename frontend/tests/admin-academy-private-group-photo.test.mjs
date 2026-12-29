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
test('private group photo uploads and revision writes describe the actual authenticated wire format',()=>{
  const {paths}=JSON.parse(read('contracts/openapi.json'));
  const root='/api/admin/football/academy-group-profiles/{groupId}';
  const post=paths[root+'/media'].post,{get,put}=paths[root+'/photo'];
  const header=(op,name)=>op.parameters.find(p=>p.in==='header'&&p.name===name);
  for(const op of [get,post,put]){
    const id=op.parameters.find(p=>p.in==='path'&&p.name==='groupId');
    assert.equal(id.required,true);
    assert.equal(id.schema.pattern,'^[A-Za-z0-9_-]{1,128}$');
  }
  for(const op of [post,put]){
    assert.equal(header(op,'X-Lefteria-Admin').required,true);
    assert.deepEqual(header(op,'X-Lefteria-Admin').schema.enum,['1']);
    assert.equal(op.requestBody.required,true);
  }
  assert.equal(header(post,'Idempotency-Key').required,true);
  assert.equal(header(post,'Idempotency-Key').schema.format,'uuid');
  const media=post.requestBody.content['multipart/form-data'].schema;
  assert.deepEqual(media.required.sort(),['alt','file']);
  assert.equal(media.properties.file.format,'binary');
  const response=op=>op.responses[200].content['application/json'].schema;
  assert.deepEqual(response(post).required.sort(),['asset_id','content_type','height','url','variant','variants','width']);
  const body=put.requestBody.content['application/json'].schema;
  assert.deepEqual(body.required.sort(),['asset_id','expected_revision','variant']);
  assert.equal(body.properties.expected_revision.maximum,9007199254740990);
  assert.deepEqual(response(get),response(put));
  assert.deepEqual(response(get).required.sort(),['asset_id','group_id','organization_id','revision','variant']);
  assert.deepEqual(response(get).properties.organization_id.enum,['lefteria_fc_academy']);
  for(const schema of [response(get),body]){
    assert.equal(schema.additionalProperties,false);
    assert.deepEqual(schema.not.oneOf.map(branch=>Object.keys(branch.properties)[0]),['asset_id','variant']);
    for(const key of ['asset_id','variant'])assert.ok(schema.properties[key].type.includes('null'));
  }
  assert.ok(!Object.keys(paths).some(path=>/\/(coaches|players)\/[^/]+\/(private-profile\/)?photo$/.test(path)));
});
test('a pending group upload locks selection and photo writes until retry or cancellation',()=>{
  assert.match(panel,/\{#key attempt\?\.key\?\?photo\.revision\}/);
  assert.match(panel,/if\(busy\|\|attempt\|\|staged\|\|!photo\|\|conflict\)return/);
  assert.match(panel,/if\(busy\|\|attempt\|\|!photo\|\|conflict\|\|remove/);
  assert.match(panel,/disabled=\{!!busy\|\|!!attempt\|\|!!staged\|\|conflict\}/);
  assert.match(panel,/onclick=\{cancel\}>Ακύρωση επιλογής/);
});
test('generated private photo client requires a binary upload and revision-bound selection',()=>{
  const types=read('frontend/src/lib/api/schema.d.ts');
  const operation=name=>{
    const start=types.indexOf('    '+name+': {');
    assert.ok(start>=0);
    return types.slice(start,types.indexOf('\n    };',start));
  };
  const upload=operation('UploadAdminAcademyGroupPhoto');
  assert.match(upload,/"Idempotency-Key": string/);
  assert.match(upload,/"multipart\/form-data": \{[\s\S]*alt: string;[\s\S]*file: Blob;/);
  assert.match(upload,/variants: \{/);
  const save=operation('SaveAdminAcademyGroupPhoto');
  assert.match(save,/expected_revision: number;/);
  for(const write of [upload,save])assert.match(write,/"X-Lefteria-Admin": "1"/);
  for(const selection of [operation('ReadAdminAcademyGroupPhoto'),save]){
    assert.match(selection,/organization_id: "lefteria_fc_academy";/);
    assert.match(selection,/asset_id: null \| string;/);
    assert.match(selection,/variant: null \| string;/);
    assert.match(selection,/group_id: string;/);
    assert.match(selection,/revision: number;/);
  }
});
