import test from 'node:test';
import assert from 'node:assert/strict';
import {nativeEvidenceReport,nativeEvidenceBoard,nativeEvidenceTime,nativeEvidenceDisplayStatus}
  from '../src/lib/admin/zev-native-evidence.ts';
import {nativeEvidenceHttpFailureReason,nativeEvidenceRequestFailureReason,nativeEvidenceOwnPhotoQuery,nativeEvidenceNavigationReadAllowed,
  nativeEvidenceDashboardDataQuery,nativeEvidenceAbandonedDashboardRead,nativeEvidencePhase}
  from '../scripts/zev-native-evidence-browser-check.mjs';

// These synthetic wire values exercise presentation validation only. They are
// not signed evidence, an executed source proof, or a compiled artifact.
const at='2027-01-01T10:00:00.000Z',now=Date.parse(at);
const id='11111111-2222-4333-8444-555555555555';
const compiler='328e7d5a1f90e7d90b553255c1e45ba4196254b2b5fccab2f07bfb5f981faf1f';
function report(extra={}){
  return {
    schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',environment:'preview',report_id:id,
    cycle_id:'22222222-2222-4333-8444-555555555555',revision:2,bundle_sha256:'a'.repeat(64),lineage_dossier_sha256:'c1'.repeat(32),
    source_pull_number:1078,draft_pull_number:1079,base_commit_sha:'a'.repeat(40),candidate_commit_sha:'b'.repeat(40),
    candidate_tree_sha:'c'.repeat(40),repaired_path:'frontend/src/lib/Budget.ts',
    build_attestation_payload_sha256:'b'.repeat(64),build_attestation_file_sha256:'c'.repeat(64),build_signer_sha256:'d'.repeat(64),
    build_finished_at:'2027-01-01T09:00:00.000Z',source_evidence_sha256:'e'.repeat(64),source_context_sha256:'f'.repeat(64),
    source_evidence_signer_sha256:'1'.repeat(64),source_path:'native/budget.go',source_blob_sha:'d'.repeat(40),
    source_sha256:'2'.repeat(64),contract_path:'native/budget.contract.json',contract_blob_sha:'e'.repeat(40),
    contract_sha256:'3'.repeat(64),verifier_sha256:'4'.repeat(64),solver_sha256:'5'.repeat(64),query_sha256:'6'.repeat(64),
    source_checked_at:'2027-01-01T09:59:00.000Z',source_expires_at:'2027-01-01T10:07:00.000Z',
    native_evidence_sha256:'7'.repeat(64),native_build_context_sha256:'8'.repeat(64),native_build_signer_sha256:'9'.repeat(64),
    native_built_at:'2027-01-01T09:59:30.000Z',native_expires_at:'2027-01-01T10:05:00.000Z',
    profile_id:'go1.27.5-linux-amd64-package-v1',artifact_kind:'go_package_archive',artifact_name:'package.a',
    artifact_sha256:'0'.repeat(64),artifact_size:2356,compiler_version:'go1.27.5',compiler_sha256:compiler,
    recipe_sha256:'a1'.repeat(32),target_os:'linux',target_arch:'amd64',goamd64:'v1',import_path:'zev/verified-source',
    language_version:'go1.23',observed_at:'2027-01-01T09:59:50.000Z',valid_until:'2027-01-01T10:01:50.000Z',
    observation_signer_sha256:'b1'.repeat(32),source_contract_verified:true,compilation_observed:true,
    artifact_provenance_verified:true,compiler_correctness_verified:false,compiled_semantics_verified:false,
    repaired_source_verified:false,release_authorized:false,...extra
  };
}
const board=(rows=[{report:report(),status:'fresh'}],extra={})=>({configured:true,read_at:at,reports:rows,...extra});
const anchor={wall_time:now,monotonic_time:100};
const clock=(elapsed,wallElapsed=elapsed)=>({wall_time:now+wallElapsed,monotonic_time:100+elapsed});

test('accepts the exact source/archive projection without granting additional verification',()=>{
  const value=report();assert.equal(Object.keys(value).length,60);
  assert.deepEqual(nativeEvidenceReport(value,at),value);
  assert.deepEqual(nativeEvidenceBoard(board(),now),board());
  assert.ok(nativeEvidenceReport(report({revision:5}),at));
  assert.notEqual(value.repaired_path,value.source_path);
  assert.notEqual(value.build_attestation_payload_sha256,value.build_attestation_file_sha256);
  for(const field of ['compiler_correctness_verified','compiled_semantics_verified','repaired_source_verified','release_authorized'])
    assert.equal(nativeEvidenceBoard(board(),now).reports[0].report[field],false);
});

test('every one of the 60 report fields is required and nonnull, and unknown fields are refused',()=>{
  for(const key of Object.keys(report())){
    const missing=report();delete missing[key];
    assert.equal(nativeEvidenceReport(missing,at),null,'missing '+key);
    assert.equal(nativeEvidenceReport(report({[key]:null}),at),null,'null '+key);
  }
  for(const value of [null,[],{},'report',{...report(),approved:true},{...report(),payload:'unsigned text'}])
    assert.equal(nativeEvidenceReport(value,at),null);
});

test('rejects altered identity, noninteger identifiers and mismatched commit kinds',()=>{
  const invalid={schema_version:[0,2,'1'],repository:['other/repo','mikecy-com/Lefteria-FC-OS'],environment:['production'],
    revision:[0,1,3,4,6,'2',2.1],source_pull_number:[0,-1,2147483648,'1078',1.5,NaN,Infinity],
    draft_pull_number:[0,1078,2147483648],report_id:['00000000-0000-0000-0000-000000000000','not-a-uuid',id.toUpperCase()],
    cycle_id:['00000000-0000-0000-0000-000000000000','actor-id'],base_commit_sha:['main','b'.repeat(40)],
    candidate_commit_sha:['b'.repeat(64)],candidate_tree_sha:['c'.repeat(39)],source_blob_sha:['D'.repeat(40)],contract_blob_sha:['g'.repeat(40)]};
  // The numeric-only fixture UUID has no letter to uppercase; use an actual uppercase hex UUID.
  invalid.report_id[2]='AAAAAAAA-2222-4333-8444-555555555555';
  for(const [key,values] of Object.entries(invalid))for(const value of values)
    assert.equal(nativeEvidenceReport(report({[key]:value}),at),null,key+' '+String(value));
});

test('every SHA256 binding is lowercase and exact length, including the separately pinned build file',()=>{
  for(const key of Object.keys(report()).filter(key=>key.endsWith('_sha256'))){
    for(const value of ['a'.repeat(63),'a'.repeat(65),'A'.repeat(64),'g'.repeat(64),1])
      assert.equal(nativeEvidenceReport(report({[key]:value}),at),null,key);
  }
});

test('build, source, native and observation signatures cannot reuse the same signer identity',()=>{
  const keys=['build_signer_sha256','source_evidence_signer_sha256','native_build_signer_sha256','observation_signer_sha256'];
  for(let left=0;left<keys.length;left++)for(let right=left+1;right<keys.length;right++)
    assert.equal(nativeEvidenceReport(report({[keys[right]]:report()[keys[left]]}),at),null,keys[left]+' / '+keys[right]);
});

test('refuses scope escalation, alternative compilers, targets and archive names',()=>{
  for(const [key,value] of Object.entries({profile_id:'custom',artifact_kind:'source_blob',artifact_name:'source.go',
    compiler_version:'go1.28',compiler_sha256:'a'.repeat(64),target_os:'windows',target_arch:'arm64',goamd64:'v3',
    import_path:'main',language_version:'go1.27',source_contract_verified:false,compilation_observed:false,
    artifact_provenance_verified:false,compiler_correctness_verified:true,compiled_semantics_verified:true,
    repaired_source_verified:true,release_authorized:true}))
    assert.equal(nativeEvidenceReport(report({[key]:value}),at),null,key);
  for(const key of ['source_contract_verified','compilation_observed','artifact_provenance_verified',
    'compiler_correctness_verified','compiled_semantics_verified','repaired_source_verified','release_authorized'])
    for(const value of ['true','false',0,1])assert.equal(nativeEvidenceReport(report({[key]:value}),at),null,key);
});

test('requires bounded safe distinct paths and the source/contract extensions',()=>{
  for(const key of ['repaired_path','source_path','contract_path'])for(const value of [
    '', '/native/a.go','native//a.go','native/../a.go','./native/a.go','native/.hidden.go','native/-a.go',
    'native/a.go/','native\\a.go','native/a go','native/a\n.go','native/a%2f.go','native/.git/a.go','native/.GiT/a.go',
    'https://example.test/a.go','native/α.go','a'.repeat(513)])
    assert.equal(nativeEvidenceReport(report({[key]:value}),at),null,key+' '+JSON.stringify(value));
  assert.ok(nativeEvidenceReport(report({source_path:'native/'+'a'.repeat(502)+'.go'}),at));
  assert.equal(nativeEvidenceReport(report({source_path:'native/'+'a'.repeat(503)+'.go'}),at),null);
  for(const patch of [{source_path:'native/budget.GO'},{contract_path:'native/budget.txt'},
    {repaired_path:'native/budget.go'},{repaired_path:'native/budget.contract.json'},
    {source_path:'native/both.go',contract_path:'native/both.go'}])assert.equal(nativeEvidenceReport(report(patch),at),null);
});

test('archive size uses the observed bounded integer byte count',()=>{
  for(const artifact_size of [256,1048576])assert.ok(nativeEvidenceReport(report({artifact_size}),at));
  for(const artifact_size of [0,255,1048577,256.5,'2356',NaN,Infinity])
    assert.equal(nativeEvidenceReport(report({artifact_size}),at),null);
});

test('UTC timestamps accept host and .NET precision but reject rollover and other clock formats',()=>{
  const keys=['build_finished_at','source_checked_at','source_expires_at','native_built_at','native_expires_at','observed_at','valid_until'];
  const exact=report();for(const key of keys)exact[key]=exact[key].replace('.000Z','.0000000+00:00');
  assert.ok(nativeEvidenceReport(exact,at.replace('.000Z','+00:00')));
  const seconds=report();for(const key of keys)seconds[key]=seconds[key].replace('.000Z','Z');
  assert.ok(nativeEvidenceReport(seconds,at));
  for(const value of ['2027-02-29T10:00:00Z','2027-04-31T10:00:00Z','2027-13-01T10:00:00Z','2027-01-01T24:00:00Z',
    '2027-01-01T10:00:60Z','2027-01-01','2027-01-01 10:00:00Z','2027-01-01T12:00:00+02:00',
    '2027-01-01T10:00:00.00000000Z','Fri, 01 Jan 2027 10:00:00 GMT',0,NaN])
    assert.equal(nativeEvidenceReport(report({observed_at:value}),at),null,String(value));
});

test('validates the full build-to-read chronology including submillisecond future observations',()=>{
  for(const patch of [{build_finished_at:'2027-01-01T09:59:00.0000001Z'},
    {source_checked_at:'2027-01-01T09:59:30.0000001Z'},
    {native_built_at:'2027-01-01T09:59:50.0000001Z'},
    {observed_at:'2027-01-01T10:00:00.0000001Z',valid_until:'2027-01-01T10:02:00.0000001Z'}])
    assert.equal(nativeEvidenceReport(report(patch),at),null);
  assert.equal(nativeEvidenceReport(report(), '2027-01-01T09:59:49.9999999Z'),null);
});

test('source/native windows cannot be empty, exceed ten minutes or expand source expiry',()=>{
  for(const patch of [{source_expires_at:'2027-01-01T09:59:00.000Z'},
    {source_expires_at:'2027-01-01T10:09:00.0000001Z'},
    {native_expires_at:'2027-01-01T09:59:30.000Z'},
    {native_expires_at:'2027-01-01T10:09:30.0000001Z'},
    {native_expires_at:'2027-01-01T10:07:00.0000001Z'}])assert.equal(nativeEvidenceReport(report(patch),at),null);
  assert.ok(nativeEvidenceReport(report({source_expires_at:'2027-01-01T10:09:00.000Z'}),at));
});

test('valid_until is exactly the earliest source, native, original-build or two-minute deadline',()=>{
  const observed=Date.parse(report().observed_at),iso=offset=>new Date(observed+offset).toISOString();
  for(const patch of [
    {source_expires_at:iso(30000),native_expires_at:iso(30000),valid_until:iso(30000)},
    {native_expires_at:iso(40000),valid_until:iso(40000)},
    {build_finished_at:iso(-86400000+50000),valid_until:iso(50000)}])assert.ok(nativeEvidenceReport(report(patch),at));
  for(const valid_until of ['2027-01-01T10:01:49.9999999Z','2027-01-01T10:01:50.0000001Z',
    report().observed_at,'2027-01-01T10:05:00.000Z'])assert.equal(nativeEvidenceReport(report({valid_until}),at),null);
  assert.equal(nativeEvidenceReport(report({build_finished_at:iso(-86400000),valid_until:iso(0)}),at),null);
});

test('board requires the exact projection shape and clears malformed/unconfigured data',()=>{
  for(const value of [null,[],{},board([], {configured:'true'}),board([], {read_at:null}),
    board([], {extra:true}),board([], {reports:{}}),board(undefined,{configured:false})])
    assert.equal(nativeEvidenceBoard(value,now),null);
  assert.deepEqual(nativeEvidenceBoard(board([],{configured:false}),now),board([],{configured:false}));
  assert.deepEqual(nativeEvidenceBoard(board([]),now),board([]));
  for(const row of [{report:report()},{status:'fresh'},{report:report(),status:'fresh',approved:true},
    {report:report(),status:'verified'},{report:report(),status:{toString:()=> 'fresh'}},
    {report:report({release_authorized:true}),status:'fresh'},null])assert.equal(nativeEvidenceBoard(board([row]),now),null);
});

test('read_at must be valid UTC and cannot be in the browser future',()=>{
  for(const read_at of ['2027-01-01T10:00:00.0000001Z','2027-01-01T10:00:01.000Z','bad', '2027-02-30T10:00:00Z'])
    assert.equal(nativeEvidenceBoard(board([],{read_at}),now),null);
  for(const clockValue of [0,-1,NaN,Infinity,now+.5])assert.equal(nativeEvidenceBoard(board([]),clockValue),null);
});

test('board status follows its read time, preserving superseded priority over expiry',()=>{
  const value=report(),end=Date.parse(value.valid_until);
  assert.equal(nativeEvidenceBoard(board([{report:value,status:'expired'}]),now),null);
  assert.ok(nativeEvidenceBoard(board([{report:value,status:'superseded'}]),now));
  assert.equal(nativeEvidenceBoard(board([{report:value,status:'fresh'}],{read_at:value.valid_until}),end),null);
  assert.ok(nativeEvidenceBoard(board([{report:value,status:'expired'}],{read_at:value.valid_until}),end));
  assert.ok(nativeEvidenceBoard(board([{report:value,status:'superseded'}],{read_at:value.valid_until}),end));
});

test('boards are bounded, newest first and unique by report identifier',()=>{
  const row=report(),older=report({report_id:'33333333-2222-4333-8444-555555555555',
    observed_at:'2027-01-01T09:59:40.000Z',valid_until:'2027-01-01T10:01:40.000Z'});
  assert.ok(nativeEvidenceBoard(board([{report:row,status:'fresh'},{report:older,status:'superseded'}]),now));
  assert.equal(nativeEvidenceBoard(board([{report:older,status:'fresh'},{report:row,status:'fresh'}]),now),null);
  assert.equal(nativeEvidenceBoard(board([{report:row,status:'fresh'},{report:row,status:'superseded'}]),now),null);
  const many=Array.from({length:51},(_,index)=>({report:report({report_id:'11111111-2222-4333-8444-'+
    (index+1).toString(16).padStart(12,'0')}),status:'fresh'}));
  assert.ok(nativeEvidenceBoard(board(many.slice(0,50)),now));
  assert.equal(nativeEvidenceBoard(board(many),now),null);
});

test('monotonic request age removes fresh status at sixty seconds even with a frozen wall clock',()=>{
  const row={report:report(),status:'fresh'};
  assert.equal(nativeEvidenceDisplayStatus(row,at,anchor,clock(59999,0)),'fresh');
  assert.equal(nativeEvidenceDisplayStatus(row,at,anchor,clock(60000,0)),'unconfirmed');
  assert.equal(nativeEvidenceTime(at,anchor,clock(60000,0)),now+60000);
  assert.equal(nativeEvidenceDisplayStatus(row,at,anchor,clock(1,60000)),'unconfirmed');
  assert.equal(nativeEvidenceDisplayStatus(row,at,anchor,clock(1,110000)),'expired');
});

test('local evidence expiry is independent of refreshing and never revives a historical status',()=>{
  const end='2027-01-01T10:00:05.000Z',row={report:report({native_expires_at:end,valid_until:end}),status:'fresh'};
  assert.ok(nativeEvidenceBoard(board([row]),now));
  assert.equal(nativeEvidenceDisplayStatus(row,at,anchor,clock(4999)),'fresh');
  assert.equal(nativeEvidenceDisplayStatus(row,at,anchor,clock(5000)),'expired');
  assert.equal(nativeEvidenceDisplayStatus({...row,status:'expired'},at,anchor,clock(0)),'expired');
  assert.equal(nativeEvidenceDisplayStatus({...row,status:'superseded'},at,anchor,clock(5001)),'superseded');
});

test('old responses, invalid clocks and clock regression cannot produce a current success indicator',()=>{
  const row={report:report(),status:'fresh'};
  for(const value of [{wall_time:now-1,monotonic_time:100},{wall_time:now,monotonic_time:99},
    {wall_time:NaN,monotonic_time:100},{wall_time:now,monotonic_time:Infinity}])
    assert.equal(nativeEvidenceDisplayStatus(row,at,anchor,value),'unconfirmed');
  assert.equal(nativeEvidenceTime(at,{wall_time:now,monotonic_time:-1},clock(0)),null);
  assert.equal(nativeEvidenceTime('bad',anchor,clock(0)),null);
  const oldRead='2027-01-01T09:59:00.000Z';
  assert.equal(nativeEvidenceDisplayStatus(row,oldRead,anchor,clock(0)),'unconfirmed');
  // A slow request consumes the local allowance, even before its response is displayed.
  assert.equal(nativeEvidenceDisplayStatus(row,at,anchor,clock(65000,65000)),'unconfirmed');
});

test('browser accounting refuses font and other asset failures instead of calling every resource error expected',()=>{
  const failure={path:'/@fs/tmp/shared/font.woff2',same_origin:true,method:'GET',resource_type:'font',status:403};
  assert.equal(nativeEvidenceHttpFailureReason(failure),null);
  for(const resource_type of ['script','stylesheet','image','document'])
    assert.equal(nativeEvidenceHttpFailureReason({...failure,resource_type}),null);
  assert.equal(nativeEvidenceHttpFailureReason({...failure,path:'/api/admin/zev/native-evidence',resource_type:'fetch',status:503}),null);
});

test('only an exact justified unavailable existing-panel read can be classified as expected',()=>{
  const allowances=[{path:'/api/admin/zev/brain',statuses:[404,503],reason:'The isolated BrowserHost does not map the existing brain panel.'}];
  const failure={path:'/api/admin/zev/brain',same_origin:true,method:'GET',resource_type:'fetch',status:404};
  assert.match(nativeEvidenceHttpFailureReason(failure,allowances),/^isolated_existing_panel:/);
  for(const patch of [{path:'/api/admin/zev/other'},{status:500},{status:401},{method:'POST'},
    {resource_type:'font'},{same_origin:false},{forwarding_failure:true}])
    assert.equal(nativeEvidenceHttpFailureReason({...failure,...patch},allowances),null);
  assert.equal(nativeEvidenceHttpFailureReason(failure),null);
  for(const path of ['/api/admin/zev/native-evidence','/api/admin/auth/me','/@fs/font.woff2'])
    assert.throws(()=>nativeEvidenceHttpFailureReason(failure,[{...allowances[0],path}]));
  assert.throws(()=>nativeEvidenceHttpFailureReason(failure,[{...allowances[0],reason:''}]));
  assert.throws(()=>nativeEvidenceHttpFailureReason(failure,[{...allowances[0],statuses:[200]}]));
  assert.throws(()=>nativeEvidenceHttpFailureReason(failure,[allowances[0],allowances[0]]));
});

test('native fault status must match an intentional request marker and real auth denials need their exact context',()=>{
  const failure={path:'/api/admin/zev/native-evidence',same_origin:true,method:'GET',resource_type:'fetch',status:401};
  assert.equal(nativeEvidenceHttpFailureReason(failure),null);
  assert.equal(nativeEvidenceHttpFailureReason({...failure,intentional_status:401}),'deliberate_native_negative_fault');
  assert.equal(nativeEvidenceHttpFailureReason({...failure,intentional_status:503}),null);
  assert.equal(nativeEvidenceHttpFailureReason({...failure,intentional_status:401,forwarding_failure:true}),null);
  assert.equal(nativeEvidenceHttpFailureReason({...failure,status:403,expected_role_denial:true}),'actual_wrong_role_denial');
  assert.equal(nativeEvidenceHttpFailureReason({...failure,path:'/api/admin/auth/me'}),null);
  assert.equal(nativeEvidenceHttpFailureReason({...failure,path:'/api/admin/auth/me',anonymous_auth_read:true}),'actual_anonymous_session_read');
  assert.equal(nativeEvidenceHttpFailureReason({...failure,path:'/api/admin/auth/me',status:503,anonymous_auth_read:true}),null);
});

test('only explicitly fixture-absent authenticated own-photo404 is an expected image fallback',()=>{
  const failure={path:'/api/admin/auth/profile/photo',same_origin:true,method:'GET',resource_type:'image',status:404,
    authenticated_request:true,fixture_own_photo_absent:true,has_query:false};
  assert.equal(nativeEvidenceHttpFailureReason(failure),'actual_authenticated_own_photo_absent_in_fixture');
  for(const patch of [{authenticated_request:false},{fixture_own_photo_absent:false},{has_query:true},
    {status:401},{status:403},{status:500},{path:'/@fs/shared/font.woff2'},{path:'/api/admin/auth/profile/photo/other'},
    {resource_type:'font'},{resource_type:'fetch'},{same_origin:false},{method:'POST'},{forwarding_failure:true}])
    assert.equal(nativeEvidenceHttpFailureReason({...failure,...patch}),null);
});

test('own-photo fixture fallback permits only the actual canonical revision cache-buster',()=>{
  for(const query of ['', '?revision=0','?revision=1','?revision=9007199254740991'])
    assert.equal(nativeEvidenceOwnPhotoQuery(query),true,query);
  for(const query of ['?revision=-1','?revision=01','?revision=1.5','?revision=9007199254740992','?revision=1e2',
    '?revision=%30','?revision=+1','?revision=0&actor=someone','?revision=0&revision=1','?actor=someone','?revision=',null])
    assert.equal(nativeEvidenceOwnPhotoQuery(query),false,String(query));
  const failure={path:'/api/admin/auth/profile/photo',same_origin:true,method:'GET',resource_type:'image',status:404,
    authenticated_request:true,fixture_own_photo_absent:true,has_query:true,own_photo_revision_query:true};
  assert.equal(nativeEvidenceHttpFailureReason(failure),'actual_authenticated_own_photo_absent_in_fixture');
  assert.equal(nativeEvidenceHttpFailureReason({...failure,own_photo_revision_query:false}),null);
});

test('an aborted expected HTTP refusal is matched by request identity, never only its path or status',()=>{
  const request={},otherRequest={},refusals=new WeakMap(),cancellations=new WeakMap();
  refusals.set(request,{status:404,reason:'explicitly_unavailable_existing_panel'});
  assert.match(nativeEvidenceRequestFailureReason(request,'net::ERR_ABORTED',refusals,cancellations),/^completed_expected_http_refusal: 404 /);
  assert.equal(nativeEvidenceRequestFailureReason(otherRequest,'net::ERR_ABORTED',refusals,cancellations),null);
  assert.equal(nativeEvidenceRequestFailureReason(request,'net::ERR_CONNECTION_REFUSED',refusals,cancellations),null);
  assert.equal(nativeEvidenceRequestFailureReason(request,'net::ERR_FAILED',refusals,cancellations),null);
  cancellations.set(otherRequest,'deliberate_hidden_lifecycle');
  assert.equal(nativeEvidenceRequestFailureReason(otherRequest,'net::ERR_ABORTED',refusals,cancellations),'deliberate_hidden_lifecycle');
});

test('navigation-window cancellation covers only explicitly listed unrelated reads on the same active page',()=>{
  const allowances=[{path:'/api/admin/website/news',statuses:[404],reason:'The isolated BrowserHost omits the existing dashboard news read.'}];
  const request={path:'/api/admin/website/news',same_origin:true,method:'GET',resource_type:'fetch'};
  assert.equal(nativeEvidenceNavigationReadAllowed(request,allowances,true),true);
  assert.equal(nativeEvidenceNavigationReadAllowed(request,allowances,false),false);
  assert.equal(nativeEvidenceNavigationReadAllowed(request,[],true),false);
  for(const patch of [{path:'/api/admin/zev/native-evidence'},{path:'/api/admin/auth/me'},
    {path:'/api/admin/auth/profile/photo'},{path:'/api/admin/website/other'},
    {resource_type:'image'},{resource_type:'font'},{resource_type:'script'},{method:'POST'},{same_origin:false}])
    assert.equal(nativeEvidenceNavigationReadAllowed({...request,...patch},allowances,true),false);
});

test('only the exact abandoned dashboard data route and canonical three-node query can join the navigation window',()=>{
  for(const query of ['?x-sveltekit-invalidated=100','?x-sveltekit-invalidated=000','?x-sveltekit-invalidated=111'])
    assert.equal(nativeEvidenceDashboardDataQuery(query),true);
  for(const query of ['', '?x-sveltekit-invalidated=1','?x-sveltekit-invalidated=1000','?x-sveltekit-invalidated=10x',
    '?x-sveltekit-invalidated=%31%30%30','?x-sveltekit-invalidated=100&actor=someone',
    '?x-sveltekit-invalidated=100&x-sveltekit-invalidated=000',null])assert.equal(nativeEvidenceDashboardDataQuery(query),false);
  const request={path:'/admin/__data.json',same_origin:true,method:'GET',resource_type:'fetch',dashboard_data_query:true};
  assert.equal(nativeEvidenceAbandonedDashboardRead(request),true);
  assert.equal(nativeEvidenceNavigationReadAllowed(request,[],true),true);
  assert.equal(nativeEvidenceNavigationReadAllowed(request,[],false),false);
  for(const patch of [{path:'/admin/zev/__data.json'},{path:'/admin/auth/__data.json'},{path:'/admin/login/__data.json'},{path:'/api/admin/zev/native-evidence'},
    {resource_type:'image'},{resource_type:'xhr'},{method:'POST'},{same_origin:false},{dashboard_data_query:false}]){
    assert.equal(nativeEvidenceAbandonedDashboardRead({...request,...patch}),false);
    assert.equal(nativeEvidenceNavigationReadAllowed({...request,...patch},[],true),false);
  }
});

test('a pending browser response or render phase fails with its exact label on the Node-clock deadline',async()=>{
  await assert.rejects(nativeEvidencePhase('sign-in dashboard response body',()=>new Promise(()=>{}),15),
    /^Error: sign-in dashboard response body: Timed out after 15ms\.$/);
});

test('bounded browser phases preserve successful values and label an actual operation failure',async()=>{
  assert.equal(await nativeEvidencePhase('completed browser operation',()=>42),42);
  await assert.rejects(nativeEvidencePhase('session switch focus original tab',()=>{throw new Error('page closed');}),
    /^Error: session switch focus original tab: page closed$/);
  await assert.rejects(nativeEvidencePhase('unbounded operation',()=>42,0),/named bounded deadline/);
});

// Bookkeeping fixtures only. The browser audit obtains these facts from the
// actual logout UI, upstream HTTP response, cookie jar, and server session reads.
const completedLogout=()=>({same_origin:true,path:'/api/admin/auth/logout',has_query:false,method:'POST',resource_type:'fetch',
  browser_status:204,upstream_status:204,upstream_body_bytes:0,old_session_status_before:200,
  old_session_owner_matches:true,cookie_removed:true,old_session_status_after:401});

test('completed empty-body logout classification is deferred until proof and binds only the exact request identity',()=>{
  const request={},otherRequest={},refusals=new WeakMap(),cancellations=new WeakMap(),confirmations=new WeakMap();
  assert.equal(nativeEvidenceRequestFailureReason(request,'net::ERR_ABORTED',refusals,cancellations,confirmations),null);
  confirmations.set(request,completedLogout());
  assert.equal(nativeEvidenceRequestFailureReason(request,'net::ERR_ABORTED',refusals,cancellations,confirmations),
    'completed_logout_empty_body_cancellation');
  assert.equal(nativeEvidenceRequestFailureReason(otherRequest,'net::ERR_ABORTED',refusals,cancellations,confirmations),null);
  for(const error of ['net::ERR_FAILED','net::ERR_CONNECTION_REFUSED','net::ERR_CONNECTION_RESET','unknown_request_failure'])
    assert.equal(nativeEvidenceRequestFailureReason(request,error,refusals,cancellations,confirmations),null,error);
});

test('logout cancellation cannot be classified without every exact HTTP, cookie and old-session revocation fact',()=>{
  const request={},refusals=new WeakMap(),cancellations=new WeakMap();
  const reason=proof=>nativeEvidenceRequestFailureReason(request,'net::ERR_ABORTED',refusals,cancellations,new WeakMap([[request,proof]]));
  for(const key of Object.keys(completedLogout())){
    const missing=completedLogout();delete missing[key];assert.equal(reason(missing),null,'missing '+key);
    assert.equal(reason({...completedLogout(),[key]:null}),null,'null '+key);
  }
  for(const patch of [{same_origin:false},{path:'/api/admin/auth/login'},{path:'/api/admin/auth/me'},
    {path:'/api/admin/zev/native-evidence'},{has_query:true},{method:'GET'},{resource_type:'xhr'},
    {browser_status:401},{browser_status:200},{upstream_status:200},{upstream_body_bytes:1},
    {old_session_status_before:401},{old_session_owner_matches:false},{cookie_removed:false},{old_session_status_after:200}])
    assert.equal(reason({...completedLogout(),...patch}),null,JSON.stringify(patch));
  assert.equal(nativeEvidenceHttpFailureReason({same_origin:true,path:'/api/admin/auth/logout',method:'POST',resource_type:'fetch',status:401}),null);
});
