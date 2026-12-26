import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';

const page=name=>readFileSync(new URL('../src/routes/admin/'+name+'/+page.svelte',import.meta.url),'utf8');

test('admin guidance shares the contextual hint while editable tasks stay in the page',()=>{
  for(const name of ['academy-office','academy/methodology','drills','hub','matches','referrals','schedule','settings','sponsors','polls','pos/terminal','staff','territories','users','website-pages']){
    const source=page(name);
    assert.match(source,/<ContextHint\b/,name);
    assert.doesNotMatch(source,/AdminFieldHint|<details class="(?:admin-page-help|registration-help|help)"/,name);
  }
  for(const name of ['groups','territories']){
    assert.match(page(name),/<details class="admin-task-disclosure"><summary>Προχωρημένες ρυθμίσεις URL<\/summary>\s*<label>[^<]+<input bind:value=\{locationSlug\}/);
  }
  assert.match(page('pos/terminal'),/if\(result==='help'\)installationHelp\?\.show\(\)/);
});

test('CMS secondary actions preserve authorization and confirm destructive draft changes',()=>{
  const cms=page('website-pages');
  const tools=cms.slice(cms.indexOf('<div class="cms-block-tools">'),cms.indexOf('{#if isLockedRegion || selectedCanvasBlock===index}'));
  assert.match(tools,/\{#if !isLockedRegion&&canWrite\}[\s\S]*?<RecordActions[^>]+context=\{JSON\.stringify\(/);
  assert.match(tools,/\{#snippet primary\(\)\}[\s\S]*?cms-drag-handle[\s\S]*?\{#snippet more\(\)\}[\s\S]*?duplicateBlock\(index\)[\s\S]*?data-danger[^\n]*removeBlock\(index\)/);
  assert.match(cms,/function removeBlock\(index:number\)[\s\S]*?if\(!window\.confirm\([\s\S]*?return;[\s\S]*?draft\.blocks=draft\.blocks\.filter/);
  assert.match(cms,/type="submit" form="cms-editor-form" class="admin-primary"/);
});

test('status changes and publishing remain directly available while removal is confirmed',()=>{
  assert.match(page('polls'),/\{#if canWrite\}\s*<button[^\n]*setActive\(poll, !poll\.is_active\)/);
  assert.match(page('announcements'),/\{#snippet primary\(\)\}[\s\S]*?data-testid="announcement-publish"/);
  const reels=page('fan-reels');
  assert.match(reels,/if\(!publish&&!window\.confirm\(/);
  assert.match(reels,/data-danger[^\n]*window\.confirm\([^\n]*approve:false/);
  assert.match(page('academy-office'),/\{#snippet primary\(\)\}[\s\S]*?Παραδόθηκε[\s\S]*?\{#snippet more\(\)\}[\s\S]*?data-danger[\s\S]*?window\.confirm\([^\n]*status:'cancelled'/);
});
