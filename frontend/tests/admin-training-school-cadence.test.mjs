import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {schoolCalendarScopes} from '../src/lib/admin/training-school-calendar.ts';
import {readSchoolCadence,schoolCadenceDecision,effectiveSchoolCadence} from '../src/lib/admin/training-school-cadence.ts';

const row=scope=>({scope,revision:0,next_days:7,practice_hours:48,reason:null,changed_at:null});
const initial={organization_id:'lefteria_fc_academy',can_edit:true,rules:schoolCalendarScopes.map(row)};
const request='11111111-2222-4333-8444-555555555555',reason='Synthetic longer lesson cycle';
const changed=(scope,next_days,practice_hours=48)=>({...row(scope),revision:1,next_days,practice_hours,reason,changed_at:'2026-12-09T12:00:00Z'});

test('cadence requires an exact complete Academy response and current role',()=>{
  assert.deepEqual(readSchoolCadence(initial,true),initial);
  const updated={...initial,rules:initial.rules.map(r=>r.scope==='U10'?changed('U10',14):r)};
  assert.deepEqual(readSchoolCadence(updated,true),updated);
  const manager={...updated,can_edit:false,rules:updated.rules.map(r=>({...r,reason:null}))};
  assert.deepEqual(readSchoolCadence(manager,false),manager);
  assert.equal(readSchoolCadence({...manager,rules:updated.rules},false),null);
  for(const candidate of [null,{}, {...initial,organization_id:'lefteria_fc'}, {...initial,can_edit:false},
    {...initial,rules:initial.rules.slice(1)}, {...initial,rules:[initial.rules[1],...initial.rules.slice(1)]},
    {...initial,rules:initial.rules.map((r,i)=>i===0?{...r,next_days:14}:r)},
    ...[47,169,72.5,'72',null].map(practice_hours=>({...updated,rules:updated.rules.map(r=>r.scope==='U10'?{...r,practice_hours}:r)})),
    ...[6,29,7.5,'14',null].map(next_days=>({...updated,rules:updated.rules.map(r=>r.scope==='U10'?{...r,next_days}:r)})),
    {...updated,rules:updated.rules.map(r=>r.scope==='U10'?{...r,player_id:'private'}:r)}])
    assert.equal(readSchoolCadence(candidate,true),null);
});

test('settings save requires exact scope, current revision, confirmation and bounded timing values',()=>{
  assert.equal(schoolCadenceDecision(row('U10'),14,48,reason,false,request),null);
  assert.equal(schoolCadenceDecision(row('U10'),7,48,reason,true,request),null);
  assert.equal(schoolCadenceDecision(row('U10'),14,48,'short',true,request),null);
  assert.equal(schoolCadenceDecision(row('all'),14,48,reason,true,'invalid'),null);
  for(const days of [6,29,14.5,'14',undefined])assert.equal(schoolCadenceDecision(row('U10'),days,48,reason,true,request),null);
  for(const hours of [47,169,108.5,'108',undefined])assert.equal(schoolCadenceDecision(row('U10'),14,hours,reason,true,request),null);
  assert.deepEqual(schoolCadenceDecision(row('U10'),14,108,reason,true,request),
    {scope:'U10',expected_revision:0,next_days:14,practice_hours:108,reason,request_id:request,confirmed:true});
  assert.deepEqual(schoolCadenceDecision(row('U10'),7,108,reason,true,request),
    {scope:'U10',expected_revision:0,next_days:7,practice_hours:108,reason,request_id:request,confirmed:true});
  assert.deepEqual(schoolCadenceDecision(changed('U10',14),7,48,reason,true,request),
    {scope:'U10',expected_revision:1,next_days:7,practice_hours:48,reason,request_id:request,confirmed:true});
});

test('longer school or age rule determines the next prospective assignment',()=>{
  const combined={...initial,rules:initial.rules.map(r=>r.scope==='all'?changed('all',10,72):r.scope==='U10'?changed('U10',14,108):r)};
  assert.deepEqual(effectiveSchoolCadence(combined,'U10'),{days:14,controlling:['U10'],practiceHours:108,practiceControlling:['U10']});
  assert.deepEqual(effectiveSchoolCadence(combined,'U8'),{days:10,controlling:['all'],practiceHours:72,practiceControlling:['all']});
  assert.deepEqual(effectiveSchoolCadence(initial,'U8'),{days:7,controlling:['all','U8'],practiceHours:48,practiceControlling:['all','U8']});
});

test('school settings mount real cadence controls and learner page uses the server clock',()=>{
  const read=p=>readFileSync(new URL('../src/lib/'+p,import.meta.url),'utf8');
  const panel=read('admin/AdminTrainingSchoolCadence.svelte'),parent=read('admin/AdminTrainingSchoolSettings.svelte');
  assert.ok(compile(panel,{filename:'AdminTrainingSchoolCadence.svelte',generate:'client'}).js.code.length>100);
  assert.match(parent,/<AdminTrainingSchoolCadence \{actorId\} \{canEdit\} \{onExpired\} \{onRevoked\}/);
  assert.match(panel,/credentials:'same-origin',cache:'no-store'/);
  assert.match(panel,/schoolCadenceDecision\(prior,days,practiceHours,reason\.trim\(\),confirmed,crypto\.randomUUID\(\)\)/);
  assert.match(panel,/Τα ήδη ανατεθειμένα μαθήματα κρατούν τον αρχικό τους ρυθμό/);
  const journey=read('mobile/components/MobileTrainingJourney.svelte');
  assert.doesNotMatch(journey,/Επόμενη ενότητα · Ημέρα 7/);
  assert.match(journey,/dates\(unit.clock.next_at\)/);
  assert.match(journey,/Date\.parse\(unit.clock.practice_at\)/);
  assert.match(panel,/Άνοιγμα εξάσκησης Football IQ \(ώρες\)/);
});
