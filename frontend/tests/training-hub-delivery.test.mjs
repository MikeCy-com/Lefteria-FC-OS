import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {validTrainingDelivery} from '../src/lib/mobile/training-delivery.ts';
const id='12345678-1234-1234-1234-123456789012',v='12345678-1234-1234-1234-123456789013';
const date='2026-12-03T08:00:00+00:00';
const page={status:'released',assignment_id:id,unit_version_id:v,unit_number:1,released_at:date,locale:'el',
  objective:'Learn to pass',estimated_minutes:10,lesson:{title:'Passing',body:'Practice the pass.',revision_id:v},
  lesson_completed_at:null,assessment:null,clock:{practice_at:date,quiz_at:date,next_at:date,quiz_ready:false,next_ready:false}};
test('delivery decoder rejects unexpected source fields, answer keys and mismatched assignment',()=>{
  assert.equal(validTrainingDelivery(page,{operation:'read'}),true);
  assert.equal(validTrainingDelivery({...page,lesson_ready_notice:true},{operation:'read'}),true);
  assert.equal(validTrainingDelivery({...page,lesson_ready_notice:false},{operation:'read'}),true);
  assert.equal(validTrainingDelivery({...page,quiz_ready_notice:true},{operation:'read'}),false);
  assert.equal(validTrainingDelivery({...page,quiz_ready_notice:'true'},{operation:'read'}),false);
  assert.equal(validTrainingDelivery({...page,quiz_ready_notice:true,lesson_completed_at:date,clock:{...page.clock,quiz_ready:true}},{operation:'read'}),true);
  assert.equal(validTrainingDelivery({...page,lesson_ready_notice:true,lesson_completed_at:date},{operation:'read'}),false);
  assert.equal(validTrainingDelivery({...page,lesson_ready_notice:{title:'private data'}},{operation:'read'}),false);
  assert.equal(validTrainingDelivery({status:'unit_review_required',lesson_ready_notice:true},{operation:'read'}),false);
  assert.equal(validTrainingDelivery({...page,lesson:{...page.lesson,correct_index:0}},{operation:'read'}),false);
  assert.equal(validTrainingDelivery(page,{operation:'release',locale:'en'}),false);
  assert.equal(validTrainingDelivery(page,{operation:'complete',assignment_id:v,unit_version_id:v}),false);
  assert.equal(validTrainingDelivery({status:'locked'},{operation:'read'}),true);
  assert.equal(validTrainingDelivery({status:'locked',questions:[]},{operation:'read'}),false);
  const req={operation:'assessment',assignment_id:id,unit_version_id:v};
  const questions=[1,2,3].map(i=>({id:'12345678-1234-1234-1234-12345678901'+i,sequence:i,prompt:'Question '+i,choices:['A','B','C','D']}));
  const quiz={status:'ready',assignment_id:id,unit_version_id:v,questions};
  assert.equal(validTrainingDelivery(quiz,req),true);
  assert.equal(validTrainingDelivery({...quiz,questions:questions.map(q=>({...q,correct_index:0}))},req),false);
  assert.equal(validTrainingDelivery({...quiz,questions:[questions[0],questions[0],questions[2]]},req),false);
  assert.equal(validTrainingDelivery(quiz,{operation:'read'}),false);
  assert.equal(validTrainingDelivery({status:'assessed',assignment_id:id,unit_version_id:v,score:0,total:3,submitted_at:date},req),true);
  assert.equal(validTrainingDelivery({status:'assessed',assignment_id:id,unit_version_id:v,score:4,total:3,submitted_at:date},req),false);
});
test('reviewed feedback requires a submit receipt with exactly the submitted questions and grade',()=>{
  const questions=['014','015','016'].map(x=>'12345678-1234-1234-1234-123456789'+x);
  const request={operation:'submit',assignment_id:id,unit_version_id:v,
    answers:questions.map(question_id=>({question_id,selected_index:1}))};
  const receipt={status:'assessed',assignment_id:id,unit_version_id:v,score:2,total:3,submitted_at:date};
  const feedback=questions.map((question_id,i)=>({question_id,sequence:i+1,correct:i!==1,explanation:i===0?'Reviewed α':''}));
  const reviewed={...receipt,feedback};
  assert.equal(validTrainingDelivery(receipt,request),true,'old server remains compatible');
  assert.equal(validTrainingDelivery(reviewed,request),true);
  assert.equal(validTrainingDelivery(reviewed,{...request,operation:'assessment'}),false);
  assert.equal(validTrainingDelivery({...page,assessment:{score:2,total:3,submitted_at:date,feedback}},{operation:'read'}),false);
  assert.equal(validTrainingDelivery({status:'locked',feedback},request),false);
  assert.equal(validTrainingDelivery({...reviewed,score:1},request),false);
  assert.equal(validTrainingDelivery({...reviewed,unit_version_id:id},request),false);
  for(const items of [
    feedback.slice(1),[feedback[0],feedback[0],feedback[2]], [feedback[1],feedback[0],feedback[2]],
    [{...feedback[0],correct_index:1},...feedback.slice(1)],
    [{...feedback[0],explanation:'x'.repeat(4001)},...feedback.slice(1)],
    [{...feedback[0],correct:'true'},...feedback.slice(1)],
    [{...feedback[0],question_id:id},...feedback.slice(1)]
  ])assert.equal(validTrainingDelivery({...reviewed,feedback:items},request),false);
});
test('delivery is a private exact route; independent release gate and current actor fence',()=>{
  const read=p=>readFileSync(new URL(p,import.meta.url),'utf8');
  const sql=read('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261203050000_TrainingHubMobileDeliveryBoundary.cs');
  const api=read('../../backend/src/LefteriaFc.Api/Hub/MobileTrainingDeliveryEndpoints.cs');
  const component=read('../src/lib/mobile/components/MobileTrainingJourney.svelte');
  const controller=read('../src/lib/mobile/controller.ts');
  assert.ok(sql.includes('identity.assert_training_mobile_session'));
  assert.ok(sql.includes('r.singleton AND r.enabled'));
  assert.ok(api.includes('TrainingHubAvailability.CanReadDelivery(configuration,actor.Role)'));
  const availability=read('../../backend/src/LefteriaFc.Api/Hub/MobileTrainingEnrollmentEndpoints.cs');
  assert.ok(availability.includes('CanEnroll(configuration, role) && configuration["TrainingHub:DeliveryEnabled"] == "true"'));
  assert.ok(api.includes('RequireAuthorization(IdentityServices.Policy)'));
  assert.ok(api.includes('ExcludeFromDescription()'));
  assert.ok(component.includes("operation:'submit'"));
  assert.ok(component.includes('unit.clock.next_ready'));
  assert.ok(component.includes('document.visibilityState'));
  assert.ok(!component.includes('localStorage')&&!component.includes('correct_index')&&!component.includes('{@html'));
  assert.ok(controller.includes("chatRequest('/api/mobile/hub/training-delivery','POST',request,request.operation==='submit'"));
  assert.ok(controller.includes("?{'X-Lefteria-Lesson-Notice':'3','X-Lefteria-Assessment-Feedback':'1'}:{'X-Lefteria-Lesson-Notice':'3'}"));
});
