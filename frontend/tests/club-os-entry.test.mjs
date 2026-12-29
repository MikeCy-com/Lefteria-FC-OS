import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';
import {adminRoleActions,dashboardTasks} from '../src/lib/admin/admin-role-workflows.ts';

const academy='lefteria_fc_academy',team='lefteria_fc';
const actor=(role,permissions,owners=[team,academy])=>({
  role,permissions,organizations:owners.map(id=>({id,name:id})),id:'staff',username:'staff',name:'Staff'
});
const tasks=user=>dashboardTasks(user,adminRoleActions(user));
const rosters=user=>tasks(user).map(action=>action.href).filter(href=>href.startsWith('/admin/groups'));

test('roster destinations are separate, deterministic and fall back to the authorized squad',()=>{
  const both=['teams:*','academy:*','finance:read','training:read','news:read'];
  for(const owners of [[team,academy],[academy,team]]){
    const manager=actor('manager',both,owners);
    assert.deepEqual(rosters(manager),['/admin/groups?organization_id='+academy+'&view=players',
      '/admin/groups?organization_id='+team]);
    assert.ok(tasks(manager).some(t=>t.id==='site-finance'));
    const admin=actor('super_admin',['*:*'],owners);
    assert.deepEqual(rosters(admin),['/admin/groups?organization_id='+academy+'&view=players',
      '/admin/groups?organization_id='+team+'&view=players']);
    assert.ok(tasks(admin).some(t=>t.id==='payabl'));
  }
  assert.deepEqual(rosters(actor('manager',['academy:read'])),['/admin/groups?organization_id='+academy]);
  assert.deepEqual(rosters(actor('manager',['teams:read','academy:write'])),['/admin/groups?organization_id='+team]);
  const first=actor('manager',both,[team]);
  assert.ok(tasks(first).some(t=>t.href==='/admin/territories?organization_id='+team));
  assert.ok(!tasks(first).some(t=>t.href.includes(academy)||t.id==='site-finance'));
});

test('club login and all eight workboards render real destinations before hydration',async t=>{
  const hook=registerHooks({
    load(url,context,next){
      if(!url.endsWith('.svelte'))return next(url,context);
      const filename=fileURLToPath(url);
      const {js,warnings}=compile(readFileSync(filename,'utf8'),{filename,generate:'server'});
      assert.deepEqual(warnings.filter(w=>w.code.startsWith('a11y_')),[]);
      return {format:'module',source:js.code,shortCircuit:true};
    }
  });
  t.after(()=>hook.deregister());
  const {default:Open}=await import('../src/routes/app/open/+page.svelte');
  const html=render(Open).body;
  assert.deepEqual([...html.matchAll(/<a\b[^>]*?href="([^"]+)"/g)].map(m=>m[1]),['/app/login','/app','/']);
  assert.doesNotMatch(html,/target="_blank"|\/admin|\?role=|<form/);
  const {default:Board}=await import('../src/lib/admin/AdminRoleWorkboard.svelte');
  const cases=[
    ['super_admin',['*:*'],'registrations'],
    ['manager',['teams:*','academy:*'],'registrations'],
    ['coach',['training:read_assigned','attendance:read_assigned'],'assigned_groups'],
    ['matchday_editor',['teams:read','fixtures:read'],'published_fixtures'],
    ['accountant',['finance:read'],'payabl'],
    ['cashier',['shop:operate'],'registers'],
    ['editor',['news:read','gallery:read'],'news'],
    ['marketing',['news:*','marketing:*'],'campaigns']
  ];
  for(const [role,grants,first] of cases){
    const user=actor(role,grants);
    const markup=render(Board,{props:{user}}).body;
    const ids=[...markup.matchAll(/data-testid="admin-role-action-([\w-]+)"/g)].map(m=>m[1]).filter(id=>id!=='list');
    assert.equal(ids[0],first,role);
    assert.deepEqual(ids,tasks(user).map(t=>t.id),role);
    assert.ok(ids.length<=6);
    assert.match(markup,/Πρώτη ομάδα · Ακαδημία/);
    assert.match(markup,/href="\/admin\/profile#access"/);
    assert.deepEqual(tasks(actor(role,grants,[])),[]);
  }
  for(const role of ['school_manager','fan','unknown','constructor','__proto__']){
    assert.deepEqual(tasks(actor(role,['*:*'])),[]);
  }
});
