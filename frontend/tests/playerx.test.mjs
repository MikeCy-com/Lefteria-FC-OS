import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {webcrypto} from 'node:crypto';
import {beginHandoff,consumeHandoff,grantUrl,invitation,member,paid,registeredOrigin,schoolOpen,validSession,REQUEST} from '../src/lib/playerx/access.ts';
import {schoolManagerPath,schoolProgress} from '../src/lib/admin/playerx-panel.ts';
import {hubEditorialOrganizations,schoolManagementOrganizations} from '../src/lib/admin/hub-workspace-access.ts';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';
import {fanLessonAllowed} from '../src/lib/mobile/fan-payabl.ts';
import {isPrivateIndexPath} from '../src/lib/server/indexing-policy.ts';

const school='https://school.example.org',club='https://club.example.org';
const id='11111111-2222-4333-8444-555555555555';
const expires_at=new Date(Date.now()+90000).toISOString();
const storage=()=>{const map=new Map();return {getItem:k=>map.get(k)??null,setItem:(k,v)=>map.set(k,v),removeItem:k=>map.delete(k)};};
const grant='a'.repeat(43);

test('PlayerX browser handoff sends a challenge, keeps verifier in this tab, and consumes state once',async()=>{
  const tab=storage();
  const action=new URL(await beginHandoff(tab,club));
  assert.equal(action.origin,club);
  assert.equal(action.pathname,'/app/playerx/web-approve');
  const tx=invitation(action.searchParams);
  assert.equal(tx.client,'web');
  assert.equal(action.searchParams.has('verifier'),false);
  const callback=new URL(grantUrl({code:grant,redirect_uri:school+'/auth/web-callback',state:tx.state},tx.state,school));
  assert.equal(consumeHandoff(storage(),callback.searchParams),null);
  const body=consumeHandoff(tab,callback.searchParams);
  assert.equal(body.code,grant);
  const hash=await webcrypto.subtle.digest('SHA-256',new TextEncoder().encode(body.verifier));
  assert.equal(Buffer.from(hash).toString('base64url'),tx.challenge);
  assert.equal(consumeHandoff(tab,callback.searchParams),null);
  assert.equal(tab.getItem(REQUEST),null);
});

test('rejects duplicate inputs, mismatched state, stale requests and unregistered callback forms',async()=>{
  const tab=storage();
  const query=new URL(await beginHandoff(tab,club)).searchParams;
  const state=query.get('state');
  const bad=new URLSearchParams(query);
  bad.append('state',state);
  assert.equal(invitation(bad),null);
  for(const origin of ['http://example.org','https://user@example.org','https://example.org/path','https://example.org?redirect=1','//example.org'])
    assert.equal(registeredOrigin(origin),'');
  for(const redirect_uri of [school+'/auth/callback',school+'/auth/web-callback/other',club+'/auth/web-callback',school+'/auth/web-callback?bad=1']){
    assert.throws(()=>grantUrl({code:grant,state,redirect_uri},state,school));
  }
  assert.equal(consumeHandoff(tab,new URLSearchParams({state:'b'.repeat(43),code:grant})),null);
  tab.setItem(REQUEST,JSON.stringify({state,verifier:grant,created:Date.now()-601000}));
  assert.equal(consumeHandoff(tab,new URLSearchParams({state,code:grant})),null);
  assert.equal(validSession('club-token'),false);
  assert.equal(validSession('px1.'+grant),true);
});

test('free active players and paid students only, including after a refund or expiry',()=>{
  const player=member({identity_id:id,expires_at,role:'player'});
  assert.equal(schoolOpen(player,null),true);
  assert.equal(member({...player,role:'parent'}),null);
  assert.equal(member({...player,expires_at:'2000-01-01'}),null);
  const fan=member({...player,role:'fan'});
  const receipt={status:'active',expires_at,currency:'EUR'};
  assert.equal(schoolOpen(fan,receipt),true);
  assert.equal(paid({...receipt,expires_at:null}),false);
  assert.equal(paid({...receipt,expires_at:'2000-01-01'}),false);
  for(const status of ['parent_only','pending','none','refunded','past_due','age_review_required'])
    assert.equal(schoolOpen(fan,{...receipt,status}),false);
});

test('a school-only controller never asks for an OS profile or exchanges a legacy bearer',async()=>{
  for(const status of [200,401]){
    const calls=[];
    let checked;
    const controller=createMobileAuthController({
      baseUrl:school,schoolOnly:value=>checked=value,
      storage:{readToken:()=> 'px1.'+grant,write:()=>assert.fail('club storage'),clear:()=>{}},
      fetch:async request=>{
        calls.push(request.url);
        assert.equal(request.credentials,'omit');
        return Response.json(status===200?{role:'player',identity_id:id,expires_at}:{code:'session_expired'},{status});
      }
    });
    await controller.bootstrap();
    assert.deepEqual(calls,[school+'/api/playerx/auth/me']);
    assert.equal(checked?.identity_id,status===200?id:undefined);
    assert.equal(controller.getState().status,status===200?'authenticated':'anonymous');
    await assert.rejects(controller.approvePlayerX({consent:true}));
    controller.dispose();
  }
});

test('school manager rail exposes the assigned school, quizzes and school settings only',()=>{
  const permissions=['playerx:read','playerx:write'],owner='lefteria_fc_academy';
  const user={role:'school_manager',permissions,organizations:[{id:owner}]};
  assert.deepEqual(hubEditorialOrganizations(user),[owner]);
  assert.deepEqual(schoolManagementOrganizations(user),[owner]);
  assert.deepEqual(hubEditorialOrganizations({...user,permissions:['news:*']}),[]);
  assert.deepEqual(workspaceDirectoryFor({...user,organizations:[]}),[]);
  const directory=workspaceDirectoryFor(user);
  assert.deepEqual(directory.map(s=>s.id),['education']);
  assert.deepEqual(directory[0].links.map(l=>l.id),['hub_editorial','hub-quizzes','school-settings']);
  for(const link of directory[0].links)assert.ok(schoolManagerPath(new URL(link.href,club).pathname));
  assert.equal(schoolManagerPath('/admin/playerx/quizzes'),true);
  assert.equal(schoolManagerPath('/admin/playerx/finance'),false);
  for(const path of ['/admin','/admin/users','/admin/finance','/admin/hub/subscriptions','/admin/settings/providers','/admin/academy','/admin/hub/player-quizzes/extra'])
    assert.equal(schoolManagerPath(path),false);
  const progress={organization_id:owner,learners:2,assigned_units:3,completed_lessons:1,assessments:0};
  assert.deepEqual(schoolProgress(progress),progress);
  for(const invalid of [{learners:-1},{organization_id:'lefteria_fc'},{name:'private'},{assessments:1.5}])
    assert.equal(schoolProgress({...progress,...invalid}),null);
});

test('school pages and callback stay private, and parent education stays in the club app',()=>{
  for(const path of ['/playerx','/auth/callback','/auth/web-callback','/app/playerx/web-approve','/api/playerx/auth/me','/app/playerx/authorize','/admin/playerx'])
    assert.ok(isPrivateIndexPath(path));
  const app=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');
  assert.match(app,/activeTab === 'education' && role === 'parent'/);
  assert.match(app,/playerXOrigin&&\(activeTab==='traininghub'\|\|activeTab==='hub'\)&&\(role==='player'\|\|role==='fan'\)/);
  assert.match(app,/MobilePersonalLearningJourney/);
});

test('installed apps cannot consume browser approval or callback state',async()=>{
  const tab=storage();
  const url=new URL(await beginHandoff(tab,club));
  const params=url.searchParams;
  const state=params.get('state');
  assert.equal(invitation(params,false),null);
  for(const client of ['ios','android']){
    params.set('client',client);
    assert.equal(invitation(params),null);
    assert.equal(invitation(params,false).client,client);
    const data={code:grant,redirect_uri:school+'/auth/callback',state};
    assert.throws(()=>grantUrl(data,state,school));
    assert.equal(new URL(grantUrl(data,state,school,false)).pathname,'/auth/callback');
    assert.throws(()=>grantUrl({...data,redirect_uri:school+'/auth/web-callback'},state,school,false));
  }
  for(const host of ['os','playerx']){
    const association=readFileSync(new URL('../../native/member-apps/associations/'+host+'/apple-app-site-association.template',import.meta.url),'utf8');
    assert.doesNotMatch(association,/web-approve|web-callback/);
  }
  const fallback=readFileSync(new URL('../src/routes/auth/callback/+page.svelte',import.meta.url),'utf8');
  assert.doesNotMatch(fallback,/consumeHandoff|sessionStorage|exchange/);
});

test('club parent education works for a paid parent or dual plan without starting a player lesson',()=>{
  const app=readFileSync(new URL('../src/routes/app/[...path]/+page.svelte',import.meta.url),'utf8');
  assert.match(app,/role==='fan'&&activeTab==='hub'[\s\S]{1,140}<MobileFanPayablHub \{controller\} parentsOnly/);
  for(const audience_parent of [true,false])for(const audience_player of [true,false]){
    const active={status:'active',audience_parent,audience_player};
    assert.equal(fanLessonAllowed(active,'parent',true),audience_parent);
    assert.equal(fanLessonAllowed(active,'player',true),false);
    assert.equal(fanLessonAllowed(active,'player',false),audience_player);
    for(const status of ['none','pending','past_due','age_review_required'])
      assert.equal(fanLessonAllowed({...active,status},'parent',true),false);
  }
  assert.equal(fanLessonAllowed(null,'parent',true),false);
});
