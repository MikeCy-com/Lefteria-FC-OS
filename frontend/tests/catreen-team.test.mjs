import test from 'node:test';
import assert from 'node:assert/strict';
import {departmentReady,readTeam,saveTeam,startTeamMeeting,teamBoard,teamMeeting,teamRoles,validTeamConfig} from '../src/lib/admin/catreen-team.ts';
const id=n=>`${String(n).padStart(8,'0')}-1111-4111-8111-111111111111`;
const config={revision:1,departments:[{id:id(1),name:'Τεχνολογία'}],members:teamRoles.map((role,index)=>({id:id(index+2),department_id:id(1),
  name:['Catreen','Alex','Maria','Chris'][index],role,appearance:index%2===0?'female':'male',enabled:true}))};
const receipt={id:id(9),department_id:id(1),department_name:'Τεχνολογία',team_revision:1,topic:'python_async',language:'el-GR',
  status:'draft',requested_at:'2027-01-02T10:00:00+00:00',finished_at:'2027-01-02T10:00:30+00:00',participants:config.members,
  result:{outcome:'draft',draft:'Review a bounded task queue.',evidence:'A complete source quotation.',stages:teamRoles.map(role=>({role,state:'completed',summary:'A real recorded stage.'})),
    sources:[{url:'https://docs.python.org/3.12/library/asyncio-task.html',title:'Python',version:'3.12',retrieved_at:'2027-01-02T09:00:00+00:00'}],next_step:'review_proposal'}};
test('real DateTimeOffset wire timestamps and complete immutable participant receipts are accepted',()=>{
  assert.ok(teamMeeting(receipt));assert.ok(teamBoard({provider_enabled:true,team:config,meetings:[receipt]}));
  assert.ok(teamMeeting({...receipt,requested_at:'2027-01-02T10:00:00Z'}));
  assert.equal(teamMeeting({...receipt,finished_at:'2027-01-02T12:00:30+02:00'}),null);
  assert.equal(teamMeeting({...receipt,participants:receipt.participants.slice(1)}),null);
  assert.equal(teamMeeting({...receipt,status:'reserved'}),null);
  assert.ok(teamMeeting({...receipt,status:'unconfirmed',finished_at:null,result:null}));
  assert.equal(teamMeeting({...receipt,result:{...receipt.result,sources:[{...receipt.result.sources[0],url:'javascript:alert(1)'}]}}),null);
});
test('department membership and four distinct enabled roles are required before dispatch',()=>{
  assert.ok(validTeamConfig(config));assert.equal(departmentReady(config,id(1)),true);
  const missing={...config,members:config.members.slice(1)};
  assert.ok(validTeamConfig(missing));assert.equal(departmentReady(missing,id(1)),false);
  assert.equal(validTeamConfig({...config,members:[...config.members,{...config.members[0],id:id(20)}]}),false);
  assert.equal(validTeamConfig({...config,members:[{...config.members[0],department_id:id(20)}]}),false);
});
function globals(t,fetcher){
  for(const [key,value] of Object.entries({location:{origin:'https://fixture.test'},document:{hidden:false}})){
    const previous=Object.getOwnPropertyDescriptor(globalThis,key);Object.defineProperty(globalThis,key,{value,configurable:true});
    t.after(()=>{if(previous)Object.defineProperty(globalThis,key,previous);else delete globalThis[key];});
  }
  t.mock.method(globalThis,'fetch',fetcher);
}
test('confirmed no-op configuration is accepted without requiring a false revision increment',async t=>{
  let calls=0;
  globals(t,async request=>{calls++;assert.equal(request.method,'PUT');assert.equal(request.headers.get('X-Lefteria-Admin'),'1');
    return Response.json({...config,members:[...config.members].reverse()});});
  const saved=await saveTeam(config,new AbortController().signal);assert.equal(saved.revision,1);assert.equal(calls,1);
});
test('meeting sends one reservation identity and never retries a failed transport',async t=>{
  const calls=[];
  globals(t,async request=>{calls.push(await request.json());throw Error('Network failed after reservation');});
  await assert.rejects(startTeamMeeting(config,id(1),'python_async','el-GR',id(9),new AbortController().signal));
  assert.deepEqual(calls,[{request_id:id(9),expected_revision:1,department_id:id(1),topic:'python_async',language:'el-GR'}]);
});
test('receipt identities must match the request and a board refresh never dispatches work',async t=>{
  const methods=[];
  globals(t,async request=>{methods.push(request.method);return Response.json(request.method==='POST'?{...receipt,id:id(10)}:
    {provider_enabled:true,team:config,meetings:[receipt]});});
  await assert.rejects(startTeamMeeting(config,id(1),'python_async','el-GR',id(9),new AbortController().signal));
  const board=await readTeam(new AbortController().signal);assert.equal(board.meetings[0].id,id(9));assert.deepEqual(methods,['POST','GET']);
});
