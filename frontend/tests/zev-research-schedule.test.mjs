import test from 'node:test';
import assert from 'node:assert/strict';
import {scheduleBoard,scheduleCommand,matchesSchedule} from '../src/lib/admin/zev-research-schedule.ts';
const id='11111111-2222-4333-8444-555555555555',at='2026-12-31T12:00:00Z';
const board=()=>({worker_configured:true,schedule:{revision:1,enabled:false,topic:'decision_making',interval_hours:24,next_due_at:null,running:false,last_search:null}});
test('scheduled research remains paused unless a configured worker and valid cadence are explicitly selected',()=>{
  const b=board();assert.ok(scheduleBoard(b));
  assert.deepEqual(scheduleCommand(b,true,'goalkeeping',72),{expected_revision:1,enabled:true,topic:'goalkeeping',interval_hours:72});
  assert.equal(scheduleCommand({...b,worker_configured:false},true,'goalkeeping',72),null);
  assert.ok(scheduleCommand({...b,worker_configured:false},false,'goalkeeping',72));
  assert.equal(scheduleCommand(b,true,'arbitrary_url',24),null);
  assert.equal(scheduleCommand(b,true,'goalkeeping',1),null);
});
test('schedule board rejects invented or inconsistent progress',()=>{
  const b=board();b.schedule.enabled=true;b.schedule.next_due_at=at;
  assert.ok(scheduleBoard(b));
  const running={...b.schedule,running:true,last_search:{id,topic:'decision_making',state:'reserved',requested_at:at,finished_at:null,hit_count:null,articles:[]}};
  assert.ok(scheduleBoard({...b,schedule:running}));
  for(const s of [{...running,last_search:null},{...running,enabled:false},{...b.schedule,next_due_at:null},{...b.schedule,revision:'1'},{...b.schedule,interval_hours:25}])
    assert.equal(scheduleBoard({...b,schedule:s}),null);
  const c=scheduleCommand(board(),true,'decision_making',24);
  assert.ok(matchesSchedule({...b,schedule:{...b.schedule,revision:2}},c));
  assert.equal(matchesSchedule({...b,schedule:{...b.schedule,revision:3}},c),false);
});
