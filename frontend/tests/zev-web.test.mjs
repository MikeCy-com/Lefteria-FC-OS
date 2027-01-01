import test from 'node:test';
import assert from 'node:assert/strict';
import {connectedRequest,relevantNote} from '../src/lib/admin/zev-connected.ts';
import {webResult,publicSource} from '../src/lib/admin/zev-web.ts';
import {creationBoard,creationDraft,cycleHeadline,cycleStatus,nextStep} from '../src/lib/admin/zev-creations.ts';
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
const lesson={id,kind:'lesson',title:'Passing',body:'Look for space.',sources:['https://example.org/a','https://example.org/b'],
  created_at:'2027-01-01T10:00:00Z',patch:null,source_sha256:null};
const code={...lesson,id:'22222222-2222-4333-8444-555555555555',kind:'code',sources:[],source_sha256:'a'.repeat(64),
  patch:'--- a/ops/zev/local-agent/agent/brain.py\n+fixture'};
test('the creation feed separates downloadable proposals from cited, expiring drafts',()=>{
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
const legacy={items:[],status:'running',failed:[],next_run:null};
const activity={stage:'lesson',phase:'researching',profile:'focused',deployments:2,rollbacks:1,archived:57,reused:4,rounds:9};
test('legacy and disabled creation feeds do not invent activity, counts or active settings',()=>{
  for(const board of [legacy,{...legacy,activity:null}]){
    assert.equal(creationBoard(board),board);
    assert.equal(cycleStatus(board,false),'Research in progress.');
    assert.equal(cycleStatus(board,true),'Η έρευνα είναι σε εξέλιξη.');
  }
  assert.equal(cycleStatus({...legacy,status:'off',activity},false),'Automatic research is off.');
});
test('the recent board can rotate independently of archive size and describes only available actions',()=>{
  const items=Array.from({length:21},(_,i)=>({...lesson,id:id.slice(0,-2)+String(i).padStart(2,'0')}));
  assert.ok(creationBoard({...legacy,activity,items:items.slice(0,20)}));
  assert.equal(creationBoard({...legacy,activity,items}),null);
  for(const archived of [0,57]){
    const board={...legacy,activity:{...activity,archived},items:[lesson,code]};
    assert.equal(creationBoard(board),board);
    const en=cycleStatus(board,false),el=cycleStatus(board,true);
    assert.ok(en.includes('archived results '+archived));
    assert.ok(el.includes('αρχειοθετημένα αποτελέσματα '+archived));
    assert.match(en,/up to 20 recent creations.*replace older ones.*shared draft.*Download code proposals.*\.patch/);
    assert.match(el,/έως 20 πρόσφατες δημιουργίες.*αντικαθιστούν τις παλιότερες.*Αποθήκευση κοινού προσχεδίου.*Κατέβασε.*\.patch/);
    assert.doesNotMatch(cycleStatus({...board,items:[code]},false),/shared draft/);
    assert.doesNotMatch(cycleStatus({...board,items:[lesson]},true),/\.patch/);
  }
  const oversized={...lesson,body:'a'.repeat(1000),sources:[...lesson.sources,'https://example.org/'+'b'.repeat(220)]};
  const board={...legacy,activity,items:[oversized]};
  assert.equal(creationBoard(board),board);
  assert.equal(creationDraft(oversized),null);
  assert.doesNotMatch(cycleStatus(board,false),/shared draft|\.patch/);
  assert.doesNotMatch(cycleStatus({...board,items:[]},true),/πρόσφατες δημιουργίες/);
});
test('activity shows current work, archived research, reuse and reader changes in Greek and English',()=>{
  const board={...legacy,activity};
  assert.equal(creationBoard(board),board);
  assert.equal(cycleHeadline(board,true),'Αναζήτηση δημόσιων πηγών · Μάθημα');
  assert.equal(cycleHeadline(board,false),'Searching public sources · Lesson');
  assert.match(cycleStatus(board,true),/Αποσπάσματα σχετικά.*9.*57.*4.*ρυθμίσεων 2.*επαναφορές 1/);
  assert.match(cycleStatus(board,false),/Passages relevant.*9.*57.*4.*reader settings.*2.*rollbacks 1/);
  const writing={corrected:4,withdrawn:1,active:['quiz']};
  const learned={...board,activity:{...board.activity,writing}};
  assert.equal(creationBoard(learned),learned);
  assert.match(cycleStatus(learned,false),/Verified corrections 4.*Quiz.*withdrawn 1/);
  assert.match(cycleStatus(learned,true),/διορθώσεις 4.*Κουίζ.*Αποσύρθηκαν 1/);
  for(const patch of [{corrected:3},{withdrawn:-1},{active:['code']},{active:['quiz','quiz']},{extra:true}])
    assert.equal(creationBoard({...board,activity:{...board.activity,writing:{...writing,...patch}}}),null);
  for(const [stage,phase] of [['code','testing'],['quiz','verifying'],['session','waiting'],
    ['drill','retrying'],['improvement','backoff'],['game','researching']]){
    const updated={...legacy,activity:{...activity,stage,phase,profile:'opening',rollbacks:0}};
    assert.equal(creationBoard(updated),updated);
    assert.match(cycleStatus(updated,false),/Opening paragraphs/);
    assert.match(cycleStatus(updated,true),/Αρχικές παράγραφοι/);
  }
});
test('bounded lab metrics are optional and cannot carry arbitrary worker text',()=>{
  const lab={modules:44,pages:98,operations:557,tables:475,relationships:830,findings:16,focus:'academy',
    attempts:12,verified:11,average_ms:2200,slow:1,issue:'slow',issue_stage:'drill',examples:10,
    evaluations:1,baseline:4,candidate:8,trials:8,activations:1,withdrawals:0,active:true};
  const board={...legacy,activity:{...activity,lab}};
  assert.equal(creationBoard(board),board);
  assert.match(cycleStatus(board,false),/11\/12.*Drill.*slow step/);
  assert.match(cycleStatus(board,true),/11\/12.*Άσκηση.*αργό βήμα/);
  for(const patch of [{focus:'https://x'},{attempts:33},{verified:13},{slow:13},{average_ms:-1},{candidate:9},
    {baseline:9},{activations:0},{issue:'error text'},{issue_stage:'custom'},{notes:'private'},{active:'true'}])
    assert.equal(creationBoard({...legacy,activity:{...activity,lab:{...lab,...patch}}}),null);
});
test('rejects malformed or unknown activity even when the visible rows are valid',()=>{
  for(const invalid of [false,'',[],{},...[
    {stage:'custom'},{stage:'__proto__'},{phase:'constructor'},{phase:'published'},{profile:'model'},
    {profile:['focused']},{stage:null},{rounds:undefined},{unexpected:true}
  ].map(patch=>({...activity,...patch}))])assert.equal(creationBoard({...legacy,activity:invalid}),null);
  for(const key of ['deployments','rollbacks','archived','reused','rounds']){
    for(const value of [-1,0.5,2147483648,NaN,null,'0',true])
      assert.equal(creationBoard({...legacy,activity:{...activity,[key]:value}}),null);
  }
});
test('active recovery deadlines are never shown as the next scheduled research step',()=>{
  const board={...legacy,next_run:'2027-01-01T10:00:00Z',failed:['drill']};
  assert.equal(nextStep(board),board.next_run);
  for(const phase of ['testing','researching','verifying'])
    assert.equal(nextStep({...board,activity:{...activity,phase}}),null);
  for(const phase of ['waiting','backoff','retrying'])
    assert.equal(nextStep({...board,activity:{...activity,phase}}),board.next_run);
  assert.match(cycleStatus({...board,activity},false),/Incomplete · Drill/);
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
