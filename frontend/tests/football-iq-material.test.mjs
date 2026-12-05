import test from 'node:test';
import assert from 'node:assert/strict';
import {validPassingMaterial,matchesMaterial,sameMaterial,passingMaterialPreview,matchesMaterialPreview,validPassingMaterialAvailability,availabilityPreview,validMaterialAcknowledgment,acknowledgmentTarget,acknowledgedFor} from '../src/lib/mobile/football-iq-material.ts';
const id=n=>'11111111-1111-4111-8111-'+String(n).padStart(12,'0');
const p={status:'optional_practice',policy_version:1,focus:'passing_decisions',assignment_id:id(1),unit_version_id:id(2),scenario_version_id:id(3)};
const r={...p,status:'optional_material',content_id:id(4),revision_id:id(5),title:'Fixture approved article',body:'Look up and check the free passing lanes. '.repeat(4)};
test('exact material shape, bounds and recommendation match',()=>{
 assert.ok(validPassingMaterial(r));assert.ok(matchesMaterial(r,p));assert.ok(sameMaterial(r,{...r}));
 assert.ok(validPassingMaterial({status:'no_material',policy_version:1}));
 for(const change of [{focus:'passing_execution'},{assignment_id:id(6)},{unit_version_id:id(6)},{scenario_version_id:id(6)}])
  assert.equal(matchesMaterial({...r,...change},p),false);
 for(const change of [{revision_id:id(6)},{content_id:id(6)},{body:r.body+'x'}])
  assert.equal(sameMaterial(r,{...r,...change}),false);
});
test('rejects unexpected fields and unsafe text',()=>{
 for(const bad of [{...r,learner_id:id(7)},{...r,policy_version:2},{...r,title:'<script>'},
  {...r,body:'x'.repeat(6001)},{...r,body:'short'},{...r,revision_id:'00000000-0000-0000-0000-000000000000'},
  {status:'no_material',policy_version:1,title:r.title},null,[]])assert.equal(validPassingMaterial(bad),false);
});

test('availability exposes only current matching approved article metadata',()=>{
 const preview=passingMaterialPreview(r,p);
 assert.deepEqual(preview,{content_id:r.content_id,revision_id:r.revision_id,title:r.title});
 assert.equal(Object.hasOwn(preview,'body'),false);
 assert.equal(passingMaterialPreview({status:'no_material',policy_version:1},p),null);
 assert.equal(passingMaterialPreview(null,p),null);
 for(const change of [{focus:'passing_execution'},{assignment_id:id(6)},{unit_version_id:id(6)},{scenario_version_id:id(6)}])
   assert.equal(passingMaterialPreview({...r,...change},p),null);
 assert.ok(matchesMaterialPreview(preview,r));
 for(const change of [{revision_id:id(6)},{content_id:id(6)},{title:'Another approved article'}])
   assert.equal(matchesMaterialPreview(preview,{...r,...change}),false);
});

test('private material notice excludes body and matches exact active practice',()=>{
 const {body,...available}=r;
 assert.ok(validPassingMaterialAvailability(available));
 assert.ok(validPassingMaterialAvailability({status:'no_material',policy_version:1}));
 assert.equal(validPassingMaterialAvailability(r),false);
 assert.equal(validPassingMaterialAvailability({...available,learner_id:id(7)}),false);
 assert.equal(validPassingMaterialAvailability({...available,title:'<script>'}),false);
 assert.deepEqual(availabilityPreview(available,p),passingMaterialPreview(r,p));
 assert.equal(availabilityPreview({...available,assignment_id:id(7)},p),null);
 assert.equal(availabilityPreview({status:'no_material',policy_version:1},p),null);
});

test('only exact current revision can confirm an acknowledgment',()=>{
 const target=acknowledgmentTarget(p,r.revision_id);
 const receipt={status:'available',...target,acknowledged:true};
 assert.ok(validMaterialAcknowledgment(receipt));
 assert.ok(validMaterialAcknowledgment({status:'no_material'}));
 assert.equal(acknowledgedFor(receipt,target),true);
 assert.equal(acknowledgedFor({...receipt,acknowledged:false},target),false);
 for(const change of [{assignment_id:id(7)},{unit_version_id:id(7)},{revision_id:id(7)}])
   assert.equal(acknowledgedFor({...receipt,...change},target),null);
 assert.equal(acknowledgedFor(null,target),null);
 assert.equal(acknowledgedFor({status:'no_material'},target),null);
 for(const bad of [{...receipt,acknowledged:'true'},{...receipt,body:r.body},{...receipt,revision_id:null},null,[]])
   assert.equal(validMaterialAcknowledgment(bad),false);
});
