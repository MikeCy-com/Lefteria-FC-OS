import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';

const parentId='21111111-1111-4111-8111-111111111111';
const child={id:'academy-child',name:'Synthetic learner',organization_id:'lefteria_fc_academy',team_type:'Academy',team_id:null,academy_group_ids:[]};
const team={...child,id:'senior',team_type:'First Team',organization_id:'lefteria_fc'};

async function fixture(role='parent'){
  const calls=[];
  let response;
  const controller=createMobileAuthController({
    baseUrl:'https://club.example',storage:{readToken:()=> 'isolated-member',write(){},clear(){}},
    async fetch(input,init){
      const request=new Request(input,init);
      const {pathname,search}=new URL(request.url);
      if(pathname.endsWith('/auth/me'))return Response.json({
        id:parentId,name:'Synthetic',role,phone:'+35799000000',
        current_role_available:true,available_roles:[role],platform:'Web/PWA',
        created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-01T00:00:00Z'
      });
      if(pathname.endsWith('/family'))return Response.json({children:[child,team]});
      if(pathname.endsWith('/logout'))return Response.json({});
      calls.push({pathname,search,cache:request.cache,body:request.method==='GET'?null:await request.json()});
      return Response.json(response);
    }
  });
  await controller.bootstrap();
  if(role==='parent')await controller.loadFamily();
  return {controller,calls,respond(value){response=value;}};
}

test('learning and guardian sharing require a linked Academy learner and explicit access',async()=>{
  const {controller,calls,respond}=await fixture();
  for(const id of ['other',team.id]){
    assert.equal(controller.guardianLearningSummarySession(parentId,id),null);
    assert.equal(controller.guardianEducationalShareSession(id),null);
  }
  assert.equal(controller.guardianLearningSummarySession('other',child.id),null);
  const summary=controller.guardianLearningSummarySession(parentId,child.id);
  const share=controller.guardianEducationalShareSession(child.id);
  assert.ok(summary&&share);
  assert.equal(calls.length,0);
  respond({status:'available',unit_number:2,lesson_completed:true,assessment_completed:false,grade:10});
  assert.equal(await summary.read(),null);
  respond({status:'not_started'});
  assert.deepEqual(await summary.read(),{status:'not_started'});
  respond({status:'not_granted',policy_version:1,revision:0});
  assert.equal((await share.consent()).status,'not_granted');
  assert.deepEqual(calls.map(c=>c.body),[{player_id:child.id},{player_id:child.id},{player_id:child.id,operation:'read'}]);
  assert.ok(calls.every(c=>c.cache==='no-store'&&c.search===''));
  await controller.logout();
  assert.equal(await summary.read(),null);
  assert.equal(await share.consent(),null);
  assert.equal(calls.length,3);
});

test('a different badge, format or private details cannot authorize a preview',async()=>{
  const {controller,respond}=await fixture();
  const session=controller.guardianEducationalShareSession(child.id);
  const card={status:'authorized',catalog_version:1,code:'first_lesson',format:'story'};
  for(const patch of [{code:'first_assessment'},{format:'square'},{name:'Synthetic learner'}]){
    respond({...card,...patch});
    assert.equal(await session.authorize('first_lesson','story'),null);
  }
  respond(card);
  assert.deepEqual(await session.authorize('first_lesson','story'),card);
});

test('player celebration reads do not share, acknowledge or reveal unrelated achievements',async()=>{
  const {controller,calls,respond}=await fixture('player');
  assert.equal(controller.guardianEducationalShareSession(child.id),null);
  assert.equal(controller.educationalShareSession(),null);
  const session=controller.educationalCelebrationSession();
  respond({status:'available',catalog_version:1,pending:['first_lesson']});
  assert.deepEqual((await session.read()).pending,['first_lesson']);
  assert.equal(calls.length,1);
  assert.equal(calls[0].body,null);
  assert.equal(await session.read('first_lesson'),null);
  assert.deepEqual(calls[1].body,{code:'first_lesson'});
});

test('education controls compile without accessibility warnings or separate persistence',()=>{
  for(const name of ['GuardianLearningSummary','GuardianEducationalSharing','EducationalSharePanel','EducationalCelebration']){
    const filename='Mobile'+name+'.svelte';
    const source=readFileSync(new URL('../src/lib/mobile/components/'+filename,import.meta.url),'utf8');
    assert.deepEqual(compile(source,{filename,generate:'client'}).warnings.map(w=>w.code),[],filename);
    assert.doesNotMatch(source,/sessionStorage|localStorage|indexedDB|navigator\.share|navigator\.clipboard|fetch\(|\{@html/);
    assert.match(source,/visibilitychange/);
    assert.match(source,/:focus-visible/);
  }
});
