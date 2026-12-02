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
});
