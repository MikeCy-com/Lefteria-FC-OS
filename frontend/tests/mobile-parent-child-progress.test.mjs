import test from 'node:test';
import assert from 'node:assert/strict';
import { childProfileHref, verifiedGuardianChildProgress } from '../src/lib/mobile/parent-child-progress.ts';
import { createMobileAuthController } from '../src/lib/mobile/controller.ts';

const parentId='11111111-1111-4111-8111-111111111111';
const player='academy-child', owner='lefteria_fc_academy';
const report={id:'22222222-2222-4222-8222-222222222222',text:'Ορατή παρατήρηση για την προπόνηση.',published_at:'2026-12-03T14:00:00Z'};
const data={player_id:player,organization_id:owner,training_hub_eligible:true,coach_reports:[report]};

test('only the exact linked-child projection and explicitly shared report shape are accepted',()=>{
  assert.equal(verifiedGuardianChildProgress(data,player,owner),true);
  assert.equal(verifiedGuardianChildProgress({...data,training_hub_eligible:false,coach_reports:[]},player,owner),true);
  for(const patch of [{player_id:'sibling'}, {organization_id:'other'}, {training_hub_eligible:1},
    {birth_date:'private'}, {coach_reports:[{...report,private_note:'staff-only'}]}, {coach_reports:[report,report]},
    {coach_reports:[{...report,published_at:'invalid'}]}, {coach_reports:[{...report,text:''}]}]) {
    assert.equal(verifiedGuardianChildProgress({...data,...patch},player,owner),false);
  }
  assert.equal(verifiedGuardianChildProgress({...data,organization_id:'lefteria_fc'},player,'lefteria_fc'),false);
  const url=new URL(childProfileHref('a&tab=chat',true),'https://example.test');
  assert.equal(url.pathname,'/app'); assert.equal(url.searchParams.get('player_id'),'a&tab=chat');
  assert.deepEqual(url.searchParams.getAll('tab'),['children']); assert.equal(url.searchParams.get('view'),'progress');
});

test('guardian progress checks the current family before reading and discards a late response after logout',async()=>{
  let complete;const delayed=new Promise(resolve=>{complete=resolve;});const reads=[];
  const controller=createMobileAuthController({
    baseUrl:'https://club.example', storage:{readToken:()=> 'synthetic',write(){},clear(){}},
    async fetch(request){
      const {pathname} = new URL(request.url);
      if (pathname.endsWith('/me'))return Response.json({id:parentId,role:'parent',name:'Parent',phone:'+35799000000',
        platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-12-01T00:00:00Z',available_roles:['parent'],current_role_available:true});
      if ((pathname.endsWith('/organization') || pathname.endsWith('/management/workspace')))return Response.json({organization_id:owner,organization_name:'Academy',available_organizations:[{id:owner,name:'Academy'}],requires_organization_selection:false});
      if (pathname.endsWith('/family'))return Response.json({children:[{id:player,name:'Player',organization_id:owner,team_type:'Academy',team_id:null,academy_group_ids:[]}]});
      if (pathname.endsWith('/logout'))return Response.json({});
      if (pathname.endsWith('/training-progress')){reads.push({pathname,method:request.method,cache:request.cache});return delayed;}
      throw new Error(pathname);
    }
  });
  await controller.bootstrap();
  assert.equal(controller.guardianChildProgressSession(parentId,player),null);
  await controller.loadFamily();
  assert.equal(controller.guardianChildProgressSession('other',player),null);
  assert.equal(controller.guardianChildProgressSession(parentId,'other-child'),null);
  const session=controller.guardianChildProgressSession(parentId,player);
  assert.ok(session?.isCurrent());
  assert.deepEqual(reads,[]);
  const result=session.read(new AbortController().signal);
  await controller.logout();complete(Response.json(data));
  await assert.rejects(result);
  assert.equal(session.isCurrent(),false);
  assert.deepEqual(reads,[{pathname:'/api/mobile/family/children/academy-child/training-progress',method:'GET',cache:'no-store'}]);
});
