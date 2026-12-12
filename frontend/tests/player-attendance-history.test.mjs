import test from 'node:test';
import assert from 'node:assert/strict';
import {parsePlayerAttendanceHistory,summarizeRecordedAttendance,validAttendanceRange} from '../src/lib/admin/player-attendance-history.ts';
const from='2026-09-01',to='2026-12-10',player='ci-player';
const row=(event_id,attendance,attendance_source,rsvp)=>({event_id,day:'2026-10-10',title:'Synthetic training',attendance,attendance_source,rsvp});
const payload=rows=>({organization_id:'lefteria_fc_academy',player_id:player,from,to,rows});
const read=value=>parsePlayerAttendanceHistory(value,player,from,to);

test('actual marks and RSVP never share a denominator',()=>{
  const rows=[row('old','present','legacy_import','not_going'),row('new','absent','os_manager','going'),row('rsvp',null,'not_recorded','going')];
  const report=read(payload(rows));
  assert.ok(report);
  assert.deepEqual(summarizeRecordedAttendance(report.rows),{present:1,absent:1,unrecorded:1,recorded:2,recordedPresencePercent:50});
  assert.equal(summarizeRecordedAttendance([rows[2]]).recordedPresencePercent,null);
  assert.equal(summarizeRecordedAttendance([]).recordedPresencePercent,null);
  assert.equal(summarizeRecordedAttendance([rows[1]]).recordedPresencePercent,0);
});
test('reject wrong owner/player/date, inconsistent provenance, duplicates and extra fields',()=>{
  const valid=row('e','present','os_manager','going');
  for(const bad of [{...payload([valid]),organization_id:'lefteria_fc'},{...payload([valid]),player_id:'other'},
    {...payload([valid]),from:'2026-09-02'},payload([valid,valid]),payload([{...valid,day:'2026-02-31'}]),
    payload([{...valid,day:'2026-08-31'}]),payload([{...valid,attendance:null}]),payload([{...valid,attendance_source:'not_recorded'}]),
    payload([row('e',null,'not_recorded',null)]),payload([{...valid,actor_id:'private'}]),
    {...payload([valid]),coverage:'complete'},payload(Array.from({length:501},(_,i)=>({...valid,event_id:String(i)})))]){
    assert.equal(read(bad),null);
  }
});
test('date range is civil-day bounded and rejects impossible dates',()=>{
  assert.ok(validAttendanceRange('2024-02-29','2025-02-28'));
  assert.ok(validAttendanceRange('2026-01-01','2027-01-01'));
  assert.equal(validAttendanceRange('2026-01-01','2027-01-02'),false);
  assert.equal(validAttendanceRange('2026-02-29','2026-03-01'),false);
  assert.equal(validAttendanceRange('2026-12-10','2026-12-09'),false);
});
