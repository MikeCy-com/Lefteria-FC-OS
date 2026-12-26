import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
const read=p=>readFileSync(new URL('../'+p,import.meta.url),'utf8');
const territories=read('src/routes/admin/territories/+page.svelte');
const pos=read('src/routes/admin/pos/+page.svelte');
const records=read('src/lib/admin/AdminPlayerPrivateRecordsPanel.svelte');
test('usability surfaces compile and use verified territory selections',()=>{
  for(const [name,source] of [['territories',territories],['pos',pos],['records',records]])
    assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  assert.match(territories,/bind:value=\{cityName\}/);
  assert.match(territories,/bind:value=\{locationName\}/);
  assert.match(territories,/pendingLocationId=createdId/);
  assert.match(territories,/directory\.locations\.find\(item=>item\.id===requestedLocation\)/);
  assert.match(territories,/verifiedLocation\.city_id===cityId/);
  assert.match(territories,/directory\.organization_id!==organization/);
  assert.match(territories,/data-testid="territory-create-group-direct"/);
});
test('POS shortcuts have real destinations and owner choice remains granted',()=>{
  for(const anchor of ['pos-basket','pos-sites','pos-shifts','pos-finance','pos-stock']){
    assert.ok(pos.includes('href="#'+anchor+'"'));
    assert.ok(pos.includes('id="'+anchor+'"'));
  }
  assert.match(pos,/assignments\.some\(item=>item\.id===org\.id\)/);
  assert.match(pos,/\{#key catalog\.organization_id\}/);
  assert.match(pos,/disabled=\{busy\|\|writing\|\|productWriting\|\|showCategoryForm\|\|showProductForm\}/);
});
test('private document and evaluation actions stay isolated and upload retains quarantine',()=>{
  assert.match(records,/showUpload=false;createNotice='';showCreate=true/);
  assert.match(records,/if\(!showCreate\|\|closeEvaluation\(\)\)showUpload=!showUpload/);
  assert.match(records,/admin-document-quarantine-form/);
  assert.match(records,/protectedTypes\.find\(type=>type\.id===doc\.document_type\)/);
});

test('combined football overview validates each owner independently and links to exact group workspace',()=>{
  const groups=read('src/routes/admin/groups/+page.svelte');
  assert.ok(compile(groups,{filename:'groups.svelte',generate:'server'}).js.code.length>100);
  assert.match(groups,/data-testid="admin-combined-football"/);
  assert.match(groups,/verifiedDirectory\(raw,selected\)/);
  assert.match(groups,/otherOwner===selected/);
  assert.match(groups,/item\.directory\?\.organization_id===item\.owner/);
  assert.match(groups,/organization_id=\$\{encodeURIComponent\(item\.owner\)\}&group_id=\$\{encodeURIComponent\(group\.id\)\}/);
});

test('scoped navigation opens exact organization workspace with no sibling selector',()=>{
  const groups=read('src/routes/admin/groups/+page.svelte');
  const frame=read('src/lib/admin/AdminFrame.svelte');
  assert.ok(compile(frame,{filename:'AdminFrame.svelte',generate:'server'}).js.code.length>100);
  assert.match(frame,/data-testid="admin-first-team-navigation"/);
  assert.match(frame,/data-testid="admin-academy-navigation"/);
  assert.match(frame,/\{#if firstTeamGroups \|\| firstTeamTrials \|\| liveIds\.has\('published_fixtures'\)\}/);
  assert.match(frame,/linksFor\('football',\['published_fixtures'\]\)/);
  assert.match(frame,/\{#if academyGroups \|\| academyCoachTools \|\| academyDrills \|\| academyMethodology\}/);
  assert.match(groups,/grantedAssignments\.filter\(org=>org\.id===routeOwner\)/);
  assert.match(territories,/grantedOwners\.filter\(id=>id===routeOwner\)/);
  assert.match(groups,/routeOwner===null\?assignments\.find/);
});
