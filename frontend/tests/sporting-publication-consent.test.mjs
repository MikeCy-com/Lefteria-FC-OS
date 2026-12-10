import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';
import {validSportingConsent,validSportingDecision} from '../src/lib/mobile/sporting-publication.ts';

const actor='11111111-1111-4111-8111-111111111111',player='academy-child',owner='lefteria_fc_academy';
const route='/api/mobile/family/sporting-publication/consent';
const receipt={player_id:player,status:'not_granted',revision:0,policy_version:1,can_grant:false};
const grant={operation:'grant',revision:0,policy_version:1,request_id:'22222222-2222-4222-8222-222222222222'};

test('sporting consent and decisions accept only exact current policy fields',()=>{
  assert.equal(validSportingConsent(receipt,player),true);
  assert.equal(validSportingConsent({...receipt,status:'granted',revision:1},player),true);
  assert.equal(validSportingDecision(grant),true);
  for(const patch of [{player_id:'other'},{status:'granted'},{revision:-1},{revision:'0'},
    {policy_version:2},{can_grant:1},{private_phone:'never'},{revision:2147483647}])
    assert.equal(validSportingConsent({...receipt,...patch},player),false);
  for(const patch of [{operation:'approve'},{policy_version:2},{revision:-1},
    {request_id:'00000000-0000-0000-0000-000000000000'},{player_id:'other'},{request_id:'invalid'}])
    assert.equal(validSportingDecision({...grant,...patch}),false);
});

test('Parent consent capability cannot cross child or session boundaries',async()=>{
  let next=Response.json(receipt),held=null;
  const calls=[];
  const controller=createMobileAuthController({
    baseUrl:'https://club.example',storage:{readToken:()=> 'synthetic',write(){},clear(){}},
    async fetch(input,init){
      const request=new Request(input,init),path=new URL(request.url).pathname;
      if(path.endsWith('/me'))return Response.json({id:actor,role:'parent',name:'Synthetic Parent',phone:'+35799000000',
        platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-01T00:00:00Z',
        available_roles:['parent'],current_role_available:true});
      if(path.endsWith('/organization')||path.endsWith('/management/workspace'))return Response.json({
        organization_id:owner,organization_name:'Academy',available_organizations:[{id:owner,name:'Academy'}],
        requires_organization_selection:false});
      if(path.endsWith('/family'))return Response.json({children:[
        {id:player,name:'Synthetic Child',organization_id:owner,team_type:'Academy',team_id:null,academy_group_ids:[]},
        {id:'club-player',name:'Club player',organization_id:'lefteria_fc',team_type:'First Team',team_id:null,academy_group_ids:[]}
      ]});
      if(path.endsWith('/logout'))return Response.json({});
      if(path===route){
        calls.push({body:await request.json(),method:request.method,cache:request.cache,authorization:request.headers.get('authorization')});
        return held?await held.promise:next;
      }
      throw new Error(path);
    }
  });
  await controller.bootstrap();
  assert.equal(controller.guardianSportingConsentSession(actor,player),null);
  await controller.loadFamily();
  assert.equal(controller.guardianSportingConsentSession('other',player),null);
  assert.equal(controller.guardianSportingConsentSession(actor,'unrelated'),null);
  assert.equal(controller.guardianSportingConsentSession(actor,'club-player'),null);
  const session=controller.guardianSportingConsentSession(actor,player);
  assert.ok(session?.isCurrent());
  assert.equal(calls.length,0);
  assert.deepEqual(await session.consent(),receipt);
  assert.deepEqual(calls[0],{body:{player_id:player,operation:'read'},method:'POST',cache:'no-store',authorization:'Bearer synthetic'});
  assert.equal(await session.consent({...grant,policy_version:2}),null);
  assert.equal(calls.length,1);
  next=Response.json({...receipt,player_id:'sibling'});
  assert.equal(await session.consent(),null);
  next=Response.json({...receipt,status:'granted',revision:1,can_grant:true});
  assert.equal((await session.consent(grant))?.status,'granted');
  assert.deepEqual(calls.at(-1).body,{player_id:player,operation:'grant',policy_version:1,revision:0,request_id:grant.request_id});
  const withdraw={...grant,operation:'withdraw',revision:1,request_id:'33333333-3333-4333-8333-333333333333'};
  next=Response.json({...receipt,revision:2});
  assert.deepEqual(await session.consent(withdraw),{...receipt,revision:2});
  next=Response.json({code:'role_unavailable'},{status:403});
  assert.equal(await session.consent(),null);
  held=Promise.withResolvers();
  const late=session.consent();
  await controller.logout();
  held.resolve(Response.json({...receipt,status:'granted',revision:3}));
  assert.equal(await late,null);
  assert.equal(session.isCurrent(),false);
  const before=calls.length;
  assert.equal(await session.consent(),null);
  assert.equal(calls.length,before);
});

test('child profile uses a separate confirmed optional sporting consent panel',()=>{
  const read=path=>readFileSync(new URL('../src/lib/mobile/components/'+path,import.meta.url),'utf8');
  const panel=read('MobileSportingPublicationConsent.svelte');
  const parent=read('MobileParentChildProfile.svelte');
  assert.ok(compile(panel,{filename:'MobileSportingPublicationConsent.svelte',generate:'client'}).js.code.length>100);
  assert.match(parent,/\{#if child\.organization_id === 'lefteria_fc_academy' && child\.team_type === 'Academy'\}\s*\{#key JSON\.stringify\(\[identityId,child\.id\]\)\}\s*<MobileSportingPublicationConsent/);
  assert.match(panel,/operation==='grant'&&\(!record\.can_grant\|\|record\.status!=='not_granted'\|\|!confirmed\)/);
  assert.match(panel,/document\.visibilityState==='visible'/);
  assert.match(panel,/Ανάκληση άδειας/);
  assert.match(panel,/Η άδεια από μόνη της δεν ενεργοποιεί τη δημοσίευση/);
  assert.doesNotMatch(panel,/localStorage|sessionStorage/);
});
