import { readFileSync } from 'node:fs';
import { compile } from 'svelte/compiler';
import assert from 'node:assert/strict';
import test from 'node:test';
import { readFanPost } from '../src/lib/mobile/fan-community-post.ts';

const read = name => readFileSync(new URL('../src/lib/mobile/components/Mobile' + name + '.svelte', import.meta.url), 'utf8');
const profile = read('FanCommunityProfile');
const cover = read('ProfileCover');
const timeline = read('FanPostTimeline');
const image = read('PrivatePostImage');

test('private fan controls compile and keep image reads within the mobile controller', () => {
  for (const source of [profile, cover, timeline, image]) {
    assert.deepEqual(compile(source, { generate: 'client' }).warnings, []);
    assert.doesNotMatch(source, /fetch\(|localStorage|sessionStorage|FileReader|data:image/);
  }
  assert.doesNotMatch(image, /changeFanPostImage|saveFanPost|removeFanPost/);
});

test('only private posts for the requested ID can reach image loading', () => {
  const post = { id: '22222222-2222-4222-8222-222222222222', body: 'Test', tags: [], revision: 1,
    created_at: '2026-01-02T09:00:00Z', changed_at: '2026-01-02T09:00:00Z', audience: 'private', images: [1, 3] };
  assert.deepEqual(readFanPost(post), post);
  for (const change of [{ audience: 'public' }, { images: [1, 1] }, { images: [5] }]) {
    assert.throws(() => readFanPost({ ...post, ...change }));
  }
  assert.match(timeline, /if\(post\.id!==postId\)throw[\s\S]*?detail=post/);
  assert.match(timeline, /allowImages=owner\.can_use_cover/);
  assert.match(timeline, /if\(denied\(cause\)\)\{posts=\[\];next=null;detail=null/);
  assert.match(timeline, /if allowImages\}\{#key detail\.id\+':'\+slot\+':'\+detail\.revision/);
});

test('private media expires on hide, and late responses cannot create new object URLs', () => {
  for (const source of [profile, image]) {
    assert.match(source, /visibilitychange/);
    assert.match(source, /pagehide/);
    assert.match(source, /URL\.revokeObjectURL/);
    assert.match(source, /document\.visibilityState==='visible'/);
  }
  assert.match(image, /attempt===generation&&owner===controller&&id===postId&&index===slot/);
  assert.match(image, /if\(!current\(\)\)return;\s*url=URL\.createObjectURL/);
  assert.match(profile, /attempt===coverGeneration/);
  assert.match(profile, /if\(current\(\)\)cover=URL\.createObjectURL/);
  assert.match(cover, /onImageError\?\.\(event\.currentTarget\.src\)/);
});

test('a compose URL cannot load or overwrite a post, and every write must return the requested post', () => {
  assert.match(timeline, /if\(composing\)return;\s*if\(postId\)/);
  assert.match(timeline, /const targetId=composing\?draftId:detail\?\.id/);
  assert.match(timeline, /const version=composing\?0:detail\?\.revision/);
  assert.match(timeline, /controller\.saveFanPost\(targetId,body.trim\(\),version\)[\s\S]*?if\(saved\.id!==targetId\)throw[\s\S]*?goto\(target\(saved\.id\)/);
  assert.match(timeline, /controller\.changeFanPostImage[\s\S]*?if\(saved\.id!==current\.id\)throw[\s\S]*?detail=saved;file=null/);
});

test('a failed media check cannot refresh the confirmed revision before deletion', () => {
  assert.match(timeline, /if\(busy\|\|editing\|\|file\|\|confirming\)return/);
  assert.match(timeline, /disabled=\{busy\|\|loading\|\|confirming\} onclick=\{\(\)=>void load\(\)\}/);
  assert.match(timeline, /removalRevision=detail\?\.revision\?\?null/);
  assert.match(timeline, /if\(busy\|\|loading\|\|!detail\|\|detail\.revision!==removalRevision\)return/);
});

test('choosing a file keeps edit and delete controls locked until save or cancellation', () => {
  for (const source of [profile, timeline]) {
    assert.match(source, /file=null;if\(picker\)picker.value='';picker\?\.focus\(\)/);
    assert.match(source, /accept="image\/jpeg,image\/png,image\/webp"/);
    assert.match(source, /:focus-within/);
  }
  assert.match(timeline, /busy\|\|loading\|\|!!file\|\|confirming/);
  assert.match(timeline, /controller\.changeFanPostImage\(current\.id,slot,current\.revision,image\)/);
  assert.match(profile, /if\(!profile\|\|busy\|\|file\)return/);
  assert.match(profile, /controller\.updateFanCommunityCover\(version,next\)/);
});
