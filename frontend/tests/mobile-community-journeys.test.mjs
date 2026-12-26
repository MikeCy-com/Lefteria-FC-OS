import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import test from 'node:test';
import {compile} from 'svelte/compiler';
import {readComment, readReel, reelEmbedUrl} from '../src/lib/mobile/fan-reels.ts';

const components = ['FanCommunityProfile','FanPostEditor','FanReels','ReelComments','ReelVideo'];
const source = name => readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');

test('fan workflows compile with accessible controls and keep drafts local to mounted views',()=>{
  for(const name of components){
    const text=source(name);
    const {warnings}=compile(text,{filename:'Mobile'+name+'.svelte',generate:'client'});
    assert.deepEqual(warnings.map(w=>w.code),[],name);
    assert.doesNotMatch(text,/localStorage|sessionStorage|indexedDB|document\.cookie|fetch\(/);
    assert.match(text,/:focus-visible/);
  }
});

test('profile editor protects unsaved owner fields before cancellation and keeps optimistic concurrency',()=>{
  const text=source('FanCommunityProfile');
  for(const pair of ['handle!==(profile.handle','displayName!==profile.display_name','bio!==profile.bio','city!==profile.city']){
    assert.ok(text.includes(pair),pair);
  }
  assert.match(text,/if\(dirty\|\|file\)\{[^}]*discard\?\.showModal\(\)/);
  assert.match(text,/expected_version:profile\.revision/);
  assert.match(text,/if\(denied\).*profile=null;file=null;editing=false/);
  assert.match(text,/onclick=\{\(\)=>discard\?\.close\(\)\}>Συνέχεια επεξεργασίας/);
});

test('only explicit save can persist the private post, preview and dismissal remain reversible',()=>{
  const text=source('FanPostEditor');
  assert.match(text,/Κοινό ανάρτησης[\s\S]*Μόνο εγώ/);
  assert.match(text,/maxlength="2000"/);
  assert.equal(text.match(/type="submit"/g)?.length,1);
  assert.match(text,/previewOpen = true; preview\.showModal\(\)/);
  assert.match(text,/previewOpen = false; previewButton\?\.focus\(\)/);
  assert.match(text,/body !== initialBody[\s\S]*askToDiscard\(\)/);
});

test('provider playback requires an active selection, and closed or hidden views clear playback',()=>{
  const text=source('FanReels');
  assert.match(text,/playerUrl && playingProvider===row\.id && i===active && !comments/);
  assert.match(text,/if\(document\.hidden\)playingProvider=null/);
  assert.match(text,/active=\{i===active&&!comments\}/);
  assert.match(source('ReelVideo'),/if\(!active\|\|!visible\|\|!onscreen\|\|!motion\)video\.pause\(\)/);
  assert.equal(reelEmbedUrl('youtube','https://www.youtube.com.evil/watch?v=abcdefghijk'),null);
  assert.throws(()=>readReel({provider:'direct',media_url:'javascript:alert(1)'}));
});

test('a pending request locks both reply target controls until response, including retries',()=>{
  const text=source('ReelComments');
  assert.match(text,/function setReply\([^)]+\)\{\s*if\(busy\)return;\s*reply=target;\s*requestId=''/);
  assert.match(text,/disabled=\{busy\} onclick=\{\(\)=>setReply\(null\)\}>Άκυρο/);
  assert.match(text,/disabled=\{busy\} onclick=\{\(\)=>setReply\(row\)\}>Απάντηση/);
  assert.match(text,/requestId\|\|=crypto\.randomUUID\(\)/);
});

test('reply and cancellation preserve text, refocus the field and never display someone else’s pending comment',()=>{
  const text=source('ReelComments');
  const reply=text.slice(text.indexOf('function setReply'),text.indexOf('function report('));
  assert.match(reply,/requestId='';\s*field\.focus\(\)/);
  assert.doesNotMatch(reply,/text\s*=|\.saveReelComment/);
  assert.match(text,/onclick=\{\(\)=>setReply\(null\)\}/);
  assert.match(text,/aria-describedby="comment-length"[^\n]*maxlength="1000"/);
  const row={id:'11111111-1111-4111-8111-111111111111',parent_id:null,body:'Δοκιμή',author_name:'Μέλος',created_at:'2026-12-01T10:00:00Z',state:'pending',own:true};
  assert.deepEqual(readComment(row),row);
  assert.throws(()=>readComment({...row,own:false}));
});
