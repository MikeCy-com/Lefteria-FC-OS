import test from 'node:test';
import assert from 'node:assert/strict';
import {connectedRequest,relevantNote} from '../src/lib/admin/zev-connected.ts';
import {webResult,publicSource} from '../src/lib/admin/zev-web.ts';
import {creationBoard,creationDraft} from '../src/lib/admin/zev-creations.ts';
import {routeConversation} from '../src/lib/admin/zev-conversation-context.ts';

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
test('new material routes to an editable preview, separate from tasks, schedules and the existing PlayerX flow',()=>{
  assert.deepEqual(connectedRequest('Zev, create a quiz about passing'),{kind:'web',el:false,query:'passing',format:'quiz'});
  assert.deepEqual(connectedRequest('Φτιάξε ένα κουίζ για πάσες'),{kind:'web',el:true,query:'πάσες',format:'quiz'});
  for(const [name,format] of [['lesson','lesson'],['drill','drill'],['game','game'],['training session','session'],
    ['proposal','improvement'],['draft','custom']]){
    assert.equal(connectedRequest('Build a '+name+' for switching play').format,format);
  }
  for(const text of ['What have you created?','Τι έφτιαξες σήμερα;','Show creations'])assert.equal(connectedRequest(text).kind,'creations');
  for(const text of ['remember that create a game for scanning','create a training session tomorrow at 17:00',
    'Φτιάξε μια προπόνηση αύριο','create a lesson for PlayerX','New task: make a quiz about passing'])
    assert.notEqual(connectedRequest(text)?.kind,'web');
  for(const text of ['Create a training session for U13 next Monday','Create a game on Friday',
    'Δημιούργησε προπόνηση για τη Δευτέρα','Create a game for the first team','Create a game on 2027-01-14',
    'Create a training session at 5pm','Φτιάξε προπόνηση για Κ12']){
    assert.equal(connectedRequest(text),null,text);
    assert.equal(routeConversation(text,null).kind,'schedule',text);
  }
  assert.equal(connectedRequest('Create a game about scanning').format,'game');
  assert.equal(connectedRequest('Create a training session about passing').format,'session');
});
test('the daily feed separates downloadable proposals from cited, expiring drafts',()=>{
  const lesson={id,kind:'lesson',title:'Passing',body:'Look for space.',sources:['https://example.org/a','https://example.org/b'],
    created_at:'2027-01-01T10:00:00Z',patch:null,source_sha256:null};
  const code={...lesson,id:'22222222-2222-4333-8444-555555555555',kind:'code',sources:[],source_sha256:'a'.repeat(64),
    patch:'--- a/ops/zev/local-agent/agent/brain.py\n+fixture'};
  const board={items:[code,lesson],status:'partial',failed:['quiz'],next_run:null};
  assert.equal(creationBoard(board),board);
  assert.equal(creationDraft(code),null);
  const draft=creationDraft(lesson);
  assert.equal(draft.id,id);assert.equal(draft.state,'draft');assert.equal(draft.expected_revision,0);
  assert.equal(draft.expires_on,'2027-01-31');assert.equal(draft.source_url,lesson.sources[0]);assert.ok(draft.body.includes(lesson.sources[1]));
  for(const items of [[lesson,lesson],[{...code,sources:lesson.sources}],[{...lesson,sources:['https://localhost/']}],
    [{...lesson,kind:'__proto__'}],[{...lesson,patch:code.patch}],[{...lesson,created_at:'yesterday'}]])
    assert.equal(creationBoard({...board,items}),null);
  assert.equal(creationBoard({...board,status:'published'}),null);
  assert.equal(creationBoard({...board,failed:['shell']}),null);
});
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
