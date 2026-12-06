import test from 'node:test';
import assert from 'node:assert/strict';
import {parseGuardianLearningSummary} from '../src/lib/mobile/guardian-learning-summary.ts';

test('Guardian progress accepts only the authorized minimal projection', ()=>{
  for(const status of ['not_started','on_hold']){
    assert.deepEqual(parseGuardianLearningSummary({status}),{status});
    assert.equal(parseGuardianLearningSummary({status,unit_number:1}),null);
  }
  const available={status:'available',unit_number:4,lesson_completed:true,assessment_completed:false};
  for(const unit_number of [1,4,520])assert.deepEqual(parseGuardianLearningSummary({...available,unit_number}),{...available,unit_number});
  for(const patch of [{unit_number:0},{unit_number:521},{unit_number:1.5},{unit_number:'4'},
    {lesson_completed:1},{assessment_completed:null},{score:3},{player_id:'foreign'},
    {lesson_body:'raw content'},{status:'unavailable'}])
    assert.equal(parseGuardianLearningSummary({...available,...patch}),null);
  for(const invalid of [null,[],true,{},Object.create({status:'on_hold'})])
    assert.equal(parseGuardianLearningSummary(invalid),null);
});
