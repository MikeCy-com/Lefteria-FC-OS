import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import {engineeringCycle,engineeringCycleBoard,engineeringCycleDispatch,cycleSelection,cycleNext,cycleCanCancel,cycleCanRetry} from '../src/lib/admin/zev-engineering-cycle.ts';

const id='11111111-2222-4333-8444-555555555555',other='22222222-2222-4333-8444-555555555555',
  inspection='33333333-2222-4333-8444-555555555555',at='2026-12-31T12:00:00Z',sha='a'.repeat(40);
const location={path:'backend/src/Foo.cs',start_line:12,end_line:13,level:'failure'};
const failure={check_id:'2',name:'Build',conclusion:'failure',locations:[location]};
const job=(extra={})=>({id,inspection_id:inspection,pull_number:1078,head_sha:sha,check_id:'2',location_index:0,
  location,priority:0,state:'queued',revision:0,attempts:0,created_at:at,updated_at:at,lease_until:null,bundle_sha256:null,...extra});
const pull={number:1078,title:'Synthetic PR',head_sha:sha,draft:true,created_at:at,updated_at:at,
  checks:{total:1,observed:1,success:0,failure:1,pending:0,other:0,failure_details:[failure]}};
const receipt={id:inspection,state:'completed',requested_at:at,finished_at:at,main_sha:sha,pulls:[pull]};

test('queue metadata accepts only observed repair scope, valid revisions and explicit state evidence',()=>{
  assert.ok(engineeringCycle(job()));
  assert.deepEqual(cycleSelection(receipt,pull,failure,0,id),{request_id:id,inspection_id:inspection,pull_number:1078,check_id:'2',
    location_index:0,path:location.path,head_sha:sha,start_line:12});
  assert.equal(cycleSelection(receipt,pull,failure,1,id),null);
  for(const bad of [job({head_sha:'main'}),job({priority:2}),job({attempts:2}),job({revision:-1}),
    job({state:'drafting'}),job({state:'awaiting_build',attempts:1,revision:2}),
    job({bundle_sha256:'d'.repeat(64)}),job({state:'passed'}),job({location:{...location,path:'backend/src/Auth/Foo.cs'}}),
    job({approved:true})])assert.equal(engineeringCycle(bad),null);
  assert.equal(engineeringCycleBoard({enabled:true,cycles:[job(),job()]}),null);
  const high=job({id:other,priority:1});
  assert.equal(cycleNext({enabled:true,cycles:[high,job()]})?.id,other);
  assert.equal(cycleNext({enabled:false,cycles:[high]}),null);
  assert.equal(cycleNext({enabled:true,cycles:[job({state:'drafting',revision:1,attempts:1,lease_until:'2026-12-31T12:01:30Z'}),high]}),null);
  assert.equal(cycleCanCancel(job()),true);
  assert.equal(cycleCanRetry(job({state:'failed',attempts:1,revision:2})),true);
  assert.equal(cycleCanRetry(job({state:'failed',attempts:2,revision:5})),false);
});
test('dispatch verifies exact transient bundle bytes, current job and revision, never infers build success',async()=>{
  const draft={head_sha:sha,check_id:'2',path:location.path,start_line:12,original_lines:['old','line'],
    replacement_lines:['new'],error_codes:['CS0712'],state:'proposal',reason:'Use instance type.'};
  const bundle_json=JSON.stringify({schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:sha,check_id:'2',
    path:location.path,start_line:12,original_lines:draft.original_lines,replacement_lines:draft.replacement_lines,error_codes:draft.error_codes})+'\n';
  const cycle=job({state:'awaiting_build',revision:2,attempts:1,bundle_sha256:createHash('sha256').update(bundle_json).digest('hex')});
  const input={request_id:other,id,expected_revision:0,consent:true};
  const response={claimed:true,cycle,draft,bundle_json};
  assert.ok(await engineeringCycleDispatch(response,input));
  assert.ok(await engineeringCycleDispatch({claimed:false,cycle,draft:null,bundle_json:null},input));
  assert.ok(await engineeringCycleDispatch({claimed:true,cycle:job({state:'cancelled',attempts:1,revision:2}),draft:null,bundle_json:null},input));
  for(const bad of [{...response,bundle_json:bundle_json+' '},{...response,cycle:{...cycle,id:other}},
    {...response,cycle:{...cycle,revision:3}},{...response,cycle:{...cycle,bundle_sha256:'d'.repeat(64)}},
    {...response,claimed:false},{...response,draft:null,bundle_json:null},
    {...response,draft:{...draft,replacement_lines:['tampered']}},{...response,full_ci_verified:true}])
    assert.equal(await engineeringCycleDispatch(bad,input),null);
});
