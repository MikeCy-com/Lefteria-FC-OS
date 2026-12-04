import test from 'node:test';
import assert from 'node:assert/strict';
import {validEducationalRelease,validReleaseApproval} from '../src/lib/admin/training-educational-release.ts';
test('release state requires exact bounded server projection',()=>{
  const valid={status:'available',revision:2,adult_enabled:true,guardian_enabled:false};
  assert.equal(validEducationalRelease(valid),true);
  assert.equal(validEducationalRelease({status:'unavailable',revision:0,adult_enabled:false,guardian_enabled:false}),true);
  for(const raw of [null,{...valid,actor_id:'private'},{...valid,revision:-1},{...valid,revision:0.5},
    {...valid,revision:2147483647},{...valid,adult_enabled:'true'},{...valid,status:'unavailable'}])
    assert.equal(validEducationalRelease(raw),false);
});
test('release requires a real nonzero approval UUID shape',()=>{
  assert.equal(validReleaseApproval('11111111-2222-4333-8444-555555555555'),true);
  for(const value of ['','approved','00000000-0000-0000-0000-000000000000'])assert.equal(validReleaseApproval(value),false);
});
