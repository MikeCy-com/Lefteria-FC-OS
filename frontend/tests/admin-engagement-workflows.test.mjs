import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const route=name=>readFileSync(new URL('../src/routes/admin/'+name+'/+page.svelte',import.meta.url),'utf8');

test('admin engagement workspaces compile for browser and server',()=>{
  for(const name of ['announcements','polls','trials','sponsors']){
    for(const generate of ['client','server']){
      const {warnings}=compile(route(name),{generate,filename:name+'.svelte'});
      assert.deepEqual(warnings.map(w=>w.code),[],name);
    }
  }
});

test('announcement panels keep unsaved text mounted, guard refresh and wait for validated results',()=>{
  const page=route('announcements');
  for(const name of ['compose','drafts','published']){
    assert.ok(page.includes("aria-pressed={panel==='"+name+"'}"));
    assert.ok(page.includes("hidden={panel!=='"+name+"'}"));
  }
  assert.match(page,/if\(\(title\|\|body\)&&!window.confirm/);
  assert.ok(page.indexOf('inventoryReady=true')>page.indexOf('!validPublished(liveRaw,owner)'));
  assert.match(page,/if inventoryReady\}\s*<div class="admin-workspace-tabs/);
});

test('poll review uses the verified option values and does not unmount the composer while filtering',()=>{
  const page=route('polls');
  assert.match(page,/<details[^>]+poll-composer[\s\S]*?admin-polls-form[\s\S]*?<\/details>/);
  assert.match(page,/polls\.filter\(p=>filter==='all'/);
  assert.match(page,/each visiblePolls as poll/);
  assert.match(page,/value=\{option.percent\}/);
  assert.match(page,/\{option.votes\}/);
});

test('trial recovery remains read only, and the closed state follows validation',()=>{
  const page=route('trials');
  assert.match(page,/onclick=\{\(\)=>reload\+\+\}/);
  assert.match(page,/result.open === false/);
  assert.doesNotMatch(page,/method:\s*'(POST|PUT|DELETE)'/);
});

test('poll public link, hidden draft and late responses follow the selected organization',()=>{
  const page=route('polls');
  assert.ok(page.includes("href={'/polls?organization_id='+owner}"));
  assert.match(page,/dirty&&\!window.confirm/);
  assert.match(page,/input.value=owner/);
  assert.match(page,/void writeScope;[\s\S]*?resetDraft\(\)/);
  assert.match(page,/version===generation&&scope===writeScope/);
  assert.match(page,/disabled=\{saving\} onchange=\{event=>changeOwner/);
});

test('sponsor selection snapshots a Svelte proxy and does not replace an already open draft',()=>{
  const page=route('sponsors');
  assert.match(page,/if\(selectedKey!==item.kind\+':'\+item.item_id\)[\s\S]*?draft=\$state.snapshot\(item.draft\)/);
  assert.doesNotMatch(page,/structuredClone\(item.draft\)/);
  assert.match(page,/e.currentTarget.value=organization/);
  assert.match(page,/editorPanel\?\.focus/);
  assert.match(page,/sponsorship-reset/);
});
