import test from 'node:test';
import assert from 'node:assert/strict';
import { trainingFeeSummary, validParentTrainingFees, validTrainingFee, validTrainingFeePreferences, parentFinanceChildren, parentFinanceView, parentFeeBucket, createParentFinanceScopeGuard } from '../src/lib/mobile/finance.ts';

const fee = {
  id: '10000000-1000-4000-8000-000000000001', player_id: 'child-one', child_name: 'Παίκτης Α',
  fee_month: '2026-12-01', due_date: '2026-12-10', amount_cents: 6000, currency: 'EUR',
  status: 'issued', payment_status: 'not_created', checkout_url: null
};
const preferences = { preferred_day: 5, save_card_requested: false,
  automatic_collection_requested: false, automatic_collection_active: false, saved_card_available: false };

test('two sibling charges in one billing month count one month and both issued amounts', () => {
  const sibling = {...fee, player_id: 'child-two', amount_cents: 4000};
  assert.deepEqual(trainingFeeSummary([fee,sibling]),{billedMonths:1,outstandingCents:10000});
  assert.deepEqual(trainingFeeSummary([fee,sibling,{...sibling,fee_month:'2025-12-01',status:'paid'},
    {...fee,fee_month:'2026-11-01',status:'review_required'}]),{billedMonths:3,outstandingCents:10000});
  assert.deepEqual(trainingFeeSummary([]),{billedMonths:0,outstandingCents:0});
});

test('fee dates are real calendar dates before localized display', () => {
  assert.equal(validTrainingFee({...fee,due_date:'2028-02-29'}),true);
  assert.equal(validTrainingFee({...fee,due_date:'2026-02-29'}),false);
  assert.equal(validTrainingFee({...fee,due_date:'2026-04-31'}),false);
});

test('a preference response must confirm card state, scheduled collection and provider inactivity', () => {
  assert.equal(validTrainingFeePreferences(preferences),true);
  assert.equal(validTrainingFeePreferences({preferred_day:5,automatic_collection_active:false}),false);
  assert.equal(validTrainingFeePreferences({...preferences,automatic_collection_active:true}),false);
  assert.equal(validParentTrainingFees({...preferences,fees:[fee]}),true);
  assert.equal(validParentTrainingFees(preferences),false);
});

test('current finance views distinguish due, future, pending, review and paid records without altering source order',()=>{
  const today='2026-12-23';
  const rows=[
    fee,
    {...fee,id:'future',due_date:'2027-01-05',amount_cents:5000},
    {...fee,id:'pending',payment_status:'awaiting_settlement',amount_cents:3000},
    {...fee,id:'initiating',payment_status:'initiating',amount_cents:2000},
    {...fee,id:'review',status:'review_required',amount_cents:1000},
    {...fee,id:'inconsistent',payment_status:'paid',amount_cents:1200},
    {...fee,id:'cash',status:'paid',payment_status:'not_created',amount_cents:6000,fee_month:'2026-10-01'},
    {...fee,id:'card',status:'paid',payment_status:'paid',amount_cents:6000,fee_month:'2026-11-01'},
    {...fee,id:'sibling',player_id:'child-two',amount_cents:4000,due_date:today}
  ];
  const initial=rows.map(row=>row.id);
  const all=parentFinanceView(rows,null,today);
  assert.deepEqual([all.dueCents,all.upcomingCents,all.pendingCents,all.reviewCents,all.paidCents,all.openCents],
    [10000,5000,5000,2200,12000,22200]);
  assert.deepEqual(all.groups.paid.map(row=>row.id),['card','cash']);
  assert.deepEqual(all.groups.due.map(row=>row.id),[fee.id,'sibling']);
  assert.deepEqual(rows.map(row=>row.id),initial);
  const child=parentFinanceView(rows,'child-one',today);
  assert.equal(child.dueCents,6000);
  assert.equal(child.paidCents,12000);
  assert.equal(child.fees.length,8);
  assert.deepEqual(parentFinanceView(rows,'child-two',today).fees,[rows.at(-1)]);
  assert.deepEqual(parentFinanceView(rows,'not-authorized',today).fees,[]);
  assert.equal(parentFinanceView([],null,today).openCents,0);
  assert.throws(()=>parentFinanceView(rows,null,'2026-02-29'));
  assert.equal(parentFeeBucket({...fee,due_date:today},today),'due');
  assert.equal(parentFeeBucket({...fee,due_date:'2026-12-24'},today),'upcoming');
  assert.equal(parentFeeBucket({...fee,payment_status:'failed'},today),'due');
  assert.equal(parentFeeBucket({...fee,payment_status:'review_required'},today),'review');
});
test('child choices retain exact IDs, same-name siblings and verified children without invoices',()=>{
  const family=[{id:'child-one',name:'Same name'},{id:'child-two',name:'Same name'},{id:'child-three',name:'No fees'}];
  const choices=parentFinanceChildren([fee,{...fee,child_name:'Old label'}],family);
  assert.deepEqual(choices.map(x=>[x.id,x.label]),[['child-one','Same name (1)'],['child-two','Same name (2)'],['child-three','No fees']]);
  assert.deepEqual(parentFinanceChildren([fee]),[{id:'child-one',name:fee.child_name,label:fee.child_name}]);
  assert.deepEqual(parentFinanceChildren([]),[]);
  assert.equal(parentFinanceChildren([],family).length,3);
  assert.equal(parentFinanceView([fee],choices[1].id,'2026-12-23').fees.length,0);
});
test('duplicate invoice identities fail closed rather than doubling totals or producing ambiguous PDFs',()=>{
  assert.equal(validParentTrainingFees({...preferences,fees:[fee,{...fee}]}),false);
  const id='abcdefab-1000-4000-8000-000000000001';
  assert.equal(validParentTrainingFees({...preferences,fees:[{...fee,id},{...fee,id:id.toUpperCase()}]}),false);
  assert.equal(validParentTrainingFees({...preferences,fees:[fee,{...fee,id:'10000000-1000-4000-8000-000000000002'}]}),true);
});

test('finance scope epochs permanently invalidate delayed reads and receipts on observed family or actor changes',()=>{
  const scope=createParentFinanceScopeGuard();
  const both={children:[{id:'child-one'},{id:'child-two'}]};
  const one={children:[{id:'child-one'}]};
  assert.equal(scope.capture(),null);
  assert.equal(scope.observe('parent-a',both),true);
  const old=scope.capture();
  assert.equal(scope.current(old),true);
  assert.equal(scope.observe('parent-a',both),false);
  assert.equal(scope.current(old),true);
  assert.equal(scope.observe('parent-a',one),true);
  assert.equal(scope.current(old),false);
  const narrowed=scope.capture();
  assert.equal(scope.current(narrowed),true);
  assert.equal(scope.observe('parent-a',null),true);
  assert.equal(scope.capture(),null);
  assert.equal(scope.current(old),false);
  assert.equal(scope.current(narrowed),false);
  assert.equal(scope.observe('parent-a',null),false);
  assert.equal(scope.current(old),false);
  assert.equal(scope.observe('parent-a',both),true);
  const fresh=scope.capture();
  assert.equal(scope.current(old),false);
  assert.equal(scope.current(narrowed),false);
  assert.equal(scope.current(fresh),true);
  assert.equal(scope.observe('parent-b',both),true);
  assert.equal(scope.current(fresh),false);
  assert.equal(scope.observe(null,both),true);
  assert.equal(scope.capture(),null);
  assert.equal(scope.current(null),false);
});

test('capped family rows are only a visible subset, not an authoritative child balance',()=>{
  const roster=[{id:'child-one',name:'Older due child'},{id:'child-two',name:'Settled sibling'}];
  const newest=Array.from({length:100},(_,i)=>({...fee,
    id:'10000000-1000-4000-8000-'+String(1000+i).padStart(12,'0'),
    player_id:'child-two',child_name:'Settled sibling',amount_cents:6500,
    fee_month:`${2020+Math.floor(i/12)}-${String(i%12+1).padStart(2,'0')}-01`,
    status:'paid',payment_status:'paid'}));
  const omitted={...fee,amount_cents:6500,fee_month:'2019-12-01',due_date:'2019-12-10'};
  assert.equal(parentFinanceChildren(newest,roster).length,2);
  assert.equal(parentFinanceView(newest,'child-one','2026-12-23').fees.length,0);
  assert.equal(parentFinanceView(newest,null,'2026-12-23').dueCents,0);
  assert.equal(parentFinanceView([...newest,omitted],'child-one','2026-12-23').dueCents,6500);
  assert.equal(parentFinanceView(newest,'child-two','2026-12-23').paidCents,650000);
});
