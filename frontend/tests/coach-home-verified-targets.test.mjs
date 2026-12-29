import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const component=readFileSync(new URL('../src/lib/mobile/components/MobileCoachFeedbackTargets.svelte',import.meta.url),'utf8');
const controller=readFileSync(new URL('../src/lib/mobile/controller.ts',import.meta.url),'utf8');
const route=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');
test('coach target panel is a strict private, current-assignment read',()=>{
  assert.match(component,/controller\.getCoachFeedbackTargets\(\)/);
  assert.match(component,/data-testid="coach-player-directory-search"/);
  assert.match(component,/visibleTargets/);
  assert.doesNotMatch(component,/targets\.slice\(0,8\)/);
  assert.match(component,/target\.organization_id==='lefteria_fc_academy'/);
  assert.match(component,/return\(\)=>\{alive=false;revision\+\+;goalRevision\+\+;targets=\[\];goals=\[\];\}/);
  assert.match(controller,/state\.user\?\.role!=='coach'/);
  assert.match(controller,/validCoachFeedbackTargets\(result\)/);
  assert.doesNotMatch(component,/fetch\(|localStorage|mockPlayer|playerPhone|birthday|date_of_birth/);
  assert.ok(compile(component,{filename:'MobileCoachFeedbackTargets.svelte',generate:'server'}).js.code.length>0);
});
test('coach home opens a dedicated roster and the existing guarded feedback editor',()=>{
  const home=readFileSync(new URL('../src/lib/mobile/components/MobileRoleHome.svelte',import.meta.url),'utf8');
  assert.match(home,/data-testid="coach-roster-shortcut"/);
  assert.match(home,/data-testid="coach-roster-tab"/);
  assert.match(home,/!bottomTabs\.includes\(tab\) \|\| role==='coach' && tab==='calendar'/);
  assert.match(home,/data-testid="coach-home-training-filter" href=\{busy \? undefined : trainingCalendar\}/);
  assert.match(home,/role==='coach' && !hasBottomNavigation\}\s*<nav class="coach-sections"/);
  assert.match(route,/onOpenRoster=\{openCoachRoster\}/);
  assert.match(route,/onTabChange=\{\(tab\) => tab==='shop' && shopBack \? goto\(shopBack,\{replace:true\}\) :\s*role === 'coach' && tab === 'squad' \? openCoachRoster\(\) : openTab\(tab\)\}/);
  assert.match(route,/navigateFromApp\('\/app\?tab=squad&view=roster'\)/);
  assert.match(route,/activeTab === 'squad' && role === 'coach'[\s\S]*?\{#if coachRoster\}[\s\S]*?<MobileCoachFeedbackTargets[\s\S]*?\{:else\}\s*<MobileCoachFeedbackComposer/);
  assert.match(route,/onOpenFeedback=\{target=>navigateFromApp\(rosterFeedbackHref\(target\)\)\}/);
});
