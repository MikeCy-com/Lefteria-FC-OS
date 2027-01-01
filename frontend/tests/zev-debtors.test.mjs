import test from 'node:test';
import assert from 'node:assert/strict';
import {debtorReport,validDebtorMonth} from '../src/lib/admin/zev-debtors.ts';
const month='2026-12',at='2026-12-31T12:00:00Z';
const row=(n,status)=>({fee_id:'11111111-2222-4333-8444-'+String(n).padStart(12,'0'),
  player_id:'synthetic-'+n,player_name:'Synthetic player '+n,due_date:month+'-05',amount_cents:6000,status});
const report=()=>({month:month+'-01',currency:'EUR',offset:0,observed_at:at,total:2,open_count:1,review_count:1,
  open_cents:6000,review_cents:6000,next_offset:null,rows:[row(1,'issued'),row(2,'review_required')]});
test('debtor report validates actual month, separate financial categories and absence of extra personal fields',()=>{
  assert.ok(debtorReport(report(),month,0));
  for(const change of [r=>r.open_cents=0,r=>r.review_count=0,r=>r.rows[0].status='paid',
    r=>r.rows[0].due_date='2026-12-32',r=>r.rows[0].payer_phone='private',
    r=>r.rows[1].player_id=r.rows[0].player_id,r=>r.rows[0].amount_cents='6000',
    r=>r.next_offset=100,r=>r.month='2026-11-01']){
    const r=report();change(r);assert.equal(debtorReport(r,month,0),null);
  }
  assert.equal(validDebtorMonth('2026-13'),false);
});
test('debtor page exposes whole-month totals and bounded continuation without pretending the page is the whole report',()=>{
  const rows=Array.from({length:100},(_,i)=>row(i+1,'issued'));
  const r={...report(),total:101,open_count:100,review_count:1,open_cents:600000,next_offset:100,rows};
  assert.ok(debtorReport(r,month,0));
  const last={...r,offset:100,next_offset:null,rows:[row(101,'review_required')]};
  assert.ok(debtorReport(last,month,100));
  assert.equal(debtorReport({...last,offset:0},month,100),null);
});
