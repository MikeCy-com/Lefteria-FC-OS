import test from 'node:test';
import assert from 'node:assert/strict';
import {validPassingHistory,passingActivity} from '../src/lib/mobile/football-iq-history.ts';
const id='11111111-1111-4111-8111-111111111111';
const sample={scenario_version_id:id,rule_version:1,completed_runs:1,substantial_runs:0,opportunities:1,
 received:0,intercepted:1,decision_points:0,execution_points:0,evidence_status:'insufficient',decision_percent:null,execution_percent:null};
const history=(samples)=>({status:'available',window_days:30,sample_limit:100,samples});
const sufficient={...sample,completed_runs:2,opportunities:8,received:7,intercepted:1,decision_points:9,
 execution_points:14,evidence_status:'sufficient',decision_percent:56,execution_percent:88};
test('history accepts bounded aggregates and insufficient evidence without invented scores',()=>{
 assert.ok(validPassingHistory(history([])));assert.ok(validPassingHistory(history([sample])));
 assert.ok(validPassingHistory(history([sufficient])));
 assert.deepEqual(passingActivity(history([sufficient,{...sample,scenario_version_id:'22222222-2222-4222-8222-222222222222'}])),
 {attempts:3,opportunities:9,received:7});
});
test('history rejects leaked identity, forged scores, invalid aggregates and repeated versions',()=>{
 for(const bad of [{...sample,decision_percent:0},{...sample,received:1},{...sample,learner_id:id},
 {...sufficient,execution_percent:87},{...sufficient,decision_percent:100},{...sample,substantial_runs:1},
 {...sample,execution_points:1},{...sample,scenario_version_id:'00000000-0000-0000-0000-000000000000'}])
   assert.equal(validPassingHistory(history([bad])),false);
 assert.equal(validPassingHistory(history([sample,sample])),false);
 assert.equal(validPassingHistory({...history([]),window_days:31}),false);
 assert.equal(validPassingHistory(history(Array.from({length:101},()=>sample))),false);
});
