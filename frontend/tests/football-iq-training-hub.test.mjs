import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {reviewedHiddenMobileEntries} from '../../deploy/preview/generate-edge.mjs';
const read=p=>readFileSync(new URL(p,import.meta.url),'utf8');
test('only exact private Football IQ routes are exposed in preview edge',()=>{
 const entries=reviewedHiddenMobileEntries.filter(([,path])=>path.includes('/football-iq/'));
 assert.deepEqual(entries,[['post','/api/mobile/hub/football-iq/passing'],['post','/api/mobile/hub/football-iq/passing/submit'],['get','/api/mobile/hub/football-iq/passing/history'],['get','/api/mobile/hub/football-iq/passing/recommendation'],['get','/api/mobile/hub/football-iq/passing/material'],['get','/api/mobile/hub/football-iq/passing/material/availability'],['get','/api/mobile/hub/football-iq/passing/material/acknowledgment'],['post','/api/mobile/hub/football-iq/passing/material/acknowledgment'],['post','/api/mobile/hub/football-iq/passing/material/push-preference'],['post','/api/mobile/hub/football-iq/passing/material/push-quiet-hours'],['post','/api/mobile/hub/football-iq/passing/material/fan-push-device'],['post','/api/mobile/hub/football-iq/passing/material/fan-push-quiet-hours'],['get','/api/mobile/hub/football-iq/passing/material/fan-push-config'],['post','/api/mobile/hub/football-iq/passing/cohort-demand']]);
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

test('material availability is private and full body is opened separately',()=>{
 const panel=read('../src/lib/mobile/components/MobileFootballIqRecommendation.svelte');
 const controller=read('../src/lib/mobile/controller.ts');
 const api=read('../../backend/src/LefteriaFc.Api/Hub/MobilePassingMaterialEndpoints.cs');
 assert.ok(panel.includes('if(!read&&!previousArticle)'));
 assert.ok(panel.indexOf('await capability.materialAvailability()')<panel.indexOf('await capability.material()'));
 assert.ok(panel.includes('data-testid="football-iq-material-notice"'));
 assert.ok(controller.includes("chatRequest('/api/mobile/hub/football-iq/passing/material/availability','GET')"));
 assert.ok(api.includes('availabilityOnly:true'));
 assert.ok(api.includes('.Where(p=>p.Name!="body")'));
 assert.ok(api.includes('private, no-store'));
 assert.ok(api.includes('RequireAuthorization(IdentityServices.Policy)'));
});

test('material acknowledgment uses exact private revision and bounded explicit write',()=>{
 const api=read('../../backend/src/LefteriaFc.Api/Hub/MobilePassingMaterialEndpoints.cs');
 const grants=read('../../ops/postgres/identity-app-grants.sql');
 assert.ok(api.includes('const int limit=256'));
 assert.ok(api.includes('e.EnumerateObject().Count()!=3'));
 assert.ok(api.includes('target.RevisionId==revision'));
 assert.ok(api.includes('target is null?"read":"acknowledge"'));
 assert.ok(api.includes('hub.mobile_training_passing_material_acknowledgment'));
 assert.ok(api.includes('MapPost("/api/mobile/hub/football-iq/passing/material/acknowledgment"'));
 assert.ok(grants.includes('hub.mobile_training_passing_material_acknowledgment(uuid,bigint,uuid,text,text,timestamptz,text,uuid,uuid,uuid)'));
});

test('educational push preference is separate and uses only the owned browser hash',()=>{
 const api=read('../../backend/src/LefteriaFc.Api/Hub/MobilePassingMaterialEndpoints.cs');
 const panel=read('../src/lib/mobile/components/MobileTrainingPushPreference.svelte');
 const controller=read('../src/lib/mobile/controller.ts');
 assert.ok(api.includes('TrainingHub:MaterialPushPreferenceEnabled'));
 assert.ok(api.includes('actor.Role!=MobileRole.Player'));
 assert.ok(api.includes('const int limit=160'));
 assert.ok(panel.includes("crypto.subtle.digest('SHA-256'"));
 assert.ok(panel.includes('capability.isCurrent()'));
 assert.ok(!panel.includes('requestPermission'));
 assert.ok(!panel.includes('enableBrowserPush'));
 assert.ok(controller.includes('{endpoint_hash:hash,enabled}'));
});

test('paid fan registration uses isolated private exact ingress and trusted URI policy',()=>{
 const api=read('../../backend/src/LefteriaFc.Api/Hub/MobilePassingMaterialEndpoints.cs');
 const grants=read('../../ops/postgres/identity-app-grants.sql');
 assert.ok(api.includes('TrainingHub:FanMaterialPushRegistrationEnabled'));
 assert.ok(api.includes('actor.Role!=MobileRole.Fan'));
 assert.ok(api.includes('const int limit=2400'));
 assert.ok(api.includes('WebPushEndpointPolicy.TryEndpoint(url,out _)'));
 assert.ok(api.includes('SHA256.HashData(Encoding.UTF8.GetBytes(url))'));
 assert.ok(api.includes('hub.mobile_training_fan_material_push_registration'));
 assert.ok(grants.includes('hub.mobile_training_fan_material_push_registration(uuid,bigint,uuid,text,text,timestamptz,text,boolean,text)'));
});

test('fan educational service worker and preference remain isolated from club announcements',()=>{
 const api=read('../../backend/src/LefteriaFc.Api/Hub/MobilePassingMaterialEndpoints.cs');
 const panel=read('../src/lib/mobile/components/MobileFanTrainingPushPreference.svelte');
 const helper=read('../src/lib/mobile/web-push.ts');
 const worker=read('../static/mobile/education-push/push-service-worker.js');
 assert.ok(api.includes('FanPushConfigAsync'));
 assert.ok(api.includes('current.Status!="enrolled"'));
 assert.ok(helper.includes("EDUCATIONAL_PUSH_SCOPE='/mobile/education-push/'"));
 assert.ok(helper.includes('reg?.scope===new URL(EDUCATIONAL_PUSH_SCOPE'));
 assert.ok(panel.includes('onclick={()=>void change(true)}'));
 assert.ok(panel.includes('fanMaterialPushDevice(hash,false,null)'));
 assert.ok(panel.includes('capability.isCurrent()'));
 assert.ok(!worker.includes('event.data'));
 assert.ok(!worker.includes('fetch('));
 assert.ok(!worker.includes('localStorage'));
 assert.ok(worker.includes('/app?tab=traininghub'));
 assert.ok(!worker.includes('tab=notifications'));
});
