import test from 'node:test';
import assert from 'node:assert/strict';
import {adminRoleActions,dashboardTasks} from '../src/lib/admin/admin-role-workflows.ts';
import {firstTask,priorityContext,priorityScope,restorePriority,savePriority} from '../src/lib/admin/workboard-priority.ts';

const actor=role=>({role,id:'private-user',permissions:['*:*'],organizations:[{id:'lefteria_fc'},{id:'lefteria_fc_academy'}]});
const expiry='2027-01-03T08:13:14Z';
const board=user=>dashboardTasks(user,adminRoleActions(user));

test('all eight workboards can reorder only the current server-authorized shortcuts',()=>{
  for(const role of ['super_admin','manager','coach','matchday_editor','accountant','cashier','editor','marketing']){
    const user=actor(role),tasks=board(user);
    assert.ok(tasks.length,role);
    const original=tasks.slice(),id=tasks.at(-1).id;
    const ordered=firstTask(tasks,id);
    assert.deepEqual(ordered,[original.at(-1),...original.slice(0,-1)]);
    assert.deepEqual(tasks,original);
    assert.equal(firstTask(tasks,'/admin/unknown'),tasks);
    assert.equal(firstTask(tasks,''),tasks);
    assert.deepEqual(firstTask(board({...user,organizations:[]}),id),[]);
  }
});

test('one opaque tab preference expires on account, session, role, grant, destination or assignment change',async t=>{
  const data=new Map();
  const previous=Object.getOwnPropertyDescriptor(globalThis,'sessionStorage');
  Object.defineProperty(globalThis,'sessionStorage',{configurable:true,value:{
    setItem:(key,value)=>data.set(key,value),getItem:key=>data.get(key),removeItem:key=>data.delete(key)
  }});
  t.after(()=>{if(previous)Object.defineProperty(globalThis,'sessionStorage',previous);else delete globalThis.sessionStorage;});
  const user=actor('manager'),tasks=board(user),id=tasks.at(-1).id;
  const scopeFor=(change={},expires=expiry,options=tasks)=>priorityScope(priorityContext({...user,...change},expires,options));
  const scope=await scopeFor();
  assert.match(scope,/^[a-f0-9]{64}$/);
  assert.equal(await scopeFor({organizations:[...user.organizations].reverse()}),scope);
  for(const other of [await scopeFor({id:'other'}),await scopeFor({role:'coach'}),await scopeFor({permissions:[]}),
    await scopeFor({organizations:user.organizations.slice(1)}),await scopeFor({},'2027-01-03T07:02:01Z'),
    await scopeFor({},expiry,tasks.map(t=>({...t,href:'/changed'}))),await scopeFor({},'')]){
    assert.notEqual(scope,other);
    assert.equal(savePriority(scope,tasks,id),id);
    assert.equal(restorePriority(scope,tasks),id);
    assert.equal(data.size,1);
    assert.equal([...data.values()][0],scope+':'+id);
    assert.equal(restorePriority(other,tasks),'');
    assert.equal(data.size,0);
  }
  savePriority(scope,tasks,id);
  const slot=[...data.keys()][0];
  data.set(slot,scope+':/admin/unknown');
  assert.equal(restorePriority(scope,tasks),'');
  assert.equal(savePriority(scope,tasks,'__proto__'),'');
  assert.equal(data.size,0);
  savePriority(scope,tasks,id);
  assert.equal(savePriority(scope,tasks,''),'');
  assert.equal(data.size,0);
  Object.defineProperty(globalThis,'sessionStorage',{configurable:true,get(){throw new Error('Storage disabled');}});
  assert.equal(savePriority(scope,tasks,id),id);
  assert.equal(restorePriority(scope,tasks),'');
});
