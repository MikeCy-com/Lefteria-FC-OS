import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {inlineDrillRole,matchingInlineDrill} from '../src/lib/admin/inline-drill-creation.ts';
const form={title:'Passing',category:'technical',age_band:'all',duration_minutes:15,objective:'First touch',instructions:'Pass and move'};
const draft={...form,id:'12345678-1234-1234-1234-123456789abc',organization_id:'lefteria_fc_academy',status:'draft',version:1};
test('only Academy Super Admin and assigned coach can create inline',()=>{
  assert.equal(inlineDrillRole('super_admin',['*:*'],true),'admin');
  assert.equal(inlineDrillRole('coach',['training:write_assigned'],true),'coach');
  assert.equal(inlineDrillRole('manager',['training:write'],true),null);
  assert.equal(inlineDrillRole('coach',['training:read_assigned'],true),null);
  assert.equal(inlineDrillRole('super_admin',['*:*'],false),null);
});
test('draft and approved drill responses must match exact version and content',()=>{
  assert.equal(matchingInlineDrill(draft,form,'draft'),true);
  assert.equal(matchingInlineDrill({...draft,status:'approved',version:2},form,'approved',draft),true);
  assert.equal(matchingInlineDrill({...draft,status:'approved',version:3},form,'approved',draft),false);
  assert.equal(matchingInlineDrill({...draft,title:'Different'},form,'draft'),false);
  assert.equal(matchingInlineDrill({...draft,status:'approved',version:2,id:'12345678-1234-1234-1234-123456789abd'},form,'approved',draft),false);
});
test('inline editor uses protected existing APIs and requires explicit approval before adding',()=>{
  const read=p=>readFileSync(new URL('../src/lib/admin/'+p,import.meta.url),'utf8');
  const panel=read('AdminInlineDrillCreate.svelte'),builder=read('AdminTrainingDrillBuilder.svelte');
  for(const [name,source] of [['panel',panel],['builder',builder]])assert.ok(compile(source,{filename:name+'.svelte',generate:'server'}).js.code.length>100);
  assert.ok(panel.includes("fetch('/api/admin/academy/drills'+suffix"));
  assert.match(panel,/'X-Lefteria-Admin':'1'/);
  assert.match(panel,/action:'approve',expected_version:previous.version/);
  assert.ok(panel.includes("approve&&previous?'/'+encodeURIComponent(previous.id):owner==='coach'?'/proposals':''"));
  assert.match(panel,/if\(approve\)\{reset\(\);open=false;onApproved\(raw\)/);
  assert.match(panel,/matchingInlineDrill\(raw,body/);
  assert.match(builder,/<AdminInlineDrillCreate \{actor\}/);
  assert.match(builder,/onApproved=\{add\}/);
  assert.match(builder,/running\|\|inlineBusy/);
});
