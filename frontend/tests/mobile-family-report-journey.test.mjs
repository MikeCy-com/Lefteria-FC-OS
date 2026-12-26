import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';

const source=name=>readFileSync(new URL('../src/lib/mobile/components/Mobile'+name+'.svelte',import.meta.url),'utf8');
const target={id:'player-1',organization_id:'lefteria_fc_academy',name:'Παίκτης δοκιμής'};
const requestId='22222222-2222-4222-8222-222222222222';
const message='Καλή συνεργασία με τους συμπαίκτες στην προπόνηση.';
const receipt={id:'33333333-3333-4333-8333-333333333333',player_id:target.id,organization_id:target.organization_id};

async function setup(role='coach'){
  const requests=[];
  let response=receipt;
  const controller=createMobileAuthController({
    baseUrl:'https://club.example',storage:{readToken:()=> 'isolated-coach',write(){},clear(){}},
    async fetch(input,init){
      const request=new Request(input,init);
      const {pathname}=new URL(request.url);
      if(pathname.endsWith('/auth/me'))return Response.json({
        id:'11111111-1111-4111-8111-111111111111',name:'Synthetic',role,phone:'+35799000000',
        current_role_available:true,available_roles:[role],platform:'Web/PWA',
        created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-01T00:00:00Z'
      });
      requests.push(request);
      return Response.json(response);
    }
  });
  await controller.bootstrap();
  return {controller,requests,respond(value){response=value;}};
}

test('family reports require the active coach, valid target and a non-empty bounded body',async()=>{
  const parent=await setup('parent');
  await assert.rejects(parent.controller.publishFamilyCoachReport(target,requestId,message));
  assert.equal(parent.requests.length,0);
  const coach=await setup();
  for(const body of ['   ','α'.repeat(1601)]){
    await assert.rejects(coach.controller.publishFamilyCoachReport(target,requestId,body));
  }
  await assert.rejects(coach.controller.publishFamilyCoachReport({...target,organization_id:'other'},requestId,message));
  assert.equal(coach.requests.length,0);
});

test('out-of-scope receipts cannot confirm a report and retry keeps private text out of the URL',async()=>{
  const coach=await setup();
  const publish=()=>coach.controller.publishFamilyCoachReport(target,requestId,message);
  for(const patch of [{player_id:'other'},{organization_id:'lefteria_fc'},{id:''}]){
    coach.respond({...receipt,...patch});
    await assert.rejects(publish(),/Unverified family report receipt/);
  }
  coach.respond(receipt);
  await publish();
  assert.equal(coach.requests.length,4);
  for(const request of coach.requests){
    assert.equal(request.method,'POST');
    assert.equal(request.cache,'no-store');
    assert.equal(request.url,'https://club.example/api/mobile/coach/players/player-1/family-reports');
    assert.deepEqual(await request.json(),{organization_id:target.organization_id,request_id:requestId,text:message});
  }
});

test('the family preview is optional and its lifetime belongs to a single selected player',()=>{
  const composer=source('FamilyReportComposer');
  assert.match(source('CoachFeedbackComposer'),/\{#key key\(selected\)\}<MobileFamilyReportComposer/);
  assert.match(composer,/type="button" bind:this=\{previewButton\}/);
  assert.match(composer,/if\(text!==lastText\).*crypto\.randomUUID\(\)/);
  assert.equal(composer.match(/type="submit"/g)?.length,1);
  assert.match(composer,/await controller\.publishFamilyCoachReport\(target,requestId,text\);\s*published=true/);
  assert.match(composer,/maxlength="1600"/);
  assert.doesNotMatch(composer,/localStorage|sessionStorage|indexedDB|document\.cookie|fetch\(|\{@html/);
});

test('a family report and a personal draft cannot race or silently abandon the selected player',()=>{
  const parent=source('CoachFeedbackComposer');
  const family=source('FamilyReportComposer');
  assert.match(parent,/if\(playerKey!==selectedKey\|\|stage!=='edit'\)return/);
  assert.match(parent,/id="coach-feedback-player" value=\{selectedKey\} disabled=\{stage!=='edit'\|\|busy\|\|familyPending\}/);
  assert.match(parent,/if\(busy\|\|familyPending\|\|stage!=='edit'\|\|next===selectedKey\)return/);
  assert.match(parent,/if\(!selected\|\|busy\|\|familyPending\|\|stage!=='edit'/);
  assert.match(parent,/!confirmed&&\(familyDirty\|\|observation\.trim\(\)\|\|focusPoint\.trim\(\)\)/);
  assert.match(parent,/if\(familyDirty&&!confirmed\)/);
  assert.match(parent,/locked=\{busy\} onState=\{reportState\}/);
  assert.match(family,/if\(pending\|\|locked\|\|published\|\|!text\)return/);
  assert.match(family,/onState\(coachFeedbackTargetKey\(target\),!!report\.trim\(\),pending\)/);
  assert.doesNotMatch(parent,/beforeNavigate|onbeforeunload/);
});

test('reports retain identity, trusted month, selected match scope and keyboard return',()=>{
  const reports=source('CoachReports');
  assert.match(reports,/isTrustedRoleHomeContext\(loaded, 'coach', identityId, null, today\)/);
  assert.match(reports,/if \(matchRequest !== request \|\| current !== scope\) return/);
  assert.match(reports,/report = approvedCoachReport\(data\)/);
  assert.match(reports,/heading\.focus\(/);
  assert.match(reports,/button\?\.focus\(\)/);
  for(const name of ['CoachReports','FamilyReportComposer','CoachFeedbackComposer']){
    const result=compile(source(name),{filename:'Mobile'+name+'.svelte',generate:'client'});
    assert.deepEqual(result.warnings.map(w=>w.code),[],name);
  }
});
