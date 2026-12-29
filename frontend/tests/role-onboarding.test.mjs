import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {ONBOARDING_VERSION,ADMIN_ONBOARDING_VERSION,mobileGuide,adminGuide} from '../src/lib/onboarding/guides.ts';
import {normalizeTab} from '../src/lib/mobile/navigation.ts';

const source = file => readFileSync(new URL(file,import.meta.url),'utf8');
const mobileRoles=['fan','player','parent','coach','management'];

test('every mobile role has a versioned own-role profile-first walkthrough',()=>{
  assert.match(ONBOARDING_VERSION,/^20\d\d\.\d\d\.\d\d\.\d+$/);
  for(const role of mobileRoles){
    const guide=mobileGuide({role,first_name:'',last_name:'',birthday:null});
    assert.equal(guide[0].id,'profile',role);
    assert.equal(guide[0].state,'ready',role);
    assert.equal(guide[0].destination,'/app?tab=profile',role);
    assert.ok(guide.length>=3,role);
    assert.equal(new Set(guide.map(x=>x.id)).size,guide.length,role);
    for(const step of guide){
      if(step.state==='planned')assert.equal(step.destination,undefined,role+': '+step.id);
      if(step.destination){
        const tab=new URL(step.destination,'https://fixture.invalid').searchParams.get('tab');
        assert.equal(normalizeTab(tab,role),tab,role+': '+step.id);
      }
    }
  }
});

test('actual profile fields are required before a completed profile is shown',()=>{
  assert.equal(mobileGuide({role:'parent',first_name:'Anna',last_name:'Fixture',birthday:'2010-01-01'})[0].state,'verified');
  assert.equal(mobileGuide({role:'coach',first_name:'Anna',last_name:'',birthday:'2010-01-01'})[0].state,'ready');
  assert.equal(mobileGuide({role:'fan',first_name:' ',last_name:'Test',birthday:'2010-01-01'})[0].state,'ready');
  assert.equal(mobileGuide({role:'player',first_name:'Anna',last_name:'Test'})[0].state,'ready');
});

test('admin walkthrough is owner-scoped and never invents publication or checkout',()=>{
  const manager=adminGuide({role:'manager',name:'Manager',organizations:[{id:'lefteria_fc',name:'FC'}],permissions:['teams:*','shop:read']});
  assert.deepEqual(manager.map(s=>s.id),['account','organizations','groups','facilities','staff','drafts','pos']);
  assert.equal(manager[0].destination,'/admin/profile');
  assert.equal(manager[1].destination,'/admin/settings');
  assert.equal(manager.find(s=>s.id==='facilities')?.destination,'/admin/territories');
  assert.equal(manager.find(s=>s.id==='drafts')?.destination,'/admin/announcements');
  const coach=adminGuide({role:'coach',name:'Coach',organizations:[{id:'lefteria_fc_academy',name:'Academy'}],permissions:['academy:read_assigned']});
  assert.ok(!coach.some(s=>s.id==='drafts'));
  assert.ok(coach.some(s=>s.state==='planned'));
  assert.equal(adminGuide({role:'editor',name:'Editor',organizations:[],permissions:['news:read']})
    .find(s=>s.id==='organizations')?.state,'ready');
  const superAdmin=adminGuide({role:'super_admin',name:'Admin',
    organizations:[{id:'lefteria_fc',name:'FC'}],permissions:['users:read']});
  assert.equal(superAdmin.find(s=>s.id==='users')?.destination,'/admin/users');
  assert.equal(superAdmin.some(s=>s.id==='facilities'),false);
  assert.ok(!adminGuide({role:'manager',name:'Scoped manager',
    organizations:[{id:'lefteria_fc',name:'FC'}],permissions:['academy:read']})
    .some(s=>s.id==='groups'||s.id==='facilities'));
  assert.equal(adminGuide({role:'accountant',name:'Finance',
    organizations:[{id:'lefteria_fc',name:'FC'}],permissions:['finance:read']})
    .some(s=>s.id==='users'||s.id==='staff'||s.id==='facilities'),false);
  assert.match(ADMIN_ONBOARDING_VERSION,/^20\d\d\.\d\d\.\d\d\.\d+$/);
  assert.notEqual(ONBOARDING_VERSION,ADMIN_ONBOARDING_VERSION);
});

test('assigned Academy coach guide opens the existing schedule with its exact capability and owner',()=>{
  const coach=(permissions,owners=['lefteria_fc_academy'],role='coach')=>({
    role,name:'Synthetic coach',permissions,organizations:owners.map(id=>({id,name:id}))
  });
  const allowed=adminGuide(coach(['training:read_assigned']));
  const assigned=allowed.find(entry=>entry.id==='assigned');
  assert.equal(assigned?.state,'ready');
  assert.equal(assigned?.destination,'/admin/schedule');
  assert.equal(allowed.filter(entry=>entry.id==='assigned').length,1);
  assert.ok(!allowed.some(entry=>entry.id==='drafts'||entry.id==='staff'));
  for(const denied of [
    coach([]),coach(['training:read']),coach(['academy:read_assigned']),
    coach(['training:read_assigned'],[]),coach(['training:read_assigned'],['lefteria_fc']),
    coach(['training:read_assigned'],['unrelated']),coach(['training:read_assigned'],['lefteria_fc_academy'],'assistant_coach')
  ])assert.ok(!adminGuide(denied).some(entry=>entry.destination==='/admin/schedule'));
});

test('news guide needs a current known organization grant as well as read permission',()=>{
  const editor=(owners,permissions=['news:read'])=>({
    role:'editor',name:'Synthetic editor',permissions,organizations:owners.map(id=>({id,name:id}))
  });
  for(const owner of ['lefteria_fc','lefteria_fc_academy']){
    const news=adminGuide(editor([owner])).find(entry=>entry.id==='news');
    assert.equal(news?.state,'ready');
    assert.equal(news?.destination,'/admin/news');
  }
  for(const denied of [editor([]),editor(['unrelated']),editor(['lefteria_fc'],[]),editor(['lefteria_fc'],['news:write'])])
    assert.ok(!adminGuide(denied).some(entry=>entry.destination==='/admin/news'));
});

test('mobile onboarding is integrated with real current-role profile, and web onboarding is separate',()=>{
  const app=source('../src/routes/app/[...path]/+page.svelte');
  const profile=source('../src/lib/mobile/components/MobileProfile.svelte');
  const guided=source('../src/lib/onboarding/GuidedSetup.svelte');
  const admin=source('../src/routes/admin/onboarding/+page.svelte');
  assert.match(app,/onNavigate=\{async href=>\{await goto\(href\);\}\}/);
  assert.match(app,/\{:else if activeTab === 'profile'\}\s*\{#key user\.id\+':'\+role\}/);
  assert.match(app,/<MobileProfile bind:this=\{accountProfile\} \{user\}/);
  assert.match(app,/\{#if !footVers && activeTab === 'home'\}[\s\S]*?steps=\{mobileGuide\(\{\.\.\.user,role\}\)\}\s*scope=\{'mobile:'\+user\.id\+':'\+role\}/);
  assert.doesNotMatch(app,/controller\.switchRole\(/);
  assert.match(profile,/\{#if footVers && user\.role === 'fan'\}\s*<form [^>]+data-testid="favorite-team-form"/);
  assert.match(profile,/data-testid="mobile-own-profile"/);
  assert.match(guided,/localStorage\.setItem/);
  assert.match(guided,/scope\.startsWith\('admin:'\)\?ADMIN_ONBOARDING_VERSION:ONBOARDING_VERSION/);
  assert.match(guided,/step\.state!=='ready' \|\| id==='profile'/);
  assert.match(admin,/adminGuide\(\$auth\.session\.user\)/);
  assert.doesNotMatch(admin,/method:'POST'|fetch\(|\/api\/admin\/profile/);
});

test('Management onboarding opens current scoped views without asking for an organization switch',()=>{
  const guide=mobileGuide({role:'management'});
  for(const id of ['teams','calendar','announcements','chat']){
    const step=guide.find(entry=>entry.id===id);
    assert.equal(step.state,'ready');assert.equal(step.destination,'/app?tab='+id);
    assert.doesNotMatch(step.description,/Επίλεξε τον οργανισμό|δεν έχουν ακόμη ενεργοποιηθεί/);
  }
});
