import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {readSchoolPlayerCalendar,schoolPlayerCalendarUrl,schoolPlayerCalendarDecision,schoolPlayerCalendarReceipt,
  canSaveSchoolPlayerCalendar,schoolPlayerCalendarState} from '../src/lib/admin/training-school-player-calendar.ts';

const player='canonical-academy-player',requestId='11111111-2222-4333-8444-555555555555',reason='Synthetic personal calendar decision';
const initial={organization_id:'lefteria_fc_academy',can_edit:true,evaluated_at:'2026-12-14T12:00:00.0000001Z',
  rule:{player_id:player,revision:0,mode:'normal',not_before:null,not_before_local:null,reason:null,changed_at:null}};
const saved=(mode='paused',not_before=null,not_before_local=null)=>({...initial,rule:{...initial.rule,revision:1,mode,
  not_before,not_before_local,reason,changed_at:'2026-12-14T11:00:00Z'}});
const read=value=>readSchoolPlayerCalendar(value,player,true);

test('calendar reads accept only the selected canonical player and exact Super Admin configuration',()=>{
  assert.deepEqual(read(initial),initial);
  assert.deepEqual(read(saved()),saved());
  assert.deepEqual(read(saved('normal')),saved('normal'),'A recorded reset is different from the unwritten baseline');
  for(const permission of [false,null,1,'true'])assert.equal(readSchoolPlayerCalendar(initial,player,permission),null);
  for(const id of ['other-player','',' player',player+'\n','x'.repeat(129)])assert.equal(readSchoolPlayerCalendar(initial,id,true),null);
  for(const value of [null,[],{}, {...initial,organization_id:'lefteria_fc'},{...initial,can_edit:false},
    {...initial,player_id:player},{...initial,learner_id:requestId},{...initial,actor_id:requestId},
    {...initial,rule:{...initial.rule,player_name:'Private'}},{...initial,rule:{...initial.rule,groups:[]}},
    {...initial,rule:{...initial.rule,reason}},{...initial,rule:{...initial.rule,changed_at:'2026-12-13T10:00:00Z'}},
    {...initial,rule:{...initial.rule,mode:'paused'}},{...initial,rule:{...initial.rule,mode:'unknown'}},
    ...[-1,0.5,2147483647,'1',NaN,Infinity].map(revision=>({...saved(),rule:{...saved().rule,revision}})),
    ...[null,'short','x'.repeat(251),' Synthetic reason','Synthetic\nreason','Synthetic\u0085reason'].map(value=>({...saved(),rule:{...saved().rule,reason:value}}))])
    assert.equal(read(value),null);
});

test('stored evidence timestamps are valid instants and changed_at cannot follow evaluated_at at API precision',()=>{
  for(const evaluated_at of [null,'2026-12-14T12:00:00','2026-02-30T12:00:00Z','2026-12-14T24:00:00Z',
    '2026-12-14T12:00:60Z','0000-12-14T12:00:00Z','2026-12-14T12:00:00+15:00','2026-12-14T12:00:00.12345678Z'])
    assert.equal(read({...initial,evaluated_at}),null);
  for(const changed_at of [null,'invalid','2026-12-14T12:00:00.0000002Z','2026-12-14T13:00:00Z'])
    assert.equal(read({...saved(),rule:{...saved().rule,changed_at}}),null);
  const exact={...saved(),rule:{...saved().rule,changed_at:initial.evaluated_at}};
  assert.deepEqual(read(exact),exact);
  const offset={...saved(),rule:{...saved().rule,changed_at:'2026-12-14T14:00:00.0000001+02:00'}};
  assert.deepEqual(read(offset),offset);
});

test('past calendar dates and both historical DST folds remain readable with their original matching Cyprus instant',()=>{
  for(const [utc,civil] of [['2026-12-20T08:00:00Z','2026-12-20T10:00'],['2025-07-20T08:00:00Z','2025-07-20T11:00'],
    ['2026-10-25T00:30:00Z','2026-10-25T03:30'],['2026-10-25T01:30:00Z','2026-10-25T03:30']]){
    const value=saved('not_before',utc,civil);assert.deepEqual(read(value),value);
  }
  for(const [utc,civil] of [[null,null],['2026-12-20T08:00:00Z',null],['2026-12-20T08:00:00Z','2026-12-20T11:00'],
    ['2026-02-30T08:00:00Z','2026-02-30T10:00'],['2026-12-20T08:00:00Z','2026-12-20T10:00Z']])
    assert.equal(read(saved('not_before',utc,civil)),null);
  for(const mode of ['normal','paused'])assert.equal(read(saved(mode,'2026-12-20T08:00:00Z','2026-12-20T10:00')),null);
});

test('only the saved personal restriction is evaluated at the database instant, including the exact expiry boundary',()=>{
  assert.equal(schoolPlayerCalendarState(initial),'unrestricted');
  assert.equal(schoolPlayerCalendarState(saved()),'paused');
  const value=saved('not_before','2026-12-20T08:00:00.0000001Z','2026-12-20T10:00');
  assert.equal(schoolPlayerCalendarState(value),'delayed');
  assert.equal(schoolPlayerCalendarState({...value,evaluated_at:'2026-12-20T08:00:00Z'}),'delayed');
  assert.equal(schoolPlayerCalendarState({...value,evaluated_at:value.rule.not_before}),'unrestricted');
  assert.equal(schoolPlayerCalendarState(saved('not_before','2025-07-20T08:00:00Z','2025-07-20T11:00')),'unrestricted');
});

test('a confirmed decision contains exactly six keys and never supplies an owner, subject or delivery instruction',()=>{
  const decide=(record=initial.rule,mode='paused',date='',why=reason,confirmed=true,id=requestId)=>
    schoolPlayerCalendarDecision(record,mode,date,why,confirmed,id);
  assert.deepEqual(decide(),{expected_revision:0,mode:'paused',not_before_local:null,reason,request_id:requestId,confirmed:true});
  assert.deepEqual(decide(saved().rule,'normal'),{expected_revision:1,mode:'normal',not_before_local:null,reason,request_id:requestId,confirmed:true});
  assert.deepEqual(decide(initial.rule,'not_before','2026-12-20T10:00'),{expected_revision:0,mode:'not_before',
    not_before_local:'2026-12-20T10:00',reason,request_id:requestId,confirmed:true});
  assert.equal(decide(initial.rule,'normal'),null);
  assert.equal(decide(saved('not_before','2026-12-20T08:00:00Z','2026-12-20T10:00').rule,'not_before','2026-12-20T10:00'),null);
  for(const confirmed of [false,null,1,'true'])assert.equal(decide(initial.rule,'paused','',reason,confirmed),null);
  for(const date of ['','2026-12-20','2026-02-30T10:00','2026-12-20T24:00','2026-12-20T10:60','2026-12-20T10:00Z'])
    assert.equal(decide(initial.rule,'not_before',date),null);
  // The backend owns current time, future horizon and civil-time ambiguity.
  assert.ok(decide(initial.rule,'not_before','2027-03-28T03:30'));
  for(const why of ['short','x'.repeat(251),'Synthetic\nreason',' Synthetic reason'])assert.equal(decide(initial.rule,'paused','',why),null);
  for(const id of [null,'invalid',requestId+'\n','00000000-0000-0000-0000-000000000000'])assert.equal(decide(initial.rule,'paused','',reason,true,id),null);
  for(const record of [{...initial.rule,player_id:''},{...initial.rule,revision:-1},{...initial.rule,revision:0.1},{...initial.rule,revision:2147483646}])
    assert.equal(decide(record),null);
  assert.ok(decide({...initial.rule,revision:2147483645}));
  assert.equal(decide(initial.rule,'unknown'),null);
  assert.equal(canSaveSchoolPlayerCalendar(initial.rule,'paused','',reason,true),true);
});

test('a saved receipt must match the submitted next revision, mode, local date and exact reason',()=>{
  const decision=schoolPlayerCalendarDecision(initial.rule,'paused','',reason,true,requestId);
  assert.equal(schoolPlayerCalendarReceipt(saved(),decision),true);
  for(const change of [{revision:0},{revision:2},{mode:'normal'},{reason:'Another synthetic decision'},{not_before_local:'2026-12-20T10:00'}])
    assert.equal(schoolPlayerCalendarReceipt({...saved(),rule:{...saved().rule,...change}},decision),false);
  const dated=schoolPlayerCalendarDecision(initial.rule,'not_before','2026-12-20T10:00',reason,true,requestId);
  assert.equal(schoolPlayerCalendarReceipt(saved('not_before','2026-12-20T08:00:00Z','2026-12-20T10:00'),dated),true);
});

test('the endpoint has one encoded canonical player path and no query or alternate owner',()=>{
  const url=new URL(schoolPlayerCalendarUrl('canonical & player/2'),'https://isolated.invalid');
  assert.equal(url.pathname,'/api/admin/hub/players/canonical%20%26%20player%2F2/school-calendar');
  assert.equal(url.search,'');
  for(const id of ['',' bad','x'.repeat(129),'bad\nidentity'])assert.equal(schoolPlayerCalendarUrl(id),null);
});

test('the real Player360 sibling compiles with navigation and private-state guards independent of progress loading',()=>{
  const read=name=>readFileSync(new URL('../src/lib/admin/'+name,import.meta.url),'utf8');
  const panel=read('AdminTrainingSchoolPlayerCalendar.svelte'),parent=read('AdminRosterPlayersPanel.svelte');
  assert.ok(compile(panel,{filename:'AdminTrainingSchoolPlayerCalendar.svelte',generate:'client'}).js.code.length>100);
  assert.ok(compile(parent,{filename:'AdminRosterPlayersPanel.svelte',generate:'client'}).js.code.length>100);
  assert.match(parent,/\{#if player360Tab==='training'&&allowTrainingProgress&&owner==='lefteria_fc_academy'\}\s*<AdminTrainingSchoolPlayerCalendar/);
  assert.match(parent,/onEditState=\{state=>\{if\(selectedPlayer360===player.id&&player360Tab==='training'\)pendingProfileEdits=state;\}\}/);
  assert.match(panel,/profileEditState\(canEdit&&expanded,dirty,saving\)/);
  assert.doesNotMatch(panel,/timingAllowed|training-progress|training-unit-timing|training-unit-history|localStorage|sessionStorage/);
});
