import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const home=readFileSync(new URL('../src/lib/mobile/components/MobileParentHome.svelte',import.meta.url),'utf8');
const app=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');
test('Parent Home links to its own educational material while the bottom menu owns announcements, messages and payments',()=>{
  assert.match(home,/href="\/app\?tab=hub"[^>]*[\s\S]{0,170}data-testid="parent-home-promo"/);
  assert.doesNotMatch(home,/data-testid="parent-shortcut-(announcements|financials|messages)"/);
  assert.match(app,/activeTab === 'financials' && role === 'parent'/);
  assert.match(app,/<MobileTrainingFees \{controller\}\/>/);
  assert.match(app,/activeTab === 'chat' && role !== 'fan'/);
  assert.ok(compile(home,{filename:'MobileParentHome.svelte',generate:'server'}).js.code.length>0);
});
test('shortcuts do not invent transactions or bypass current session role checks',()=>{
  assert.doesNotMatch(home,/fetch\(|localStorage|paymentToken|cardNumber|chargeSuccessful/);
  assert.match(app,/!user\.current_role_available/);
});
