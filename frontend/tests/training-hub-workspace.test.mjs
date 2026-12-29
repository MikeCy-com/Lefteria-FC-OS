import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {validTrainingEnrollment} from '../src/lib/mobile/training-enrollment.ts';
import {footVersTab} from '../src/lib/mobile/footvers/client.ts';
import {allowedTabs,clubPrimaryTabs,clubTab,normalizeTab,primaryTabs} from '../src/lib/mobile/navigation.ts';
import {isGuestPublicTab} from '../src/lib/mobile/guest-navigation.ts';
import {mobileSectionGroups} from '../src/lib/mobile/section-directory.ts';

const sample={status:'enrolled',created:false,learner_id:'12345678-1234-1234-1234-123456789012',
  started_at:'2026-12-02T12:00:00+00:00',policy_version:1,age_band:'U10',
  verified_position:'all',classification_changed:false};
test('training enrollment response validates server classification, role and start semantics',()=>{
  assert.equal(validTrainingEnrollment(sample,'player'),true);
  assert.equal(validTrainingEnrollment(sample,'fan'),true);
  assert.equal(validTrainingEnrollment({...sample,verified_position:'winger'},'player'),true);
  assert.equal(validTrainingEnrollment({...sample,verified_position:'winger'},'fan'),false);
  assert.equal(validTrainingEnrollment({...sample,created:true},'player'),false);
  assert.equal(validTrainingEnrollment({...sample,created:true},'player',true),true);
  assert.equal(validTrainingEnrollment({status:'not_started',created:false},'player'),true);
  assert.equal(validTrainingEnrollment({status:'not_started',created:false},'fan',true),false);
  assert.equal(validTrainingEnrollment({status:'legacy_review_required',created:false},'fan',true),true);
  assert.equal(validTrainingEnrollment({status:'legacy_review_required',created:false,learner_id:sample.learner_id},'player'),false);
  for(const item of [{...sample,learner_id:'00000000-0000-0000-0000-000000000000'},
    {...sample,age_band:'U20'},{...sample,policy_version:0},{...sample,started_at:'today'},
    {...sample,classification_changed:null},{...sample,answer_key:1},null,[],{}])
    assert.equal(validTrainingEnrollment(item,'player'),false);
});
test('Training Hub stays private and primary for club players and fans, outside FootVers',()=>{
  for(const role of ['player','fan']){
    assert.ok(allowedTabs(role).includes('traininghub'));
    assert.equal(normalizeTab('traininghub',role),'traininghub');
  }
  for(const role of ['player','fan']) assert.ok(clubPrimaryTabs(role).includes('traininghub'));
  assert.ok(clubTab('traininghub'));
  assert.equal(footVersTab('traininghub'),false);
  assert.ok(primaryTabs('player').includes('traininghub'));
  assert.ok(!primaryTabs('fan').includes('traininghub'));
  for(const role of ['parent','coach','management'])
    assert.equal(normalizeTab('traininghub',role),'home');
  assert.equal(isGuestPublicTab('traininghub'),false);
  assert.ok(primaryTabs('fan').includes('gamehub'));
});
test('entry waits for server enrollment and does not start legacy lesson or quiz clocks',()=>{
  const read=path=>readFileSync(new URL(path,import.meta.url),'utf8');
  const workspace=read('../src/lib/mobile/components/MobileTrainingHub.svelte');
  const controller=read('../src/lib/mobile/controller.ts');
  const route=read('../src/routes/app/[...path]/+page.svelte');
  assert.ok(workspace.includes('{#if enrollment}'));
  assert.ok(workspace.includes('controller.trainingEnrollment(start)'));
  assert.ok(workspace.includes('onclick={()=>void refresh(true)}'));
  assert.ok(workspace.includes('document.visibilityState'));
  assert.ok(workspace.includes('epoch!==id'));
  assert.ok(!workspace.includes('enrollPersonalLessonSchedule'));
  assert.ok(!workspace.includes('enrollFanWeeklyLessonDelivery'));
  assert.ok(!workspace.includes('startPlayerWeeklyQuiz'));
  assert.ok(controller.includes("chatRequest('/api/mobile/hub/training-enrollment'+(start?'/start':''),start?'POST':'GET')"));
  assert.ok(route.includes("activeTab==='traininghub'&&(role==='player'||role==='fan')"));
  assert.match(route,/desktopNavigation = new MediaQuery\('\(min-width: 1024px\)'\)/);
  assert.match(route,/\{#if data\.playerXOrigin&&\(role==='player'\|\|role==='fan'\)\}\s*<PlayerXEntry \{role\} origin=\{data\.playerXOrigin\}\/>\s*\{:else if role==='player'&&academyAgePathway\}\s*<MobileAcademyAgePathwayGate \{controller\} compact=\{true\} scopeCurrent=\{\(\)=>academyPathwayScope\('home'\)\} onOpen=\{\(\)=>openTab\('traininghub'\)\}>\s*\{#snippet youth\(\)\}<MobileTrainingHub \{controller\} role="player" compact=\{true\}/);
  assert.match(route,/\{:else if role==='player'\}\s*<MobileTrainingHub \{controller\} \{role\} compact=\{true\}/);
  assert.match(route,/const groups = role \? mobileSectionGroups\(role\) : \[\]/);
  assert.match(route,/tabs:group\.tabs\.filter\(footVers \? footVersTab : clubTab\)/);
  for(const role of ['player','fan']){
    const groups=mobileSectionGroups(role);
    assert.ok(groups.find(group=>group.id==='learning')?.tabs.includes('traininghub'));
    assert.ok(groups.flatMap(group=>group.tabs).every(tab=>allowedTabs(role).includes(tab)));
  }
  assert.ok(route.includes('MobilePlayerWeeklyQuiz {controller}'));
});

test('classroom readiness exposes only bounded topic/language counts for enrolled current classification',()=>{
  const room={topic:'passing',locale:'el',reviewed_lessons:2};
  assert.equal(validTrainingEnrollment({...sample,classrooms:[room]},'player'),true);
  assert.equal(validTrainingEnrollment({...sample,classrooms:[room]},'fan'),true);
  assert.equal(validTrainingEnrollment({...sample,classrooms:[]},'player'),true);
  assert.equal(validTrainingEnrollment({...sample,classification_changed:true,classrooms:[room]},'player'),false);
  assert.equal(validTrainingEnrollment({...sample,created:true,classrooms:[room]},'player',true),false);
  assert.equal(validTrainingEnrollment({status:'not_started',created:false,classrooms:[room]},'player'),false);
  for(const rows of [[room,room],[{...room,reviewed_lessons:0}],[{...room,locale:'fr'}],
    [{...room,body:'unreleased'}],[{...room,topic:'unknown'}]])
    assert.equal(validTrainingEnrollment({...sample,classrooms:rows},'player'),false);
});
test('age-band approval is explicit and version-bound; workspace does not release lesson bodies',()=>{
  const read=path=>readFileSync(new URL(path,import.meta.url),'utf8');
  const review=read('../src/lib/admin/AdminTrainingLessonBand.svelte');
  const sql=read('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261202163000_TrainingHubReviewedLessonBands.cs');
  assert.ok(review.includes('revision_id:selected.revision_id'));
  assert.ok(review.includes('decision_version:selected.decision_version'));
  assert.ok(review.includes('attested:true'));
  assert.ok(sql.includes('c.version=e.content_version'));
  assert.ok(sql.includes('newer.revision>r.revision'));
  assert.ok(sql.includes("e.action='approved'"));
  assert.ok(sql.includes('hub.read_training_enrollment(_sid,_generation,_identity,_phone,_role,_expires)'));
  const workspace=sql.slice(sql.indexOf('CREATE FUNCTION hub.read_training_workspace'));
  assert.ok(!workspace.includes('body_text'));
  assert.ok(!workspace.includes('INSERT INTO'));
});

test('curriculum editor uses reviewed source inspection, exact optimistic version and separate admin authority',()=>{
  const read=path=>readFileSync(new URL(path,import.meta.url),'utf8');
  const editor=read('../src/lib/admin/AdminTrainingCurriculum.svelte');
  const parent=read('../src/lib/admin/AdminTrainingReview.svelte');
  const sql=read('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261202210000_TrainingHubCurriculumEditor.cs');
  assert.ok(parent.includes('<AdminTrainingCurriculum {request}/>'));
  assert.ok(editor.includes("operation:'unit_inspect'"));
  assert.ok(editor.includes('unit_version:expected'));
  assert.ok(editor.includes('decision_version:selected.lesson_decision_version'));
  assert.ok(editor.includes('fingerprint:selected.fingerprint'));
  assert.ok(editor.includes('attested:true'));
  assert.ok(sql.includes('hub.admin_review_training_unit(_digest,_operation'));
  assert.ok(sql.includes("v_role<>'super_admin'"));
  assert.ok(sql.includes('LIMIT 50'));
  assert.ok(sql.includes('hub.training_quiz_fingerprint(_quiz)'));
});
