import test from 'node:test';
import assert from 'node:assert/strict';
import {activitySnapshot,acceptsSnapshot,freshFor,observedChanges,localSignal,retainObservations,visibleSignals,
  activityLimit,signalLimit,signalLifetime} from '../src/lib/admin/zev-activity.ts';

const snapshot=()=>({observed_at:'2027-01-02T10:00:02Z',freshness:'fresh',source_id:'a'.repeat(32),
  source_observed_at:'2027-01-02T10:00:01Z',revision:4,changed_at:'2027-01-02T10:00:00Z',
  cycle:{enabled:true,operation_id:'b'.repeat(32),stage:'code',phase:'testing',pause_reason:null,next_run:null},
  admission:{start_allowed:true,reason:'ready'},
  code:{source_sha256:'c'.repeat(64),checked_at:null,check_state:'running',checked_targets:[],proposal_id:null,
    proposal_source_sha256:null,approval:'none'}});
const observation=(n,source='worker')=>({id:source+':'+n,source,kind:'check',title:'Observed check',detail:'Fixed target',
  at:'2027-01-02T10:00:00Z',expires:signalLifetime,tone:'active',sourceId:'a'.repeat(32),revision:n,
  operationId:null,fingerprint:null,proposalId:null,targets:[],href:null});

test('activity wire accepts only bounded fixed metadata and rejects fabricated successful checks',()=>{
  const valid=snapshot();assert.deepEqual(activitySnapshot(valid),valid);
  for(const change of [
    b=>b.prompt='private text',b=>b.freshness=['fresh'],b=>b.code.approval=['none'],
    b=>b.cycle.phase='thinking privately',b=>b.cycle.operation_id='x'.repeat(500),
    b=>b.source_id='A'.repeat(32),b=>b.revision=Number.MAX_SAFE_INTEGER+1,
    b=>b.admission={start_allowed:true,reason:'memory_pressure'},
    b=>b.code.checked_targets=['reader_excerpt','reader_excerpt'],
    b=>b.code.checked_targets=['whole_repository'],b=>b.code.check_state='passed',
    b=>b.cycle.phase='off',b=>b.cycle.enabled=false,b=>b.cycle.operation_id=null,b=>b.cycle.stage='lesson',
    b=>b.cycle.pause_reason='ready',b=>b.code.checked_at=b.changed_at,b=>b.code.check_state='not_run',
    b=>b.source_id='0'.repeat(32),b=>b.source_observed_at='2027-01-02T10:00:03Z',
    b=>{b.code.check_state='passed';b.code.checked_at=b.changed_at;b.code.checked_targets=['answer_verification'];},
    b=>{b.code.proposal_id='11111111-2222-4333-8444-555555555555';},
    b=>b.code.approval='installed',b=>b.changed_at='2027-01-02T10:05:00Z'
  ]){const b=snapshot();change(b);assert.equal(activitySnapshot(b),null);}
  const passed=snapshot();passed.code={...passed.code,check_state:'passed',checked_at:'2027-01-02T10:00:00Z',checked_targets:['reader_excerpt','retrieval_controls']};
  assert.ok(activitySnapshot(passed));
  for(const freshness of ['off','unavailable']){
    const unavailable={...snapshot(),freshness,source_id:null,source_observed_at:null,revision:null,changed_at:null,cycle:null,admission:null,code:null};
    assert.ok(activitySnapshot(unavailable));assert.equal(activitySnapshot({...unavailable,cycle:snapshot().cycle}),null);
  }
});

test('freshness expires using monotonic elapsed time and cannot be revived by stale status',()=>{
  const board=snapshot();
  assert.equal(freshFor(board,0),9000);assert.equal(freshFor(board,8000),1000);
  assert.equal(freshFor(board,9000),0);assert.equal(freshFor(board,1e9),0);
  assert.equal(freshFor(board,-1),0);assert.equal(freshFor(board,NaN),0);
  assert.equal(freshFor({...board,freshness:'stale'},0),0);
});

test('same revision accepts heartbeat refresh but rejects conflicting content and older observations',()=>{
  const previous=snapshot(),next={...snapshot(),observed_at:'2027-01-02T10:00:04Z',source_observed_at:'2027-01-02T10:00:03Z'};
  assert.equal(acceptsSnapshot(previous,next),true);
  assert.equal(acceptsSnapshot(previous,{...next,revision:3}),false);
  assert.equal(acceptsSnapshot(previous,{...next,source_observed_at:'2027-01-02T09:59:59Z'}),false);
  assert.equal(acceptsSnapshot(previous,{...next,revision:9,changed_at:'2027-01-02T09:59:59Z'}),false);
  assert.equal(acceptsSnapshot(previous,{...next,cycle:{...next.cycle,phase:'researching'}}),false);
  assert.equal(acceptsSnapshot(previous,{...next,revision:5,cycle:{...next.cycle,phase:'researching'}}),true);
  assert.equal(acceptsSnapshot(previous,{...next,source_id:'d'.repeat(32),revision:0}),true);
});

test('observed changes deduplicate heartbeat reads and never reconstruct unobserved stages',()=>{
  const first=snapshot(),initial=observedChanges(first,null,100);
  assert.deepEqual(initial.map(row=>row.kind),['cycle','check']);
  assert.ok(initial.every(row=>row.expires===100+signalLifetime));
  assert.deepEqual(observedChanges({...first,observed_at:'2027-01-02T10:00:04Z'},first,200),[]);
  const after=snapshot();after.revision=8;after.cycle.phase='waiting';
  const changes=observedChanges(after,first,300);
  assert.equal(changes.length,1);assert.equal(changes[0].kind,'cycle');
  assert.ok(!changes.some(row=>row.title.includes('πηγών')));
  assert.equal(observedChanges({...after,freshness:'stale'},first,300)[0].expires,300);
  assert.equal(observedChanges(after,first,300,9500)[0].expires,300,'Network delay must not revive an old observation');
});

test('proposal review and completed checks retain exact evidence and only fixed read-only links',()=>{
  const first=snapshot(),next=snapshot();next.revision++;
  next.code={...next.code,check_state:'passed',checked_at:'2027-01-02T10:00:01Z',checked_targets:['reader_excerpt','retrieval_controls'],
    proposal_id:'11111111-2222-4333-8444-555555555555',proposal_source_sha256:'d'.repeat(64),approval:'external_review_required'};
  const changes=observedChanges(next,first,0);
  assert.deepEqual(changes.map(row=>row.kind),['check','proposal']);
  assert.equal(changes[0].targets.length,2);assert.equal(changes[0].fingerprint,'c'.repeat(64));
  assert.equal(changes[1].fingerprint,'d'.repeat(64));assert.equal(changes[1].proposalId,next.code.proposal_id);
  assert.ok(changes.every(row=>row.href==='/admin/zev#zev-creations-title'));
  assert.match(changes[1].detail,/ανθρώπινο τεχνικό έλεγχο/);
  assert.match(changes[0].detail,/Δεν αποτελούν πλήρη επιθεώρηση/);
});

test('retained observations and visible controls remain bounded while focus and selection survive expiry',()=>{
  let history=[];
  for(let i=0;i<1000;i++)history=retainObservations(history,[observation(i)],['worker:0']);
  assert.equal(history.length,activityLimit);assert.equal(new Set(history.map(row=>row.id)).size,activityLimit);
  assert.ok(history.some(row=>row.id==='worker:0'));
  assert.equal(visibleSignals(history,0,[]).length,signalLimit);
  assert.deepEqual(visibleSignals(history,signalLifetime+1,['worker:0']).map(row=>row.id),['worker:0']);
  assert.deepEqual(visibleSignals(history,1,[],false),[]);
  const local=observation(1001,'local');
  assert.equal(visibleSignals([local,...history],1,[],false)[0].source,'local');
  assert.equal(retainObservations(history,[history[0]],[]).length,activityLimit);
  const visible=visibleSignals(history,0);
  assert.deepEqual(visibleSignals(history,0,[visible[1].id]),visible,'Focus must not reorder a visible control');
});

test('foreground signals describe local lifecycle without asserting tool execution',()=>{
  assert.equal(localSignal('idle','idle'),null);
  assert.equal(localSignal('listening','idle').key,'listening');
  assert.equal(localSignal('speaking','idle').key,'speaking');
  assert.equal(localSignal('idle','review').key,'review');
  const task=localSignal('idle','task');assert.equal(task.key,'request');
  assert.match(task.detail,/Δεν επιβεβαιώνει εκτέλεση εργαλείου/);
  assert.equal(localSignal('error','idle').key,'error');
});
