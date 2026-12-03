import test from 'node:test';
import assert from 'node:assert/strict';
import {validPassingRecommendation,matchesPractice,samePractice} from '../src/lib/mobile/football-iq-recommendation.ts';
const id=n=>'11111111-1111-4111-8111-'+String(n).padStart(12,'0');
const r={status:'optional_practice',policy_version:1,focus:'passing_decisions',assignment_id:id(1),unit_version_id:id(2),scenario_version_id:id(3)};
test('exact recommendation projection and approved target match',()=>{
 assert.ok(validPassingRecommendation(r));assert.ok(matchesPractice(r,id(1),id(2)));assert.ok(samePractice(r,{...r}));
 for(const status of ['current_unit_first','no_approved_practice','no_repeated_difficulty']){
  const hold={status,policy_version:1};assert.ok(validPassingRecommendation(hold));assert.equal(matchesPractice(hold,id(1),id(2)),false);
 }
 for(const changed of [{assignment_id:id(4)},{unit_version_id:id(4)},{scenario_version_id:id(4)},{focus:'passing_execution'}])
  assert.equal(samePractice(r,{...r,...changed}),false);
});
test('rejects unknown policy, extra data, missing/zero IDs and unsupported focus',()=>{
 for(const bad of [{...r,policy_version:2},{...r,learner_id:id(4)},{...r,scenario_version_id:null},
 {...r,assignment_id:'00000000-0000-0000-0000-000000000000'},{...r,focus:'fitness'},
 {status:'no_approved_practice',policy_version:1,score:10},null,[]])
 assert.equal(validPassingRecommendation(bad),false);
});
