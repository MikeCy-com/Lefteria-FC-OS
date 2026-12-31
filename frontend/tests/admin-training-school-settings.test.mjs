import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {schoolCalendarScopes,readSchoolCalendar,schoolCalendarDecision,schoolCalendarRestriction,effectiveSchoolCalendar} from '../src/lib/admin/training-school-calendar.ts';

const row=scope=>({scope,revision:0,mode:'normal',not_before:null,not_before_local:null,reason:null,changed_at:null});
const initial={organization_id:'lefteria_fc_academy',can_edit:true,evaluated_at:'2026-12-09T14:00:00Z',rules:schoolCalendarScopes.map(row)};
const request='11111111-2222-4333-8444-555555555555';
const reason='Synthetic school holiday calendar';
const delayed={...row('U10'),revision:1,mode:'not_before',not_before:'2027-01-05T16:00:00Z',
  not_before_local:'2027-01-05T18:00',reason,changed_at:'2026-12-09T12:00:00Z'};

test('school calendar validates only the complete exact Academy projection and role',()=>{
  assert.deepEqual(readSchoolCalendar(initial,true),initial);
  const updated={...initial,rules:initial.rules.map(r=>r.scope==='U10'?delayed:r)};
  assert.deepEqual(readSchoolCalendar(updated,true),updated);
  const manager={...updated,can_edit:false,rules:updated.rules.map(r=>({...r,reason:null}))};
  assert.deepEqual(readSchoolCalendar(manager,false),manager);
  assert.equal(readSchoolCalendar({...manager,rules:updated.rules},false),null);
  for(const candidate of [null,{}, {...initial,evaluated_at:'tomorrow'}, {...initial,evaluated_at:undefined}, {...initial,organization_id:'lefteria_fc'}, {...initial,can_edit:false},
    {...initial,rules:initial.rules.slice(1)}, {...initial,rules:[initial.rules[1],...initial.rules.slice(1)]},
    {...initial,rules:initial.rules.map((r,i)=>i===0?{...r,mode:'paused'}:r)},
    {...updated,rules:updated.rules.map(r=>r.scope==='U10'?{...r,private_player_id:'sentinel'}:r)},
    {...updated,rules:updated.rules.map(r=>r.scope==='U10'?{...r,not_before:'tomorrow'}:r)}])
    assert.equal(readSchoolCalendar(candidate,true),null);
});

test('school calendar decisions require confirmation, valid scope, reason, revision and explicit date',()=>{
  assert.equal(schoolCalendarDecision(row('U10'),'paused','',reason,false,request),null);
  assert.equal(schoolCalendarDecision(row('U10'),'paused','','short',true,request),null);
  assert.equal(schoolCalendarDecision(row('U10'),'not_before','tomorrow',reason,true,request),null);
  assert.equal(schoolCalendarDecision(row('unknown'),'paused','',reason,true,request),null);
  assert.equal(schoolCalendarDecision(row('all'),'paused','',reason,true,'invalid'),null);
  assert.deepEqual(schoolCalendarDecision(row('U10'),'not_before','2027-01-05T18:00',reason,true,request),
    {scope:'U10',expected_revision:0,mode:'not_before',not_before_local:'2027-01-05T18:00',
      reason,request_id:request,confirmed:true});
  assert.deepEqual(schoolCalendarDecision(delayed,'normal','',reason,true,request),
    {scope:'U10',expected_revision:1,mode:'normal',not_before_local:null,reason,request_id:request,confirmed:true});
  assert.equal(schoolCalendarRestriction(delayed,Date.parse('2027-01-05T15:59:59Z')),true);
  assert.equal(schoolCalendarRestriction(delayed,Date.parse('2027-01-05T16:00:00Z')),false);
  assert.equal(schoolCalendarRestriction({...delayed,mode:'paused'},Date.parse('2027-01-06')),true);
});

test('effective calendar uses its trusted snapshot and intersects the saved school and category rules',()=>{
  const base={...initial,rules:initial.rules.map(r=>r.scope==='U10'?delayed:r)};
  const second={...delayed,scope:'all',not_before:'2027-01-08T10:00:00Z',not_before_local:'2027-01-08T12:00'};
  const both={...base,rules:base.rules.map(r=>r.scope==='all'?second:r)};
  assert.deepEqual(effectiveSchoolCalendar(both,'U10'),{
    state:'delayed',blockers:[second,delayed],earliest:'2027-01-08T10:00:00.000Z'});
  assert.deepEqual(effectiveSchoolCalendar(both,'U8'),{
    state:'delayed',blockers:[second],earliest:'2027-01-08T10:00:00.000Z'});
  const pause={...second,mode:'paused',not_before:null,not_before_local:null};
  const paused={...both,rules:both.rules.map(r=>r.scope==='all'?pause:r)};
  assert.deepEqual(effectiveSchoolCalendar(paused,'U10'),{
    state:'paused',blockers:[pause,delayed],earliest:null});
  const after={...both,evaluated_at:'2027-01-08T10:00:00Z'};
  assert.deepEqual(effectiveSchoolCalendar(after,'U10'),{state:'permitted',blockers:[],earliest:null});
  assert.equal(effectiveSchoolCalendar(base,'U8').state,'permitted');
  assert.equal(effectiveSchoolCalendar(base,'all').state,'permitted');
  const redacted={...paused,can_edit:false,rules:paused.rules.map(r=>({...r,reason:null}))};
  const checked=readSchoolCalendar(redacted,false);
  assert.ok(checked);
  assert.ok(effectiveSchoolCalendar(checked,'U10').blockers.every(r=>r.reason===null));
  const beforeChange={...base,evaluated_at:'2026-12-09T11:59:59Z'};
  assert.equal(readSchoolCalendar(beforeChange,true),null);
});

test('school settings panel is integrated into the existing authorized Academy workspace',()=>{
  const read=p=>readFileSync(new URL('../src/'+p,import.meta.url),'utf8');
  const panel=read('lib/admin/AdminTrainingSchoolSettings.svelte'),hub=read('routes/admin/hub/+page.svelte');
  assert.ok(compile(panel,{filename:'AdminTrainingSchoolSettings.svelte',generate:'client'}).js.code.length>100);
  assert.match(hub,/canSchoolSettings&&activeSection==='hub-settings'&&documentVisible&&!adultSuspended/);
  assert.match(hub,/canEdit=\{canReviewAcademy\|\|schoolWriter\}/);
  assert.match(panel,/credentials:'same-origin',cache:'no-store'/);
  assert.match(panel,/schoolCalendarDecision\(prior,mode,date,reason\.trim\(\),confirmed,crypto\.randomUUID\(\)\)/);
  assert.match(panel,/type="datetime-local"/);
  assert.match(panel,/Ημερομηνία και ώρα Κύπρου/);
  assert.match(panel,/href="#hub-review"/);
  assert.ok(panel.includes("href={quizPath+'?organization_id=lefteria_fc_academy&from=hub-settings'}"));
  assert.ok(hub.includes("dedicated?'/admin/playerx/quizzes':'/admin/hub/player-quizzes'"));
  assert.doesNotMatch(panel,/localStorage|sessionStorage/);
});
