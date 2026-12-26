import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';

const source = path => readFileSync(new URL('../src/'+path,import.meta.url),'utf8');
const profile = source('routes/admin/profile/+page.svelte');
const guide = source('routes/admin/onboarding/+page.svelte');
const login = source('lib/admin/AdminSignIn.svelte');

test('admin login explains duration and contact help without a separate authentication flow',()=>{
  assert.match(login,/aria-describedby="admin-duration-help"/);
  assert.match(login,/rememberDays = \$state<AdminRememberDays>\(null\)/);
  assert.match(login,/finally \{ password = ''; showPassword = false; \}/);
  assert.match(login,/<div class="signin-help">[\s\S]*?<ContextHint label="Σύνδεση προσωπικού">[\s\S]*?href="\/contact"[\s\S]*?<\/ContextHint>/);
  assert.doesNotMatch(login,/\bfetch\(|localStorage|sessionStorage/);
});

test('role guide retains its permission-scoped step controller and uses existing account destinations',()=>{
  assert.match(guide,/steps=\{adminGuide\(\$auth\.session\.user\)\}/);
  assert.match(guide,/user\.permissions\.join/);
  assert.match(guide,/current\.focus\(\{preventScroll:true\}\)/);
  for(const id of ['security','access'])assert.ok(guide.includes('href="/admin/profile#'+id+'"'));
  assert.doesNotMatch(guide,/localStorage|sessionStorage|fetch\(/);
});

test('all profile links target a named focusable region and preserve deep links after session load',()=>{
  for(const id of ['account','email','photo','security','access']){
    assert.ok(profile.includes("{id:'"+id+"',label:"));
    assert.ok(profile.includes('id="'+id+'" aria-labelledby="my-profile-'+id+'-heading" tabindex="-1"'));
  }
  assert.match(profile,/sections\.some\(section=>section\.id===id\)/);
  assert.match(profile,/void sync\(\);[\s\S]*?addEventListener\('hashchange',sync\)/);
  assert.match(profile,/removeEventListener\('hashchange',sync\)/);
});

test('the verified response supplies the saved email summary independently of unsaved edits',()=>{
  const details=profile.match(/<dl class="admin-details">[\s\S]*?<\/dl>/)?.[0];
  assert.ok(details);
  assert.match(details,/savedEmail/);
  assert.doesNotMatch(details,/emailValue/);
  assert.match(profile,/savedEmail='';emailValue='';emailPassword=''/);
  assert.match(profile,/raw\.verified!==false[\s\S]*?user\?\.id===actor[\s\S]*?savedEmail=raw\.email\?\?'';/);
  assert.match(profile,/bind:value=\{emailValue\}/);
  assert.match(profile,/!emailLoaded&&!emailReading&&emailError[\s\S]*?type="button"[\s\S]*?emailRevision\+\+/);
});
