import test from 'node:test';
import assert from 'node:assert/strict';
import {educationalCatalog} from '../src/lib/mobile/training-achievements.ts';
import {validEducationalCelebrations,nextEducationalGoal} from '../src/lib/mobile/training-educational-celebrations.ts';
const queue=pending=>({status:'available',catalog_version:1,pending});
test('celebration queue accepts only ordered, unique educational codes',()=>{
  assert.equal(validEducationalCelebrations(queue([])),true);
  assert.equal(validEducationalCelebrations(queue(['first_lesson','football_iq_scholar'])),true);
  for(const raw of [null,[],queue(['mvp']),queue(['first_assessment','first_lesson']),
    queue(['first_lesson','first_lesson']),{...queue([]),learner_id:'private'},
    {...queue([]),catalog_version:2}])assert.equal(validEducationalCelebrations(raw),false);
  assert.equal(validEducationalCelebrations(queue(['first_lesson']),'first_lesson'),false);
});
test('next learning goal is derived from the verified collection, not sporting results',()=>{
  const collection=earned=>({status:'available',catalog_version:1,items:educationalCatalog.map((b,i)=>({
    code:b.code,target:b.target,earned:i<earned,progress:i<earned?b.target:0
  }))});
  assert.equal(nextEducationalGoal(collection(0)).code,'first_lesson');
  assert.equal(nextEducationalGoal(collection(1)).code,'first_assessment');
  assert.equal(nextEducationalGoal(collection(7)),null);
});
