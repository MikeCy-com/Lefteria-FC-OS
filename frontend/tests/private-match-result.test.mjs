import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validPrivateMatchResult,validResultInput,matchingPrivateMatchResult} from '../src/lib/admin/private-match-result.ts';
test('private results preserve zero scores and require both bounded integer scores',()=>{
  assert.equal(validResultInput('completed',0,2),true);
  for(const [a,b] of [[undefined,2],[null,0],[-1,0],[1.5,2],[100,0],['0',2]])assert.equal(validResultInput('completed',a,b),false);
  assert.equal(validResultInput('pending',null,null),true);
  assert.equal(validResultInput('pending',0,0),false);
  assert.equal(validPrivateMatchResult({result_version:0,result_status:'completed',home_score:0,away_score:0}),false);
});
test('write confirmation requires exact organization, host, score, version and private status',()=>{
  const row={organization_id:'lefteria_fc_academy',host_id:'g',id:'m',result_version:2,result_status:'completed',home_score:0,away_score:3,published:false};
  const match=value=>matchingPrivateMatchResult(value,'lefteria_fc_academy','g','m',2,'completed',0,3);
  assert.equal(match(row),true);
  for(const change of [{host_id:'other'},{id:'other'},{result_version:1},{published:true},{home_score:1},{organization_id:'lefteria_fc'}])assert.equal(match({...row,...change}),false);
});
test('private result editor compiles and uses protected API with exact version',()=>{
  const source=readFileSync(new URL('../src/lib/admin/AdminGroupMatchDraftPanel.svelte',import.meta.url),'utf8');
  assert.match(source,/data-testid="private-match-result-editor"/);
  assert.match(source,/kind:'match_result_draft'/);
  assert.match(source,/expected_version:target.result_version/);
  assert.match(source,/matchingPrivateMatchResult/);
  assert.ok(compile(source,{filename:'AdminGroupMatchDraftPanel.svelte',generate:'server'}).js.code.length>100);
});
