import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {calendarLabels,dashboardCalendarOwners,monthGrid,moveMonth,readDashboardMonth} from '../src/lib/admin/dashboard-calendar.ts';

const academy='lefteria_fc_academy',team='lefteria_fc',month='2026-12';
const user=(role,permissions,ids=[academy,team])=>({id:'test',role,permissions,organizations:ids.map(id=>({id,name:id}))});
const coach=['academy:read_assigned','training:read_assigned','fixtures:read'];
const manager=['teams:*','academy:*','events:*','training:*','fixtures:*'];
const entry={id:'one',kind:'training',day:'2026-12-03',end_day:'2026-12-03',title:'Practice',time:'16:00',
  location:null,is_cancelled:false,groups:[{id:'one',name:'Group A'}]};
const page=events=>({organization_id:academy,month,events});
const read=(events,coach=false)=>readDashboardMonth(page(events),academy,month,coach);

test('calendar is restricted to operational roles and current owner grants',()=>{
  assert.deepEqual(dashboardCalendarOwners(user('super_admin',['*:*'])),[academy,team]);
  assert.deepEqual(dashboardCalendarOwners(user('manager',manager,[team,team])),[team]);
  assert.deepEqual(dashboardCalendarOwners(user('coach',coach)),[academy]);
  assert.deepEqual(dashboardCalendarOwners(user('coach',[...coach,'teams:read_assigned'])),[academy,team]);
  for(const role of ['editor','marketing','accountant','matchday_editor','cashier','unknown'])
    assert.deepEqual(dashboardCalendarOwners(user(role,['*:*'])),[]);
  assert.deepEqual(dashboardCalendarOwners(user('manager',manager,[])),[]);
  assert.deepEqual(dashboardCalendarOwners(user('coach',coach.slice(1))),[]);
  assert.deepEqual(dashboardCalendarOwners(user('coach',coach.slice(0,2))),[]);
});

test('month grid uses Monday first and crosses years without local timezone shifts',()=>{
  assert.equal(monthGrid('2026-12')[1],'2026-12-01');
  assert.equal(monthGrid('2024-02').at(-1),'2024-02-29');
  assert.equal(monthGrid('2026-02')[6],'2026-02-01');
  assert.equal(monthGrid('2026-06')[0],'2026-06-01');
  assert.equal(moveMonth(month,1),'2027-01');
  assert.equal(moveMonth('2027-01',-1),month);
});

test('all calendar kinds, cross-month spans, cancelled items and stable group colors survive filtering',()=>{
  const rows=read([entry,{...entry,kind:'match',time:'14:30',is_cancelled:true,groups:[{id:'two',name:'B'}]},
    {...entry,kind:'event',day:'2026-11-30',end_day:'2026-12-02',groups:[]}]);
  assert.deepEqual(rows.map(item=>item.kind),['event','match','training']);
  assert.ok(rows[1].is_cancelled);
  const label=calendarLabels(rows);
  assert.notEqual(label(rows[1])[0].color,label(rows[2])[0].color);
  assert.equal(label(rows[2])[0].name,'Group A');
  assert.deepEqual(read([]),[]);
});

test('calendar rejects another month, foreign owners, unsupported or malformed events and duplicate groups',()=>{
  assert.equal(readDashboardMonth(page([entry]),team,month,false),null);
  assert.equal(readDashboardMonth(page([entry]),academy,'2026-11',false),null);
  assert.equal(read([entry,entry]),null);
  for(const change of [{day:'2026-12-00'},{end_day:'2026-12-02'},{day:'2027-01-01',end_day:'2027-01-01'},
    {kind:'response'},{time:'24:00'},{title:' '},{groups:[entry.groups[0],entry.groups[0]]},{groups:null}])
    assert.equal(read([{...entry,...change}]),null);
});

test('web coaches see assigned training and matches only, never generic or unassigned events',()=>{
  assert.equal(read([entry,{...entry,kind:'match'}],true)?.length,2);
  assert.equal(read([{...entry,kind:'event'}],true),null);
  assert.equal(read([{...entry,groups:[]}],true),null);
});

test('calendar uses an authenticated bounded read, suppresses stale responses and has an explicit unavailable state',()=>{
  const component=readFileSync(new URL('../src/lib/admin/AdminDashboardCalendar.svelte',import.meta.url),'utf8');
  compile(component,{generate:'client'});
  assert.match(component,/cache:'no-store'/);
  assert.match(component,/controller\.abort\(\)/);
  assert.match(component,/key===scope&&requested===month/);
  assert.match(component,/role="alert"/);
  assert.doesNotMatch(component,/\/api\/public|\/api\/mobile/);
  const schema=JSON.parse(readFileSync(new URL('../../contracts/openapi.json',import.meta.url),'utf8'));
  const route=schema.paths['/api/admin/football/calendar'];
  assert.deepEqual(Object.keys(route),['get']);
  assert.deepEqual(route.get.security,[{WebAdmin:[]}]);
  assert.ok(route.get.parameters.every(item=>item.required));
  assert.deepEqual(Object.keys(route.get.responses).sort(),['200','400','401','403','503']);
});
