import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import {engineeringCycle,engineeringCycleBoard,engineeringCycleDispatch,cycleSelection,cycleNext,cycleCanCancel,cycleCanRetry,engineeringBuildBoard,engineeringBuildResult,matchingBuild,engineeringBuildDispatch,matchingBuildDispatch,buildImport,cycleBuildHandoff} from '../src/lib/admin/zev-engineering-cycle.ts';
import {engineeringPublicationResult,engineeringPublicationBoard,matchingPublication,engineeringCiObservation,ciObservationLabel,engineeringCiFailureTarget,engineeringFollowupStatus,followupCommand,engineeringFollowupResult,engineeringPublicationDispatch,matchingPublicationDispatch,publicationApproval,engineeringPublicationReconciliation} from '../src/lib/admin/zev-engineering-cycle.ts';

const id='11111111-2222-4333-8444-555555555555',other='22222222-2222-4333-8444-555555555555',
  inspection='33333333-2222-4333-8444-555555555555',at='2026-12-31T12:00:00Z',sha='a'.repeat(40);
const location={path:'backend/src/Foo.cs',start_line:12,end_line:13,level:'failure'};
const failure={check_id:'2',name:'Build',conclusion:'failure',locations:[location]};
const job=(extra={})=>({id,inspection_id:inspection,pull_number:1078,head_sha:sha,check_id:'2',location_index:0,
  location,priority:0,state:'queued',revision:0,attempts:0,created_at:at,updated_at:at,lease_until:null,bundle_sha256:null,...extra});
const pull={number:1078,title:'Synthetic PR',head_sha:sha,draft:true,created_at:at,updated_at:at,
  checks:{total:1,observed:1,success:0,failure:1,pending:0,other:0,failure_details:[failure]}};
const receipt={id:inspection,state:'completed',requested_at:at,finished_at:at,main_sha:sha,pulls:[pull]};

test('repair consent identifies a supported destination for the selected cycle',()=>{
  const base={enabled:true,cycles:[]};
  for(const repair_provider of ['local','openai'])assert.equal(engineeringCycleBoard({...base,repair_provider}).repair_provider,repair_provider);
  for(const repair_provider of ['public','',null,false])assert.equal(engineeringCycleBoard({...base,repair_provider}),null);
});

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

test('only current revision and digest expose a signed build result, never full CI approval',()=>{
  const row=job({state:'awaiting_build',revision:2,attempts:1,bundle_sha256:'d'.repeat(64)});
  const result={cycle_id:id,revision:2,bundle_sha256:row.bundle_sha256,state:'profile_passed',exit_code:0,profile:'backend',
    image_id:'sha256:'+'1'.repeat(64),candidate_blob_sha:'b'.repeat(40),patch_sha256:'2'.repeat(64),receipt_sha256:'3'.repeat(64),
    signer_sha256:'4'.repeat(64),attestation_sha256:'5'.repeat(64),finished_at:at,recorded_at:at};
  assert.ok(engineeringBuildResult(result));
  const board=engineeringBuildBoard({enabled:true,builds:[result],dispatch_enabled:false,dispatches:[]});
  assert.deepEqual(matchingBuild(board,row),result);
  assert.equal(matchingBuild(board,{...row,revision:5}),null);
  assert.equal(matchingBuild(board,{...row,bundle_sha256:'e'.repeat(64)}),null);
  assert.equal(matchingBuild(board,{...row,state:'cancelled'}),null);
  assert.equal(engineeringBuildBoard({enabled:true,builds:[result,result],dispatch_enabled:false,dispatches:[]}),null);
  for(const bad of [{...result,exit_code:1},{...result,state:'passed'},{...result,image_id:'node:latest'},
    {...result,release_authorized:true},{...result,recorded_at:'2026-12-30T12:00:00Z'}])assert.equal(engineeringBuildResult(bad),null);
  const envelope={payload:'{}',signature:'A'.repeat(86)+'=='};
  assert.deepEqual(buildImport(JSON.stringify(envelope)),envelope);
  assert.equal(buildImport(JSON.stringify({...envelope,signature:'bad'})),null);
  assert.equal(buildImport(JSON.stringify({...envelope,approved:true})),null);
  assert.equal(cycleBuildHandoff(null),null);
});

test('publication displays only the exact signed candidate or its cancelled history',()=>{
  const row=job({state:'awaiting_build',revision:2,attempts:1,bundle_sha256:'d'.repeat(64)});
  const build={cycle_id:id,revision:2,bundle_sha256:row.bundle_sha256,state:'profile_passed',exit_code:0,profile:'backend',
    image_id:'sha256:'+'1'.repeat(64),candidate_blob_sha:'b'.repeat(40),patch_sha256:'2'.repeat(64),receipt_sha256:'3'.repeat(64),
    signer_sha256:'4'.repeat(64),attestation_sha256:'5'.repeat(64),finished_at:at,recorded_at:at};
  const publication={cycle_id:id,revision:2,bundle_sha256:row.bundle_sha256,source_pull_number:row.pull_number,source_head_sha:row.head_sha,
    draft_pull_number:row.pull_number+1,draft_head_sha:'c'.repeat(40),base_branch:'feat/example',
    branch:'fix/zev-repair/pr-'+row.pull_number+'-'+row.head_sha.slice(0,12)+'-'+build.candidate_blob_sha.slice(0,12),
    candidate_blob_sha:build.candidate_blob_sha,attestation_sha256:build.attestation_sha256,recorded_at:at,ci_observation:null,followup:null};
  assert.ok(engineeringPublicationResult(publication));
  const board=engineeringPublicationBoard({enabled:true,publications:[publication],dispatch_enabled:false,dispatches:[],followup_enabled:false,followup_build_enabled:false});
  assert.deepEqual(matchingPublication(board,row,build),publication);
  assert.equal(matchingPublication(board,row,{...build,attestation_sha256:'0'.repeat(64)}),null);
  assert.equal(matchingPublication(board,row,null),null);
  assert.equal(matchingPublication(board,{...row,revision:5},build),null);
  assert.deepEqual(matchingPublication(board,{...row,state:'cancelled',revision:3,bundle_sha256:null},null),publication);
  assert.equal(engineeringPublicationBoard({enabled:true,publications:[publication,publication],dispatch_enabled:false,dispatches:[],followup_enabled:false,followup_build_enabled:false}),null);
  assert.equal(engineeringPublicationResult({...publication,branch:'main'}),null);
});

test('CI observations never imply release approval and reject incomplete or forged counts',()=>{
  const ci={attempt:1,state:'observed',checked_at:at,total:4,success:3,failure:0,pending:1,other:0,failure_target:null};
  assert.deepEqual(engineeringCiObservation(ci),ci);
  assert.match(ciObservationLabel(ci),/εκκρεμή/);
  const green={...ci,success:4,pending:0};
  assert.match(ciObservationLabel(green),/παρατηρημένα/);
  for(const invalid of [{...ci,total:3},{...ci,attempt:13},{...ci,state:'stale'},{...ci,release_authorized:true},
    {...ci,state:'observed',total:null}])assert.equal(engineeringCiObservation(invalid),null);
  const unknown={...ci,state:'unconfirmed',total:null,success:null,failure:null,pending:null,other:null};
  assert.ok(engineeringCiObservation(unknown));
  assert.equal(engineeringCiObservation({...unknown,state:'reserved'}).state,'reserved');
});

test('encrypted dispatch status binds to the exact cycle and does not expose artifacts',()=>{
  const bundle='d'.repeat(64),row=job({state:'awaiting_build',revision:2,attempts:1,bundle_sha256:bundle});
  const d={cycle_id:id,revision:2,bundle_sha256:bundle,state:'queued',queued_at:at,updated_at:at,lease_until:null};
  assert.deepEqual(engineeringBuildDispatch(d),d);
  const board=engineeringBuildBoard({enabled:true,builds:[],dispatch_enabled:true,dispatches:[d]});
  assert.deepEqual(matchingBuildDispatch(board,row),d);
  assert.equal(matchingBuildDispatch(board,{...row,revision:5}),null);
  assert.equal(matchingBuildDispatch(board,{...row,bundle_sha256:'e'.repeat(64)}),null);
  for(const bad of [{...d,state:'leased'},{...d,ciphertext:'secret'},{...d,revision:1},{...d,lease_until:at}])
    assert.equal(engineeringBuildDispatch(bad),null);
  assert.equal(engineeringBuildBoard({enabled:false,builds:[],dispatch_enabled:true,dispatches:[]}),null);
  assert.equal(engineeringBuildBoard({enabled:true,builds:[],dispatch_enabled:true,dispatches:[d,d]}),null);
});

test('publication approval binds the exact verified build and a staged package',()=>{
  const bundle='d'.repeat(64),attestation='a'.repeat(64);
  const row=job({state:'awaiting_build',revision:2,attempts:1,bundle_sha256:bundle});
  const evidence={cycle_id:id,revision:2,bundle_sha256:bundle,state:'profile_passed',attestation_sha256:attestation};
  const delivery={cycle_id:id,revision:2,bundle_sha256:bundle,key_sha256:'e'.repeat(64),state:'staged',
    queued_at:at,updated_at:at,claimed_at:null,lease_until:null,approved_attestation_sha256:null,draft_pull_number:null,draft_head_sha:null,reconciliation:null};
  assert.deepEqual(engineeringPublicationDispatch(delivery),delivery);
  const board=engineeringPublicationBoard({enabled:true,publications:[],dispatch_enabled:true,dispatches:[delivery],followup_enabled:false,followup_build_enabled:false});
  assert.deepEqual(matchingPublicationDispatch(board,row),delivery);
  assert.deepEqual(publicationApproval(row,evidence,delivery,true),{cycle_id:id,revision:2,attestation_sha256:attestation,consent:true});
  assert.equal(publicationApproval(row,evidence,delivery,false),null);
  assert.equal(publicationApproval(row,{...evidence,state:'profile_failed'},delivery,true),null);
  assert.equal(publicationApproval(row,{...evidence,revision:5},delivery,true),null);
  assert.equal(publicationApproval(row,evidence,{...delivery,state:'approved'},true),null);
  assert.equal(engineeringPublicationDispatch({...delivery,state:'reported',approved_attestation_sha256:attestation}),null);
  assert.equal(engineeringPublicationDispatch({...delivery,ciphertext:'private'}),null);
  assert.equal(engineeringPublicationBoard({enabled:true,publications:[],dispatch_enabled:true,dispatches:[delivery,delivery],followup_enabled:false,followup_build_enabled:false}),null);
});

test('reconciliation status is bounded metadata, never a publisher claim or release decision',()=>{
  const observation={attempt:1,state:'verified',checked_at:at};
  assert.deepEqual(engineeringPublicationReconciliation(observation),observation);
  for(const bad of [{...observation,attempt:5},{...observation,state:'merged'},{...observation,release_authorized:true},
    {...observation,checked_at:'wrong'}])assert.equal(engineeringPublicationReconciliation(bad),null);
  const delivery={cycle_id:id,revision:2,bundle_sha256:'d'.repeat(64),key_sha256:'e'.repeat(64),state:'reported',
    queued_at:at,updated_at:at,claimed_at:at,lease_until:null,approved_attestation_sha256:'a'.repeat(64),
    draft_pull_number:1079,draft_head_sha:'b'.repeat(40),reconciliation:observation};
  assert.ok(engineeringPublicationDispatch(delivery));
  assert.equal(engineeringPublicationDispatch({...delivery,reconciliation:{...observation,checked_at:'2026-12-30T00:00:00Z'}}),null);
  assert.equal(engineeringPublicationDispatch({...delivery,state:'approved',draft_pull_number:null,draft_head_sha:null}),null);
});

test('CI failure intake is metadata only and bound to a supported compiler location',()=>{
  const target={check_id:'17',path:'backend/src/Foo.cs',start_line:12,end_line:13,error_code:'CS0029'};
  assert.deepEqual(engineeringCiFailureTarget(target),target);
  const observed={attempt:1,state:'observed',checked_at:at,total:2,success:1,failure:1,pending:0,other:0,failure_target:target};
  assert.deepEqual(engineeringCiObservation(observed),observed);
  for(const bad of [{...target,path:'backend/src/Auth/Foo.cs'},{...target,path:'backend/src/ZevFoo.cs'},
    {...target,path:'../Foo.cs'},{...target,check_id:'0'},{...target,end_line:18},{...target,error_code:'TS2322'},
    {...target,error_code:'CS9999'},{...target,message:'untrusted annotation'}])
    assert.equal(engineeringCiFailureTarget(bad),null);
  assert.equal(engineeringCiObservation({...observed,success:2,failure:0}),null);
  assert.equal(engineeringCiObservation({...observed,state:'stale',total:null,success:null,failure:null,pending:null,other:null}),null);
});

test('follow-up validates consent, exact failed head and immutable bundle digest',async()=>{
  const bundle='d'.repeat(64),head='b'.repeat(40),request='44444444-2222-4333-8444-555555555555';
  const target={check_id:'17',path:'backend/src/Foo.cs',start_line:12,end_line:13,error_code:'CS0029'};
  const row=job({state:'awaiting_build',revision:2,attempts:1,bundle_sha256:bundle});
  const p={cycle_id:id,revision:2,bundle_sha256:bundle,source_head_sha:row.head_sha,draft_head_sha:head,
    ci_observation:{state:'observed',failure:1,checked_at:at,failure_target:target},followup:null};
  const command=followupCommand(row,p,request,true,Date.parse(at));
  assert.deepEqual(command,{request_id:request,cycle_id:id,revision:2,head_sha:head,check_id:'17',consent:true,auto_build:false});
  assert.equal(followupCommand(row,p,request,true,Date.parse(at),true).auto_build,true);
  assert.equal(followupCommand(row,p,request,false,Date.parse(at)),null);
  assert.equal(followupCommand(row,p,request,true,Date.parse(at)+86400001),null);
  assert.equal(followupCommand(row,{...p,revision:5},request,true,Date.parse(at)),null);
  const draft={head_sha:head,check_id:'17',path:target.path,start_line:12,original_lines:['old','line'],
    replacement_lines:['new'],error_codes:['CS0029'],state:'proposal',reason:'Minimal candidate.'};
  const patch={schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:head,check_id:'17',path:target.path,
    start_line:12,original_lines:draft.original_lines,replacement_lines:draft.replacement_lines,error_codes:draft.error_codes};
  const bundle_json=JSON.stringify(patch)+'\n';
  const digest=createHash('sha256').update(bundle_json).digest('hex');
  const status={request_id:request,cycle_id:id,revision:2,head_sha:head,check_id:'17',state:'proposal',
    requested_at:at,finished_at:at,bundle_sha256:digest,retest:null};
  assert.deepEqual(engineeringFollowupStatus(status),status);
  assert.equal(followupCommand(row,{...p,followup:status},request,true,Date.parse(at)),null);
  const result={status,draft,bundle_json};
  assert.deepEqual(await engineeringFollowupResult(result,command,p),result);
  assert.equal(await engineeringFollowupResult({...result,bundle_json:bundle_json+' '},command,p),null);
  assert.equal(await engineeringFollowupResult({...result,status:{...status,head_sha:'c'.repeat(40)}},command,p),null);
  assert.equal(await engineeringFollowupResult({...result,draft:{...draft,error_codes:['CS0103']}},command,p),null);
  assert.equal(engineeringFollowupStatus({...status,release_authorized:true}),null);
  const queued={state:'queued',queued_at:at,updated_at:at,lease_until:null,evidence:null};
  const automated={...status,retest:queued};
  assert.deepEqual(engineeringFollowupStatus(automated),automated);
  assert.deepEqual(await engineeringFollowupResult({...result,status:automated},{...command,auto_build:true},p),{...result,status:automated});
  assert.equal(await engineeringFollowupResult(result,{...command,auto_build:true},p),null);
  const evidence={cycle_id:request,revision:2,bundle_sha256:digest,state:'profile_passed',exit_code:0,profile:'backend',
    image_id:'sha256:'+'1'.repeat(64),candidate_blob_sha:'e'.repeat(40),patch_sha256:'2'.repeat(64),receipt_sha256:'3'.repeat(64),
    signer_sha256:'4'.repeat(64),attestation_sha256:'5'.repeat(64),finished_at:at,recorded_at:at};
  const verified={...queued,state:'verified',evidence};
  assert.ok(engineeringFollowupStatus({...status,retest:verified}));
  assert.equal(engineeringFollowupStatus({...status,retest:{...verified,evidence:{...evidence,cycle_id:id}}}),null);
  assert.equal(engineeringFollowupStatus({...status,retest:{...verified,evidence:{...evidence,bundle_sha256:bundle}}}),null);
  assert.equal(engineeringFollowupStatus({...status,retest:{...queued,evidence}}),null);
  assert.equal(engineeringFollowupStatus({...status,retest:{...queued,state:'leased'}}),null);
});
