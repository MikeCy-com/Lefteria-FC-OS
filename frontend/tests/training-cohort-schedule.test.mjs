import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validCohortScheduleStatus} from '../src/lib/admin/training-cohort-schedule.ts';
test('exact scheduling status contains no private learner data',()=>{
 const status={status:'available',release_revision:1,approval:'approved',eligible:true,evaluated_today:true};
 assert.equal(validCohortScheduleStatus(status),true);
 assert.equal(validCohortScheduleStatus({status:'unavailable',release_revision:0,approval:'not_approved',eligible:false,evaluated_today:false}),true);
 for(const raw of [null,{...status,approval:'revoked'},{...status,release_revision:-1},{...status,learner_id:'private'},{...status,evaluated_today:1},{...status,status:'unavailable'}])
   assert.equal(validCohortScheduleStatus(raw),false);
});
test('schedule settings require explicit revision-bound decision and show daily result',()=>{
 const read=p=>readFileSync(new URL('../src/lib/admin/'+p,import.meta.url),'utf8');
 const panel=read('AdminTrainingCohortSchedule.svelte');
 assert.ok(compile(panel,{filename:'AdminTrainingCohortSchedule.svelte',generate:'server'}).js.code.length>100);
 assert.ok(read('AdminTrainingReview.svelte').includes('<AdminTrainingCohortSchedule/>'));
 for(const expected of ['window.confirm(', 'release_revision:prior?.release_revision','validReleaseApproval(reference.trim())','request?.abort()','current.evaluated_today','current.eligible',"'X-Lefteria-Admin':'1'"])assert.ok(panel.includes(expected),expected);
});
