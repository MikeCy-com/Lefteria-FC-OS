import test from 'node:test';
import assert from 'node:assert/strict';
import {zevMonitorBoard,monitorCanConfigure} from '../src/lib/admin/zev-monitor.ts';
const id='11111111-2222-4333-8444-555555555555';
const requested='2026-12-31T10:00:00Z',expires='2027-01-01T10:00:00Z';
const empty=()=>({worker_configured:false,monitor:{revision:0,enabled:false,interval_minutes:15,next_due_at:null,
  last_tick_at:null,last_tick_state:null,queued_count:0,total_count:0,jobs:[]}});
const queued=()=>({id,source:'operator',action:'inspect_platform_schema',requested_at:requested,expires_at:expires,
  state:'queued',finished_at:null,club_schema:null,playerx_schema:null,footvers_schema:null});
const withJob=()=>{const b=empty();b.monitor.jobs=[queued()];b.monitor.queued_count=1;b.monitor.total_count=1;return b;};

test('ZEV board verifies paused, queued and completed database observations',()=>{
  assert.deepEqual(zevMonitorBoard(empty()),empty());
  assert.deepEqual(zevMonitorBoard(withJob()),withJob());
  const b=withJob();b.worker_configured=true;
  b.monitor.enabled=true;b.monitor.next_due_at=expires;b.monitor.last_tick_at=requested;b.monitor.last_tick_state='completed';
  b.monitor.queued_count=0;Object.assign(b.monitor.jobs[0],{state:'completed',finished_at:requested,club_schema:true,playerx_schema:true,footvers_schema:false});
  assert.deepEqual(zevMonitorBoard(b),b);
});
test('ZEV refuses malformed snapshots and cannot fabricate verified work',()=>{
  for(const change of [
    b=>b.monitor.revision='0',b=>b.monitor.enabled=true,b=>b.monitor.last_tick_at=requested,
    b=>b.monitor.queued_count=2,b=>b.monitor.total_count=2,b=>b.monitor.jobs[0].state='completed',
    b=>b.monitor.jobs[0].club_schema=true,b=>b.monitor.jobs[0].expires_at=requested,
    b=>b.monitor.jobs[0].action='arbitrary_command',b=>b.monitor.jobs.push(queued())
  ]){const b=withJob();change(b);assert.equal(zevMonitorBoard(b),null);}
});
test('ZEV configuration rejects invalid cadence, stale bounds and unconfigured host activation',()=>{
  const b=empty();
  assert.equal(monitorCanConfigure(b,true,15),false);
  assert.equal(monitorCanConfigure(b,false,15),false);
  assert.equal(monitorCanConfigure(b,false,20),true);
  b.worker_configured=true;
  assert.equal(monitorCanConfigure(b,true,15),true);
  for(const n of [4,61,5.5,NaN])assert.equal(monitorCanConfigure(b,true,n),false);
  b.monitor.revision=Number.MAX_SAFE_INTEGER;
  assert.equal(monitorCanConfigure(b,true,15),false);
});
