import test from 'node:test';
import assert from 'node:assert/strict';
import { filterRevisions, readHistory, requestStatus } from '../src/lib/admin/footvers-subscription-history.ts';

const row={
  plan_id:'3a59b0e2-aa29-484f-b4f3-545dd963e084',revision:2,name:'Διαρκείας Plus',duration_days:30,
  amount_cents:1295,status:'published',changed_at:'2026-12-29T10:00:00.123456+00:00',
  pending_count:2,settled_count:7,reversed_count:2,net_cents:6475
};
const archived={
  ...row,revision:4,status:'archived',changed_at:'2026-12-30T00:00:00Z',
  pending_count:0,settled_count:0,reversed_count:0,net_cents:0
};
const snapshot={
  requests_enabled:false,bank_transfer:false,card:true,payment_status:'current',
  pending_count:2,settled_count:7,reversed_count:2,net_cents:6475,history:[archived,row]
};

test('a later archive leaves pending requests and settlements on the original published terms',()=>{
  assert.deepEqual(readHistory(snapshot),snapshot);
  const empty={...snapshot,history:[],pending_count:0,settled_count:0,reversed_count:0,net_cents:0};
  assert.deepEqual(readHistory(empty),empty);
  assert.equal(readHistory({...snapshot,history:[]}),null);
  const hiddenActivity={...snapshot,history:[{...row,status:'paused'}]};
  assert.equal(readHistory(hiddenActivity),null);
  assert.equal(readHistory({...snapshot,history:[{...row,amount_cents:1995}]}),null);
});

test('accept exact all-time totals, reject a reversal counted twice or an off-by-one cent',()=>{
  for (const patch of [
    {reversed_count:8},{settled_count:-1},{settled_count:7.01},{pending_count:3},
    {net_cents:6476},{net_cents:'6475'},{net_cents:Number.MAX_SAFE_INTEGER+1}
  ]) assert.equal(readHistory({...snapshot,...patch}),null);
  const reversed={reversed_count:7,net_cents:0};
  assert.ok(readHistory({...snapshot,...reversed,history:[{...row,...reversed}]}));
  const large={settled_count:1_000_000,net_cents:999_998_000_000};
  assert.ok(readHistory({...snapshot,...large,history:[{...row,...large,amount_cents:1_000_000}]}));
});

test('only a full 60-row window can omit prior results, and remaining totals must be possible',()=>{
  const history=Array.from({length:60},(_,index)=>({...archived,revision:60-index,status:'draft'}));
  const window={...snapshot,history};
  assert.ok(readHistory(window));
  assert.equal(readHistory({...window,history:history.slice(1)}),null);
  assert.equal(readHistory({...window,history:[...history,row]}),null);
  const withOne={...snapshot,history:[row,...history.slice(0,59)].map((r,i)=>i===0?{...r,revision:80}:r)};
  assert.ok(readHistory(withOne));
  assert.equal(readHistory({...withOne,net_cents:6476}),null);
  assert.equal(readHistory({...withOne,reversed_count:3}),null);
});

test('invalid identities, duplicate revisions, dates and unknown finance states fail closed',()=>{
  for (const patch of [
    {plan_id:'00000000-0000-0000-0000-000000000000'},{revision:0},{name:'  Name'},{status:'active'},
    {duration_days:367},{amount_cents:0},{changed_at:'2026-02-30T10:00:00Z'},
    {changed_at:'2026-01-01T10:00:00+02:00'},{changed_at:'2026-01-01T10:00:00'}
  ]) assert.equal(readHistory({...snapshot,history:[{...row,...patch}]}),null);
  assert.equal(readHistory({...snapshot,history:[row,archived,{...archived,plan_id:archived.plan_id.toUpperCase()}]}),null);
  for(const patch of [{payment_status:'toString'},{requests_enabled:1},{card:'false'},{bank_transfer:null},{history:null}])
    assert.equal(readHistory({...snapshot,...patch}),null);
});

test('the offline gate, method and checkpoint can each block new requests while history stays readable',()=>{
  const enabled={...snapshot,requests_enabled:true};
  assert.match(requestStatus(snapshot),/κλειστή/);
  assert.match(requestStatus({...enabled,card:false}),/τρόπος πληρωμής/);
  assert.match(requestStatus(enabled),/υπό όρους/);
  for(const payment_status of ['paused','stale','incomplete','missing']){
    const data=readHistory({...enabled,payment_status});
    assert.match(requestStatus(data),/Αναμονή/);
    assert.deepEqual(data.history,[archived,row]);
  }
});

test('combined history filters accept accents and final sigma and never recompute the totals',()=>{
  const rows=snapshot.history;
  assert.deepEqual(filterRevisions(rows,'ΔΙΑΡΚΕΙΑΣ','all','pending'),[row]);
  assert.deepEqual(filterRevisions(rows,' διαρκειασ ','all','all'),rows);
  assert.deepEqual(filterRevisions(rows,'','archived','all'),[archived]);
  assert.deepEqual(filterRevisions(rows,'','archived','settled'),[]);
  assert.deepEqual(filterRevisions(rows,'plus','published','reversed'),[row]);
  assert.deepEqual(filterRevisions(rows,'άλλο','all','all'),[]);
  assert.deepEqual(snapshot.history,[archived,row]);
  assert.equal(snapshot.net_cents,6475);
});
