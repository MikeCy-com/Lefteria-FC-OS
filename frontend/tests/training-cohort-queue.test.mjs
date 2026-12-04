import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validCohortQueueStatus,cohortStatuses} from '../src/lib/admin/training-cohort-queue.ts';
test('only non-personal cohort status is accepted',()=>{
  for(const status of cohortStatuses)assert.equal(validCohortQueueStatus({status}),true);
  for(const raw of [null,{status:'published'},{status:'queued',count:5},{status:'queued',learner_id:'private'},{status:'queued',brief_id:'private'},[]])
    assert.equal(validCohortQueueStatus(raw),false);
});
test('cohort editorial interface requires explicit confirmation and enum-only request',()=>{
  const read=p=>readFileSync(new URL('../src/lib/admin/'+p,import.meta.url),'utf8');
  const panel=read('AdminTrainingCohortQueue.svelte');
  assert.ok(compile(panel,{filename:'AdminTrainingCohortQueue.svelte',generate:'server'}).js.code.length>100);
  assert.ok(read('AdminTrainingReview.svelte').includes('<AdminTrainingCohortQueue/>'));
  assert.ok(panel.includes('body:JSON.stringify({age_band:band,locale,focus,attested:true})'));
  assert.ok(panel.includes('window.confirm('));
  assert.ok(panel.includes('request?.abort()'));
  assert.ok(panel.includes("'X-Lefteria-Admin':'1'"));
});
