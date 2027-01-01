import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync} from 'node:crypto';
import {approvalReceipt,publishRepair,repairBranch,validatePublication,verifySignedPublication} from '../../ops/zev/publish-repair.mjs';
import {buildAttestation} from '../../ops/zev/run-cycle.mjs';
import {actionsFixture} from './fixtures/zev-actions.mjs';

const repo='MikeCy-com/Lefteria-FC-OS',base='a'.repeat(40),parentTree='b'.repeat(40),baseBlob='c'.repeat(40);
const tree='d'.repeat(40),commit='e'.repeat(40),patch='f'.repeat(64),path='backend/src/Foo.cs',baseBranch='feat/example';
const hash=(v,algorithm='sha256')=>createHash(algorithm).update(v).digest('hex');
const candidate=Buffer.from('before\nnew\nend\n');
const blob=hash(Buffer.concat([Buffer.from('blob '+candidate.length+'\0'),candidate]),'sha1');
const bundle={schema_version:1,repository:repo,head_sha:base,check_id:'2',path,start_line:2,
  original_lines:['old'],replacement_lines:['new'],error_codes:['CS0712']};
const receipt={schema_version:1,head_sha:base,check_id:'2',path,profile:'backend',image_id:'sha256:'+'1'.repeat(64),
  base_blob_sha:baseBlob,candidate_blob_sha:blob,patch_sha256:patch,source_entries:5,source_bytes:100,
  archive_bytes:10240,archive_sha256:'2'.repeat(64),state:'profile_passed',exit_code:0,container_removed:true,
  repository_modified:false,full_ci_verified:false,release_authorized:false};
const staged={schema_version:1,repository:repo,head_sha:base,check_id:'2',path,base_blob_sha:baseBlob,candidate_blob_sha:blob,
  base_sha256:'3'.repeat(64),candidate_sha256:hash(candidate),patch_sha256:patch,state:'patch_applied_untested',
  repository_modified:false,tests_executed:false,release_authorized:false};
const plan={bundle,receipt,staged,candidate,pullNumber:1078};
const branch=repairBranch(1078,bundle,receipt);
const ref=(name,sha)=>({ref:'refs/heads/'+name,object:{type:'commit',sha}});
const repoRef={full_name:repo};
const original=()=>({number:1078,state:'open',draft:true,head:{ref:baseBranch,sha:base,repo:repoRef},base:{ref:'main',repo:repoRef}});

function fake(){
  let branchCreated=false,draft=null,createdCommit=null;
  const calls=[];
  const flags={};
  const actions=actionsFixture({headSha:base,checkId:bundle.check_id,pullNumber:1078,headBranch:baseBranch});
  const api=async(method,url,body,optional404)=>{
    calls.push({method,url,body});
    if(method==='GET'){
      if(url==='/pulls/1078'){
        const p=original();
        if(flags.stale)p.head.sha='9'.repeat(40);
        if(flags.fork)p.head.repo={full_name:'other/repo'};
        if(flags.unsafeBase)p.head.ref='main';
        if(flags.staleAfterRef&&branchCreated)p.head.sha='9'.repeat(40);
        return p;
      }
      if(url==='/git/ref/heads/'+baseBranch)return ref(baseBranch,flags.advanced?'9'.repeat(40):base);
      if(url==='/check-runs/2')return {...actions.check,conclusion:flags.green?'success':'failure'};
      const action=actions.read(url);if(action!==undefined)return action;
      if(url==='/check-runs/2/annotations?per_page=5&page=1')return [{path,start_line:2,end_line:2,annotation_level:'failure',message:flags.wrongCode?'CS0103':'CS0712'}];
      if(url==='/git/commits/'+base)return {sha:base,tree:{sha:parentTree}};
      if(url==='/contents/'+path+'?ref='+base)return {path,type:'file',sha:flags.wrongBase?'8'.repeat(40):baseBlob};
      if(url.startsWith('/pulls?state=all&head=')){
        assert.equal(url,'/pulls?state=all&head='+encodeURIComponent('MikeCy-com:'+branch)+'&per_page=10');
        return draft?[draft]:[];
      }
      if(url==='/git/ref/heads/'+branch){
        if(!branchCreated){assert.equal(optional404,true);return null;}
        return ref(branch,commit);
      }
      if(url==='/git/commits/'+commit)return flags.wrongTree?{...createdCommit,tree:{sha:parentTree}}:createdCommit;
      if(url==='/pulls/1079')return draft;
    }
    if(method==='POST'){
      if(url==='/git/blobs'){
        assert.deepEqual(body,{content:candidate.toString('base64'),encoding:'base64'});
        return {sha:flags.wrongBlob?'7'.repeat(40):blob};
      }
      if(url==='/git/trees'){
        assert.deepEqual(body,{base_tree:parentTree,tree:[{path,mode:'100644',type:'blob',sha:blob}]});
        return {sha:tree,truncated:false};
      }
      if(url==='/git/commits'){
        assert.equal(body.tree,tree);assert.deepEqual(body.parents,[base]);
        createdCommit={sha:commit,tree:{sha:tree},parents:[{sha:base}],message:body.message};
        return createdCommit;
      }
      if(url==='/git/refs'){
        assert.deepEqual(body,{ref:'refs/heads/'+branch,sha:commit});branchCreated=true;
        return ref(branch,commit);
      }
      if(url==='/pulls'){
        assert.equal(body.head,branch);assert.equal(body.base,baseBranch);assert.equal(body.draft,true);
        assert.match(body.body,/not full CI or independent release approval/);
        draft={number:1079,state:'open',draft:!flags.notDraft,body:body.body,head:{ref:branch,sha:commit,repo:repoRef},
          base:{ref:baseBranch,sha:base,repo:repoRef}};
        return draft;
      }
    }
    throw new Error('unexpected fixture request '+method+' '+url);
  };
  return {api,calls,flags,actions,writes:()=>calls.filter(x=>x.method==='POST')};
}
test('publication binds independent receipt acknowledgement, exact candidate and successful limited profile',()=>{
  const bytes=Buffer.from(JSON.stringify(receipt));
  assert.deepEqual(approvalReceipt(bytes,hash(bytes)),receipt);
  assert.throws(()=>approvalReceipt(bytes,'0'.repeat(64)),/approval_digest_mismatch/);
  assert.throws(()=>approvalReceipt(Buffer.concat([bytes,Buffer.from('\n')]),hash(bytes)),/approval_digest_mismatch/);
  assert.equal(validatePublication(bundle,receipt,staged,candidate,1078).path,path);
  for(const bad of [{...receipt,state:'profile_failed'},{...receipt,exit_code:1},{...receipt,container_removed:false},
    {...receipt,release_authorized:true},{...receipt,full_ci_verified:true},{...receipt,repository_modified:true},
    {...receipt,profile:'frontend'},{...receipt,patch_sha256:'0'.repeat(64)},{...receipt,head_sha:'0'.repeat(40)},
    {...receipt,archive_bytes:1},{...receipt,image_id:'node:latest'},{...receipt,extra:true}]){
    assert.throws(()=>validatePublication(bundle,bad,staged,candidate,1078),/unverified_candidate/);
  }
  assert.throws(()=>validatePublication(bundle,receipt,staged,Buffer.from('tampered'),1078),/unverified_candidate/);
  assert.equal(branch,'fix/zev-repair/pr-1078-'+base.slice(0,12)+'-'+blob.slice(0,12));
});

test('publisher creates only one new branch and a stacked draft, then safely reuses them',async()=>{
  const f=fake(),r=await publishRepair(plan,f.api);
  assert.equal(r.pr_number,1079);assert.equal(r.pr_url,'https://github.com/'+repo+'/pull/1079');
  assert.equal(r.base_branch,baseBranch);assert.equal(r.head_sha,commit);
  assert.equal(r.full_ci_verified,false);assert.equal(r.release_authorized,false);
  assert.deepEqual(f.writes().map(x=>x.url),['/git/blobs','/git/trees','/git/commits','/git/refs','/pulls']);
  assert.equal(f.calls.length,32,'new publication uses the existing 32-request transport budget');
  const start=f.calls.length;
  assert.deepEqual(await publishRepair(plan,f.api),r);
  assert.deepEqual(f.calls.slice(start).filter(x=>x.method==='POST').map(x=>x.url),['/git/blobs','/git/trees']);
  f.flags.wrongTree=true;
  const again=f.calls.length;
  await assert.rejects(publishRepair(plan,f.api),/branch_commit_mismatch/);
  assert.ok(!f.calls.slice(again).some(x=>x.method==='POST'&&['/git/refs','/pulls'].includes(x.url)));
});

test('stale head, foreign fork, unsafe base, non-failure or mismatched evidence cannot create Git objects',async()=>{
  for(const flag of ['stale','fork','unsafeBase','advanced','green','wrongCode','wrongBase']){
    const f=fake();f.flags[flag]=true;
    await assert.rejects(publishRepair(plan,f.api));
    assert.deepEqual(f.writes(),[],flag);
  }
  const f=fake();
  await assert.rejects(publishRepair({...plan,receipt:{...receipt,state:'timed_out'}},f.api),/unverified_candidate/);
  assert.deepEqual(f.calls,[]);
});

test('a provider mismatch, concurrent base change or non-draft response is never reported as a successful publication',async()=>{
  const bad=fake();bad.flags.wrongBlob=true;
  await assert.rejects(publishRepair(plan,bad.api),/created_blob_mismatch/);
  assert.deepEqual(bad.writes().map(x=>x.url),['/git/blobs']);
  const stale=fake();stale.flags.staleAfterRef=true;
  await assert.rejects(publishRepair(plan,stale.api),/stale_or_unsupported_source_pr/);
  assert.ok(!stale.writes().some(x=>x.url==='/pulls'));
  const notDraft=fake();notDraft.flags.notDraft=true;
  await assert.rejects(publishRepair(plan,notDraft.api),/draft_pr_mismatch/);
  assert.ok(notDraft.writes().some(x=>x.url==='/pulls'));
  assert.ok(notDraft.calls.every(x=>['GET','POST'].includes(x.method)));
});

test('verified signed build evidence accompanies the stacked draft and prevents unsigned reuse',async()=>{
  const {privateKey,publicKey}=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  const der=publicKey.export({format:'der',type:'spki'}),now=new Date(),bundle_json=JSON.stringify(bundle)+'\n';
  const handoff={schema_version:1,cycle_id:'11111111-2222-4333-8444-555555555555',revision:2,
    bundle_sha256:hash(bundle_json),bundle_json};
  const receiptBytes=Buffer.from(JSON.stringify(receipt)+'\n');
  const {envelope}=buildAttestation(handoff,receiptBytes,now,privateKey);
  const att=Buffer.from(JSON.stringify(envelope,null,2)+'\n');
  const proof=verifySignedPublication(handoff,receiptBytes,att,der,hash(att),hash(der),now);
  const signedPlan={...plan,signedProof:proof},f=fake();
  const r=await publishRepair(signedPlan,f.api);
  assert.deepEqual(r.verified_build_evidence,proof.evidence);
  assert.equal(r.release_authorized,false);
  const draft=f.writes().find(c=>c.url==='/pulls').body;
  assert.ok(draft.body.includes('Signed runner evidence: '+JSON.stringify(proof.evidence)));
  assert.ok(!draft.body.includes(envelope.signature));
  assert.deepEqual(await publishRepair(signedPlan,f.api),r);
  const unsigned=fake();await publishRepair(plan,unsigned.api);
  const before=unsigned.writes().length;
  await assert.rejects(publishRepair(signedPlan,unsigned.api),/draft_signed_evidence_mismatch/);
  assert.equal(unsigned.writes().length,before);
  const forged=fake();
  await assert.rejects(publishRepair({...plan,signedProof:{...proof}},forged.api),/signed_publication_proof_required/);
  assert.deepEqual(forged.calls,[]);
});

test('current Actions attempt is mandatory even while the old failed check still exists',async()=>{
  for(const flags of [{newRun:'pending'},{newRun:'green'},{pendingAttempt:true},{changedAttempt:true},
    {changedAttempt:true,greenAttempt:true},{missingJob:true},{wrongJob:true},{ambiguous:true},
    {listAmbiguous:true},{truncated:true},{truncatedJobs:true},{duplicate:true},{noScope:true}]){
    const f=fake();Object.assign(f.actions.flags,flags);
    await assert.rejects(publishRepair(plan,f.api),undefined,JSON.stringify(flags));
    assert.equal(f.writes().length,0,JSON.stringify(flags));
  }
});
test('original publisher refuses supersession at every GitHub mutation boundary',async()=>{
  for(let allowed=0;allowed<=5;allowed++){
    const f=fake();
    const api=async(...args)=>{if(f.writes().length>=allowed)f.actions.flags.newRun='pending';return f.api(...args);};
    await assert.rejects(publishRepair(plan,api),/recorded_failure_not_current/);
    assert.equal(f.writes().length,allowed);
    assert.ok(f.calls.length<=32);
  }
});
test('an explicitly distinct PR or event does not supersede the source repair',async()=>{
  for(const flags of [{distinctPr:true},{distinctEvent:true}]){
    const f=fake();Object.assign(f.actions.flags,flags);
    assert.equal((await publishRepair(plan,f.api)).pr_number,1079);
    assert.ok(f.calls.length<=32);
  }
});
