import test from 'node:test';
import assert from 'node:assert/strict';
import {canOpenZev,enabledFootVersFeatures,footVersFeatureKeys,projectProbe,zevProjects} from '../src/lib/admin/zev-access.ts';
const actor=(role='super_admin',permissions=['*:*'],ids=['lefteria_fc','lefteria_fc_academy'])=>({
  role,permissions,organizations:ids.map(id=>({id}))
});
test('ZEV is only discoverable by a super admin with both current organization grants',()=>{
  assert.equal(canOpenZev(actor()),true);
  for(const role of ['school_manager','footvers_manager','manager','coach','accountant','editor','cashier','unknown'])
    assert.equal(canOpenZev(actor(role)),false);
  assert.equal(canOpenZev(actor('super_admin',[],['lefteria_fc','lefteria_fc_academy'])),false);
  assert.equal(canOpenZev(actor('super_admin',['*:*'],['lefteria_fc'])),false);
  assert.equal(canOpenZev(actor('super_admin',['*:*'],['lefteria_fc_academy'])),false);
  assert.equal(canOpenZev(null),false);
});
test('FootVers summary validates every feature and revision, not just HTTP success',()=>{
  const flags=Object.fromEntries(footVersFeatureKeys.map(key=>[key,false]));
  assert.equal(enabledFootVersFeatures({revision:1,...flags}),0);
  assert.equal(enabledFootVersFeatures({revision:2,...flags,ads:true,posts:true}),2);
  assert.equal(enabledFootVersFeatures({revision:1,...flags,ads:'true'}),null);
  assert.equal(enabledFootVersFeatures({revision:0,...flags}),null);
  assert.equal(enabledFootVersFeatures({revision:1}),null);
  assert.equal(enabledFootVersFeatures(null),null);
});
test('ZEV never diagnoses failure or success from ambiguous or unauthorized responses',()=>{
  assert.equal(projectProbe(200,true),'verified');
  assert.equal(projectProbe(200,false),'unknown');
  assert.equal(projectProbe(503,false),'unknown');
  for(const status of [0,401,403,404,429,500,503])assert.equal(projectProbe(status,true),'unknown');
});
test('the three project destinations are fixed same-origin staff routes',()=>{
  assert.deepEqual(zevProjects.map(project=>project.id),['club','playerx','footvers']);
  for(const project of zevProjects)for(const link of project.links)
    assert.match(link.href,/^\/(?:admin(?:\/|$)|footvers-admin(?:\?|$))/);
});
