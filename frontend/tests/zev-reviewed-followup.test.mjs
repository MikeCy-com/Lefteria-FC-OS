import test from 'node:test';
import assert from 'node:assert/strict';
import {generateKeyPairSync,createHash} from 'node:crypto';
import {buildFollowupAttestation,buildAttestation} from '../../ops/zev/run-cycle.mjs';
import {verifyFollowupReview,signFollowupReview,authorizeFollowupReview,followupBranch,publishReviewedFollowup} from '../../ops/zev/reviewed-followup.mjs';
import {actionsFixture} from './fixtures/zev-actions.mjs';

const hash=(v,algorithm='sha256')=>createHash(algorithm).update(v).digest('hex');
const h=(s,n=64)=>s.repeat(n);
const request='11111111-1111-4111-8111-111111111111',cycle='22222222-2222-4222-8222-222222222222';
const now=new Date('2027-01-01T10:00:00.000Z'),runner=generateKeyPairSync('ec',{namedCurve:'prime256v1'}),reviewer=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const der=k=>k.publicKey.export({format:'der',type:'spki'});
const runnerDer=der(runner),runnerPin=hash(runnerDer),reviewerDer=der(reviewer),reviewerPin=hash(reviewerDer);
const repo='MikeCy-com/Lefteria-FC-OS',candidate=Buffer.from('const n: number = 1;\n');
const candidateSha=hash(Buffer.concat([Buffer.from('blob '+candidate.length+'\0'),candidate]),'sha1');
const bundle={schema_version:1,repository:repo,head_sha:h('b',40),check_id:'123',path:'frontend/src/lib/example.ts',
  start_line:1,original_lines:['const n: number = "x";'],replacement_lines:['const n: number = 1;'],error_codes:['TS2322']};
const bundleText=JSON.stringify(bundle)+'\n',handoff={schema_version:1,cycle_id:request,revision:2,bundle_sha256:hash(bundleText),bundle_json:bundleText};
const receipt={schema_version:1,head_sha:bundle.head_sha,check_id:bundle.check_id,path:bundle.path,profile:'frontend',
  image_id:'sha256:'+h('a'),base_blob_sha:h('c',40),candidate_blob_sha:candidateSha,patch_sha256:h('d'),source_entries:1,
  source_bytes:20,archive_bytes:30,archive_sha256:h('e'),state:'profile_passed',exit_code:0,container_removed:true,
  repository_modified:false,full_ci_verified:false,release_authorized:false};
const receiptBytes=Buffer.from(JSON.stringify(receipt));
const signed=buildFollowupAttestation(handoff,receiptBytes,now,runner.privateKey);
const packet={schema_version:1,repository:repo,request_id:request,cycle_id:cycle,revision:2,source_pull_number:10,
  source_head_sha:h('a',40),draft_pull_number:11,draft_head_sha:bundle.head_sha,base_branch:'feat/example',
  branch:'fix/zev-repair/pr-10-'+h('a',12)+'-'+h('c',12),bundle_sha256:handoff.bundle_sha256,
  prior_bundle_sha256:h('1'),prior_attestation_sha256:h('2'),prior_candidate_blob_sha:receipt.base_blob_sha,
  prior_receipt_sha256:h('3'),prior_signer_sha256:runnerPin,signer_sha256:runnerPin,...signed.envelope};
const verify=(p=packet,t=bundleText)=>verifyFollowupReview(p,t,runnerDer,runnerPin,now);
function approval(proof=verify()){
  const envelope=signFollowupReview(proof,proof.packet_sha256,reviewer.privateKey,now);
  return authorizeFollowupReview(proof,envelope,reviewerDer,reviewerPin,now);
}
test('only a current domain-separated passed retest can enter review',()=>{
  const proof=verify();
  assert.equal(proof.payload.candidate_blob_sha,candidateSha);
  assert.match(followupBranch(proof),/^fix\/zev-followup\/pr-11-/);
  assert.throws(()=>verify({...packet,...buildAttestation(handoff,receiptBytes,now,runner.privateKey).envelope}));
  assert.throws(()=>verify({...packet,draft_head_sha:h('f',40)}));
  assert.throws(()=>verify({...packet,prior_candidate_blob_sha:h('f',40)}));
  assert.throws(()=>verify(packet,bundleText+' '));
  assert.throws(()=>verify({...packet,signer_sha256:reviewerPin}));
  const failed=buildFollowupAttestation(handoff,Buffer.from(JSON.stringify({...receipt,state:'profile_failed',exit_code:1})),now,runner.privateKey);
  assert.throws(()=>verify({...packet,...failed.envelope}));
});
test('independent reviewer key, explicit exact digest and expiry are mandatory',()=>{
  const proof=verify();
  assert.throws(()=>signFollowupReview(proof,h('0'),reviewer.privateKey,now));
  assert.throws(()=>signFollowupReview(proof,proof.packet_sha256,runner.privateKey,now));
  const signedReview=signFollowupReview(proof,proof.packet_sha256,reviewer.privateKey,now);
  assert.throws(()=>authorizeFollowupReview(proof,signedReview,runnerDer,runnerPin,now));
  assert.throws(()=>authorizeFollowupReview(proof,signedReview,reviewerDer,reviewerPin,new Date(now.getTime()+900000)));
  const other=verify({...packet,prior_attestation_sha256:h('f')});
  assert.throws(()=>authorizeFollowupReview(other,signedReview,reviewerDer,reviewerPin,now));
  assert.equal(approval(proof).proof,proof);
});
const staged={state:'patch_applied_untested',repository:repo,head_sha:bundle.head_sha,check_id:bundle.check_id,path:bundle.path,
  repository_modified:false,tests_executed:false,release_authorized:false,base_blob_sha:receipt.base_blob_sha,
  candidate_blob_sha:candidateSha,patch_sha256:receipt.patch_sha256,candidate_sha256:hash(candidate)};
function fakeApi({stale=false,existing=false}={}){
  const calls=[],ref=branch=>'/git/ref/heads/'+branch;
  const source={number:10,state:'open',merged:false,head:{ref:packet.base_branch,sha:packet.source_head_sha,repo:{full_name:repo}},
    base:{ref:'main',sha:h('9',40),repo:{full_name:repo}}};
  const prior={number:11,state:'open',draft:true,merged:false,changed_files:1,
    head:{ref:packet.branch,sha:packet.draft_head_sha,repo:{full_name:repo}},
    base:{ref:packet.base_branch,sha:packet.source_head_sha,repo:{full_name:repo}},
    body:'Signed runner evidence: '+JSON.stringify({cycle_id:cycle,revision:2,bundle_sha256:packet.prior_bundle_sha256,
      signer_sha256:runnerPin,attestation_file_sha256:h('8'),signed_payload_sha256:packet.prior_attestation_sha256,
      receipt_sha256:packet.prior_receipt_sha256})};
  const proof=verify(),branch=followupBranch(proof),newHead=h('f',40);
  const actions=actionsFixture({headSha:bundle.head_sha,checkId:bundle.check_id,pullNumber:11,headBranch:packet.branch});
  if(stale)actions.check.conclusion='success';
  let draft=null;
  const api=async(method,path,body)=>{
    calls.push({method,path});
    if(method==='GET'){
      if(path==='/pulls/10')return source;
      if(path==='/pulls/11')return prior;
      if(path==='/pulls/12')return draft;
      const action=actions.read(path);if(action!==undefined)return action;
      if(path.startsWith('/commits/'))return {total_count:1,check_runs:[{id:123,head_sha:bundle.head_sha,
        status:'completed',conclusion:stale?'success':'failure',app:{slug:'github-actions'}}]};
      if(path==='/git/commits/'+bundle.head_sha)return {sha:bundle.head_sha,tree:{sha:h('1',40)},parents:[{sha:packet.source_head_sha}]};
      if(path.startsWith('/pulls/11/files'))return [{filename:bundle.path,status:'modified',sha:receipt.base_blob_sha}];
      if(path.startsWith('/pulls?'))return [];
      if(path===ref(branch))return existing||draft?{ref:'refs/heads/'+branch,object:{type:'commit',sha:newHead}}:null;
    }
    if(method==='POST'){
      if(path==='/git/blobs')return {sha:candidateSha};
      if(path==='/git/trees')return {sha:h('2',40)};
      if(path==='/git/commits')return {sha:newHead,tree:{sha:body.tree},message:body.message,parents:body.parents.map(sha=>({sha}))};
      if(path==='/git/refs')return {ref:body.ref,object:{type:'commit',sha:body.sha}};
      if(path==='/pulls'){
        draft={number:12,state:'open',merged:false,draft:true,body:body.body,
          head:{ref:body.head,sha:newHead,repo:{full_name:repo}},base:{ref:body.base,sha:bundle.head_sha,repo:{full_name:repo}}};
        return draft;
      }
    }
    throw Error('unexpected '+method+' '+path);
  };
  return {api,calls,actions};
}
test('reviewed publication creates only a new stacked draft, with fresh checks before each write',async()=>{
  const {api,calls}=fakeApi();let reads=0;
  const result=await publishReviewedFollowup({authorization:approval(),staged,candidate,livePacket:()=>{reads++;return packet;}},api,()=>now);
  assert.equal(result.pr_number,12);assert.equal(result.release_authorized,false);
  assert.equal(result.full_ci_verified,false);assert.equal(reads,7);
  assert.deepEqual(calls.filter(c=>c.method==='POST').map(c=>c.path),['/git/blobs','/git/trees','/git/commits','/git/refs','/pulls']);
  assert.equal(calls.length,32);
});
test('stale failure, revoked live packet, existing branch and forged authorization cause no writes',async()=>{
  for(const [options,live,auth] of [[{stale:true},()=>packet,approval()],[{},()=>null,approval()],
    [{existing:true},()=>packet,approval()],[{},()=>packet,{...approval()}]]){
    const {api,calls}=fakeApi(options);
    await assert.rejects(publishReviewedFollowup({authorization:auth,staged,candidate,livePacket:live},api,()=>now));
    assert.equal(calls.filter(c=>c.method==='POST').length,0);
  }
});

test('reviewed followup refuses historical failures superseded by runs or attempts',async()=>{
  for(const flags of [{newRun:'pending'},{newRun:'green'},{pendingAttempt:true},{changedAttempt:true},
    {changedAttempt:true,greenAttempt:true},{missingJob:true},{wrongJob:true},{ambiguous:true},
    {listAmbiguous:true},{truncated:true},{truncatedJobs:true},{duplicate:true},{noScope:true}]){
    const f=fakeApi();Object.assign(f.actions.flags,flags);
    await assert.rejects(publishReviewedFollowup({authorization:approval(),staged,candidate,livePacket:()=>packet},f.api,()=>now),undefined,JSON.stringify(flags));
    assert.equal(f.calls.filter(c=>c.method==='POST').length,0,JSON.stringify(flags));
    assert.ok(f.calls.length<=32);
  }
});
test('reviewed followup guards every mutation and final result against a new applicable run',async()=>{
  for(let allowed=0;allowed<=5;allowed++){
    const f=fakeApi();
    const api=async(...args)=>{if(f.calls.filter(c=>c.method==='POST').length>=allowed)f.actions.flags.newRun='green';return f.api(...args);};
    await assert.rejects(publishReviewedFollowup({authorization:approval(),staged,candidate,livePacket:()=>packet},api,()=>now),/recorded_failure_not_current/);
    assert.equal(f.calls.filter(c=>c.method==='POST').length,allowed);
    assert.ok(f.calls.length<=32);
  }
});
test('reviewed followup accepts demonstrably distinct PR or event without increasing the request cap',async()=>{
  for(const flags of [{distinctPr:true},{distinctEvent:true}]){
    const f=fakeApi();Object.assign(f.actions.flags,flags);
    const result=await publishReviewedFollowup({authorization:approval(),staged,candidate,livePacket:()=>packet},f.api,()=>now);
    assert.equal(result.pr_number,12);assert.ok(f.calls.length<=32);
  }
});
