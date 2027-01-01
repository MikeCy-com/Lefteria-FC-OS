import test from 'node:test';
import assert from 'node:assert/strict';
import {financeContext,resolveFinanceFollowup,routeConversation,reportCommand,batchFinanceContext} from '../src/lib/admin/zev-conversation-context.ts';
const now=new Date('2027-01-02T10:00:00Z');
const previous=financeContext('2026-12','fees');
test('follow-up month is anchored to the last verified report, not a new calendar year',()=>{
  assert.deepEqual(routeConversation('και τον προηγούμενο μήνα',previous,now).tool,{kind:'fees',month:'2026-11'});
  assert.deepEqual(routeConversation('and next month',previous,now).tool,{kind:'fees',month:'2027-01'});
  assert.deepEqual(routeConversation('και Νοέμβριο',previous,now).tool,{kind:'fees',month:'2026-11'});
  assert.deepEqual(routeConversation('and January 2027',previous,now).tool,{kind:'fees',month:'2027-01'});
  assert.deepEqual(routeConversation('and this month',previous,now).tool,{kind:'fees',month:'2027-01'});
  assert.deepEqual(routeConversation('2025-03',previous,now).tool,{kind:'fees',month:'2025-03'});
});
test('named details require an explicit view request; no identities or approval carry over',()=>{
  assert.deepEqual(routeConversation('δείξε μου τα ονόματα',previous,now).tool,{kind:'debtors',month:'2026-12'});
  assert.deepEqual(routeConversation('και συνολικά',financeContext('2026-11','debtors'),now).tool,{kind:'fees',month:'2026-11'});
  assert.equal(routeConversation('και τον προηγούμενο μήνα',null,now).kind,'clarify');
  assert.equal(routeConversation('show names',null,now).kind,'clarify');
  for(const s of ['send names to parents','pay previous month','και στείλε τα ονόματα','next month create match','και Νοέμβριο U10'])
    assert.equal(resolveFinanceFollowup(s,previous,now),null,s);
  assert.equal(routeConversation('What do I have today?',previous,now).kind,'fallback');
});
test('only two distinct and completely resolved aggregate reports form an ordered batch',()=>{
  const batch=routeConversation('Κάνε οικονομική αναφορά Δεκεμβρίου 2026 και έλεγξε την ασφάλεια του FootVers',null,now);
  assert.equal(batch.kind,'batch');assert.deepEqual(batch.tasks,[{kind:'fees',month:'2026-12'},{kind:'safety'}]);
  assert.deepEqual(batchFinanceContext(batch.tasks),previous);
  const two=routeConversation('Financial report 2026-11 and financial report 2026-12',null,now);
  assert.equal(two.kind,'batch');assert.equal(batchFinanceContext(two.tasks),null);
  for(const s of ['Financial report 2026-12 and financial report 2026-12','Show fees and FootVers safety report',
    'Who owes fees 2026-12 and FootVers safety report','Create a match and FootVers safety report',
    'Financial report 2026-12 and create PlayerX lesson','Financial report 2026-12 and FootVers safety report and create a match',
    'Financial report 2026-12 and do not check FootVers safety report'])
    assert.notEqual(routeConversation(s,null,now).kind,'batch',s);
  assert.equal(routeConversation('Financial report 2026-12 and check weather',null,now).kind,'clarify');
  assert.equal(routeConversation('FootVers safety report and unknown action',null,now).kind,'clarify');
  assert.equal(routeConversation('Financial report 2026-12 and financial report 2026-11 and check weather',null,now).kind,'clarify');
  const id='11111111-2222-4333-8444-555555555555';
  assert.deepEqual(reportCommand(batch.tasks[0],id),{request_id:id,plan_id:null,action:'academy_fee_report',month:'2026-12-01',
    agent:null,expected_revision:null,confirmed:false});
  assert.equal(reportCommand(batch.tasks[1],id).action,'footvers_safety_report');
  assert.throws(()=>reportCommand({kind:'fees',month:'bad'},id));
});
