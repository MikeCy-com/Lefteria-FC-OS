import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {schoolCalendarScopes} from '../src/lib/admin/training-school-calendar.ts';
import {schoolHistoryKinds,schoolSettingsHistoryUrl,readSchoolSettingsHistory} from '../src/lib/admin/training-school-settings-history.ts';

const defaults={calendar:{mode:'normal',not_before:null},cadence:{next_days:7,practice_hours:48},assessment:{quiz_hours:96}};
const changed={calendar:{mode:'not_before',not_before:'2025-01-10T08:00:00Z'},cadence:{next_days:28,practice_hours:168},assessment:{quiz_hours:672}};
const reason='Synthetic school settings decision';
function page(kind='assessment',scope='U10',count=2,before=null,reasons=true){
  const entries=Array.from({length:count},(_,i)=>({revision:i+1,recorded_at:'2026-12-14T12:00:00Z',reason:reasons?reason:null,
    before:i%2===0?defaults[kind]:changed[kind],after:i%2===0?changed[kind]:defaults[kind]}))
    .filter(e=>before===null||e.revision<before).reverse().slice(0,25);
  return {organization_id:'lefteria_fc_academy',can_view_reasons:reasons,kind,scope,latest_revision:count,
    initial_values:defaults[kind],next_before_revision:entries.at(-1)?.revision>1?entries.at(-1).revision:null,entries};
}
const read=(value,canViewReasons=true,before=null)=>readSchoolSettingsHistory(value,canViewReasons,value.kind,value.scope,before);

test('history accepts each existing rule stream, explicit defaults, past calendar instants and real reset decisions',()=>{
  for(const kind of schoolHistoryKinds)for(const scope of schoolCalendarScopes){
    const empty=page(kind,scope,0),saved=page(kind,scope);
    assert.deepEqual(read(empty),empty);
    assert.deepEqual(read(saved),saved);
    assert.equal(saved.entries[0].revision,2);
    assert.deepEqual(saved.entries[0].after,defaults[kind],'Reset remains a saved revision, not a fabricated baseline event');
  }
  const original=page('calendar');
  original.entries[0].before={mode:'not_before',not_before:'2025-01-10T10:00:00+02:00'};
  assert.ok(read(original),'Equivalent historical instants remain comparable');
});

test('history query is one exact bounded stream with a canonical positive exclusive revision cursor',()=>{
  assert.equal(schoolSettingsHistoryUrl('calendar','all'),'/api/admin/hub/school-settings-history?kind=calendar&scope=all');
  assert.equal(schoolSettingsHistoryUrl('assessment','U18',2147483646),
    '/api/admin/hub/school-settings-history?kind=assessment&scope=U18&before_revision=2147483646');
  for(const cursor of [0,-1,2147483647,0.5,NaN,Infinity,'1','01',undefined]){
    if(cursor===undefined)continue;
    assert.equal(schoolSettingsHistoryUrl('cadence','U10',cursor),null);
  }
  assert.equal(schoolSettingsHistoryUrl('delivery','U10'),null);
  assert.equal(schoolSettingsHistoryUrl('assessment','player-id'),null);
});

test('history uses contiguous revisions and true predecessor values across page boundaries and concurrent saves',()=>{
  const first=page('assessment','U10',28);
  assert.deepEqual(read(first),first);
  assert.equal(first.entries.length,25);assert.equal(first.next_before_revision,4);
  const older=page('assessment','U10',29,4);
  assert.deepEqual(read(older,true,4),older,'A new save changes the live head without entering an older page');
  assert.deepEqual(older.entries.map(e=>e.revision),[3,2,1]);
  assert.deepEqual(first.entries.at(-1).before,older.entries[0].after);
  assert.equal(older.next_before_revision,null);
  const noOlder=page('assessment','U10',29,1);assert.deepEqual(read(noOlder,true,1),noOlder);
  const backward=structuredClone(first);backward.entries[0].recorded_at='2024-01-01T00:00:00Z';
  assert.ok(read(backward),'Recorded timestamps do not replace revision order');
  for(const mutate of [
    v=>v.entries.pop(),v=>v.entries.reverse(),v=>v.entries[0].revision++,v=>v.entries[2].revision--,
    v=>v.next_before_revision=3,v=>v.next_before_revision=null,
    v=>v.entries[0].before={quiz_hours:240},v=>v.entries[1].after={quiz_hours:240}
  ]){const invalid=structuredClone(first);mutate(invalid);assert.equal(read(invalid),null);}
  const broken=page();broken.entries[1].before={quiz_hours:120};assert.equal(read(broken),null,'Only canonical defaults may precede revision one');
  assert.equal(readSchoolSettingsHistory(older,true,'assessment','U10',3),null,'A page for another cursor is rejected');
});

test('history fails closed on wrong authority, private fields, malformed values and untrusted pages',()=>{
  const full=page(),manager=page('assessment','U10',2,null,false);
  assert.deepEqual(read(manager,false),manager);
  assert.equal(read(full,false),null);
  assert.equal(read(manager,true),null);
  assert.equal(read({...manager,entries:full.entries},false),null,'Reasons must be redacted before reaching manager rendering');
  for(const value of [null,{},[],{...full,organization_id:'lefteria_fc'},{...full,actor_id:'private'},
    {...full,can_view_reasons:'true'},{...full,latest_revision:-1},{...full,latest_revision:2147483647},
    {...full,latest_revision:2.5},{...full,latest_revision:3},{...full,initial_values:{quiz_hours:120}},
    {...full,entries:[...full.entries,{revision:0,recorded_at:null,reason:null,before:defaults.assessment,after:defaults.assessment}]}]){
    assert.equal(readSchoolSettingsHistory(value,true,'assessment','U10'),null);
  }
  assert.equal(readSchoolSettingsHistory(full,true,'cadence','U10'),null);
  assert.equal(readSchoolSettingsHistory(full,true,'assessment','all'),null);
  for(const field of [{actor_id:'private'},{request_id:'private'},{learner_id:'private'}]){
    const invalid=structuredClone(full);Object.assign(invalid.entries[0],field);assert.equal(read(invalid),null);
  }
  for(const bad of [null,'short',' padded reason ','Synthetic\nreason','x'.repeat(251)]){
    const invalid=structuredClone(full);invalid.entries[0].reason=bad;assert.equal(read(invalid),null);
  }
  for(const bad of [null,'yesterday','2026-12-14T12:00:00','2026-12-14T12:00:00Z\n']){
    const invalid=structuredClone(full);invalid.entries[0].recorded_at=bad;assert.equal(read(invalid),null);
  }
  for(const [kind,bad] of [
    ['calendar',{mode:'normal',not_before:'2025-01-01T00:00:00Z'}],['calendar',{mode:'not_before',not_before:null}],
    ['calendar',{mode:'expired',not_before:null}],['cadence',{next_days:6,practice_hours:48}],
    ['cadence',{next_days:28,practice_hours:169}],['assessment',{quiz_hours:95}],['assessment',{quiz_hours:673}],
    ['assessment',{quiz_hours:'96'}],['assessment',{quiz_hours:96,actor_id:'private'}]
  ]){const invalid=page(kind);invalid.entries[0].after=bad;assert.equal(read(invalid),null);}
});

test('existing School Settings mounts a read-only history panel and invalidates it after every confirmed save',()=>{
  const source=name=>readFileSync(new URL('../src/lib/admin/'+name,import.meta.url),'utf8');
  const history=source('AdminTrainingSchoolSettingsHistory.svelte'),parent=source('AdminTrainingSchoolSettings.svelte'),assessment=source('AdminTrainingSchoolAssessment.svelte');
  for(const [name,text] of [['AdminTrainingSchoolSettingsHistory.svelte',history],['AdminTrainingSchoolSettings.svelte',parent],['AdminTrainingSchoolAssessment.svelte',assessment]])
    assert.ok(compile(text,{filename:name,generate:'client'}).js.code.length>100);
  assert.match(parent,/<AdminTrainingSchoolSettingsHistory \{actorId\} canViewReasons=\{canEdit\} refreshRevision=\{historyRevision\}/);
  assert.match(parent,/onSaved=\{\(\)=>\{cadenceRevision\+\+;historyRevision\+\+;\}\}/);
  assert.match(parent,/onSaved=\{\(\)=>historyRevision\+\+\}/);
  assert.match(parent,/if\(save\)\{notice='Η ρύθμιση αποθηκεύτηκε\.[^']+';historyRevision\+\+;\}/);
  assert.match(assessment,/if\(save\)\{notice='[^']+';onSaved\?\.\(\);\}/);
  assert.match(history,/method:'GET',credentials:'same-origin',cache:'no-store'/);
  assert.doesNotMatch(history,/method:'POST'|localStorage|sessionStorage/);
  assert.match(history,/history=next/);assert.doesNotMatch(history,/\.entries\.push|\.\.\.history\.entries/);
  assert.match(history,/pagehide/);assert.match(history,/visibilitychange/);assert.match(history,/request\.signal/);
});
