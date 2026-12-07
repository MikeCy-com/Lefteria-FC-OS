import test from 'node:test';
import assert from 'node:assert/strict';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';
import {clubToday} from '../src/lib/mobile/calendar.ts';
import {readParentTeams,readParentTeamDetail,todayTeamResponses,readGuardianOptions,parentTeamHref,parentTeamActivityHref,parentActivityReturnHref,positionLabel} from '../src/lib/mobile/parent-team.ts';

const actor='11111111-1111-4111-8111-111111111111', owner='lefteria_fc_academy', child='child-1';
const today=clubToday();
const team={id:'group-a',kind:'academy_group',name:'Ακαδημία Κ12',banner_url:null};
const roster=[{id:child,name:'Own child',number:0,position:'Defender'}, {id:'other',name:'Teammate',number:7,position:'Forward'}];
const event={id:'event',kind:'training',title:'Προπόνηση',date:today,end_date:today,start_time:'17:00',location:null,is_cancelled:false};
const reply={event_id:'event',kind:'training',player_id:'other',status:'maybe'};
const detail={player_id:child,organization_id:owner,team,roster,staff:[{name:'Coach',role:'Head Coach'}],today,training_schedule:null,activities:[event],today_rsvps:[reply]};
const parse=(patch={})=>readParentTeamDetail({...detail,...patch},child,owner,team.kind,team.id,today);

test('team membership, player-only fields, correct Cyprus date and roster/event identity are strict',()=>{
  assert.deepEqual(parse(),detail);
  for (const patch of [{player_id:'sibling'},{today:'2018-04-01'},{organization_id:'lefteria_fc'},{team:{...team,id:'other'}},
    {staff:[{...detail.staff[0],email:'private@example.com'}]},{roster:[...roster,{...roster[0]}]},
    {roster:[roster[1]]},{roster:[{...roster[0],birth_date:'private'}]},
    {today_rsvps:[reply,reply]},{today_rsvps:[{...reply,player_id:'other-group'}]},
    {today_rsvps:[{...reply,kind:'match'}]},{activities:[{...event,is_cancelled:true}]},
    {today_rsvps:[{...reply,status:'absent'}]}]) assert.equal(parse(patch),null);
  assert.deepEqual(todayTeamResponses(detail,event).map(r=>r.status),['no_response','maybe']);
  assert.equal(positionLabel('Goalkeeper'),'Τερματοφύλακας');
  assert.deepEqual(parse({team:{...team,banner_url:'javascript:alert(1)'}})?.team.banner_url,null);
});

test('a team activity opens the exact child and calendar event and returns to the same private team',()=>{
  const scopedTeam={...team,id:'ομάδα & U10'};
  for (const kind of ['training','match']) {
    const url=new URL(parentTeamActivityHref(child,scopedTeam,{...event,kind}), 'https://club.example');
    assert.equal(url.pathname,'/app/'+kind+'/event');
    assert.equal(url.searchParams.get('player_id'),child);
    assert.equal(url.searchParams.get('date'),today);
    assert.equal(parentActivityReturnHref(url.searchParams),parentTeamHref(child,team.kind,scopedTeam.id));
  }
  const valid=new URLSearchParams({player_id:child,team_kind:team.kind,team_id:team.id});
  for (const key of valid.keys()) {
    const duplicate=new URLSearchParams(valid);duplicate.append(key,'another');
    assert.equal(parentActivityReturnHref(duplicate),null);
  }
  assert.equal(parentActivityReturnHref(new URLSearchParams({return_to:'https://elsewhere.example'})),null);
  assert.equal(parentTeamActivityHref(child,team,{...event,id:'bad/encoded'}),null);
  assert.equal(parentTeamActivityHref('bad/child',team,event),null);
  assert.equal(parentTeamActivityHref(child,{...team,id:'a'.repeat(129)},event),null);
});

test('team links and adult eligibility carry exact opaque scope',()=>{
  const list={player_id:child,organization_id:owner,teams:[team]};
  assert.deepEqual(readParentTeams(list,child,owner),[team]);
  assert.equal(readParentTeams({...list,teams:[team,team]},child,owner),null);
  assert.equal(readParentTeams(list,'other',owner),null);
  const url=new URL(parentTeamHref('a&tab=chat','academy_group','b/2','m&foo=yes'),'https://club.example');
  assert.deepEqual(Object.fromEntries(url.searchParams),{tab:'children',player_id:'a&tab=chat',view:'team',kind:'academy_group',team_id:'b/2',member_id:'m&foo=yes'});
  const option={key:'a'.repeat(64),name:'Γονέας'};
  assert.deepEqual(readGuardianOptions({parents:[option]}),[option]);
  assert.equal(readGuardianOptions({parents:[{...option,phone:'private'}]}),null);
  assert.equal(readGuardianOptions({parents:[{...option,key:'guardian-id'}]}),null);
  assert.equal(readGuardianOptions({parents:[option,option]}),null);
});

async function parentSession(handler) {
  const calls=[];
  const controller=createMobileAuthController({baseUrl:'https://club.example',storage:{readToken:()=> 'synthetic',write(){},clear(){}},
    async fetch(request){
      const {pathname}=new URL(request.url);
      if (pathname.endsWith('/me')) return Response.json({id:actor,role:'parent',name:'Parent',phone:'+35799000000',platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-01T00:00:00Z',available_roles:['parent'],current_role_available:true});
      if (pathname.endsWith('/organization')) return Response.json({organization_id:owner,organization_name:'Academy',available_organizations:[{id:owner,name:'Academy'}],requires_organization_selection:false});
      if (pathname.endsWith('/family')) return Response.json({children:[{id:child,name:'Own child',organization_id:owner,team_type:'Academy',team_id:null,academy_group_ids:[team.id]}]});
      if (pathname.endsWith('/logout')) return Response.json({});
      calls.push({method:request.method,path:pathname,cache:request.cache});return handler(request);
    }});
  await controller.bootstrap();
  assert.equal(controller.guardianTeamSession(actor,child),null);
  await controller.loadFamily();
  assert.equal(controller.guardianTeamSession(actor,'unlinked'),null);
  assert.equal(controller.guardianTeamSession('different',child),null);
  return {controller,session:controller.guardianTeamSession(actor,child),calls};
}
test('a current child or team read never invites; scoped denials preserve the rest of the Parent account',async()=>{
  const {controller,session,calls}=await parentSession(request=>{
    if(request.url.endsWith('/teams'))return Response.json({player_id:child,organization_id:owner,teams:[team]});
    if(request.url.endsWith('/parents'))return Response.json({parents:[]});
    if(request.url.endsWith('/denied'))return Response.json({error:{code:'family_unavailable',message:'denied'}},{status:403});
    return Response.json(detail);
  });
  const signal=new AbortController().signal;
  assert.deepEqual(await session.list(signal),[team]);
  assert.deepEqual(await session.detail(team.kind,team.id,signal),detail);
  assert.deepEqual(await session.parents(team.id,'other',signal),[]);
  assert.throws(()=>session.parents(team.id,child,signal));
  assert.throws(()=>session.invite(team.id,'other','not-an-opaque-key',signal));
  assert.equal(await session.detail(team.kind,'denied',signal),null);
  assert.equal(controller.getState().user.current_role_available,true);
  assert.equal(calls.length,4);assert.ok(calls.every(c=>c.method==='GET'&&c.cache==='no-store'));
});

test('consent CTA posts only one opaque choice and navigates only from a matching parent-to-parent room',async()=>{
  const expectedId='33333333-3333-4333-8333-333333333333', key='a'.repeat(64), payloads=[];
  const conversation={id:expectedId,organization_id:owner,group_id:team.id,partner_id:'22222222-2222-4222-8222-222222222222',partner_name:'Parent',partner_role:'parent',status:'pending',is_initiator:true};
  let reply=conversation;
  const {session,calls}=await parentSession(async request=>{payloads.push(await request.json());return Response.json(reply);});
  const signal=new AbortController().signal;
  assert.deepEqual(calls,[]);
  assert.equal(await session.invite(team.id,'other',key,signal),expectedId);
  assert.deepEqual(calls,[{method:'POST',path:`/api/mobile/family/children/${child}/teams/${owner}/${team.id}/players/other/parent-conversation`,cache:'no-store'}]);
  assert.deepEqual(payloads,[{parent_key:key}]);
  for(const patch of [{partner_role:'coach'},{organization_id:'lefteria_fc'},{group_id:'another'},{partner_id:actor}]){
    reply={...conversation,...patch};await assert.rejects(session.invite(team.id,'other',key,signal));
  }
});

test('late parent directory results cannot populate a signed-out session',async()=>{
  let complete;const deferred=new Promise(resolve=>{complete=resolve;});
  const {session,controller}=await parentSession(()=>deferred);
  const pending=session.parents(team.id,'other',new AbortController().signal);
  await controller.logout();complete(Response.json({parents:[{key:'b'.repeat(64),name:'Guardian'}]}));
  await assert.rejects(pending);assert.equal(session.isCurrent(),false);
});
