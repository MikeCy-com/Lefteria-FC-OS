import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {schoolCalendarScopes} from '../src/lib/admin/training-school-calendar.ts';
import {readSchoolAssessment,schoolAssessmentDecision,effectiveSchoolAssessment,previewSchoolAssessment} from '../src/lib/admin/training-school-assessment.ts';
import {effectiveSchoolCadence} from '../src/lib/admin/training-school-cadence.ts';

const row=scope=>({scope,revision:0,quiz_hours:96,reason:null,changed_at:null});
const initial={organization_id:'lefteria_fc_academy',can_edit:true,rules:schoolCalendarScopes.map(row)};
const request='11111111-2222-4333-8444-555555555555',reason='Synthetic assessment opening';
const changed=(scope,quiz_hours,revision=1)=>({...row(scope),revision,quiz_hours,reason,changed_at:'2026-12-14T12:00:00Z'});
const replace=(scope,quiz_hours)=>({...initial,rules:initial.rules.map(r=>r.scope===scope?changed(scope,quiz_hours):r)});

test('assessment settings accept only the complete exact Academy projection and current role',()=>{
  assert.deepEqual(readSchoolAssessment(initial,true),initial);
  const updated=replace('U10',672);
  assert.deepEqual(readSchoolAssessment(updated,true),updated);
  const manager={...updated,can_edit:false,rules:updated.rules.map(r=>({...r,reason:null}))};
  assert.deepEqual(readSchoolAssessment(manager,false),manager);
  assert.equal(readSchoolAssessment({...manager,rules:updated.rules},false),null,'Private decision reason leaked to manager');
  for(const candidate of [null,[],{}, {...initial,organization_id:'lefteria_fc'}, {...initial,can_edit:false},
    {...initial,actor_id:request},{...initial,rules:initial.rules.slice(1)},
    {...initial,rules:[initial.rules[1],...initial.rules.slice(1)]},
    {...initial,rules:[...initial.rules].reverse()},
    {...initial,rules:initial.rules.map((r,i)=>i===0?{...r,quiz_hours:120}:r)},
    ...[95,673,96.5,'96',null,NaN,Infinity].map(quiz_hours=>replace('U10',quiz_hours)),
    ...[-1,2147483647,0.5,'1'].map(revision=>({...updated,rules:updated.rules.map(r=>r.scope==='U10'?{...r,revision}:r)})),
    ...[null,'yesterday','2026-12-14T12:00:00',''].map(changed_at=>({...updated,rules:updated.rules.map(r=>r.scope==='U10'?{...r,changed_at}:r)})),
    ...[null,'short',' ','x'.repeat(251),'Synthetic\nreason'].map(value=>({...updated,rules:updated.rules.map(r=>r.scope==='U10'?{...r,reason:value}:r)})),
    {...updated,rules:updated.rules.map(r=>r.scope==='U10'?{...r,player_id:'private'}:r)}]){
    assert.equal(readSchoolAssessment(candidate,true),null);
  }
});

test('assessment decisions require confirmation, a current writable revision and exact supported hours',()=>{
  for(const hours of [95,673,96.5,'120',undefined,null,Infinity])
    assert.equal(schoolAssessmentDecision(row('U10'),hours,reason,true,request),null);
  assert.equal(schoolAssessmentDecision(row('U10'),120,reason,false,request),null);
  assert.equal(schoolAssessmentDecision(row('U10'),96,reason,true,request),null,'Unchanged value must not create another decision');
  for(const value of ['short','x'.repeat(251),'Synthetic\nreason',' Synthetic reason'])
    assert.equal(schoolAssessmentDecision(row('U10'),120,value,true,request),null);
  for(const id of ['invalid','00000000-0000-0000-0000-000000000000',request+'\n'])
    assert.equal(schoolAssessmentDecision(row('U10'),120,reason,true,id),null);
  for(const record of [{...row('U10'),scope:'U9'},{...row('U10'),revision:-1},{...row('U10'),revision:2147483646}])
    assert.equal(schoolAssessmentDecision(record,120,reason,true,request),null);
  assert.deepEqual(schoolAssessmentDecision(row('U10'),672,reason,true,request),
    {scope:'U10',expected_revision:0,quiz_hours:672,reason,request_id:request,confirmed:true});
  assert.deepEqual(schoolAssessmentDecision(changed('all',240,4),96,reason,true,request),
    {scope:'all',expected_revision:4,quiz_hours:96,reason,request_id:request,confirmed:true});
});

test('school and age-band restrictions combine without clamping to cadence or optional practice',()=>{
  const combined={...initial,rules:initial.rules.map(r=>r.scope==='all'?changed('all',240):r.scope==='U10'?changed('U10',288):r)};
  assert.deepEqual(effectiveSchoolAssessment(combined,'U10'),{quizHours:288,reminderHours:336,controlling:['U10']});
  assert.deepEqual(effectiveSchoolAssessment(combined,'U8'),{quizHours:240,reminderHours:288,controlling:['all']});
  assert.deepEqual(effectiveSchoolAssessment(initial,'U8'),{quizHours:96,reminderHours:144,controlling:['all','U8']});
  assert.deepEqual(effectiveSchoolAssessment(replace('all',672),'U10'),{quizHours:672,reminderHours:720,controlling:['all']});
  const cadence={organization_id:'lefteria_fc_academy',can_edit:true,
    rules:schoolCalendarScopes.map(scope=>({scope,revision:0,next_days:7,practice_hours:48,reason:null,changed_at:null}))};
  assert.ok(effectiveSchoolAssessment(combined,'U10').quizHours>=effectiveSchoolCadence(cadence,'U10').days*24);
  assert.equal(effectiveSchoolAssessment(initial,'U10').quizHours,96,'Optional practice is not an assessment prerequisite');
});

test('draft comparison keeps the other saved restriction and never mutates the saved response',()=>{
  const saved=replace('all',240),before=structuredClone(saved);
  assert.deepEqual(previewSchoolAssessment(saved,'U10',120),{quizHours:240,reminderHours:288,controlling:['all']});
  assert.deepEqual(previewSchoolAssessment(saved,'U10',288),{quizHours:288,reminderHours:336,controlling:['U10']});
  assert.deepEqual(previewSchoolAssessment(saved,'U10',240),{quizHours:240,reminderHours:288,controlling:['all','U10']});
  assert.equal(previewSchoolAssessment(saved,'U10',undefined),null);
  assert.equal(previewSchoolAssessment(saved,'U10',673),null);
  assert.deepEqual(saved,before);
});

test('school assessment panel compiles and learner labels use actual server timing',()=>{
  const read=p=>readFileSync(new URL('../src/lib/'+p,import.meta.url),'utf8');
  const panel=read('admin/AdminTrainingSchoolAssessment.svelte'),parent=read('admin/AdminTrainingSchoolSettings.svelte');
  assert.ok(compile(panel,{filename:'AdminTrainingSchoolAssessment.svelte',generate:'client'}).js.code.length>100);
  assert.ok(compile(parent,{filename:'AdminTrainingSchoolSettings.svelte',generate:'client'}).js.code.length>100);
  assert.match(parent,/<AdminTrainingSchoolAssessment /);
  const journey=read('mobile/components/MobileTrainingJourney.svelte');
  assert.doesNotMatch(journey,/Ημέρα [46]/);
  assert.match(journey,/dates\(unit.clock.quiz_at\)/);
  assert.match(journey,/48 ώρες μετά την παρακάτω ημερομηνία/);
});
