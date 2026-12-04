import test from 'node:test';
import assert from 'node:assert/strict';
import {validGuardianShareConsent,validGuardianEarnedBadges} from '../src/lib/mobile/training-guardian-share.ts';
test('guardian consent projection accepts only versioned exact decisions',()=>{
  assert.equal(validGuardianShareConsent({status:'not_granted',revision:0,policy_version:1}),true);
  assert.equal(validGuardianShareConsent({status:'granted',revision:3,policy_version:1}),true);
  for(const raw of [null,[],{status:'granted',revision:0,policy_version:1},
    {status:'granted',revision:1,policy_version:2},{status:'granted',revision:-1,policy_version:1},
    {status:'granted',revision:0.5,policy_version:1},{status:'granted',revision:2147483647,policy_version:1},
    {status:'granted',revision:1,policy_version:1,player_id:'private'},
    {status:'granted',revision:1,policy_version:1,proof:'private'}])
    assert.equal(validGuardianShareConsent(raw),false);
});

test('guardian export list contains only ordered unique earned educational codes',()=>{
  const list=earned=>({status:'available',catalog_version:1,earned});
  assert.equal(validGuardianEarnedBadges(list([])),true);
  assert.equal(validGuardianEarnedBadges(list(['first_lesson','football_iq_scholar'])),true);
  for(const raw of [null,list(['mvp']),list(['first_lesson','first_lesson']),
    list(['first_assessment','first_lesson']),{...list([]),score:100},{...list([]),player_id:'private'}])
    assert.equal(validGuardianEarnedBadges(raw),false);
});
