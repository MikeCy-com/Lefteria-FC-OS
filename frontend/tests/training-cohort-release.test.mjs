import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validCohortRelease,validReleaseApproval} from '../src/lib/admin/training-cohort-release.ts';
test('AI cohort release decoder accepts exact separate revision and decision',()=>{
  assert.equal(validCohortRelease({status:'available',revision:1,enabled:true}),true);
  assert.equal(validCohortRelease({status:'unavailable',revision:0,enabled:false}),true);
  for(const raw of [null,{status:'available',revision:1,enabled:'true'},{status:'available',revision:-1,enabled:false},
    {status:'unavailable',revision:1,enabled:false},{status:'unavailable',revision:0,enabled:true},
    {status:'available',revision:1,enabled:true,guardian_enabled:true}])
    assert.equal(validCohortRelease(raw),false);
  assert.equal(validReleaseApproval('00000000-0000-0000-0000-000000000000'),false);
});
test('AI cohort release control is separate and requires explicit approval before save',()=>{
  const read=p=>readFileSync(new URL('../src/lib/admin/'+p,import.meta.url),'utf8');
  const panel=read('AdminTrainingCohortRelease.svelte');
  assert.ok(compile(panel,{filename:'AdminTrainingCohortRelease.svelte',generate:'server'}).js.code.length>100);
  assert.ok(read('AdminTrainingReview.svelte').includes('<AdminTrainingCohortRelease/>'));
  assert.ok(panel.includes('/api/admin/hub/training-cohort-release'));
  assert.ok(panel.includes('expected_revision:prior.revision'));
  assert.ok(panel.includes('changed&&attested&&validReleaseApproval'));
  assert.ok(panel.includes('data.revision!==prior.revision+1'));
  assert.ok(panel.includes("function stopDraft(){enabled=false;resetApproval();}"));
  assert.ok(panel.includes("'X-Lefteria-Admin':'1'"));
});
