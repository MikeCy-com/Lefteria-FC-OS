import test from 'node:test';
import assert from 'node:assert/strict';
import {validHistory} from '../src/lib/admin/admin-inbox.ts';
import {readBoard} from '../src/lib/playerx/membership.ts';
import {checkFields,readPlans} from '../src/lib/admin/footvers-subscription-plans.ts';
import {orderRecords} from '../src/lib/admin/records-table.ts';
import {pageProgress} from '../src/lib/admin/playerx-learners.ts';
import {filterRevisions} from '../src/lib/admin/footvers-subscription-history.ts';

test('local contact search matches Greek text and retains the original recipient order',()=>{
  const page=['Φίλιππος · Κλειστά','Τάσος · Ακαδημία','Κώστας · Ακαδημία'];
  const filtered=orderRecords(page,{label:'Όνομα',by:x=>x},'ΑΚΑΔΗΜΙΑ κωστασ',x=>x);
  assert.deepEqual(filtered,[page[2]]);
  assert.deepEqual(orderRecords(page,undefined),page);
  assert.deepEqual(orderRecords([],undefined,'test'),[]);
});
test('learner detail follows filtered display order without changing server pagination',()=>{
  const rows=[3,0,9,1].map((completed_lessons,i)=>({learner_id:String(i),assigned_units:1,completed_lessons,assessments:0}));
  const ordered=orderRecords(rows,{label:'Μαθήματα',by:r=>r.completed_lessons,descending:true});
  const result=pageProgress(ordered,'studying','0');
  assert.equal(result.previous.learner_id,'2');
  assert.equal(result.next.learner_id,'3');
  assert.equal(result.index,1);
  assert.deepEqual(rows.map(x=>x.learner_id),['0','1','2','3']);
});
test('FootVers ordering retains each revision and never changes the history',()=>{
  const page=[0,5,12,5].map((reversed_count,i)=>({name:'Ετήσιο',plan_id:'plan',revision:i+1,reversed_count}));
  const sorted=orderRecords(filterRevisions(page,'ετησιο','all','reversed'),
    {label:'Αντιλογισμοί',by:r=>r.reversed_count,descending:true});
  assert.deepEqual(sorted.map(r=>r.revision),[3,2,4]);
  assert.deepEqual(page.map(r=>r.revision),[1,2,3,4]);
});

const id=i=>'00000000-0000-4000-8000-'+String(i+1).padStart(12,'0');

test('a POS receipt search leaves the full, site-specific link window intact',()=>{
  const sales=Array.from({length:50},(_,i)=>({sale_id:id(i),register_id:'desk',register_label:'Γήπεδο',
    status:'paid',total_cents:500+i,created_at:'2026-12-01T10:00:00Z',paid_at:'2026-12-01T10:01:00Z',
    receipt_id:id(i+100),receipt_number:1001+i}));
  const page={organization_id:'lefteria_fc_academy',pos_location_id:'club',limit:50,sales};
  assert.ok(validHistory(page,page.organization_id,'club'));
  const visible=orderRecords(sales,undefined,'1050 γηπεδο',row=>row.register_label+' '+row.receipt_number);
  assert.equal(visible.length,1);
  assert.equal(visible[0],sales[49]);
  assert.equal(page.sales.length,50);
  assert.ok(!validHistory(page,page.organization_id,'other'));
  assert.ok(!validHistory({...page,sales:[...sales,{...sales[0],sale_id:id(50)}]},page.organization_id,'club'));
});

test('filtering a full PlayerX catalogue keeps the live price and every original revision',()=>{
  const offers=Array.from({length:30},(_,i)=>({id:id(i),version:1,price_cents:500+i,
    state:i===0?'published':'draft',label:i===0?'Μηνιαίο':'Δοκιμή '+i}));
  const board=readBoard({revision:2,queue_size:0,requests:[],offers});
  const visible=orderRecords(board.offers.filter(o=>o.state==='draft'),
    {label:'Τιμή',by:o=>o.price_cents,descending:true},'δοκιμη',o=>o.label);
  assert.equal(visible[0],board.offers[29]);
  assert.equal(visible.length,29);
  assert.equal(board.offers[0].state,'published');
  assert.equal(board.offers.length,30);
  assert.equal(readBoard({...board,offers:[...offers,{...offers[1],id:id(30)}]}),null);
});

test('hidden FootVers plans still count towards limits and duplicate name checks',()=>{
  const plans=Array.from({length:25},(_,i)=>({plan_id:id(i),revision:1,name:'Πλάνο '+i,amount_cents:500,
    duration_days:30,status:i===0?'paused':'draft',interested_count:0,updated_at:'2026-12-01T10:00:00Z'}));
  const all=readPlans({plans});
  const visible=orderRecords(all,undefined,'πλανο 24',p=>p.name);
  assert.equal(visible.length,1);
  assert.ok(checkFields(all,visible[0].plan_id,{name:'Πλάνο 0',days:'30',price:'12,50'}).issues.name);
  assert.equal(all.length,25);
  assert.equal(readPlans({plans:[...plans,{...plans[1],plan_id:id(25),name:'Νέο'}]}),null);
});
