import test from 'node:test';
import assert from 'node:assert/strict';
import {researchBoard,researchSearch,researchImport,researchSource} from '../src/lib/admin/zev-research.ts';
const id='11111111-2222-4333-8444-555555555555',at='2026-12-31T12:00:00Z';
const item=()=>({pmid:'123456789',title:'Synthetic public article',journal:'Synthetic journal',year:2026});
const row=()=>({id,topic:'decision_making',state:'completed',requested_at:at,finished_at:at,hit_count:3,articles:[item()]});
test('research results contain only bounded source metadata and exact source links',()=>{
  assert.ok(researchSearch(row()));
  assert.equal(researchSource('123456789'),'https://europepmc.org/article/MED/123456789');
  for(const bad of ['0','123?redirect=https://evil.example','https://evil.example','1/../../test','001'])assert.equal(researchSource(bad),null);
  for(const change of [
    r=>r.articles[0].pmid='https://evil.example',r=>r.articles[0].title='x'.repeat(301),
    r=>r.articles[0].year=2200,r=>r.articles[0].abstract='unreviewed',r=>r.hit_count=0,
    r=>r.articles.push(item()),r=>r.state='reserved',r=>r.topic='arbitrary_url'
  ]){const r=row();change(r);assert.equal(researchSearch(r),null);}
});
test('reserved, failed and successful empty searches cannot be confused',()=>{
  assert.ok(researchSearch({...row(),state:'reserved',finished_at:null,hit_count:null,articles:[]}));
  assert.ok(researchSearch({...row(),state:'failed',hit_count:null,articles:[]}));
  assert.ok(researchSearch({...row(),hit_count:0,articles:[]}));
  assert.equal(researchSearch({...row(),state:'failed'}),null);
});
test('history and imports require exact, unique receipts',()=>{
  assert.ok(researchBoard({enabled:false,total:1,searches:[row()]}));
  assert.equal(researchBoard({enabled:true,total:2,searches:[row(),row()]}),null);
  assert.ok(researchImport({knowledge_id:id,pmid:item().pmid,created:true},item().pmid));
  assert.equal(researchImport({knowledge_id:id,pmid:item().pmid,created:false},'2'),null);
});
