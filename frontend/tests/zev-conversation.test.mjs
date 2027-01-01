import test from 'node:test';
import assert from 'node:assert/strict';
import {conversationMonth,zevIntent,zevSchedulePrompt,conversationReceipt} from '../src/lib/admin/zev-conversation.ts';
const now=new Date('2026-12-31T14:00:00Z');
test('Greek and English finance requests resolve exact months and report scope',()=>{
  assert.deepEqual(zevIntent('Ποιοι χρωστούν αυτόν τον μήνα;',now).tool,{kind:'debtors',month:'2026-12'});
  assert.deepEqual(zevIntent('Κάνε μου οικονομικό report Δεκεμβρίου',now).tool,{kind:'fees',month:'2026-12'});
  assert.deepEqual(zevIntent('Who has not paid last month?',now).tool,{kind:'debtors',month:'2026-11'});
  assert.equal(conversationMonth('report January 2027',now),'2027-01');
  assert.equal(conversationMonth('2027-02',now),'2027-02');
  assert.equal(conversationMonth('May I have a financial report?',now),null);
  assert.equal(conversationMonth('January and February',now),null);
  assert.equal(conversationMonth('last December',now),null);
  assert.equal(conversationMonth('2026-13',now),null);
  assert.equal(zevIntent('Show Academy fees',now).tool.month,null);
});
test('schedule requests prefill the next Cyprus weekday and leave ambiguous dates untouched',()=>{
  const r=zevIntent('Κάνε μου αγώνα το Σάββατο για U10 στις 10:00',now);
  assert.equal(r.kind,'schedule');assert.equal(r.intent,'match');
  assert.equal(r.owner,'lefteria_fc_academy');assert.ok(r.prompt.endsWith('2027-01-02'));
  assert.equal(zevIntent('Cancel training tomorrow',now).intent,'cancel');
  assert.equal(zevIntent('New practice tomorrow',now).intent,'training');
  assert.equal(zevSchedulePrompt('match Saturday or Sunday',now),'match Saturday or Sunday');
  assert.equal(zevSchedulePrompt('match Saturday 2027-01-09',now),'match Saturday 2027-01-09');
  assert.equal(zevSchedulePrompt('match tomorrow Saturday',now),'match tomorrow Saturday');
});
test('PlayerX and FootVers use narrow tools and never infer approval',()=>{
  assert.deepEqual(zevIntent('Δημιούργησε μάθημα PlayerX για την επιλογή πάσας U10',now).tool,
    {kind:'playerx',topic:'passing_decisions',age:10});
  assert.equal(zevIntent('Έλεγξε την ασφάλεια του FootVers',now).tool.kind,'safety');
  assert.equal(zevIntent('Create PlayerX lesson about transition',now).tool.topic,null);
  assert.equal(zevIntent('Create PlayerX quiz',now).kind,'clarify');
  for(const input of ['Create PlayerX lesson and quiz','Publish PlayerX lesson','Create PlayerX lesson U20',
    'Create match and training','Cancel match','Do not create match','Μην ακυρώσεις προπόνηση','Do not schedule a game','Μην προγραμματίσεις αγώνα',
    'FootVers financial report','Show fees for U10','Show Academy fees and FootVers safety','Pay Academy fees'])
    assert.equal(zevIntent(input,now).kind,'clarify',input);
  assert.equal(zevIntent('Τι έχω σήμερα;',now).kind,'fallback');
});
test('conversation summaries distinguish a queued draft from a completed lesson',()=>{
  const text=conversationReceipt({draft:{age_min:10,age_max:12,language:'el'},fees:null,safety:null});
  assert.match(text,/καταχωρίστηκε στην ουρά/);assert.match(text,/Δεν έχει επιβεβαιωθεί/);
});
