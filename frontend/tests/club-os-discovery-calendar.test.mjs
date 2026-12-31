import test from 'node:test';
import assert from 'node:assert/strict';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
import {searchWorkspaceDirectory} from '../src/lib/admin/workspace-navigation.ts';
import {dashboardAgenda} from '../src/lib/admin/dashboard-calendar.ts';
import {matchCalendar} from '../src/lib/public/match-calendar.ts';
import {eventCalendar} from '../src/lib/public/event-calendar.ts';

const academy='lefteria_fc_academy',team='lefteria_fc';
const areas=(role,permissions,owners=[academy,team])=>workspaceDirectoryFor({
  id:'staff',username:'staff',name:'Staff',role,permissions,organizations:owners.map(id=>({id,name:id}))
});
const lookup=(directory,query)=>searchWorkspaceDirectory(directory,query).flatMap(area=>area.links);

test('Greeklish and mixed words only find already granted tools for all eight club roles',()=>{
  for (const [role,grants,term,result] of [
    ['super_admin',['*:*'],'paiktes Ακαδημίας','academy-players'],
    ['manager',['academy:*','teams:*'],'pektes akadimias','academy-players'],
    ['coach',['attendance:read_assigned','training:read_assigned','academy:read_assigned'],'parousies','attendance'],
    ['matchday_editor',['teams:read','fixtures:read'],'agones','published_fixtures'],
    ['accountant',['finance:read'],'TIMOLOGIA','supplier-bills'],
    ['cashier',['shop:operate'],'tameio','pos'],
    ['editor',['news:read'],'arthra','news'],
    ['marketing',['marketing:*','news:*'],'kampanies','campaigns']
  ]){
    const directory=areas(role,grants);
    const matches=lookup(directory,term);
    assert.ok(matches.some(link=>link.id===result),role+' '+term);
    assert.ok(matches.every(link=>directory.some(area=>area.links.includes(link))));
    assert.deepEqual(lookup(areas(role,grants,[]),term),[]);
  }
  assert.deepEqual(lookup(areas('cashier',['shop:operate']),'timologia'),[]);
  assert.deepEqual(lookup(areas('manager',['teams:*'],[team]),'paiktes akadimias'),[]);
  assert.deepEqual(lookup(areas('super_admin',['*:*']),'organization_id'),[]);
});

test('one monthly selection controls days, details and the next non-cancelled activity',()=>{
  const base={day:'2026-12-03',end_day:'2026-12-03',kind:'match',owner:team,is_cancelled:false};
  const items=[base,{...base,owner:academy,is_cancelled:true},
    {...base,owner:academy,day:'2026-12-28',end_day:'2027-01-02'},
    {...base,owner:academy,kind:'training',day:'2026-11-29',end_day:'2026-12-02'}];
  const matches=dashboardAgenda(items,'2026-12',academy,'match');
  assert.equal(matches.visible.length,2);
  assert.deepEqual(matches.activeDays,['2026-12-28','2026-12-29','2026-12-30','2026-12-31']);
  assert.ok(matches.days.find(d=>d.day==='2026-12-03').entries[0].is_cancelled);
  assert.deepEqual(dashboardAgenda(items,'2026-12',academy,'training').activeDays,['2026-12-01','2026-12-02']);
  assert.deepEqual(dashboardAgenda(items,'2026-12',team,'training').visible,[]);
  assert.deepEqual(dashboardAgenda(items,'2026-12',team,'').activeDays,['2026-12-03']);
  assert.equal(dashboardAgenda(items,'2026-12','','').visible.length,4);
});

test('calendar files link solely to the published canonical route, including the event owner',()=>{
  const start='2027-01-09T12:00:00+02:00';
  for(const owner of [team,academy]){
    const site={organization_id:owner,time_zone:'Asia/Nicosia',generated_at:'2027-01-08T10:00:00Z'};
    const slug='lefteria-cup-'+'stadium'.repeat(6);
    const row={organization_id:owner,id:'secret-id',public_slug:slug,registration_url:'https://example.test/secret'};
    const match=matchCalendar({...row,status:'Scheduled',match_date:'2027-01-09',match_time:'12:00',
      home_team:'ΛΕΥΤΕΡΙΑ',away_team:'Αντίπαλος'},start,site);
    const event=eventCalendar({...row,status:'live',start_at:start,title:'Τουρνουά'},site);
    for(const [text,route] of [[match,'/match/'+slug],[event,'/events/'+slug+'?scope='+(owner===team?'first_team':'academy')]]){
      const lines=text.replaceAll('\r\n ','').split('\r\n');
      assert.deepEqual(lines.filter(line=>line.startsWith('URL:')),['URL:https://lefteriafc.cy'+route]);
      assert.doesNotMatch(text,/secret|example\.test/);
      assert.ok(text.split('\r\n').every(line=>Buffer.byteLength(line)<=75));
    }
    const invalid={...row,status:'live',start_at:start,title:'Cup',organization_id:'unknown'};
    assert.equal(eventCalendar(invalid,{...site,organization_id:'unknown'}),null);
  }
});
