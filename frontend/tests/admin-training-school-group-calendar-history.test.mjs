import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {schoolGroupCalendarHistoryUrl,readSchoolGroupCalendarHistory} from '../src/lib/admin/training-school-group-calendar-history.ts';

const groupId='academy-canonical-group',otherId='academy-other-group';
const initial={mode:'normal',not_before:null},pause={mode:'paused',not_before:null};
const dated={mode:'not_before',not_before:'2025-01-10T08:00:00Z'};
const values=[pause,dated,initial];
function page(count=3,before=null){
  const entries=Array.from({length:count},(_,index)=>({revision:index+1,recorded_at:'2026-12-14T12:00:00Z',
    reason:'Synthetic group decision '+(index+1),before:index===0?initial:values[(index-1)%3],after:values[index%3]}))
    .filter(entry=>before===null||entry.revision<before).reverse().slice(0,25);
  return {organization_id:'lefteria_fc_academy',can_view_reasons:true,group_id:groupId,latest_revision:count,
    initial_values:initial,next_before_revision:entries.at(-1)?.revision>1?entries.at(-1).revision:null,entries};
}
const read=(value,before=null)=>readSchoolGroupCalendarHistory(value,groupId,true,before);

test('group history accepts the empty baseline and actual pause/date/reset decisions only for the selected Super Admin group',()=>{
  assert.deepEqual(read(page(0)),page(0));
  const saved=page();assert.deepEqual(read(saved),saved);
  assert.equal(saved.entries[0].revision,3);assert.deepEqual(saved.entries[0].after,initial);
  assert.equal(readSchoolGroupCalendarHistory(saved,groupId,false),null);
  assert.equal(readSchoolGroupCalendarHistory(saved,otherId,true),null);
  assert.equal(read({...page(0),entries:[{revision:0,recorded_at:null,reason:null,before:initial,after:initial}]}),null,
    'An empty baseline must not fabricate a saved revision-zero event');
  assert.deepEqual(read({...saved,group_id:groupId}),saved);
});

test('history URLs encode one canonical text group and an exact exclusive integer revision cursor',()=>{
  const url=new URL(schoolGroupCalendarHistoryUrl('group & canonical/2',2147483646),'https://isolated.invalid');
  assert.equal(url.pathname,'/api/admin/hub/school-group-calendar-history');
  assert.deepEqual([...url.searchParams],[['group_id','group & canonical/2'],['before_revision','2147483646']]);
  assert.equal(schoolGroupCalendarHistoryUrl(groupId),'/api/admin/hub/school-group-calendar-history?group_id='+groupId);
  for(const cursor of [0,-1,2147483647,0.5,NaN,Infinity,'1','01','+1','1e1'])assert.equal(schoolGroupCalendarHistoryUrl(groupId,cursor),null);
  for(const id of ['',null,' padded-group','group\nidentity','x'.repeat(129)])assert.equal(schoolGroupCalendarHistoryUrl(id),null);
});

test('revision paging replaces one bounded page and preserves actual predecessors when another decision is appended',()=>{
  const first=page(28);assert.deepEqual(read(first),first);
  assert.equal(first.entries.length,25);assert.equal(first.next_before_revision,4);
  const older=page(29,4);assert.deepEqual(read(older,4),older);
  assert.deepEqual(older.entries.map(entry=>entry.revision),[3,2,1]);
  assert.deepEqual(first.entries.at(-1).before,older.entries[0].after);
  assert.equal(older.latest_revision,29);assert.equal(older.next_before_revision,null);
  assert.deepEqual(read(page(29,1),1),page(29,1));
  assert.equal(read(older,3),null,'A page for another cursor cannot replace the requested page');
  for(const change of [value=>value.entries.pop(),value=>value.entries.reverse(),value=>value.entries[0].revision++,
    value=>value.entries[2].revision--,value=>value.next_before_revision=3,value=>value.next_before_revision=null,
    value=>value.entries[0].before={mode:'paused',not_before:null},value=>value.entries[1].after={mode:'paused',not_before:null}]){
    const invalid=structuredClone(first);change(invalid);assert.equal(read(invalid),null);
  }
  const broken=structuredClone(page());broken.entries.at(-1).before=pause;assert.equal(read(broken),null,
    'A non-default predecessor for revision one is invalid');
});

test('historical dates and nonmonotonic recorded times remain evidence without invented expiry events',()=>{
  const saved=structuredClone(page());saved.entries[0].recorded_at='2024-01-01T00:00:00Z';
  saved.entries[0].before={mode:'not_before',not_before:'2025-01-10T10:00:00+02:00'};
  assert.deepEqual(read(saved),saved,'Equivalent historical instants compare independently of their textual offset');
  assert.equal(read(saved).entries.length,3,'Date expiry cannot create another decision');
  assert.equal(read(saved).entries[1].after.not_before,'2025-01-10T08:00:00Z');
});

test('closed history projection rejects other authority, private fields, incomplete pages and malformed values',()=>{
  const saved=page();
  for(const value of [null,[],{}, {...saved,organization_id:'lefteria_fc'},{...saved,can_view_reasons:false},
    {...saved,can_view_reasons:'true'},{...saved,actor_id:'private'}, {...saved,kind:'calendar'}, {...saved,scope:'all'},
    ...[-1,0.5,2147483647,'3',NaN,Infinity].map(latest_revision=>({...saved,latest_revision})),
    {...saved,latest_revision:4},{...saved,initial_values:pause},{...saved,entries:[]},{...saved,next_before_revision:'1'}])assert.equal(read(value),null);
  for(const field of [{actor_id:'private'},{request_id:'private'},{learner_id:'private'},{group_name:'old name'}]){
    const invalid=structuredClone(saved);Object.assign(invalid.entries[0],field);assert.equal(read(invalid),null);
  }
  for(const reason of [null,'short',' padded reason ','Synthetic\nreason','x'.repeat(251)]){
    const invalid=structuredClone(saved);invalid.entries[0].reason=reason;assert.equal(read(invalid),null);
  }
  for(const recorded_at of [null,'yesterday','2026-12-14T12:00:00','2026-12-14T12:00:00Z\n']){
    const invalid=structuredClone(saved);invalid.entries[0].recorded_at=recorded_at;assert.equal(read(invalid),null);
  }
  for(const after of [{mode:'normal',not_before:'2025-01-01T00:00:00Z'},{mode:'not_before',not_before:null},
    {mode:'expired',not_before:null},{mode:'paused',not_before:null,actor_id:'private'}]){
    const invalid=structuredClone(saved);invalid.entries[0].after=after;assert.equal(read(invalid),null);
  }
});

test('group history and its existing parent compile while history remains a private read-only operation',()=>{
  const source=name=>readFileSync(new URL('../src/lib/admin/'+name,import.meta.url),'utf8');
  const history=source('AdminTrainingSchoolGroupCalendarHistory.svelte'),parent=source('AdminTrainingSchoolGroupCalendar.svelte');
  for(const [name,value] of [['AdminTrainingSchoolGroupCalendarHistory.svelte',history],['AdminTrainingSchoolGroupCalendar.svelte',parent]])
    assert.ok(compile(value,{filename:name,generate:'client'}).js.code.length>100);
  assert.match(parent,/<AdminTrainingSchoolGroupCalendarHistory /);
  assert.match(history,/method:'GET',credentials:'same-origin',cache:'no-store'/);
  assert.doesNotMatch(history,/method:'POST'|localStorage|sessionStorage/);
});
