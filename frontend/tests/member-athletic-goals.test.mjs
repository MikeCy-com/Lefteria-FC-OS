import test from 'node:test';
import assert from 'node:assert/strict';
import {isKnownClubPlayer, memberAthleticGoals} from '../src/lib/mobile/athletic-goals.ts';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';

const identityId='11111111-1111-4111-8111-111111111111';
const child='academy-child', sibling='academy-sibling', academy='lefteria_fc_academy';
const goal={id:'22222222-2222-4222-8222-222222222222',title:'Έλεγχος μπάλας',status:'active',progress:0,target_date:null};
const envelope=(player=child, goals=[goal])=>({identity_id:identityId,player_id:player,organization_id:academy,goals});

test('member goals accept only the agreed publication fields for the exact member and athlete',()=>{
  assert.deepEqual(memberAthleticGoals(envelope(),identityId,child),[goal]);
  assert.deepEqual(memberAthleticGoals(envelope(child,[]),identityId,child),[]);
  const completed={...goal,status:'completed',progress:100,target_date:'2028-02-29'};
  assert.deepEqual(memberAthleticGoals(envelope(child,[completed]),identityId,child),[completed]);
  for(const input of [{...envelope(),organization_id:'lefteria_fc'},envelope(sibling),
    {...envelope(),identity_id:'someone-else'},{...envelope(),history:[]},envelope(child,[goal,goal]),
    ...[{note:'staff only'},{title:' '},{progress:101},{progress:null},{progress:30.5},{progress:100},{status:'archived'},
      {target_date:'2026-02-29'}].map(change=>envelope(child,[{...goal,...change}]))]){
    assert.throws(()=>memberAthleticGoals(input,identityId,child));
  }
});

function fixture(role, readGoals) {
  const requests=[];
  const controller=createMobileAuthController({
    baseUrl:'https://club.example',storage:{readToken:()=>'synthetic',write(){},clear(){}},
    async fetch(input, init) {
      const request=new Request(input, init),url=new URL(request.url);
      if(url.pathname.endsWith('/me'))return Response.json({id:identityId,role,name:'Test',phone:'+35799000000',
        platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-01T00:00:00Z',
        linked_player_id:role==='player'?child:null,available_roles:[role],current_role_available:true});
      if(url.pathname.endsWith('/organization')||url.pathname.endsWith('/management/workspace'))
        return Response.json({organization_id:academy,organization_name:'Academy',available_organizations:[{id:academy,name:'Academy'}],requires_organization_selection:false});
      if(url.pathname.endsWith('/family'))return Response.json({children:[child,sibling].map(id=>({
        id,name:id,organization_id:academy,team_type:'Academy',team_id:null,academy_group_ids:[]}))});
      if(url.pathname.endsWith('/logout'))return Response.json({});
      if(url.pathname.endsWith('/athletic-goals')){
        assert.equal(request.method,'GET');assert.equal(request.cache,'no-store');
        assert.equal(request.headers.get('authorization'),'Bearer synthetic');
        assert.equal(url.search,'');
        requests.push(url.pathname);return readGoals(url.pathname);
      }
      throw Error('Unexpected request '+url.pathname);
    }
  });
  return {controller,requests};
}

test('parent uses only a current selected child, rejects a sibling response and clears a response after revocation',async()=>{
  let respond;
  let handler=()=>Response.json(envelope(child));
  const {controller,requests}=fixture('parent',(...args)=>handler(...args));
  await controller.bootstrap();
  assert.equal(controller.athleticGoalsSession(identityId,child),null);
  await controller.loadFamily();
  assert.equal(controller.athleticGoalsSession(identityId),null);
  assert.equal(controller.athleticGoalsSession(identityId,'outside'),null);
  assert.equal(controller.athleticGoalsSession('different',child),null);
  const session=controller.athleticGoalsSession(identityId,child);
  assert.deepEqual(await session.read(new AbortController().signal),[goal]);
  const other=controller.athleticGoalsSession(identityId,sibling);
  await assert.rejects(other.read(new AbortController().signal));
  handler=()=>new Promise(resolve=>{respond=resolve;});
  const delayed=session.read(new AbortController().signal);
  await controller.logout();
  respond(Response.json(envelope()));
  await assert.rejects(delayed);
  assert.equal(session.isCurrent(),false);
  assert.deepEqual(requests,[child,sibling,child].map(id=>'/api/mobile/family/children/'+id+'/athletic-goals'));
});

test('self player uses a server-derived route and cannot ask for another athlete',async()=>{
  const {controller,requests}=fixture('player',()=>Response.json(envelope()));
  await controller.bootstrap();
  assert.equal(controller.athleticGoalsSession(identityId,sibling),null);
  const session=controller.athleticGoalsSession(identityId);
  assert.deepEqual(await session.read(new AbortController().signal),[goal]);
  const aborted=new AbortController();aborted.abort();
  await assert.rejects(session.read(aborted.signal));
  assert.deepEqual(requests,['/api/mobile/player/athletic-goals']);
});


test('only a verified Club calendar belonging to this exact self player hides the Academy section',()=>{
  const data={role:'player',identity_id:identityId,selected_player_id:child,organization_id:'lefteria_fc',players:[{id:child,organization_id:'lefteria_fc'}]};
  assert.equal(isKnownClubPlayer(data,identityId,child),true);
  for(const other of [null,{...data,identity_id:'different'},{...data,role:'parent'},{...data,selected_player_id:sibling},
    {...data,organization_id:academy},{...data,players:[...data.players,{id:sibling,organization_id:academy}]}]){
    assert.equal(isKnownClubPlayer(other,identityId,child),false);
  }
});

test('self without eligible Academy access gets a neutral result, while service errors and parent denial remain unavailable',async()=>{
  let status=403;
  const self=fixture('player',()=>Response.json({},{status})).controller;
  await self.bootstrap();
  const session=self.athleticGoalsSession(identityId);
  assert.equal(await session.read(new AbortController().signal),null);
  status=503;await assert.rejects(session.read(new AbortController().signal));
  const parent=fixture('parent',()=>Response.json({},{status:403})).controller;
  await parent.bootstrap();await parent.loadFamily();
  await assert.rejects(parent.athleticGoalsSession(identityId,child).read(new AbortController().signal));
});
