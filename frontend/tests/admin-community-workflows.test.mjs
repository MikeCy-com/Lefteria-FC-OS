import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';

const page = name => readFileSync(new URL('../src/routes/admin/'+name+'/+page.svelte',import.meta.url),'utf8');

test('Reel filtering is local and replacing an unsaved draft requires an explicit decision',()=>{
  const source=page('fan-reels');
  assert.match(source,/visible=\$derived\(rows\.filter/);
  assert.match(source,/!row\.published_at\?'draft':row\.published_matches_draft\?'published':'changed'/);
  assert.match(source,/if\(!mayReplace\(\)\)\{select\.value=owner;return;\}/);
  assert.match(source,/!dirty\|\|window\.confirm/);
  assert.match(source,/async function review\(row:Reel\)\{\s*if\(!mayReplace\(\)\)return;/);
  assert.match(source,/function changePage\(page:number\)\{\s*resetView\(\);offset=page;/);
  assert.match(source,/canEdit&&\(user\?\.role==='super_admin'\|\|user\?\.role==='manager'\)/);
  assert.doesNotMatch(source,/localStorage|sessionStorage/);
});

test('all Reel draft fields are locked for the whole pending submission',()=>{
  const source=page('fan-reels');
  assert.match(source,/onsubmit=\{storeDraft\} aria-busy=\{busy\}/);
  for(const field of ['title','caption','media_url']){
    assert.ok(source.includes('bind:value={editing.'+field+'} disabled={busy}'),field);
  }
  assert.match(source,/busy=true;[\s\S]*?await request<[\s\S]*?finally\{busy=false;\}/);
});

test('moderation is still per member and requires fresh adult confirmation after changing search',()=>{
  const source=page('social');
  assert.match(source,/user\?\.role==='super_admin'&&user\.organizations\.some\(org=>org\.id==='lefteria_fc'\)/);
  assert.match(source,/oninput=\{\(\)=>verified=\[\]\}/);
  assert.match(source,/visible as row \(row\.member_id\)/);
  assert.match(source,/busy\|\|!row\.current_version\|\|!row\.age_eligible\|\|!verified\.includes\(row\.member_id\)/);
  assert.match(source,/expected_version:row\.revision,verified_adult:action==='approve'&&verified\.includes\(row\.member_id\)/);
});

test('provider visibility retains Facebook and existing accounts without weakening connection checks',()=>{
  const source=page('settings/social');
  assert.match(source,/provider==='facebook'\|\|accounts\.length\|\|showUnavailable/);
  assert.match(source,/validSocialSettings\(raw,owner\)/);
  assert.match(source,/connections\.filter\(account=>account\.authorized\)\.length/);
  assert.match(source,/disabled=\{!!busy\|\|!current\.meta_configured\}/);
  assert.match(source,/officialMetaAuthorization\(raw\?\.authorization_url\)/);
});

test('partner search and ordering act on report rows without altering the conversion denominator',()=>{
  const source=page('referrals');
  assert.match(source,/summary=\$derived\(report\?referralSummary\(report\):null\)/);
  assert.match(source,/report\.total\?100\*summary\.byStatus\[status\]\/report\.total/);
  assert.match(source,/filtered\.slice\(offset,offset\+25\)/);
  assert.match(source,/order==='count'\?b\.count-a\.count:0/);
  assert.match(source,/search='';offset=0;searchBox\?\.focus\(\)/);
  assert.doesNotMatch(source,/method:\s*'(POST|PUT|DELETE)'/);
});
