import test from 'node:test';
import assert from 'node:assert/strict';
import {actionBoard,actionForGoal,actionReceipt,receiptMatches,validActionCommand} from '../src/lib/admin/zev-actions.ts';
const id='11111111-2222-4333-8444-555555555555',at='2026-12-31T12:00:00Z';
const fee=()=>({id,plan_id:null,action:'academy_fee_report',month:'2026-12-01',agent:null,expected_revision:null,created_at:at,
  fees:{currency:'EUR',training:{issued_count:3,cancelled_count:1,cancelled_cents:6000,issued_cents:18000,paid_cents:6000,open_cents:6000,review_cents:6000},
    general:{issued_count:2,issued_cents:10000,collected_cents:4000,outstanding_cents:6000,overdue_count:1}},safety:null,draft:null});
const cmd=()=>({request_id:id,plan_id:null,action:'academy_fee_report',month:'2026-12-01',agent:null,expected_revision:null,confirmed:false});
const draft=()=>({...fee(),action:'playerx_draft',month:null,agent:'teamwork',expected_revision:1,fees:null,
  draft:{brief_id:id,status:'pending',agent_revision:2,age_min:10,age_max:12,language:'el'}});
test('action requests are fixed, scoped and require explicit draft confirmation',()=>{
  assert.equal(actionForGoal('club_finance'),'academy_fee_report');assert.equal(actionForGoal('club_match'),null);
  assert.ok(validActionCommand(cmd()));
  for(const p of [{action:'shell'},{month:'2026-12-02'},{agent:'teamwork'},{confirmed:true},{plan_id:'foreign'}])
    assert.equal(validActionCommand({...cmd(),...p}),false);
  const c={...cmd(),action:'playerx_draft',month:null,agent:'teamwork',expected_revision:1};
  assert.equal(validActionCommand(c),false);assert.ok(validActionCommand({...c,confirmed:true}));
});
test('receipts preserve real accounting categories and reject fabricated amounts or changed inputs',()=>{
  assert.ok(actionReceipt(fee()));assert.ok(receiptMatches(fee(),cmd()));
  assert.equal(receiptMatches(fee(),{...cmd(),month:'2026-11-01'}),false);
  for(const change of [r=>r.fees.training.open_cents=7,r=>r.fees.general.overdue_count=3,
    r=>r.fees.currency='USD',r=>r.fees.training.paid_cents='6000',r=>r.fees.training.child_name='private']){
    const r=fee();change(r);assert.equal(actionReceipt(r),null);
  }
  assert.ok(actionReceipt(draft()));
  for(const change of [r=>r.draft.status='published',r=>r.draft.agent_revision=3,r=>r.draft.age_max=19]){
    const r=draft();change(r);assert.equal(actionReceipt(r),null);
  }
});
test('action history validates unique receipts and bounded counts',()=>{
  assert.ok(actionBoard({total:1,receipts:[fee()]}));
  assert.equal(actionBoard({total:2,receipts:[fee()]}),null);
  assert.equal(actionBoard({total:2,receipts:[fee(),fee()]}),null);
  const r={...fee(),action:'footvers_safety_report',month:null,fees:null,safety:{total:4,urgent:2,unassigned:3}};
  assert.ok(actionReceipt(r));r.safety.urgent=5;assert.equal(actionReceipt(r),null);
});
