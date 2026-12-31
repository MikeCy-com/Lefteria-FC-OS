import test from 'node:test';
import assert from 'node:assert/strict';
import {registerHooks} from 'node:module';
import {readFileSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';
import {adminRoleActions,dashboardTasks} from '../src/lib/admin/admin-role-workflows.ts';
import {priorityContext,priorityScope} from '../src/lib/admin/workboard-priority.ts';
import {academyCoachWeek} from '../src/lib/admin/academy-schedule.ts';
import {dailyTarget,activeTraining,verifiedMark,readReviews,writeReviews,activityLinks} from '../src/lib/admin/daily-workspace.ts';

const academy='lefteria_fc_academy',team='lefteria_fc';
const actor=(role,permissions=['*:*'],owners=[academy,team])=>({
  role,permissions,organizations:owners.map(id=>({id,name:id})),id:'staff',username:'staff',name:'Staff'
});
const tasks=user=>dashboardTasks(user,adminRoleActions(user));
const today='2026-12-29',expiresAt='2027-01-03T08:13:14Z';
const activity={id:'training & 1',kind:'training',owner:academy,day:today,end_day:today,
  title:'Προπόνηση',time:'17:00',is_cancelled:false,groups:[{id:'Α & 2',name:'K10'},{id:'β',name:'K12'}]};
const staff=actor('coach',['academy:read_assigned','training:read_assigned','fixtures:read','attendance:read_assigned']);
const hint={group:'Α & 2',event:'training & 1',day:today};
const session={id:activity.id,day:today,title:'Κ10',is_cancelled:false,is_archived:false};
const page={organization_id:academy,group_id:hint.group,from:today,to:today,total:1,sessions:[session]};

test('only visible Academy sessions offer real scoped attendance links, separately for each returned group',()=>{
  for(const viewer of [staff,actor('manager'),actor('super_admin')]){
    const links=activityLinks(viewer,activity);
    assert.equal(links.length,2);
    const parsed=new URL(links[0].href,'https://fixture.test');
    assert.equal(parsed.pathname,'/admin/attendance');
    assert.deepEqual(dailyTarget(parsed.searchParams),hint);
    assert.match(links[0].label,/Κ?K10/);
    assert.equal(dailyTarget(new URL(links[1].href,parsed).searchParams).group,'β');
  }
  for(const viewer of [actor('coach',['attendance:read']),actor('coach',staff.permissions.slice(0,-1)),
    actor('manager',['attendance:read']),actor('manager',['*:*'],[team]),actor('editor'),actor('cashier'),
    actor('accountant'),actor('marketing'),actor('matchday_editor'),actor('school_manager')])
    assert.deepEqual(activityLinks(viewer,activity),[]);
  for(const patch of [{is_cancelled:true},{groups:[]},{owner:team},{kind:'event'},{id:'..'},{id:'a/b'}])
    assert.deepEqual(activityLinks(staff,{...activity,...patch}),[]);
  const match={...activity,owner:team,kind:'match'};
  assert.deepEqual(activityLinks(staff,match),[]);
  assert.equal(activityLinks(actor('manager'),match)[0].href,
    '/admin/groups?organization_id=lefteria_fc&group_id=%CE%91+%26+2&tab=matches');
});

test('attendance intent never substitutes an unverified day, event, group or cancelled session',()=>{
  const q=new URLSearchParams({group_id:hint.group,day:today,event_id:hint.event});
  assert.deepEqual(dailyTarget(q),hint);
  for(const key of ['group_id','event_id','day']){
    const malformed=new URLSearchParams(q);
    malformed.delete(key);
    assert.equal(dailyTarget(malformed),null);
    malformed.append(key,q.get(key));malformed.append(key,q.get(key));
    assert.equal(dailyTarget(malformed),null);
  }
  for(const [key,value] of [['group_id',''],['event_id','../next'],['day','2026-02-29'],['organization_id',team]]){
    const malformed=new URLSearchParams(q);malformed.set(key,value);
    assert.equal(dailyTarget(malformed),null);
  }
  assert.equal(activeTraining(page,hint),activity.id);
  for(const delta of [{is_archived:true},{is_cancelled:true},{day:'2026-12-28'},{id:'other'}])
    assert.equal(activeTraining({...page,sessions:[{...session,...delta}]},hint),null);
  for(const patch of [{organization_id:team},{group_id:'other'},{total:2},{sessions:[]},
    {sessions:[session,session],total:2},{from:'2026-12-28'},{to:'2026-12-30'}])
    assert.equal(activeTraining({...page,...patch},hint),null);
});

test('attendance requires the exact event, player, chosen status and a credible server version',()=>{
  const result={event_id:'e',player_id:'p',status:'absent',changed:true,replay:false,version:2};
  const verified=raw=>verifiedMark(raw,'e','p','absent',1);
  assert.equal(verified(result),true);
  assert.equal(verified({...result,changed:false,replay:true,version:1}),true);
  for(const change of [{event_id:'f'},{player_id:'q'},{status:'present'},{changed:false},
    {version:4},{version:1},{changed:false,replay:true,version:0},{replay:true}])
    assert.equal(verified({...result,...change}),false);
});

test('each club role can review only current shortcuts and the marks expire at Cyprus midnight',async t=>{
  const data=new Map();
  const previous=Object.getOwnPropertyDescriptor(globalThis,'sessionStorage');
  Object.defineProperty(globalThis,'sessionStorage',{configurable:true,value:{
    setItem:(key,value)=>data.set(key,value),getItem:key=>data.get(key),removeItem:key=>data.delete(key)
  }});
  t.after(()=>{if(previous)Object.defineProperty(globalThis,'sessionStorage',previous);else delete globalThis.sessionStorage;});
  const day=academyCoachWeek(new Date('2026-12-29T21:59:59Z')).start;
  const tomorrow=academyCoachWeek(new Date('2026-12-29T22:00:00Z')).start;
  assert.equal(day,today);
  const scope=async user=>priorityScope(priorityContext(user,expiresAt,tasks(user)));
  for(const role of ['super_admin','manager','coach','matchday_editor','accountant','cashier','editor','marketing']){
    const user=actor(role),list=tasks(user),id=list[0].id,key=await scope(user);
    for(const [other,when] of [[await scope({...user,id:'other'}),day],[key,tomorrow],['',day]]){
      writeReviews(key,day,list,[id,id,'../anything']);
      assert.deepEqual(readReviews(key,day,list),[id]);
      assert.doesNotMatch([...data.values()].join(''),/staff|\/admin|anything|lefteria/);
      assert.deepEqual(readReviews(other,when,list),[]);
      assert.equal(data.size,0);
    }
    writeReviews(key,day,list,[id]);writeReviews(key,day,list,[]);
    assert.equal(data.size,0);
  }
  Object.defineProperty(globalThis,'sessionStorage',{configurable:true,get(){throw new Error('Storage disabled');}});
  assert.deepEqual(readReviews('x',day,tasks(staff)),[]);
  assert.doesNotThrow(()=>writeReviews('x',day,tasks(staff),[tasks(staff)[0].id]));
});

test('the daily list renders all eight roles without inventing inbox counts or links',async t=>{
  const hook=registerHooks({load(url,context,next){
    if(!url.endsWith('.svelte'))return next(url,context);
    const filename=fileURLToPath(url);
    const {js,warnings}=compile(readFileSync(filename,'utf8'),{filename,generate:'server'});
    assert.deepEqual(warnings.filter(w=>w.code.startsWith('a11y_')),[]);
    return {format:'module',source:js.code,shortCircuit:true};
  }});
  t.after(()=>hook.deregister());
  const {default:Board}=await import('../src/lib/admin/AdminRoleWorkboard.svelte');
  const html=user=>render(Board,{props:{user,expiresAt,today}}).body;
  for(const role of ['super_admin','manager','coach','matchday_editor','accountant','cashier','editor','marketing']){
    const viewer=actor(role),markup=html(viewer);
    assert.match(markup,/Έλεγχος ημέρας/);
    assert.deepEqual([...markup.matchAll(/href="([^"]+)"/g)].map(m=>m[1].replaceAll('&amp;','&')),
      [...tasks(viewer).map(task=>task.href),'/admin/profile#access']);
    assert.doesNotMatch(html({...viewer,organizations:[]}),/Έλεγχος ημέρας/);
  }
  assert.doesNotMatch(html(actor('school_manager')),/Έλεγχος ημέρας/);
});
