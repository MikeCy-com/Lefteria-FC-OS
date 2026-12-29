import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
import {currentWorkspaceDestination,searchWorkspaceDirectory} from '../src/lib/admin/workspace-navigation.ts';
import {adminRoleActions} from '../src/lib/admin/admin-role-workflows.ts';
import {hubRouteOrganization,hubReturnHref} from '../src/lib/admin/hub-workspace-access.ts';

const academy='lefteria_fc_academy',team='lefteria_fc';
const actor=(role,permissions,owners=[team,academy])=>({
  id:'synthetic',name:'Test',username:'test',role,permissions,organizations:owners.map(id=>({id,name:id}))
});
const scope=owner=>new URLSearchParams({organization_id:owner});
const routes=(user,query)=>workspaceDirectoryFor(user,query).find(area=>area.id==='education')?.links??[];
const page=name=>readFileSync(new URL('../src/routes/admin/hub/'+name+'+page.svelte',import.meta.url),'utf8');

test('only an absent owner selects the first granted organization on a School subpage',()=>{
  for(const owners of [[team,academy],[academy,team]]){
    assert.equal(hubRouteOrganization(new URLSearchParams(),owners),owners[0]);
    assert.equal(hubRouteOrganization(scope(owners[1]),owners),owners[1]);
  }
  for(const query of [scope(''),scope('unknown'),scope(team),
    new URLSearchParams('organization_id='+academy+'&organization_id='+academy),
    new URLSearchParams('organization_id='+academy+'&organization_id='+team)]){
    assert.equal(hubRouteOrganization(query,[academy]),null);
  }
  assert.equal(hubRouteOrganization(scope(team),[]),null);
  assert.equal(hubRouteOrganization(new URLSearchParams(),[]),null);
});

test('same-window School links keep the owner on the rail, in search, and on return',()=>{
  const user=actor('super_admin',['*:*']);
  for(const owner of [team,academy]){
    const query=scope(owner);
    query.set('unrelated','discard');
    const areas=workspaceDirectoryFor(user,query);
    const school=searchWorkspaceDirectory(areas,'Training Hub');
    assert.deepEqual(school.map(area=>area.id),['education']);
    for(const [id,path] of [['hub_editorial',''],['hub-quizzes','/player-quizzes'],['hub_subscriptions','/subscriptions']]){
      const href='/admin/hub'+path+'?organization_id='+owner;
      assert.equal(school[0].links.find(link=>link.id===id)?.href,href);
      assert.equal(currentWorkspaceDestination(areas,href)?.link.id,id);
    }
    assert.equal(hubReturnHref(user,owner,'hub-fans'),'/admin/hub?organization_id='+owner+'#hub-fans');
    assert.equal(hubReturnHref(user,owner,'hub-settings'),'/admin/hub?organization_id='+owner+(owner===academy?'#hub-settings':'#hub-library'));
  }
  assert.deepEqual(workspaceDirectoryFor(user,scope(academy)).filter(a=>a.id!=='education'),workspaceDirectoryFor(user).filter(a=>a.id!=='education'));
  for(const name of ['','player-quizzes/','subscriptions/']){
    assert.doesNotMatch(page(name),/window\.open\(|target=["']_blank/);
  }
});

test('School-only management gets a single settings destination and finance never inherits editorial access',()=>{
  const manager=actor('manager',['academy:read']);
  const settings='/admin/hub?organization_id='+academy+'#hub-settings';
  assert.deepEqual(routes(manager).map(link=>link.href),[settings]);
  assert.equal(adminRoleActions(manager).find(link=>link.id==='hub_editorial')?.href,settings);
  const finance=actor('super_admin',['finance:read']);
  assert.deepEqual(routes(finance,scope(team)).map(link=>link.id),['hub_subscriptions']);
  assert.equal(hubReturnHref(finance,team,'hub-fans'),null);
  assert.equal(hubReturnHref(actor('super_admin',['finance:read','academy:read']),academy,'hub-fans'),settings);
  assert.equal(hubReturnHref(actor('editor',['news:read']),academy,'hub-settings'),'/admin/hub?organization_id='+academy+'#hub-library');
  assert.equal(hubReturnHref(actor('editor',['news:read'],[team]),academy,'hub-library'),null);
  for(const role of ['coach','marketing','accountant','cashier','matchday_editor']){
    const user=actor(role,['*:*']);
    assert.deepEqual(routes(user,scope(team)),[]);
    assert.equal(hubReturnHref(user,team,'hub-library'),null);
  }
});

test('query-only quiz navigation checks the effective organization before discarding a draft',()=>{
  const quiz=page('player-quizzes/');
  assert.match(quiz,/hubRouteOrganization\(page\.url\.searchParams,permitted\)/);
  assert.match(quiz,/target\?\.pathname===page\.url\.pathname&&[\s\S]*?hubRouteOrganization\(target\.searchParams,permitted\)===organization\)return/);
  assert.match(quiz,/if\(!mayLeaveQuiz\(\)\)navigation\.cancel\(\)/);
  assert.match(quiz,/if\(mayLeaveQuiz\(\)\)void auth\.logout\(\)/);
  assert.match(quiz,/\{#if permitted\.length&&!organization\}/);
});
