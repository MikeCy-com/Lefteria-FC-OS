import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {createHash,generateKeyPairSync,sign,verify} from 'node:crypto';
import {chmodSync,existsSync,lstatSync,mkdirSync,mkdtempSync,readFileSync,rmSync,symlinkSync,writeFileSync} from 'node:fs';
import {dirname,join} from 'node:path';
import {fileURLToPath} from 'node:url';
import test from 'node:test';
import {prepareCandidate} from '../prepare-patch.mjs';
import {DOMAIN,buildAttestation,buildFollowupAttestation} from '../run-cycle.mjs';
import {verifySignedPublication} from '../publish-repair.mjs';
import {SOURCE_EVIDENCE_DOMAIN,SOURCE_EVIDENCE_SCOPE,createSourceEvidence,verifySourceEvidence} from '../source-evidence.mjs';

const repository='MikeCy-com/Lefteria-FC-OS';
const cli=fileURLToPath(new URL('../run-source-evidence.mjs',import.meta.url));
const hash=bytes=>createHash('sha256').update(bytes).digest('hex');
const blobHash=bytes=>createHash('sha1').update(Buffer.from('blob '+bytes.length+'\0')).update(bytes).digest('hex');
const pretty=value=>Buffer.from(JSON.stringify(value,null,2)+'\n');
const copy=value=>JSON.parse(JSON.stringify(value));
const realTools={verifierPath:process.env.ZEV_NATIVE_PATH,verifierSHA256:process.env.ZEV_NATIVE_SHA256,
  solverPath:process.env.ZEV_Z3_PATH,solverSHA256:process.env.ZEV_Z3_SHA256};
const configured=Object.values(realTools).every(value=>typeof value==='string'&&value.length>0);
const realOptions={skip:configured?false:'Set the four ZEV_NATIVE/ZEV_Z3 path and SHA-256 variables for real integration checks.'};
const sourceBytes=Buffer.from('package contract\n\nfunc Remaining(limit, used int64) int64 { return limit - used }\n');
const baseBytes=Buffer.from('export function budget(): number {\n  return "1";\n}\n');
const repairedPath='frontend/src/lib/Budget.ts';

function write(path,bytes,mode=0o600){
  mkdirSync(dirname(path),{recursive:true,mode:0o700});
  writeFileSync(path,bytes,{mode});
  chmodSync(path,mode);
}

function git(f,args,input){
  const result=spawnSync('git',['-c','core.hooksPath=/dev/null','-c','core.autocrlf=false',
    '-c','core.excludesFile=/dev/null','-c','protocol.allow=never','-C',f.repo,...args],{
    input,encoding:null,timeout:10000,maxBuffer:2*1024*1024,
    env:{PATH:process.env.PATH,HOME:f.root,LANG:'C',LC_ALL:'C',GIT_CONFIG_NOSYSTEM:'1',
      GIT_CONFIG_GLOBAL:'/dev/null',GIT_TERMINAL_PROMPT:'0',GIT_AUTHOR_NAME:'ZEV Fixture',
      GIT_AUTHOR_EMAIL:'fixture@example.test',GIT_COMMITTER_NAME:'ZEV Fixture',
      GIT_COMMITTER_EMAIL:'fixture@example.test',GIT_AUTHOR_DATE:'2026-01-01T00:00:00Z',
      GIT_COMMITTER_DATE:'2026-01-01T00:00:00Z'}});
  assert.ifError(result.error);
  assert.equal(result.status,0,'local Git fixture operation failed: '+args[0]+' '+result.stderr.toString('utf8'));
  return result.stdout;
}
const gitText=(f,args)=>git(f,args).toString('utf8').trim();

function fixture(t,options={}){
  const root=mkdtempSync('/tmp/zev-source-evidence-test-'),repo=join(root,'repo');
  t.after(()=>rmSync(root,{recursive:true,force:true}));
  mkdirSync(repo,{mode:0o700});
  const f={root,repo,sourcePath:'native/budget.go',contractPath:'native/budget.contract.json',
    source:Buffer.from(options.source??sourceBytes),base:Buffer.from(baseBytes),
    verifierPath:realTools.verifierPath,solverPath:realTools.solverPath};
  f.contract=options.contractBytes??pretty({schema_version:1,function:'Remaining',source_sha256:hash(f.source),
    requires:options.requires??'0 <= used && used <= limit',
    ensures:options.ensures??'result >= 0 && result + used == limit'});
  write(join(repo,repairedPath),f.base,0o644);
  write(join(repo,f.sourcePath),f.source,options.sourceMode??0o644);
  write(join(repo,f.contractPath),f.contract,options.contractMode??0o644);
  if(options.sourceSymlink){
    rmSync(join(repo,f.sourcePath));symlinkSync('../frontend/src/lib/Budget.ts',join(repo,f.sourcePath));
  }
  if(options.contractSymlink){
    rmSync(join(repo,f.contractPath));symlinkSync('budget.go',join(repo,f.contractPath));
  }
  git(f,['init','--initial-branch=main']);
  git(f,['remote','add','origin','https://github.com/'+repository+'.git']);
  git(f,['add','--all']);
  git(f,['commit','-m','Fixture: reviewed source and repair baseline']);
  f.baseCommit=gitText(f,['rev-parse','HEAD']);
  f.bundle={schema_version:1,repository,head_sha:f.baseCommit,check_id:'12345',path:repairedPath,
    start_line:2,original_lines:['  return "1";'],replacement_lines:['  return 1;'],error_codes:['TS2322']};
  f.prepared=prepareCandidate(f.base,f.bundle);
  write(join(repo,repairedPath),f.prepared.bytes,0o644);
  git(f,['add','--',repairedPath]);
  git(f,['commit','-m','Fixture: apply approved repair']);
  f.candidateCommit=gitText(f,['rev-parse','HEAD']);
  f.handoff={schema_version:1,cycle_id:'11111111-2222-4333-8444-555555555555',revision:options.revision??2,
    bundle_sha256:hash(JSON.stringify(f.bundle)),bundle_json:JSON.stringify(f.bundle)};
  f.buildKeys=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  f.evidenceKeys=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  f.buildPublicKeyDer=f.buildKeys.publicKey.export({format:'der',type:'spki'});
  f.evidencePublicKeyDer=f.evidenceKeys.publicKey.export({format:'der',type:'spki'});
  f.signingKeyPath=join(root,'evidence-private.pem');
  write(f.signingKeyPath,f.evidenceKeys.privateKey.export({format:'pem',type:'pkcs8'}));
  // This is a local v1 validation fixture, not evidence that Docker or a build ran.
  f.receipt={schema_version:1,head_sha:f.baseCommit,check_id:f.bundle.check_id,path:repairedPath,
    profile:'frontend',image_id:'sha256:'+hash('synthetic local validation image'),
    base_blob_sha:blobHash(f.base),candidate_blob_sha:blobHash(f.prepared.bytes),patch_sha256:hash(f.prepared.patch),
    source_entries:3,source_bytes:f.base.length+f.source.length+f.contract.length,
    archive_bytes:f.base.length+f.source.length+f.contract.length+10240,
    archive_sha256:hash('synthetic local validation archive'),state:'profile_passed',exit_code:0,
    container_removed:true,repository_modified:false,full_ci_verified:false,release_authorized:false};
  const now=Date.now();
  f.buildFinishedAt=options.buildFinishedAt??new Date(now-5000);
  f.buildReceiptBytes=pretty(f.receipt);
  f.buildAttestationBytes=pretty(buildAttestation(f.handoff,f.buildReceiptBytes,f.buildFinishedAt,f.buildKeys.privateKey).envelope);
  f.context={schema_version:1,repository,cycle_id:f.handoff.cycle_id,revision:f.handoff.revision,
    bundle_sha256:f.handoff.bundle_sha256,base_commit_sha:f.baseCommit,candidate_commit_sha:f.candidateCommit,
    build_attestation_sha256:hash(f.buildAttestationBytes),build_signer_sha256:hash(f.buildPublicKeyDer),
    source_path:f.sourcePath,contract_path:f.contractPath,contract_sha256:hash(f.contract),
    verifier_sha256:realTools.verifierSHA256,solver_sha256:realTools.solverSHA256,
    evidence_signer_sha256:hash(f.evidencePublicKeyDer),requested_at:new Date(now-1000).toISOString(),
    expires_at:new Date(now+480000).toISOString()};
  return f;
}

function inputs(f){
  return {repo:f.repo,context:f.context,handoff:f.handoff,buildReceiptBytes:f.buildReceiptBytes,
    buildAttestationBytes:f.buildAttestationBytes,buildPublicKeyDer:f.buildPublicKeyDer};
}
const create=(f,overrides={})=>createSourceEvidence({...inputs(f),verifierPath:f.verifierPath,
  solverPath:f.solverPath,signingKeyPath:f.signingKeyPath,...overrides});
const verifyPacket=(f,packet,overrides={})=>verifySourceEvidence({...inputs(f),packetBytes:pretty(packet),
  evidencePublicKeyDer:f.evidencePublicKeyDer,...overrides});
const refused=(operation,message)=>assert.rejects(async()=>operation(),{name:'Error'},message);

function resignBuild(f,mutate,{domain=DOMAIN,key=f.buildKeys.privateKey}={}){
  const envelope=JSON.parse(f.buildAttestationBytes.toString('utf8'));
  const payload=JSON.parse(envelope.payload);mutate(payload);
  envelope.payload=JSON.stringify(payload);
  envelope.signature=sign('sha256',Buffer.from(domain+envelope.payload),{key,dsaEncoding:'ieee-p1363'}).toString('base64');
  f.buildAttestationBytes=pretty(envelope);
  f.context.build_attestation_sha256=hash(f.buildAttestationBytes);
}
function resignPacket(f,packet,mutate,{domain=SOURCE_EVIDENCE_DOMAIN,key=f.evidenceKeys.privateKey}={}){
  const next=copy(packet),payload=JSON.parse(next.envelope.payload);mutate(payload,next);
  next.envelope.payload=JSON.stringify(payload);
  next.envelope.signature=sign('sha256',Buffer.from(domain+next.envelope.payload),{key,dsaEncoding:'ieee-p1363'}).toString('base64');
  return next;
}
function refreshBuild(f){
  f.buildReceiptBytes=pretty(f.receipt);
  f.buildAttestationBytes=pretty(buildAttestation(f.handoff,f.buildReceiptBytes,f.buildFinishedAt,f.buildKeys.privateKey).envelope);
  f.context.build_attestation_sha256=hash(f.buildAttestationBytes);
}
function candidateTree(f,edit,{parents=[f.baseCommit],message='Fixture: altered candidate'}={}){
  git(f,['reset','--hard',f.candidateCommit]);edit(f);
  git(f,['add','--all']);
  const tree=gitText(f,['write-tree']);
  const commit=gitText(f,['commit-tree',tree,...parents.flatMap(parent=>['-p',parent]),'-m',message]);
  f.context.candidate_commit_sha=commit;
  return commit;
}

test('real verifier and solver configuration is explicit and independently pinned',()=>{
  if(process.env.ZEV_REQUIRE_REAL_SOLVER==='1'||Object.values(realTools).some(Boolean)){
    assert.ok(configured,'Real sidecar tests require all four ZEV_NATIVE_PATH/ZEV_NATIVE_SHA256/ZEV_Z3_PATH/ZEV_Z3_SHA256 variables.');
    for(const [path,digest] of [[realTools.verifierPath,realTools.verifierSHA256],[realTools.solverPath,realTools.solverSHA256]]){
      assert.match(path,/^\//);assert.match(digest,/^[0-9a-f]{64}$/);
      assert.ok(lstatSync(path).isFile());assert.ok(lstatSync(path).mode&0o111);
      assert.equal(hash(readFileSync(path)),digest,'Configured executable differs from its independently supplied pin.');
    }
  }
});

test('real native verification signs a source-only sidecar bound to the exact candidate',realOptions,async t=>{
  const f=fixture(t),before=git(f,['status','--porcelain=v1','-z']),packet=await create(f);
  assert.deepEqual(Object.keys(packet),['schema_version','native_receipt_json','envelope']);
  assert.equal(packet.schema_version,1);
  const native=JSON.parse(packet.native_receipt_json),payload=JSON.parse(packet.envelope.payload);
  assert.equal(packet.native_receipt_json,pretty(native).toString('utf8'));
  assert.equal(native.status,'solver_checked');
  assert.deepEqual(native.solver_results,['sat','unsat','unsat']);
  assert.equal(native.source_sha256,hash(f.source));assert.equal(native.contract_sha256,hash(f.contract));
  assert.equal(native.verifier_binary_sha256,realTools.verifierSHA256);assert.equal(native.solver_sha256,realTools.solverSHA256);
  assert.equal(native.evidence_kind,'unsigned_local_solver_observation');assert.equal(native.release_authorized,false);
  assert.ok(verify('sha256',Buffer.from(SOURCE_EVIDENCE_DOMAIN+packet.envelope.payload),
    {key:f.evidenceKeys.publicKey,dsaEncoding:'ieee-p1363'},Buffer.from(packet.envelope.signature,'base64')));
  assert.equal(payload.candidate_commit_sha,f.candidateCommit);
  assert.equal(payload.candidate_tree_sha,gitText(f,['rev-parse',f.candidateCommit+'^{tree}']));
  assert.equal(payload.artifact_git_blob_sha,blobHash(f.prepared.bytes));
  assert.equal(payload.artifact_sha256,hash(f.prepared.bytes));
  assert.equal(payload.source_blob_sha,blobHash(f.source));assert.equal(payload.source_sha256,hash(f.source));
  assert.equal(payload.contract_blob_sha,blobHash(f.contract));assert.equal(payload.contract_sha256,hash(f.contract));
  assert.equal(payload.native_receipt_sha256,hash(packet.native_receipt_json));
  assert.equal(payload.build_receipt_sha256,hash(f.buildReceiptBytes));
  assert.equal(payload.build_attestation_sha256,hash(f.buildAttestationBytes));
  assert.equal(payload.repaired_path,repairedPath);assert.equal(payload.source_path,f.sourcePath);
  assert.notEqual(payload.source_path,payload.repaired_path);
  assert.equal(payload.artifact_kind,'source_blob');assert.equal(payload.scope,SOURCE_EVIDENCE_SCOPE);
  for(const field of ['repaired_source_verified','compiled_artifact_verified','release_authorized'])assert.equal(payload[field],false);
  const result=await verifyPacket(f,packet);
  assert.equal(result.status,'source_evidence_verified');assert.equal(result.candidate_commit_sha,f.candidateCommit);
  assert.equal(result.source_path,f.sourcePath);assert.equal(result.repaired_path,repairedPath);
  assert.equal(result.artifact_kind,'source_blob');assert.equal(result.scope,SOURCE_EVIDENCE_SCOPE);
  assert.equal(result.evidence_sha256,hash(pretty(packet)));
  for(const field of ['repaired_source_verified','compiled_artifact_verified','release_authorized'])assert.equal(result[field],false);
  assert.ok(git(f,['status','--porcelain=v1','-z']).equals(before));
  assert.equal(gitText(f,['rev-parse','HEAD']),f.candidateCommit);
});

test('immutable Git objects are used even when working files and replacement refs disagree',realOptions,async t=>{
  const f=fixture(t);
  const other=candidateTree(f,()=>write(join(f.repo,repairedPath),'unapproved worktree contents\n',0o644));
  f.context.candidate_commit_sha=f.candidateCommit;
  git(f,['replace',f.candidateCommit,other]);
  write(join(f.repo,f.sourcePath),'not valid Go and must never be read\n',0o644);
  write(join(f.repo,f.contractPath),'not JSON and must never be read\n',0o644);
  const dirty=git(f,['status','--porcelain=v1','-z']);
  const packet=await create(f),payload=JSON.parse(packet.envelope.payload);
  assert.equal(payload.source_sha256,hash(f.source));assert.equal(payload.contract_sha256,hash(f.contract));
  assert.equal(payload.artifact_git_blob_sha,blobHash(f.prepared.bytes));
  assert.equal((await verifyPacket(f,packet)).status,'source_evidence_verified');
  assert.ok(git(f,['status','--porcelain=v1','-z']).equals(dirty),'Evidence collection changed the dirty working tree.');
});

test('the candidate has exactly the approved parent, file delta, mode, bytes and patch',realOptions,async t=>{
  const cases=[
    ['base commit instead of candidate',f=>{f.context.candidate_commit_sha=f.baseCommit;}],
    ['unrelated single parent',f=>{
      const parent=gitText(f,['commit-tree',gitText(f,['rev-parse',f.baseCommit+'^{tree}']),'-m','Fixture: unrelated parent']);
      candidateTree(f,()=>{},{parents:[parent]});
    }],
    ['merge with an additional parent',f=>{
      const parent=gitText(f,['commit-tree',gitText(f,['rev-parse',f.baseCommit+'^{tree}']),'-m','Fixture: additional parent']);
      candidateTree(f,()=>{},{parents:[f.baseCommit,parent]});
    }],
    ['additional changed path',f=>candidateTree(f,()=>write(join(f.repo,'extra.txt'),'outside the approved patch\n',0o644))],
    ['executable repaired file',f=>candidateTree(f,()=>{
      chmodSync(join(f.repo,repairedPath),0o755);git(f,['update-index','--chmod=+x','--',repairedPath]);
    })],
    ['different candidate blob',f=>candidateTree(f,()=>write(join(f.repo,repairedPath),'export const budget = 2;\n',0o644))],
    ['signed different blob still disagrees with prepareCandidate',f=>{
      const bytes=Buffer.from('export function budget(): number {\n  return 2;\n}\n');
      candidateTree(f,()=>write(join(f.repo,repairedPath),bytes,0o644));
      f.receipt.candidate_blob_sha=blobHash(bytes);refreshBuild(f);
    }],
    ['signed wrong patch digest',f=>{f.receipt.patch_sha256=hash('different patch');refreshBuild(f);}],
    ['changed source in addition to the repair',f=>candidateTree(f,()=>write(join(f.repo,f.sourcePath),
      Buffer.concat([f.source,Buffer.from('// changed after the approved baseline\n')]),0o644))],
    ['changed contract in addition to the repair',f=>candidateTree(f,()=>write(join(f.repo,f.contractPath),
      Buffer.concat([f.contract,Buffer.from('\n')]),0o644))]
  ];
  for(const [name,mutate] of cases)await t.test(name,async st=>{
    const f=fixture(st);mutate(f);await refused(()=>create(f),name);
  });
});

test('source and contract objects must be bounded regular Git files with an approved contract hash',realOptions,async t=>{
  const cases=[
    ['executable source',{sourceMode:0o755}],['executable contract',{contractMode:0o755}],
    ['symlink source',{sourceSymlink:true}],['symlink contract',{contractSymlink:true}],
    ['oversized source',{source:Buffer.concat([sourceBytes,Buffer.from('//'+ 'x'.repeat(65536)+'\n')])}],
    ['oversized contract',{contractBytes:Buffer.alloc(16385,0x20)}]
  ];
  for(const [name,options] of cases)await t.test(name,async st=>{
    const f=fixture(st,options);await refused(()=>create(f),name);
  });
  await t.test('independent contract pin',async st=>{
    const f=fixture(st);f.context.contract_sha256=hash('a different reviewed contract');
    await refused(()=>create(f));
  });
});

test('context shape, identity and path boundaries fail closed',realOptions,async t=>{
  const f=fixture(t);
  const cases=[
    ['unknown member',c=>{c.release_authorized=true;}],['missing member',c=>{delete c.contract_sha256;}],
    ['null member',c=>{c.contract_sha256=null;}],['unsupported schema',c=>{c.schema_version=2;}],
    ['different repository',c=>{c.repository='different-owner/Lefteria-FC-OS';}],
    ['zero cycle',c=>{c.cycle_id='00000000-0000-0000-0000-000000000000';}],
    ['unsupported revision',c=>{c.revision=3;}],
    ['uppercase digest',c=>{c.verifier_sha256=c.verifier_sha256.toUpperCase();}],
    ['uppercase Git identity',c=>{c.candidate_commit_sha=c.candidate_commit_sha.toUpperCase();}],
    ['source traversal',c=>{c.source_path='../native/budget.go';}],
    ['contract traversal',c=>{c.contract_path='native/../native/budget.contract.json';}],
    ['absolute source',c=>{c.source_path='/native/budget.go';}],
    ['Git metadata source',c=>{c.source_path='.git/budget.go';}],
    ['non-Go source',c=>{c.source_path=repairedPath;}],
    ['embedded NUL path',c=>{c.contract_path='native/\0budget.json';}],
    ['different active cycle',c=>{c.cycle_id='aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';}],
    ['different active revision',c=>{c.revision=5;}],
    ['different active bundle',c=>{c.bundle_sha256=hash('a different bundle');}]
  ];
  for(const [name,mutate] of cases)await t.test(name,async()=>{
    const context=copy(f.context);mutate(context);await refused(()=>create(f,{context}),name);
  });
  await t.test('null context',async()=>{await refused(()=>create(f,{context:null}));});
});

test('approved v1 build evidence is required and bound to this cycle',realOptions,async t=>{
  const original=fixture(t);
  const cases=[
    ['receipt bytes changed',f=>{f.buildReceiptBytes=Buffer.concat([f.buildReceiptBytes,Buffer.from('\n')]);}],
    ['attestation approval hash changed',f=>{f.context.build_attestation_sha256=hash('unapproved attestation');}],
    ['signature altered',f=>{
      const envelope=JSON.parse(f.buildAttestationBytes.toString('utf8')),bytes=Buffer.from(envelope.signature,'base64');
      bytes[0]^=1;envelope.signature=bytes.toString('base64');f.buildAttestationBytes=pretty(envelope);
      f.context.build_attestation_sha256=hash(f.buildAttestationBytes);
    }],
    ['unapproved build signer',f=>{f.buildPublicKeyDer=f.evidencePublicKeyDer;}],
    ['different pinned build signer cannot verify the signature',f=>{
      f.buildPublicKeyDer=f.evidencePublicKeyDer;f.context.build_signer_sha256=hash(f.buildPublicKeyDer);
    }],
    ['followup domain cannot replace build domain',f=>{
      f.buildAttestationBytes=pretty(buildFollowupAttestation(f.handoff,f.buildReceiptBytes,f.buildFinishedAt,f.buildKeys.privateKey).envelope);
      f.context.build_attestation_sha256=hash(f.buildAttestationBytes);
    }],
    ['signed different cycle',f=>resignBuild(f,p=>{p.cycle_id='aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';})],
    ['signed different revision',f=>resignBuild(f,p=>{p.revision=5;})],
    ['signed different bundle',f=>resignBuild(f,p=>{p.bundle_sha256=hash('different bundle');})],
    ['failed build profile',f=>{f.receipt.state='profile_failed';f.receipt.exit_code=1;refreshBuild(f);}],
    ['signed build authority escalation',f=>{
      f.receipt.release_authorized=true;f.buildReceiptBytes=pretty(f.receipt);
      resignBuild(f,p=>{p.release_authorized=true;p.receipt_sha256=hash(f.buildReceiptBytes);});
    }],
    ['old build observation',f=>{f.buildFinishedAt=new Date(Date.now()-86401000);refreshBuild(f);}],
    ['future build observation',f=>{f.buildFinishedAt=new Date(Date.now()+30000);refreshBuild(f);}]
  ];
  for(const [name,mutate] of cases)await t.test(name,async()=>{
    const f={...original,context:copy(original.context),receipt:copy(original.receipt)};
    mutate(f);await refused(()=>create(f),name);
  });
});

test('real mathematical failures never produce a signed sidecar',realOptions,async t=>{
  const cases=[
    ['postcondition counterexample',{ensures:'result < 0'}],
    ['vacuous precondition',{requires:'used < used',ensures:'true'}],
    ['possible int64 overflow',{requires:'true',ensures:'result == limit - used'}],
    ['unsupported source expression',{source:Buffer.from('package contract\nfunc Remaining(limit, used int64) int64 { return limit * used }\n')}],
    ['source hash mismatch inside contract',{contractBytes:pretty({schema_version:1,function:'Remaining',
      source_sha256:hash('different source'),requires:'true',ensures:'true'})}]
  ];
  for(const [name,options] of cases)await t.test(name,async st=>{
    const f=fixture(st,options);await refused(()=>create(f),name);
  });
});

function executable(f,name,body){
  const path=join(f.root,name+'.mjs');
  write(path,'#!'+process.execPath+'\n'+body+'\n',0o700);
  return {path,sha256:hash(readFileSync(path))};
}

test('native and solver executable identities cannot be substituted',realOptions,async t=>{
  const f=fixture(t);
  await t.test('wrong native pin',async()=>{
    await refused(()=>create(f,{context:{...f.context,verifier_sha256:hash('wrong verifier')}}));
  });
  await t.test('wrong solver pin',async()=>{
    await refused(()=>create(f,{context:{...f.context,solver_sha256:hash('wrong solver')}}));
  });
  await t.test('relative native path',async()=>{await refused(()=>create(f,{verifierPath:'zev-native'}));});
  await t.test('relative solver path',async()=>{await refused(()=>create(f,{solverPath:'z3'}));});
  await t.test('native symlink',async()=>{
    const path=join(f.root,'linked-native');symlinkSync(f.verifierPath,path);
    await refused(()=>create(f,{verifierPath:path}));
  });
  await t.test('solver symlink',async()=>{
    const path=join(f.root,'linked-solver');symlinkSync(f.solverPath,path);
    await refused(()=>create(f,{solverPath:path}));
  });
  await t.test('nonexecutable native file',async()=>{
    const helper=executable(f,'nonexecutable','process.exit(1);');chmodSync(helper.path,0o600);
    await refused(()=>create(f,{verifierPath:helper.path,context:{...f.context,verifier_sha256:helper.sha256}}));
  });
});

test('pinned native helper failures propagate without signing or exposing diagnostics',realOptions,async t=>{
  const f=fixture(t),actualPacket=await create(f),native=JSON.parse(actualPacket.native_receipt_json);
  // These trusted helpers exercise failure handling only. They are never used as mathematical evidence.
  const cases=[
    ['nonzero exit','process.exit(7);'],
    ['malformed stdout','process.stdout.write("not JSON\\n");'],
    ['empty stdout','process.exit(0);'],
    ['diagnostic output','process.stderr.write("private-fixture-diagnostic\\n");process.exit(0);'],
    ['nonpassing receipt','receipt.status="postcondition_violated";emit();'],
    ['inconclusive receipt','receipt.status="inconclusive";receipt.solver_results=["sat","unknown","unsat"];emit();'],
    ['wrong transcript shape','receipt.solver_results=["unsat"];emit();'],
    ['scope escalation','receipt.release_authorized=true;emit();'],
    ['unknown receipt field','receipt.extra=true;emit();'],
    ['output cap','process.stdout.write("x".repeat(20000));setTimeout(()=>{},30000);',6000],
    ['process timeout','setTimeout(()=>{},30000);',11000]
  ];
  for(const [name,body,maxElapsed] of cases)await t.test(name,async()=>{
    const marker=join(f.root,'native-'+name.replaceAll(' ','-')+'.called');
    const helper=executable(f,'native-'+name.replaceAll(' ','-'),
      'import {readFileSync,writeFileSync} from "node:fs";\n'+
      'import {createHash} from "node:crypto";\nimport {fileURLToPath} from "node:url";\n'+
      'writeFileSync('+JSON.stringify(marker)+',"invoked");\n'+
      'const receipt='+JSON.stringify(native)+';\n'+
      'receipt.verifier_binary_sha256=createHash("sha256").update(readFileSync(fileURLToPath(import.meta.url))).digest("hex");\n'+
      'const emit=()=>process.stdout.write(JSON.stringify(receipt,null,2)+"\\n");\n'+body);
    const started=performance.now();let error;
    try{await create(f,{verifierPath:helper.path,context:{...f.context,verifier_sha256:helper.sha256}});}catch(e){error=e;}
    const elapsed=performance.now()-started;
    assert.ok(error instanceof Error,'A failed native helper produced a packet.');
    assert.ok(existsSync(marker),'The pinned helper was not actually invoked.');
    assert.ok(!error.message.includes('private-fixture-diagnostic'),'Raw native diagnostics leaked into the public error.');
    if(maxElapsed!==undefined)assert.ok(elapsed<maxElapsed,'Native helper exceeded its outer process bound: '+elapsed+'ms');
  });
  await t.test('failed native execution precedes private key parsing',async()=>{
    const marker=join(f.root,'before-key.called'),badKey=join(f.root,'invalid-private.pem');
    write(badKey,'deliberately invalid PEM\n');
    const helper=executable(f,'before-key','import {writeFileSync} from "node:fs";\n'+
      'writeFileSync('+JSON.stringify(marker)+',"invoked");process.exit(9);');
    await refused(()=>create(f,{verifierPath:helper.path,context:{...f.context,verifier_sha256:helper.sha256},signingKeyPath:badKey}));
    assert.ok(existsSync(marker),'Private key parsing blocked the required native attempt.');
  });
});

test('real native execution propagates pinned solver failures to the outer sidecar API',realOptions,async t=>{
  const f=fixture(t);
  const cases=[['nonzero','process.exit(6);'],['malformed','process.stdout.write("unrecognized\\n");'],
    ['unknown','process.stdout.write("sat\\nunknown\\nunsat\\n");']];
  for(const [name,body] of cases)await t.test(name,async()=>{
    const marker=join(f.root,'solver-'+name+'.called');
    const helper=executable(f,'solver-'+name,'import {writeFileSync} from "node:fs";\n'+
      'writeFileSync('+JSON.stringify(marker)+',"invoked");\n'+body);
    await refused(()=>create(f,{solverPath:helper.path,context:{...f.context,solver_sha256:helper.sha256}}));
    assert.ok(existsSync(marker),'The actual native verifier did not invoke the pinned solver failure fixture.');
  });
});

test('source contexts and signed evidence are fresh within a bounded approval window',realOptions,async t=>{
  const f=fixture(t),packet=await create(f),clock=Date.now();
  const contextCases=[
    ['expired context',c=>{c.requested_at=new Date(clock-120000).toISOString();c.expires_at=new Date(clock-1).toISOString();}],
    ['future context',c=>{c.requested_at=new Date(clock+30000).toISOString();}],
    ['window over ten minutes',c=>{c.expires_at=new Date(Date.parse(c.requested_at)+600001).toISOString();}],
    ['empty validity window',c=>{c.expires_at=c.requested_at;}],
    ['noncanonical ISO time',c=>{c.requested_at=c.requested_at.replace('Z','+00:00');}]
  ];
  for(const [name,mutate] of contextCases)await t.test(name,async()=>{
    const context=copy(f.context);mutate(context);await refused(()=>create(f,{context}));
    await refused(()=>verifyPacket(f,packet,{context}));
  });
  await t.test('expiry is exclusive',async()=>{
    await refused(()=>verifyPacket(f,packet,{now:new Date(f.context.expires_at)}));
  });
  await t.test('verification cannot precede request',async()=>{
    await refused(()=>verifyPacket(f,packet,{now:new Date(Date.parse(f.context.requested_at)-1)}));
  });
  const evidenceCases=[
    ['observation before approval',p=>{p.started_at=new Date(Date.parse(f.context.requested_at)-1).toISOString();}],
    ['finish before start',p=>{p.finished_at=new Date(Date.parse(p.started_at)-1).toISOString();}],
    ['future signed observation',p=>{p.finished_at=new Date(Date.now()+30000).toISOString();}],
    ['changed expiry',p=>{p.expires_at=new Date(Date.parse(f.context.expires_at)+1).toISOString();}],
    ['noncanonical observation time',p=>{p.started_at=p.started_at.replace('Z','+00:00');}]
  ];
  for(const [name,mutate] of evidenceCases)await t.test(name,async()=>{
    await refused(()=>verifyPacket(f,resignPacket(f,packet,mutate)),name);
  });
});

test('packet signatures, signer approval and canonical JSON cannot be bypassed',realOptions,async t=>{
  const f=fixture(t),packet=await create(f);
  const byteCases=[
    ['minified packet',Buffer.from(JSON.stringify(packet))],
    ['trailing bytes',Buffer.concat([pretty(packet),Buffer.from('{}\n')])],
    ['duplicate member',Buffer.from(pretty(packet).toString('utf8').replace('"schema_version": 1,','"schema_version": 1,\n  "schema_version": 1,'))],
    ['invalid UTF-8',Buffer.concat([pretty(packet),Buffer.from([0xff])])],
    ['oversized packet',Buffer.alloc(65537,0x20)]
  ];
  for(const [name,packetBytes] of byteCases)await t.test(name,async()=>{
    await refused(()=>verifyPacket(f,packet,{packetBytes}),name);
  });
  const packetCases=[
    ['unknown packet field',p=>{p.authorized=true;}],['null receipt',p=>{p.native_receipt_json=null;}],
    ['missing envelope',p=>{delete p.envelope;}],['unknown envelope field',p=>{p.envelope.key='unapproved';}],
    ['bad signature',p=>{const bytes=Buffer.from(p.envelope.signature,'base64');bytes[0]^=1;p.envelope.signature=bytes.toString('base64');}],
    ['noncanonical signature',p=>{p.envelope.signature=p.envelope.signature.slice(0,-1)+' ';}]
  ];
  for(const [name,mutate] of packetCases)await t.test(name,async()=>{
    const changed=copy(packet);mutate(changed);await refused(()=>verifyPacket(f,changed),name);
  });
  await t.test('unapproved evidence public key',async()=>{
    await refused(()=>verifyPacket(f,packet,{evidencePublicKeyDer:f.buildPublicKeyDer}));
  });
  await t.test('signature under another approved-looking key',async()=>{
    const changed=resignPacket(f,packet,()=>{},{key:f.buildKeys.privateKey});
    await refused(()=>verifyPacket(f,changed));
  });
  await t.test('build domain cannot substitute for source domain',async()=>{
    await refused(()=>verifyPacket(f,resignPacket(f,packet,()=>{},{domain:DOMAIN})));
  });
});

test('valid source signatures cannot escalate coverage or change their bound identities',realOptions,async t=>{
  const f=fixture(t),packet=await create(f);
  const mutations=[
    ['release authority',p=>{p.release_authorized=true;}],
    ['compiled coverage',p=>{p.compiled_artifact_verified=true;}],
    ['repair coverage',p=>{p.repaired_source_verified=true;}],
    ['compiled artifact kind',p=>{p.artifact_kind='compiled_artifact';}],
    ['broader proof scope',p=>{p.scope='all_source_and_compiled_output';}],
    ['repaired path as source coverage',p=>{p.source_path=repairedPath;}],
    ['different candidate commit',p=>{p.candidate_commit_sha=f.baseCommit;}],
    ['different source blob',p=>{p.source_blob_sha='0'.repeat(40);}],
    ['different repair blob',p=>{p.artifact_git_blob_sha='0'.repeat(40);}],
    ['different contract pin',p=>{p.contract_sha256=hash('different contract');}],
    ['different build receipt',p=>{p.build_receipt_sha256=hash('different receipt');}],
    ['different context approval',p=>{p.context_sha256=hash('different context');}],
    ['different cycle',p=>{p.cycle_id='aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';}],
    ['different bundle',p=>{p.bundle_sha256=hash('different bundle');}],
    ['different revision',p=>{p.revision=5;}],
    ['unknown payload field',p=>{p.additional_authority=true;}]
  ];
  for(const [name,mutate] of mutations)await t.test(name,async()=>{
    await refused(()=>verifyPacket(f,resignPacket(f,packet,mutate)),name);
  });
  const nativeMutations=[
    ['failed status',r=>{r.status='postcondition_violated';}],
    ['vacuous transcript',r=>{r.solver_results=['unsat','unsat','unsat'];}],
    ['wrong solver identity',r=>{r.solver_sha256=hash('different solver');}],
    ['wrong verifier identity',r=>{r.verifier_binary_sha256=hash('different native');}],
    ['wrong source identity',r=>{r.source_sha256=hash('different source');}],
    ['wrong contract identity',r=>{r.contract_sha256=hash('different contract');}],
    ['native release escalation',r=>{r.release_authorized=true;}]
  ];
  for(const [name,mutate] of nativeMutations)await t.test(name,async()=>{
    const changed=resignPacket(f,packet,(p,next)=>{
      const native=JSON.parse(next.native_receipt_json);mutate(native);
      next.native_receipt_json=pretty(native).toString('utf8');p.native_receipt_sha256=hash(next.native_receipt_json);
    });
    await refused(()=>verifyPacket(f,changed),name);
  });
});

test('the sidecar preserves v1 build compatibility and cannot impersonate a v1 build',realOptions,async t=>{
  const f=fixture(t,{revision:5}),buildBytes=Buffer.from(f.buildAttestationBytes),receiptBytes=Buffer.from(f.buildReceiptBytes);
  const checkBuild=()=>verifySignedPublication(f.handoff,f.buildReceiptBytes,f.buildAttestationBytes,f.buildPublicKeyDer,
    f.context.build_attestation_sha256,f.context.build_signer_sha256);
  assert.equal(checkBuild().receipt.state,'profile_passed');
  const packet=await create(f);assert.equal((await verifyPacket(f,packet)).status,'source_evidence_verified');
  assert.equal(JSON.parse(packet.envelope.payload).revision,5);
  assert.equal(checkBuild().receipt.state,'profile_passed');
  assert.ok(f.buildAttestationBytes.equals(buildBytes));assert.ok(f.buildReceiptBytes.equals(receiptBytes));
  for(const bytes of [pretty(packet),pretty(packet.envelope)])await refused(()=>verifySignedPublication(
    f.handoff,f.buildReceiptBytes,bytes,f.evidencePublicKeyDer,hash(bytes),hash(f.evidencePublicKeyDer)));
  const rebranded=resignPacket(f,packet,()=>{},{domain:DOMAIN}),bytes=pretty(rebranded.envelope);
  await refused(()=>verifySignedPublication(f.handoff,f.buildReceiptBytes,bytes,f.evidencePublicKeyDer,hash(bytes),hash(f.evidencePublicKeyDer)));
});

test('creation rechecks expiry and clock progression after real native work',realOptions,async t=>{
  for(const kind of ['build expires during verification','context expires during verification','clock moves backward']){
    await t.test(kind,st=>{
      const f=fixture(st),RealDate=globalThis.Date,start=RealDate.now();
      f.context.requested_at=new RealDate(start-1000).toISOString();
      f.context.expires_at=new RealDate(start+480000).toISOString();
      let finish=start+1000;
      if(kind==='build expires during verification'){
        f.buildFinishedAt=new RealDate(start-86400000+500);refreshBuild(f);
      }else if(kind==='context expires during verification'){
        f.context.expires_at=new RealDate(start+500).toISOString();
      }else finish=start-1;
      let emptyConstructors=0;
      // Test-only wall-clock control. The production API and CLI accept no creation-time override.
      class ControlledDate extends RealDate{
        constructor(...args){super(...(args.length?args:[emptyConstructors++===0?start:finish]));}
        static now(){return emptyConstructors===0?start:finish;}
      }
      globalThis.Date=ControlledDate;
      try{assert.throws(()=>create(f),Error,'An observation outside its valid completion window was signed.');}
      finally{globalThis.Date=RealDate;}
      assert.ok(emptyConstructors>=2,'The test did not reach the post-native completion clock.');
    });
  }
});

test('creation requires the approved private P256 signing key in a private regular file',realOptions,async t=>{
  const f=fixture(t);
  await t.test('publicly readable key',async()=>{
    const path=join(f.root,'public-readable.pem');write(path,readFileSync(f.signingKeyPath),0o644);
    await refused(()=>create(f,{signingKeyPath:path}));
  });
  await t.test('symlink private key',async()=>{
    const path=join(f.root,'symlink-private.pem');symlinkSync(f.signingKeyPath,path);
    await refused(()=>create(f,{signingKeyPath:path}));
  });
  await t.test('different P256 signer',async()=>{
    const path=join(f.root,'other-private.pem');write(path,f.buildKeys.privateKey.export({format:'pem',type:'pkcs8'}));
    await refused(()=>create(f,{signingKeyPath:path}));
  });
  await t.test('P384 signer even with matching approval digest',async()=>{
    const keys=generateKeyPairSync('ec',{namedCurve:'secp384r1'}),path=join(f.root,'p384-private.pem');
    write(path,keys.privateKey.export({format:'pem',type:'pkcs8'}));
    await refused(()=>create(f,{signingKeyPath:path,context:{...f.context,
      evidence_signer_sha256:hash(keys.publicKey.export({format:'der',type:'spki'}))}}));
  });
});

function cliInputs(f){
  const files={context:join(f.root,'context.json'),handoff:join(f.root,'handoff.json'),
    receipt:join(f.root,'build-receipt.json'),attestation:join(f.root,'build-attestation.json'),
    buildKey:join(f.root,'build-public.der'),evidenceKey:join(f.root,'evidence-public.der'),output:join(f.root,'source-evidence.json')};
  write(files.context,pretty(f.context));write(files.handoff,pretty(f.handoff));
  write(files.receipt,f.buildReceiptBytes);write(files.attestation,f.buildAttestationBytes);
  write(files.buildKey,f.buildPublicKeyDer);write(files.evidenceKey,f.evidencePublicKeyDer);
  return files;
}
function invokeCLI(f,files,operation,tail){
  const args=[cli,operation,f.repo,files.context,files.handoff,files.receipt,files.attestation,files.buildKey,
    ...(tail??(operation==='--create'?[f.verifierPath,f.solverPath,f.signingKeyPath,files.output]:[files.output,files.evidenceKey]))];
  return spawnSync(process.execPath,args,{cwd:f.root,encoding:'utf8',timeout:15000,maxBuffer:256*1024,
    env:{PATH:process.env.PATH,HOME:f.root,LANG:'C',LC_ALL:'C'}});
}

test('CLI creates and verifies a canonical packet outside the clone without modifying v1 files',realOptions,async t=>{
  const f=fixture(t),files=cliInputs(f),before=git(f,['status','--porcelain=v1','-z']);
  const created=invokeCLI(f,files,'--create');assert.ifError(created.error);assert.equal(created.status,0,created.stderr);
  assert.equal(created.stderr,'');
  const summary=JSON.parse(created.stdout);assert.equal(summary.status,'source_evidence_signed');
  assert.equal(summary.candidate_commit_sha,f.candidateCommit);assert.equal(summary.release_authorized,false);
  assert.equal(lstatSync(files.output).mode&0o777,0o600);
  const bytes=readFileSync(files.output),packet=JSON.parse(bytes.toString('utf8'));
  assert.ok(bytes.equals(pretty(packet)));
  const verified=invokeCLI(f,files,'--verify');assert.ifError(verified.error);assert.equal(verified.status,0,verified.stderr);
  assert.equal(verified.stderr,'');assert.equal(JSON.parse(verified.stdout).status,'source_evidence_verified');
  assert.equal((await verifyPacket(f,packet)).release_authorized,false);
  assert.ok(readFileSync(files.receipt).equals(f.buildReceiptBytes));
  assert.ok(readFileSync(files.attestation).equals(f.buildAttestationBytes));
  assert.ok(git(f,['status','--porcelain=v1','-z']).equals(before));
  const again=invokeCLI(f,files,'--create');assert.notEqual(again.status,0,'CLI overwrote an existing packet.');
  assert.ok(readFileSync(files.output).equals(bytes));
});

test('CLI refuses noncanonical approvals, in-repository output and imported-receipt commands',realOptions,async t=>{
  const f=fixture(t);
  const cases=[
    ['minified context',files=>write(files.context,JSON.stringify(f.context))],
    ['duplicate context member',files=>write(files.context,pretty(f.context).toString('utf8')
      .replace('"schema_version": 1,','"schema_version": 1,\n  "schema_version": 1,'))],
    ['noncanonical handoff',files=>write(files.handoff,JSON.stringify(f.handoff))],
    ['in-repository output',files=>{files.output=join(f.repo,'source-evidence.json');}]
  ];
  for(const [name,mutate] of cases)await t.test(name,()=>{
    const files=cliInputs(f);mutate(files);const result=invokeCLI(f,files,'--create');
    assert.ifError(result.error);assert.notEqual(result.status,0,name);
    assert.equal(result.stdout,'');assert.match(result.stderr,/No release authorized/);
    assert.ok(!existsSync(files.output),'Refused CLI request left an evidence file.');
  });
  await t.test('no imported-receipt signing operation',()=>{
    const files=cliInputs(f),result=invokeCLI(f,files,'--sign-native-receipt');
    assert.ifError(result.error);assert.notEqual(result.status,0);assert.ok(!existsSync(files.output));
  });
  await t.test('no command-line clock override',()=>{
    const files=cliInputs(f),result=invokeCLI(f,files,'--create',
      [f.verifierPath,f.solverPath,f.signingKeyPath,files.output,'--now','2026-01-01T00:00:00.000Z']);
    assert.ifError(result.error);assert.notEqual(result.status,0);assert.ok(!existsSync(files.output));
  });
});
