import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {reviewedHiddenMobileEntries} from '../../deploy/preview/generate-edge.mjs';
const read=p=>readFileSync(new URL(p,import.meta.url),'utf8');
test('only exact private Football IQ routes are exposed in preview edge',()=>{
 const entries=reviewedHiddenMobileEntries.filter(([,path])=>path.includes('/football-iq/'));
 assert.deepEqual(entries,[['post','/api/mobile/hub/football-iq/passing'],['post','/api/mobile/hub/football-iq/passing/submit'],['get','/api/mobile/hub/football-iq/passing/history'],['get','/api/mobile/hub/football-iq/passing/recommendation'],['get','/api/mobile/hub/football-iq/passing/material'],['post','/api/mobile/hub/football-iq/passing/cohort-demand']]);
});
test('weekly journey mounts an authorized game for the exact current unit and suspends normal lesson refresh',()=>{
 const journey=read('../src/lib/mobile/components/MobileTrainingJourney.svelte');
 const game=read('../src/lib/mobile/components/MobileFootballIqJourney.svelte');
 const controller=read('../src/lib/mobile/controller.ts');
 for(const expected of ['gameNow>=Date.parse(unit.clock.practice_at)','{#if gameOpen&&unit}','unit.assignment_id+\':\'+unit.unit_version_id','!busy&&!gameOpen','onClose={closeGame}'])
   assert.ok(journey.includes(expected),expected);
 for(const expected of ['session=controller.passingGameSession()','crypto.randomUUID()','if(!requestId)','{#key run.run_id}','capability.isCurrent()','request.run_id!==current.run_id','operation:\'read\'','document.visibilityState','controller.subscribe','window.clearInterval'])
   assert.ok(game.includes(expected),expected);
 for(const expected of ['token===sessionToken&&revision===sessionRevision',"chatRequest('/api/mobile/hub/football-iq/passing','POST',request)","chatRequest('/api/mobile/hub/football-iq/passing/submit','POST',request)",'validPassingGame(data,request)'])
   assert.ok(controller.includes(expected),expected);
 for(const forbidden of ['localStorage','sessionStorage','{@html','fetch('])assert.ok(!game.includes(forbidden),forbidden);
});

test('cohort demand is bodyless, session-bound, throttled and non-blocking',()=>{
 const controller=read('../src/lib/mobile/controller.ts');
 const panel=read('../src/lib/mobile/components/MobileFootballIqRecommendation.svelte');
 assert.ok(controller.includes("if(current?.role!=='player'||!isCurrent())return;"));
 assert.ok(controller.includes('cohortSignalRevision===sessionRevision&&time<cohortSignalAfter'));
 assert.ok(controller.includes('cohortSignalAfter=time+15*60*1000'));
 assert.ok(controller.includes("chatRequest('/api/mobile/hub/football-iq/passing/cohort-demand','POST')"));
 assert.ok(panel.indexOf('if(!matchesPractice(data,assignmentId,unitVersionId))')<panel.indexOf('void capability.signalCohortDemand();'));
 assert.ok(!panel.includes('await capability.signalCohortDemand()'));
});
