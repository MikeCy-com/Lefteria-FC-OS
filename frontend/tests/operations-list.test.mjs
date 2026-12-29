import test from 'node:test';
import assert from 'node:assert/strict';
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
