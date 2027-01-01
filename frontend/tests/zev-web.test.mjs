import test from 'node:test';
import assert from 'node:assert/strict';
import {connectedRequest,relevantNote} from '../src/lib/admin/zev-connected.ts';
import {webResult,publicSource} from '../src/lib/admin/zev-web.ts';

test('only explicit public questions open the editable search step',()=>{
  assert.deepEqual(connectedRequest('Zev, search the web for CI failures'),{kind:'web',el:false,query:'CI failures'});
  assert.equal(connectedRequest('Ψάξε στο διαδίκτυο για οφσάιντ').query,'οφσάιντ');
  assert.equal(connectedRequest('learn from the internet').query,'');
  assert.equal(connectedRequest('remember that search online is useful').kind,'teach');
  assert.equal(connectedRequest('new task: search the web for match reports').kind,'assign');
  assert.equal(connectedRequest('research goalkeeping').kind,'research');
  assert.notEqual(connectedRequest('do not search the web for club updates')?.kind,'web');
  assert.notEqual(connectedRequest('can you tell me more?', 'web')?.kind,'web');
});
const id='11111111-2222-4333-8444-555555555555';
const answer={request_id:id,searched_at:'2027-01-01T10:00:00Z',text:'Trains 🚆 [1]',
  citations:[{url:'https://example.org/report?utm_source=search',start:10,end:13}]};
test('public evidence becomes a dated, expiring draft and stays out of recall until reviewed',()=>{
  const result=webResult(answer,id,'Trains Cyprus',false);
  assert.equal(result.spoken,'Trains 🚆');
  assert.equal(result.parts[1].text,'example.org');
  assert.equal(result.draft.source_url,'https://example.org/report');
  assert.equal(result.draft.state,'draft');
  assert.equal(result.draft.expires_on,'2027-01-31');
  assert.equal(relevantNote([result.draft],'Trains Cyprus','2027-01-02'),undefined);
  const reviewed={...result.draft,state:'reviewed'};
  assert.equal(relevantNote([reviewed],'Trains Cyprus','2027-01-02'),reviewed);
  assert.equal(relevantNote([reviewed],'Trains Cyprus','2027-02-01'),undefined);
});
test('malformed, stale and unsafe evidence never becomes a link or note',()=>{
  for(const url of ['http://example.org','https://localhost','https://a.internal','https://127.1',
    'https://u@example.org','javascript:alert(1)','https://example.org:8080/'])assert.equal(publicSource(url),null);
  for(const patch of [{request_id:'other'},{citations:[]},{citations:[{...answer.citations[0],end:999}]},
      {citations:[{...answer.citations[0],url:'https://localhost/'}]},{citations:[...answer.citations,...answer.citations]}])
    assert.equal(webResult({...answer,...patch},id,'Trains Cyprus',false),null);
  assert.equal(webResult({...answer,citations:[{...answer.citations[0],url:'https://example.org/?q=abc'}]},id,'Trains',false).draft,undefined);
});
