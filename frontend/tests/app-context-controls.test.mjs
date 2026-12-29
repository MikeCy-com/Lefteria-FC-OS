import test from 'node:test';
import assert from 'node:assert/strict';
import {readdirSync, readFileSync} from 'node:fs';
import {deletionKey,confirmFollowChange} from '../src/lib/mobile/fan-action-guards.ts';

const root=new URL('../src/',import.meta.url);
const read=file=>readFileSync(new URL(file,root),'utf8');

test('staff and member menus carry a label and a context for invalidation',()=>{
  const files=readdirSync(root,{recursive:true})
    .map(name=>name.replaceAll('\\','/'))
    .filter(name=>/^(?:routes\/(?:admin|app)|lib\/(?:admin|mobile|football|engagement|onboarding|identity|hub|academy))\/.*\.svelte$/.test(name));
  const surfaces=new Set();
  for(const file of files){
    const source=read(file);
    assert.doesNotMatch(source,/AdminFieldHint|<details class="admin-page-help"/,file);
    for(const [menu] of source.matchAll(/<RecordActions\b[\s\S]*?<\/RecordActions>/g)){
      if(!menu.includes('#snippet more('))continue;
      const props=menu.split('{#snippet')[0];
      assert.match(props,/(?:\blabel=|\{label\})/,file);
      assert.match(props,/\bcontext=/,file);
      surfaces.add(file.split('/')[1]);
    }
    for(const [hint] of source.matchAll(/<ContextHint\b[^>]*>/g))assert.match(hint,/\blabel=/,file);
  }
  assert.ok(surfaces.has('admin')&&surfaces.has('mobile'));
});

test('help is a labelled button with tap, keyboard and pointer access',()=>{
  const hint=read('lib/ui/ContextHint.svelte');
  assert.match(hint,/aria-expanded=\{opened\} aria-controls=\{id\}/);
  assert.match(hint,/role=\{short \? 'tooltip' : 'region'\}/);
  assert.match(hint,/onclick=[\s\S]*?show\(\)/);
  assert.match(hint,/onfocus=/);
  assert.match(hint,/onpointerenter=/);
  assert.match(hint,/event.key !== 'Escape'/);
  assert.match(hint,/placeActionSurface\(anchor, panel, 'center'\)/);
  assert.match(hint,/on\(document, 'pointerdown', outside/);
  assert.match(hint,/onDestroy\(\(\) => clearTimeout\(timer\)\)/);
});

test('a fan post deletion is valid only for the same owner, record and revision',()=>{
  const post={own:true,id:'p',revision:2};
  const approved=deletionKey('fan',post);
  assert.ok(approved);
  assert.equal(approved,deletionKey('fan',{...post}));
  assert.notEqual(approved,deletionKey('fan',{...post,revision:3}));
  assert.notEqual(approved,deletionKey('fan',{...post,id:'other'}));
  assert.notEqual(approved,deletionKey('another',post));
  assert.equal(deletionKey('fan',{...post,own:false}),null);
  assert.equal(deletionKey(undefined,post),null);
  const source=read('lib/mobile/components/MobileFanSocial.svelte');
  assert.match(source,/if\(confirmDelete&&!shown\.some\([^;]+\)confirmDelete=null/);
  assert.match(source,/async function load\(\)\{\s*confirmDelete=null/);
  assert.match(source,/!pendingDeletion\(post\)\)return;[\s\S]*?removeFanSocialPost\(post\.id,post\.revision\)/);
});

test('following stays direct while unfollow and request withdrawal need confirmation',()=>{
  const prompts=[];
  const original=globalThis.window;
  try{
    globalThis.window={confirm:text=>{prompts.push(text);return false;}};
    assert.equal(confirmFollowChange('none'),true);
    assert.equal(confirmFollowChange('pending'),false);
    assert.equal(confirmFollowChange('active'),false);
    assert.equal(prompts.length,2);
    assert.notEqual(prompts[0],prompts[1]);
  }finally{if(original===undefined)delete globalThis.window;else globalThis.window=original;}
});

test('moderator approval remains direct and refusal stays in the confirmed menu',()=>{
  const source=read('lib/admin/AdminFanContentReview.svelte');
  const menus=[...source.matchAll(/<RecordActions\b[\s\S]*?<\/RecordActions>/g)];
  assert.equal(menus.length,2);
  for(const [menu] of menus){
    const [main,secondary]=menu.split('{#snippet more()}');
    assert.match(main,/#snippet primary\(\)[\s\S]*?class="approve"/);
    assert.match(secondary,/data-danger/);
  }
});

test('assignment and setup controls stay direct and protect pending changes',()=>{
  const coach=read('lib/admin/AdminCoachDirectoryPanel.svelte');
  assert.match(coach,/function editCoach[\s\S]*?if\(editing!==null \|\| saving \|\| loading/);
  assert.match(coach,/disabled=\{loading\|\|saving\|\|editing!==null\}\s+onclick=\{\(\)=>refresh\+\+/);
  assert.match(coach,/\{#snippet primary\(\)\}[^]*?Προσθήκη στο τμήμα/);
  for(const [name,enable,disable] of [
    ['AdminPosLocationsPanel','Ενεργοποίηση προϊόντος στο σημείο','Απενεργοποίηση προϊόντος'],
    ['AdminPosSitesPanel','Εξουσιοδότηση','Ανάκληση']
  ]){
    const source=read('lib/admin/'+name+'.svelte');
    const group=[...source.matchAll(/<RecordActions\b[\s\S]*?<\/RecordActions>/g)].find(([text])=>text.includes(enable));
    assert.ok(group,name);
    const [main,secondary]=group[0].split('{#snippet more()}');
    assert.ok(main.includes(enable)&&secondary.includes(disable)&&secondary.includes('data-danger'),name);
  }
});
