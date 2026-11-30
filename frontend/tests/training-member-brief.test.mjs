import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {emptyMemberBrief,buildMemberBrief} from '../src/lib/admin/training-member-brief.ts';
test('structured member information is explicit and bounded',()=>{
  const brief={...emptyMemberBrief(),theme:'Πάσα',intensity:'moderate',arrival:'16:45',objective:'Πρώτη επαφή',equipment:'Νερό',players:'Έτοιμοι',parents:'Έγκαιρη άφιξη'};
  assert.equal(buildMemberBrief(brief,'17:00'),'Θέμα: Πάσα\nΈνταση: Μέτρια\nΠροσέλευση: 16:45\nΣτόχος: Πρώτη επαφή\nΕξοπλισμός: Νερό\nΓια αθλητές: Έτοιμοι\nΓια γονείς: Έγκαιρη άφιξη');
  assert.equal(buildMemberBrief(emptyMemberBrief(),'17:00'),null);
  for(const x of [{arrival:'17:01'},{arrival:'25:00'},{theme:'x'.repeat(121)},{theme:'bad\nline'},{intensity:'extreme'}])
    assert.equal(buildMemberBrief({...brief,...x},'17:00'),null);
});
test('existing reviewed summary remains the sole approved projection',()=>{
  const source=readFileSync(new URL('../src/lib/admin/AdminTrainingDrillBuilder.svelte',import.meta.url),'utf8');
  for(const generate of ['client','server'])compile(source,{filename:'AdminTrainingDrillBuilder.svelte',generate});
  assert.match(source,/buildMemberBrief\(brief,plan.start_time\)/);
  assert.match(source,/memberSummary=generatedBrief;reviewConfirmed=false/);
  assert.match(source,/expected_version:plan.version,member_summary:summary,confirm_human_review:true/);
  assert.match(source,/matchingCompleteTrainingReview\(value,plan,summary\)/);
});
