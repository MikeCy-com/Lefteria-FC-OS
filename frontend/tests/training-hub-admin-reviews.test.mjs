import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=path=>readFileSync(new URL(path,import.meta.url),'utf8');
test('Training Hub reviews are restricted to the Academy Super Admin and require an explicit case',()=>{
  const page=read('../src/routes/admin/hub/+page.svelte');
  const component=read('../src/lib/admin/AdminTrainingReview.svelte');
  const endpoint=read('../../backend/src/LefteriaFc.Api/Hub/AdminTrainingReviewEndpoints.cs');
  const sql=read('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261202070000_TrainingHubAdminReviewBoundary.cs');
  assert.doesNotThrow(()=>compile(component,{filename:'AdminTrainingReview.svelte',generate:'server'}));
  assert.ok(page.includes("organization==='lefteria_fc_academy'&&$auth.session.user.role==='super_admin'"));
  assert.ok(page.includes('<AdminTrainingReview/>'));
  assert.ok(component.includes("operation:'availability'"));
  assert.ok(component.includes("X-Lefteria-Admin"));
  assert.ok(component.includes('bind:checked={attested}'));
  assert.ok(component.includes('fingerprint:prior?.fingerprint'));
  assert.ok(endpoint.includes('RequireAuthorization(WebAdminServices.Policy)'));
  assert.ok(endpoint.includes('TrainingHub:AdminReviewEnabled'));
  assert.ok(endpoint.includes('session.User.Role!="super_admin"'));
  assert.ok(sql.includes('hub.training_review_release'));
  assert.ok(sql.includes("v_admin_role<>'super_admin'"));
  assert.ok(sql.includes("IF NOT v_enabled"));
  assert.ok(sql.includes("'reviewed_guardian'"));
  assert.ok(sql.includes('hub.admin_review_training_legacy'));
  assert.ok(!sql.includes('INSERT INTO hub.training_review_release'));
  assert.ok(!component.includes('type="file"'));
  assert.ok(component.includes("operation:'select_learner'"));
  assert.ok(component.includes("lookup_value:lookupValue.trim()"));
  assert.ok(component.includes("data.role!==requestedRole"));
  assert.ok(endpoint.includes("hub.admin_select_training_learner"));
  const selection=read('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261202111000_TrainingHubLearnerSelection.cs');
  assert.ok(selection.includes("hub.resolve_training_learner_candidate"));
  assert.ok(selection.includes("hub.admin_training_review(_digest,'availability'"));
  assert.ok(selection.includes("p.id=_lookup"));
  assert.ok(selection.includes("i.normalized_phone=_lookup"));
  assert.ok(!selection.includes("ILIKE"));
});


test('Training Hub age policy preserves separate preparation and approval controls',()=>{
  const policy=read('../src/lib/admin/AdminTrainingAgePolicy.svelte');
  const review=read('../src/lib/admin/AdminTrainingReview.svelte');
  const endpoint=read('../../backend/src/LefteriaFc.Api/Hub/AdminTrainingReviewEndpoints.cs');
  const sql=read('../../backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261202140000_TrainingHubAgePolicyManagement.cs');
  assert.doesNotThrow(()=>compile(policy,{filename:'AdminTrainingAgePolicy.svelte',generate:'server'}));
  assert.ok(review.includes('<AdminTrainingAgePolicy {request} onChanged={resetSubject}/>'));
  assert.ok(policy.includes('expected_active_version:active'));
  assert.ok(policy.includes('current.can_approve'));
  assert.ok(policy.includes('fan_case_reference:fanApproval.trim()'));
  assert.ok(policy.includes('bands.length===13'));
  assert.ok(endpoint.includes('hub.admin_manage_training_age_policy'));
  assert.ok(sql.includes('v_preparer=v_actor'));
  assert.ok(sql.includes('_expected_active<>v_active'));
  assert.ok(sql.includes('academy_intake.reject_evidence_mutation()'));
  assert.ok(sql.includes('VALUES(v_version,_start,_end,_reference,v_actor,false,_fan)'));
  assert.ok(!sql.includes('INSERT INTO hub.training_review_release'));
});
