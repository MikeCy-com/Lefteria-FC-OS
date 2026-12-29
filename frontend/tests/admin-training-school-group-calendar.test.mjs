import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {readSchoolCalendarGroups,readSchoolGroupCalendar,schoolGroupCalendarUrl,schoolGroupCalendarDecision,
  canSaveSchoolGroupCalendar,schoolGroupCalendarState} from '../src/lib/admin/training-school-group-calendar.ts';

const groupId='academy-canonical-group',otherId='academy-other-group';
const requestId='11111111-2222-4333-8444-555555555555',reason='Synthetic group calendar decision';
const initial={organization_id:'lefteria_fc_academy',can_edit:true,evaluated_at:'2026-12-14T14:00:00Z',
  rule:{group_id:groupId,revision:0,mode:'normal',not_before:null,not_before_local:null,reason:null,changed_at:null}};
const changed=(mode='paused',not_before=null,not_before_local=null)=>({...initial,rule:{...initial.rule,revision:1,mode,
  not_before,not_before_local,reason,changed_at:'2026-12-14T12:00:00Z'}});
const directory={organization_id:'lefteria_fc_academy',ready:true,unassigned_players:42,
  groups:[{id:groupId,name:'Synthetic Group',kind:'academy_group',active_players:11},
    {id:otherId,name:'Another Group',kind:'academy_group',active_players:17}]};

test('group selector retains only canonical Academy group names and identifiers, never roster counts',()=>{
  assert.deepEqual(readSchoolCalendarGroups(directory),[{id:otherId,name:'Another Group'},{id:groupId,name:'Synthetic Group'}]);
  assert.deepEqual(readSchoolCalendarGroups({...directory,groups:[]}),[]);
  // Counts have no role in selecting, authorizing or explaining a group rule.
  assert.deepEqual(readSchoolCalendarGroups({...directory,unassigned_players:null,
    groups:directory.groups.map(group=>({...group,active_players:'withheld',player_ids:['private']}))}),readSchoolCalendarGroups(directory));
  for(const candidate of [null,[],{}, {...directory,ready:false},{...directory,organization_id:'lefteria_fc'},
    {...directory,groups:{}},{...directory,groups:[directory.groups[0],directory.groups[0]]},
    ...[{id:''},{id:' bad-id'},{id:'x'.repeat(129)},{id:'bad\nidentity'},{name:''},{name:'Synthetic\nGroup'},{kind:'team'}]
      .map(change=>({...directory,groups:[{...directory.groups[0],...change}]}))])assert.equal(readSchoolCalendarGroups(candidate),null);
});

test('exact-group reads accept only the Super Admin projection and the selected canonical group',()=>{
  assert.deepEqual(readSchoolGroupCalendar(initial,groupId,true),initial);
  assert.deepEqual(readSchoolGroupCalendar(changed(),groupId,true),changed());
  assert.equal(readSchoolGroupCalendar(initial,groupId,false),null);
  assert.equal(readSchoolGroupCalendar(initial,otherId,true),null);
  for(const candidate of [null,[],{}, {...initial,organization_id:'lefteria_fc'},{...initial,can_edit:false},
    {...initial,actor_id:requestId},{...initial,rule:{...initial.rule,active_players:4}},
    {...initial,rule:{...initial.rule,mode:'paused'}},{...initial,rule:{...initial.rule,reason}},
    ...[-1,0.5,2147483647,'1',NaN,Infinity].map(revision=>({...changed(),rule:{...changed().rule,revision}})),
    ...[null,'short','x'.repeat(251),' Synthetic reason','Synthetic\nreason'].map(value=>({...changed(),rule:{...changed().rule,reason:value}})),
    ...[null,'invalid','2026-12-14T15:00:00Z'].map(changed_at=>({...changed(),rule:{...changed().rule,changed_at}})),
    {...changed(),rule:{...changed().rule,mode:'unknown'}},
    {...changed(),rule:{...changed().rule,not_before:'2026-12-20T08:00:00Z'}},
    {...initial,evaluated_at:'2026-12-14T14:00:00'}])assert.equal(readSchoolGroupCalendar(candidate,groupId,true),null);
});

test('stored dates remain readable after expiry and use matching Cyprus civil time',()=>{
  for(const calendar of [changed('not_before','2026-12-20T08:00:00Z','2026-12-20T10:00'),
    changed('not_before','2025-07-20T08:00:00Z','2025-07-20T11:00')])
    assert.deepEqual(readSchoolGroupCalendar(calendar,groupId,true),calendar);
  const future=changed('not_before','2026-12-20T08:00:00Z','2026-12-20T10:00');
  for(const [not_before,not_before_local] of [[null,null],['2026-12-20T08:00:00Z','2026-12-20T11:00'],
    ['2026-12-20T08:00:00Z',null],['2026-02-30T08:00:00Z','2026-02-30T10:00'],['invalid','2026-12-20T10:00']])
    assert.equal(readSchoolGroupCalendar({...future,rule:{...future.rule,not_before,not_before_local}},groupId,true),null);
  assert.equal(schoolGroupCalendarState(initial),'unrestricted');
  assert.equal(schoolGroupCalendarState(changed()),'paused');
  assert.equal(schoolGroupCalendarState(future),'delayed');
  assert.equal(schoolGroupCalendarState({...future,evaluated_at:future.rule.not_before}),'unrestricted','The precise saved boundary is inclusive');
  assert.equal(schoolGroupCalendarState(changed('not_before','2025-07-20T08:00:00Z','2025-07-20T11:00')),'unrestricted');
});

test('confirmed group decisions are closed, revision-bound, changed, and reject malformed dates or reasons',()=>{
  const decide=(record=initial.rule,mode='paused',date='',why=reason,confirmed=true,id=requestId)=>
    schoolGroupCalendarDecision(record,mode,date,why,confirmed,id);
  assert.deepEqual(decide(),{group_id:groupId,expected_revision:0,mode:'paused',not_before_local:null,reason,request_id:requestId,confirmed:true});
  assert.equal(decide(initial.rule,'normal'),null,'Unchanged values must not create another decision');
  assert.deepEqual(decide(changed().rule,'normal'),{group_id:groupId,expected_revision:1,mode:'normal',not_before_local:null,reason,request_id:requestId,confirmed:true});
  assert.deepEqual(decide(initial.rule,'not_before','2026-12-20T10:00'),{group_id:groupId,expected_revision:0,mode:'not_before',
    not_before_local:'2026-12-20T10:00',reason,request_id:requestId,confirmed:true});
  for(const value of [false,null,1,'true'])assert.equal(decide(initial.rule,'paused','',reason,value),null);
  for(const date of ['','2026-12-20','2026-02-30T10:00','2026-12-20T24:00','2026-12-20T10:60','2026-12-20T10:00Z'])
    assert.equal(decide(initial.rule,'not_before',date),null);
  for(const value of ['short','x'.repeat(251),'Synthetic\nreason',' Synthetic reason'])assert.equal(decide(initial.rule,'paused','',value),null);
  for(const id of ['invalid','00000000-0000-0000-0000-000000000000',requestId+'\n',null])assert.equal(decide(initial.rule,'paused','',reason,true,id),null);
  for(const record of [{...initial.rule,group_id:''},{...initial.rule,revision:-1},{...initial.rule,revision:0.5},{...initial.rule,revision:2147483646}])
    assert.equal(decide(record),null);
  assert.equal(decide(initial.rule,'unknown'),null);
  assert.equal(canSaveSchoolGroupCalendar(initial.rule,'paused','',reason,true),true);
  assert.equal(canSaveSchoolGroupCalendar(initial.rule,'paused','',reason,false),false);
});

test('group requests encode one exact identifier and the integrated panel compiles behind the Super Admin gate',()=>{
  const url=new URL(schoolGroupCalendarUrl('canonical & group/2'),'https://isolated.invalid');
  assert.equal(url.pathname,'/api/admin/hub/school-group-calendar');
  assert.deepEqual([...url.searchParams],[['group_id','canonical & group/2']]);
  for(const value of ['',' bad','x'.repeat(129),'bad\nidentity'])assert.equal(schoolGroupCalendarUrl(value),null);
  const read=name=>readFileSync(new URL('../src/lib/admin/'+name,import.meta.url),'utf8');
  const panel=read('AdminTrainingSchoolGroupCalendar.svelte'),parent=read('AdminTrainingSchoolSettings.svelte');
  assert.ok(compile(panel,{filename:'AdminTrainingSchoolGroupCalendar.svelte',generate:'client'}).js.code.length>100);
  assert.ok(compile(parent,{filename:'AdminTrainingSchoolSettings.svelte',generate:'client'}).js.code.length>100);
  assert.match(parent,/\{#if canEdit&&!schoolManager\}<AdminTrainingSchoolGroupCalendar /);
  assert.doesNotMatch(panel,/active_players|unassigned_players|player_ids/);
});
