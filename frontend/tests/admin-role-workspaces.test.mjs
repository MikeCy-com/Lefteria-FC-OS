import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {adminRoleActions,adminRoleIntro,dashboardTasks} from '../src/lib/admin/admin-role-workflows.ts';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
import {adminSectionsFor} from '../src/lib/admin/module-catalog.ts';

const read=path=>readFileSync(new URL('../src/lib/admin/'+path,import.meta.url),'utf8');
const user=(role,permissions,ids=['lefteria_fc_academy'])=>({
  id:'test',username:'test',name:'Staff',role,permissions,
  organizations:ids.map(id=>({id,name:id}))
});
const ids=account=>adminRoleActions(account).map(a=>a.id);
const urls=account=>adminRoleActions(account).map(a=>a.href);
const dashboard=account=>dashboardTasks(account,adminRoleActions(account));

test('role dashboards reuse permitted tools and preserve the exact owner and section',()=>{
  const cases=[
    [user('super_admin',['*:*']),['registrations','groups','schedule','drills','hub_editorial','payabl']],
    [user('accountant',['finance:read']),['payabl','supplier-bills','supplier-payments','vat']],
    [user('cashier',['shop:operate']),['registers','pos-install']],
    [user('coach',['training:read_assigned','attendance:read_assigned','messages:write_assigned']),['assigned_groups','attendance','drills','family-reports']],
    [user('marketing',['news:*','marketing:*','gallery:*','sponsors:*']),['campaigns','news','media','fan-reels','pages','sponsors']],
    [user('editor',['news:read','gallery:read']),['news','pages','media']],
    [user('matchday_editor',['fixtures:read','teams:read'],['lefteria_fc']),['published_fixtures']]
  ];
  for(const [actor,expected] of cases){
    const tasks=dashboard(actor);
    assert.deepEqual(tasks.slice(0,expected.length).map(task=>task.id),expected,actor.role);
    const allowed=new Set([...urls(actor),...workspaceDirectoryFor(actor).flatMap(area=>area.links.map(link=>link.href))]);
    assert.ok(tasks.every(task=>allowed.has(task.href)));
    assert.equal(new Set(tasks.map(task=>task.href)).size,tasks.length);
    assert.ok(tasks.length<=6);
    assert.deepEqual(dashboard({...actor,organizations:[]}),[]);
  }
  const manager=user('manager',['finance:read','academy:read','academy:write','training:read']);
  const links=dashboard(manager).map(t=>t.href);
  assert.ok(links.includes('/admin/territories?organization_id=lefteria_fc_academy&tab=finance'));
  assert.ok(!links.some(link=>link.startsWith('/admin/finance')));
});

test('desk shortcuts disappear when a separate permission or owner is missing',()=>{
  const coach=user('coach',['training:read_assigned']);
  assert.ok(!dashboard(coach).some(task=>['attendance','family-reports'].includes(task.id)));
  assert.ok(!workspaceDirectoryFor(coach).some(section=>section.links.some(tool=>tool.id==='attendance')));
  assert.deepEqual(dashboard(user('cashier',[])),[]);
  assert.deepEqual(dashboard(user('accountant',['news:read'])),[]);
  assert.deepEqual(dashboard(user('matchday_editor',['fixtures:read','teams:read'])),[]);
});

test('role workflow cards are a strict subset of authorized live modules',()=>{
  const fixtures=[
    user('super_admin',['*:*'],['lefteria_fc','lefteria_fc_academy']),
    user('manager',['academy:read','academy:write','marketing:read']),
    user('manager',['academy:read']),
    user('accountant',['finance:read']),
    user('cashier',['shop:operate','shop:read']),
    user('editor',['news:read','gallery:read']),
    user('marketing',['marketing:read']),
    user('coach',['academy:read_assigned']),
    user('matchday_editor',['fixtures:read']),
    user('super_admin',['*:*'],[])
  ];
  for(const account of fixtures){
    const live=new Set(adminSectionsFor(account).flatMap(s=>s.modules)
      .filter(m=>m.status==='live'&&m.href).map(m=>m.id));
    const actions=adminRoleActions(account);
    assert.ok(actions.length<=6);
    assert.equal(new Set(actions.map(a=>a.href)).size,actions.length);
    for(const a of actions){
      assert.ok(live.has(a.id),'unpermitted card '+a.id);
      assert.match(a.href,/^\/admin\//);
      assert.ok(a.title.length>0&&a.description.length>0);
    }
    assert.ok(adminRoleIntro(account.role).length>10);
  }
});

test('role-specific work queues never escalate finance or youth access',()=>{
  const accountant=user('accountant',['finance:read']);
  assert.deepEqual(ids(accountant),['payabl']);
  assert.deepEqual(urls(accountant),['/admin/finance']);
  const cashier=user('cashier',['shop:operate','shop:read']);
  assert.deepEqual(ids(cashier),['registers']);
  assert.deepEqual(ids(user('coach',['academy:read_assigned'])),[]);
  assert.deepEqual(ids(user('coach',['academy:read'])),[]);
  assert.deepEqual(ids(user('matchday_editor',['teams:read'],['lefteria_fc'])),[]);
  assert.deepEqual(ids(user('marketing',['marketing:read'])),[]);
  assert.deepEqual(ids(user('super_admin',['*:*'],[])),[]);
  assert.ok(!urls(user('manager',['academy:read','academy:write','finance:read']))
    .includes('/admin/finance'));
  assert.ok(!ids(user('editor',['finance:read','shop:operate'])).includes('payabl'));
  assert.ok(!ids(user('cashier',['shop:operate'])).includes('registrations'));
});

test('only Academy write-authorized managers get player-focused CRM deep link',()=>{
  const writable=user('manager',['academy:read','academy:write']);
  assert.ok(urls(writable).includes('/admin/groups?organization_id=lefteria_fc_academy&view=players'));
  assert.ok(urls(writable).includes('/admin/academy-office?queue=action'));
  const readonly=user('manager',['academy:read']);
  assert.ok(urls(readonly).includes('/admin/groups'));
  assert.ok(!urls(readonly).some(url=>url.includes('view=players')));
  const firstTeam=user('manager',['teams:read','teams:write'],['lefteria_fc']);
  assert.ok(!urls(firstTeam).some(url=>url.includes('academy-office')||url.includes('view=players')));
});

test('new dashboard and role workboard are Svelte compilable with no invented statistics',()=>{
  for(const [filename,c] of [
    ['AdminRoleWorkboard.svelte',read('AdminRoleWorkboard.svelte')],
    ['AdminWorkspace.svelte',read('AdminWorkspace.svelte')]
  ]){
    assert.ok(compile(c,{filename,generate:'server'}).js.code.length>50);
    assert.doesNotMatch(c,/fetch\(|\bPOST\b|\bPUT\b|\bDELETE\b/);
  }
  const workboard=read('AdminRoleWorkboard.svelte');
  assert.match(workboard,/data-testid="admin-role-workboard"/);
  assert.match(workboard,/data-testid="admin-role-no-assigned-actions"/);
  assert.match(workboard,/href="\/admin\/profile#access"/);
  assert.match(workboard,/adminRoleActions\(user\)/);
});
