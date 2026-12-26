import test from 'node:test';
import assert from 'node:assert/strict';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
import {searchWorkspaceDirectory, currentWorkspaceDestination} from '../src/lib/admin/workspace-navigation.ts';
import {adminRoleActions} from '../src/lib/admin/admin-role-workflows.ts';

const academy='lefteria_fc_academy';
const user=(role,permissions,organization=academy)=>({
  id:'staff',username:'staff',name:'Staff',role,permissions,
  organizations:[{id:organization,name:organization}]
});
const search=(actor,term)=>searchWorkspaceDirectory(workspaceDirectoryFor(actor),term)
  .flatMap(area=>area.links.map(link=>link.href));
const actions=actor=>adminRoleActions(actor).map(action=>action.href);

test('one schedule per permitted role, reachable from search, quick actions and plan deep links',()=>{
  for(const actor of [user('super_admin',['*:*']),user('manager',['training:read']),
    user('coach',['training:read_assigned'])]){
    const directory=workspaceDirectoryFor(actor);
    for(const term of ['sessions','πλάνα','ΠΡΟΓΡΑΜΜΑ','training plans'])
      assert.deepEqual(search(actor,term),['/admin/schedule']);
    assert.equal(currentWorkspaceDestination(directory,'/admin/schedule?view=plans')?.link.href,'/admin/schedule');
    assert.deepEqual(search(actor,'drills'),['/admin/drills']);
    for(const link of ['/admin/schedule','/admin/drills'])assert.ok(actions(actor).includes(link));
  }
  assert.ok(actions(user('super_admin',['*:*'])).includes('/admin/hub'));
});

test('training search respects the active organization and exact role grants',()=>{
  for(const actor of [user('accountant',['finance:read']),user('coach',['training:read']),
    user('manager',['training:read_assigned']),user('manager',['training:read'],'lefteria_fc'),
    user('editor',['training:read']),user('super_admin',['*:*'],'lefteria_fc')]){
    assert.deepEqual(search(actor,'sessions'),[]);
    assert.ok(!actions(actor).includes('/admin/schedule'));
  }
});

test('matchday editor can find the first-team published read view without group management',()=>{
  const actor=user('matchday_editor',['fixtures:read','teams:read'],'lefteria_fc');
  const link='/admin/matches?organization_id=lefteria_fc';
  assert.deepEqual(actions(actor),[link]);
  assert.deepEqual(search(actor,'results'),[link]);
  for(const other of [user('matchday_editor',['fixtures:read','teams:read']),
    user('matchday_editor',['teams:read'],'lefteria_fc'),user('coach',['fixtures:read','teams:read'],'lefteria_fc')])
    assert.deepEqual(search(other,'results'),[]);
});

test('manager site finances use the finance area without enabling provider billing',()=>{
  const actor=user('manager',['academy:read','finance:read']);
  const directory=workspaceDirectoryFor(actor);
  const target=currentWorkspaceDestination(directory,'/admin/territories?organization_id='+academy+'&tab=finance');
  assert.equal(target?.link.id,'site-finance');
  assert.equal(target?.area.id,'finance');
  assert.ok(!directory.flatMap(area=>area.links).some(link=>link.href.startsWith('/admin/finance')));
});
