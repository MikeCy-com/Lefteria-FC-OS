import test from 'node:test';
import assert from 'node:assert/strict';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
import {adminLanding,currentWorkspaceDestination,normalizeWorkspaceSearch,searchWorkspaceDirectory,workspaceLinkCurrent,workspaceLinkReload} from '../src/lib/admin/workspace-navigation.ts';

const user=(role='super_admin',permissions=['*:*'],organizations=['lefteria_fc','lefteria_fc_academy'])=>({
  id:'synthetic-admin',username:'synthetic',name:'Synthetic',role,permissions,
  organizations:organizations.map(id=>({id,name:id}))
});
const areas=workspaceDirectoryFor(user());
const results=(catalog,query)=>searchWorkspaceDirectory(catalog,query).flatMap(area=>area.links);

test('Zaevrox is the authorized admin home while explicit overview and staff links stay out of voice',()=>{
  const destination=(path,actor=user())=>adminLanding(actor,new URL(path,'https://workspace.invalid'));
  for(const path of ['/admin','/admin/','/admin#overview-assistant','/admin#admin-main'])
    assert.equal(destination(path),'zaevrox',path);
  for(const path of ['/admin?view=overview','/admin?view=overview#admin-main','/admin#overview-actions',
    '/admin#overview-metrics','/admin#overview-calendar','/admin#tab=staff','/admin/zev','/admin?view=other'])
    assert.equal(destination(path),'account',path);
  assert.deepEqual(results(areas,'Zaevrox').map(link=>link.href),['/admin/zev/settings']);
  for(const actor of [user('manager'),user('school_manager'),user('footvers_manager'),user('super_admin',[]),
    user('super_admin',['*:*'],['lefteria_fc']),user('super_admin',['*:*'],['lefteria_fc_academy'])]){
    assert.equal(destination('/admin',actor),'account');
    assert.equal(destination('/admin#overview-assistant',actor),'account');
    assert.equal(results(workspaceDirectoryFor(actor),'Zaevrox').length,0);
  }
});

test('tool search matches Greek accents, case, final sigma and words without changing its source',()=>{
  const before=JSON.stringify(areas);
  assert.equal(normalizeWorkspaceSearch('  ΤΙΜΟΛΌΓΙΑ  '),'τιμολογια');
  assert.deepEqual(results(areas,'τιμολόγια').map(link=>link.id),['supplier-bills']);
  assert.deepEqual(results(areas,'ΤΙΜΟΛΟΓΙΑ').map(link=>link.id),['supplier-bills']);
  assert.ok(results(areas,'παικτεσ ακαδημιασ').some(link=>link.id==='academy-players'));
  assert.ok(results(areas,'CRM').some(link=>link.id==='academy-players'));
  assert.ok(results(areas,'HUB').some(link=>link.id==='hub-quizzes'));
  assert.deepEqual(results(areas,'ασκησεις').map(link=>link.id),['drills'],'the search placeholder uses the common Greek form');
  assert.equal(results(areas,'δεν-υπάρχει-εργαλείο').length,0);
  assert.deepEqual(results(areas,'  '),areas.flatMap(area=>area.links));
  assert.equal(JSON.stringify(areas),before,'queries must not mutate authorized catalog');
});

test('search cannot expand a cashier, coach, editor or missing organization grant',()=>{
  const cashier=workspaceDirectoryFor(user('cashier',['shop:operate','shop:read']));
  assert.deepEqual(results(cashier,'').map(link=>link.id),['pos','pos-install']);
  assert.equal(results(cashier,'παικτες').length,0);
  assert.equal(results(cashier,'τιμολογια').length,0);
  const coach=workspaceDirectoryFor(user('coach',['training:read_assigned','messages:write_assigned']));
  assert.ok(results(coach,'οικογενειες').some(link=>link.id==='family-reports'));
  assert.equal(results(coach,'CRM').length,0);
  assert.equal(results(coach,'χρηστες').length,0);
  const editor=workspaceDirectoryFor(user('editor',['news:read']));
  assert.ok(results(editor,'reels').some(link=>link.id==='fan-reels'));
  assert.equal(results(editor,'finance').length,0);
  assert.deepEqual(results(workspaceDirectoryFor(user('super_admin',['*:*'],[])),''),[]);
});

test('School and application search aliases never mix the domains',()=>{
  for(const query of ['Training Hub','HUB','School','εκπαιδευση'])
    assert.deepEqual(searchWorkspaceDirectory(areas,query).map(area=>area.id),['education']);
  for(const query of ['App','application'])
    assert.deepEqual(searchWorkspaceDirectory(areas,query).map(area=>area.id),['app']);
  assert.deepEqual(searchWorkspaceDirectory(areas,'Marketing').map(area=>area.id),['marketing']);
  const url='/admin/hub?organization_id=lefteria_fc_academy#hub-settings';
  assert.equal(currentWorkspaceDestination(areas,url)?.area.id,'education');
  assert.equal(currentWorkspaceDestination(areas,url)?.link.id,'school-settings');
  assert.equal(workspaceLinkCurrent('/admin/hub',url,areas),'location');
  assert.equal(currentWorkspaceDestination(areas,'/admin/marketing/contact-inbox')?.area.id,'marketing');
  assert.equal(currentWorkspaceDestination(areas,'/admin/social'),null);
  assert.equal(currentWorkspaceDestination(areas,'/admin/footvers')?.area.id,'finance');
  assert.equal(currentWorkspaceDestination(areas,'/footvers-admin'),null);
  assert.equal(currentWorkspaceDestination(areas,'/admin/groups?organization_id=lefteria_fc_academy&view=players')?.area.id,'crm');
});

test('a finance fragment selects exactly one destination and marks the overview as parent location',()=>{
  const url='/admin/finance#finance-supplier-bills';
  const selected=currentWorkspaceDestination(areas,url);
  assert.equal(selected?.link.id,'supplier-bills');
  assert.equal(selected?.current,'page');
  assert.equal(workspaceLinkCurrent('/admin/finance',url,areas),'location');
  assert.equal(workspaceLinkCurrent('/admin/finance#finance-supplier-bills',url,areas),'page');
  assert.equal(workspaceLinkCurrent('/admin/finance#finance-supplier-payments',url,areas),undefined);
  assert.equal(workspaceLinkCurrent('/admin/finance#finance-provider',url,areas),undefined);
  assert.deepEqual(areas.flatMap(area=>area.links).filter(link=>workspaceLinkCurrent(link.href,url,areas)==='page').map(link=>link.id),['supplier-bills']);
});

test('finance canonical root and Overview fragment resolve to the same destination',()=>{
  for(const url of ['/admin/finance','/admin/finance#finance-overview','/admin/finance?organization_id=lefteria_fc#finance-overview']){
    assert.equal(currentWorkspaceDestination(areas,url)?.link.id,'finance-overview');
    assert.equal(workspaceLinkCurrent('/admin/finance',url,areas),'page');
    assert.equal(workspaceLinkCurrent('/admin/finance#finance-overview',url,areas),'page');
    assert.equal(workspaceLinkCurrent('/admin/finance#finance-supplier-bills',url,areas),undefined);
  }
});

test('exact organization and view select the proper directory while focused records remain its children',()=>{
  const academy='/admin/groups?organization_id=lefteria_fc_academy&view=players';
  const first='/admin/groups?organization_id=lefteria_fc&view=players';
  assert.equal(currentWorkspaceDestination(areas,academy)?.link.id,'academy-players');
  assert.equal(currentWorkspaceDestination(areas,first)?.link.id,'first-team-players');
  assert.equal(workspaceLinkCurrent(first,academy,areas),undefined);
  assert.equal(workspaceLinkCurrent(academy,academy+'&player_id=synthetic',areas),'location');
  assert.equal(workspaceLinkCurrent(academy,academy+'&organization_id=lefteria_fc',areas),undefined,'ambiguous owners never identify a destination');
  assert.equal(workspaceLinkCurrent('/admin/groups?organization_id=lefteria_fc_academy',academy,areas),'location');
  const locationFinance='/admin/territories?organization_id=lefteria_fc_academy&tab=finance';
  const managerAreas=workspaceDirectoryFor(user('manager',['academy:read','finance:read'],['lefteria_fc_academy']));
  assert.equal(currentWorkspaceDestination(managerAreas,locationFinance)?.link.id,'site-finance');
  assert.equal(workspaceLinkCurrent('/admin/territories?organization_id=lefteria_fc_academy',locationFinance,managerAreas),'location');
});

test('nested workspaces preserve their own current destination and parent context',()=>{
  assert.equal(currentWorkspaceDestination(areas,'/admin/hub/player-quizzes')?.link.id,'hub-quizzes');
  assert.equal(workspaceLinkCurrent('/admin/hub','/admin/hub/player-quizzes',areas),'location');
  assert.equal(workspaceLinkCurrent('/admin/hub/player-quizzes','/admin/hub/player-quizzes',areas),'page');
  assert.equal(workspaceLinkCurrent('/admin','/admin/hub/player-quizzes',areas),undefined);
  assert.equal(workspaceLinkCurrent('/admin/hub','/admin/hub-other',areas),undefined);
  assert.equal(workspaceLinkCurrent('https://outside.invalid/admin/finance','/admin/finance',areas),undefined);
  assert.equal(workspaceLinkCurrent('//outside.invalid/admin/finance','/admin/finance',areas),undefined);
  assert.equal(workspaceLinkCurrent('/administrator','/administrator',areas),undefined);
});

test('organization workspaces retain their existing full-remount navigation boundary',()=>{
  assert.equal(workspaceLinkReload('/admin/groups?organization_id=lefteria_fc_academy&view=players'),true);
  assert.equal(workspaceLinkReload('/admin/territories?organization_id=lefteria_fc'),true);
  assert.equal(workspaceLinkReload('/admin/finance#finance-supplier-bills'),false);
  assert.equal(workspaceLinkReload('/admin/hub/player-quizzes'),false);
});
