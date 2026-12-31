import test from 'node:test';
import assert from 'node:assert/strict';
import {matchRecords,recordsPage} from '../src/lib/admin/records-table.ts';

const sample=[{label:'Άλεξ · Τιμολόγιο 12',total:950,state:'open',kind:'ad'},
  {label:'Άλεξ · Τιμολόγιο 2',total:12700,state:'open',kind:'ad'},
  {label:'Έλενα · Τιμολόγιο 7',total:950,state:'reversed',kind:'listing'}];
const facets=['kind','state'].map(key=>({label:key,values:[],by:row=>row[key]}));
const records=(q='',filters=[],key='total',desc=false)=>
  matchRecords(sample,r=>r.label,q,facets,filters,{label:key,by:r=>r[key]},desc);
test('Greek accents, case, multiple terms and independent categories work together',()=>{
  assert.deepEqual(records('  12    ΑΛΕΞ '),[sample[0]]);
  assert.deepEqual(records('τιμολογιο',['','reversed']),[sample[2]]);
  assert.deepEqual(records('',['ad','reversed']),[]);
  assert.deepEqual(records('ΕΛΕΝΑ',['listing']),[sample[2]]);
});
test('sorts numeric values and labels, preserves ties and leaves the server response untouched',()=>{
  const snapshot=structuredClone(sample);
  assert.deepEqual(records(),[sample[0],sample[2],sample[1]]);
  assert.deepEqual(records('',[],'total',true),[sample[1],sample[0],sample[2]]);
  assert.deepEqual(records('αλεξ',[],'label'),[sample[1],sample[0]]);
  assert.deepEqual(sample,snapshot);
});
test('page size is bounded by the current matches even after a smaller reload',()=>{
  const rows=Array.from({length:41},(_,i)=>i);
  assert.deepEqual(recordsPage(rows,2,20).items,[40]);
  assert.equal(recordsPage(rows,1,10).items[0],10);
  assert.equal(recordsPage(rows,0,40).last,1);
  assert.deepEqual(recordsPage(sample,4,10).items,sample);
  assert.deepEqual(recordsPage([],1,10),{items:[],index:0,last:0,offset:0,count:0});
});
