// Trusted offline evidence host. This adds source coverage to existing signed
// build evidence; it does not change v1 publication or grant release authority.
import {spawnSync} from 'node:child_process';
import {createHash,createPrivateKey,createPublicKey,sign,verify} from 'node:crypto';
import {constants,closeSync,fstatSync,lstatSync,mkdtempSync,openSync,readSync,realpathSync,rmSync,writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {isAbsolute,join} from 'node:path';
import {prepareCandidate} from './prepare-patch.mjs';
import {verifySignedPublication} from './publish-repair.mjs';

export const SOURCE_EVIDENCE_DOMAIN='ZEV_SOURCE_EVIDENCE_V1\n';
export const SOURCE_EVIDENCE_SCOPE='one_go_source_contract_in_candidate_snapshot; repaired_source_not_verified; no_compiled_artifact_equivalence';
const repository='MikeCy-com/Lefteria-FC-OS';
const nativeScope='single_standalone_go_function_under_supplied_contract; source_only; no_compiled_artifact_equivalence';
const hash=b=>createHash('sha256').update(b).digest('hex');
const blobHash=b=>createHash('sha1').update(Buffer.from('blob '+b.length+'\0')).update(b).digest('hex');
const objectHash=(kind,b)=>createHash('sha1').update(Buffer.from(kind+' '+b.length+'\0')).update(b).digest('hex');
const fail=code=>{throw new Error(code);};
const hex=(s,n)=>typeof s==='string'&&s.length===n&&!/[^0-9a-f]/.test(s);
const exact=(v,keys)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const iso=s=>typeof s==='string'&&Number.isFinite(Date.parse(s))&&new Date(s).toISOString()===s;
const safePath=p=>typeof p==='string'&&p.length<=512&&p.split('/').every(s=>
  /^[A-Za-z0-9_][A-Za-z0-9._-]*$/.test(s)&&s.toLowerCase()!=='.git');
const contextKeys=['schema_version','repository','cycle_id','revision','bundle_sha256','base_commit_sha','candidate_commit_sha',
  'build_attestation_sha256','build_signer_sha256','source_path','contract_path','contract_sha256','verifier_sha256',
  'solver_sha256','evidence_signer_sha256','requested_at','expires_at'];

export function parseCanonicalJSON(bytes,max=65536){
  if(!Buffer.isBuffer(bytes)||bytes.length<1||bytes.length>max)fail('invalid_json_size');
  let value;
  try{value=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes));}catch{fail('invalid_json');}
  // Duplicate members and trailing data cannot disappear during parsing.
  if(!bytes.equals(Buffer.from(JSON.stringify(value,null,2)+'\n')))fail('noncanonical_json');
  return value;
}

export function readBoundedFile(path,max,{privateFile=false,executable=false}={}){
  const before=lstatSync(path);
  if(!before.isFile()||before.size<1||before.size>max||
    (privateFile&&(typeof process.getuid!=='function'||before.uid!==process.getuid()||(before.mode&0o077)!==0))||
    (executable&&(!isAbsolute(path)||(before.mode&0o111)===0)))fail('invalid_evidence_file');
  const fd=openSync(path,constants.O_RDONLY|constants.O_NOFOLLOW);
  try{
    const opened=fstatSync(fd);
    if(!opened.isFile()||opened.dev!==before.dev||opened.ino!==before.ino||opened.size!==before.size)fail('evidence_file_changed');
    const bytes=Buffer.alloc(before.size+1);
    let length=0;
    while(length<bytes.length){const n=readSync(fd,bytes,length,bytes.length-length,null);if(!n)break;length+=n;}
    const after=fstatSync(fd);
    if(length!==before.size||after.size!==before.size||after.mtimeMs!==before.mtimeMs||after.ctimeMs!==before.ctimeMs)
      fail('evidence_file_changed');
    return bytes.subarray(0,length);
  }finally{closeSync(fd);}
}

function validateContext(value,now){
  if(!exact(value,contextKeys)||value.schema_version!==1||value.repository!==repository||
    typeof value.cycle_id!=='string'||!/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(value.cycle_id)||
    value.cycle_id==='00000000-0000-0000-0000-000000000000'||![2,5].includes(value.revision)||
    !['base_commit_sha','candidate_commit_sha'].every(k=>hex(value[k],40))||value.base_commit_sha===value.candidate_commit_sha||
    !['bundle_sha256','build_attestation_sha256','build_signer_sha256','contract_sha256','verifier_sha256',
      'solver_sha256','evidence_signer_sha256'].every(k=>hex(value[k],64))||
    !safePath(value.source_path)||!value.source_path.endsWith('.go')||!safePath(value.contract_path)||
    !value.contract_path.endsWith('.json')||!iso(value.requested_at)||!iso(value.expires_at)||
    !(now instanceof Date)||!Number.isFinite(now.getTime()))fail('invalid_source_context');
  const start=Date.parse(value.requested_at),end=Date.parse(value.expires_at);
  if(start>now.getTime()||end<=now.getTime()||end<=start||end-start>600000)fail('stale_source_context');
  return Object.freeze({...value});
}

function git(repo,args,maxBuffer=256*1024){
  // Read objects only; do not check out, fetch, invoke hooks or inherit Git
  // credentials/configuration overrides. The clone, Git and host are trusted.
  const env={PATH:process.env.PATH??'/usr/bin:/bin',LANG:'C',LC_ALL:'C',
    GIT_CONFIG_NOSYSTEM:'1',GIT_CONFIG_GLOBAL:'/dev/null',GIT_OPTIONAL_LOCKS:'0',GIT_NO_REPLACE_OBJECTS:'1',
    GIT_NO_LAZY_FETCH:'1',GIT_TERMINAL_PROMPT:'0',GIT_PROTOCOL_FROM_USER:'0',
    GIT_CONFIG_COUNT:'1',GIT_CONFIG_KEY_0:'protocol.allow',GIT_CONFIG_VALUE_0:'never'};
  const result=spawnSync('git',['--no-pager','--literal-pathspecs','-C',repo,...args],{
    env,encoding:null,timeout:8000,maxBuffer,stdio:['ignore','pipe','pipe']});
  if(result.error||result.status!==0)fail('source_git_read_failed');
  return result.stdout;
}

function readBlob(repo,commit,path,max){
  const raw=git(repo,['ls-tree','-z',commit,'--',path],2048).toString('utf8');
  const match=/^100644 blob ([0-9a-f]{40})\t([A-Za-z0-9._/-]+)\0$/.exec(raw);
  if(!match||match[2]!==path)fail('source_regular_blob_required');
  const size=Number(git(repo,['cat-file','-s',match[1]],64).toString('ascii').trim());
  if(!Number.isSafeInteger(size)||size<1||size>max)fail('source_blob_size');
  const bytes=git(repo,['cat-file','blob',match[1]],max+1);
  if(bytes.length!==size||blobHash(bytes)!==match[1])fail('source_blob_identity_mismatch');
  return {bytes,sha:match[1],sha256:hash(bytes)};
}

function bindInputs(options,now){
  const context=validateContext(options.context,now);
  const {handoff,buildReceiptBytes,buildAttestationBytes,buildPublicKeyDer}=options;
  const proof=verifySignedPublication(handoff,buildReceiptBytes,buildAttestationBytes,buildPublicKeyDer,
    context.build_attestation_sha256,context.build_signer_sha256,now);
  const {bundle,receipt}=proof;
  if(handoff.cycle_id!==context.cycle_id||handoff.revision!==context.revision||
    handoff.bundle_sha256!==context.bundle_sha256||bundle.head_sha!==context.base_commit_sha||
    context.source_path===bundle.path||context.contract_path===bundle.path)fail('source_build_context_mismatch');
  const buildFinished=JSON.parse(JSON.parse(buildAttestationBytes.toString('utf8')).payload).finished_at;
  if(Date.parse(buildFinished)>now.getTime())fail('future_source_build_evidence');
  const repo=realpathSync(options.repo);
  if(git(repo,['rev-parse','--show-object-format'],64).toString('ascii').trim()!=='sha1')fail('unsupported_source_repository');
  const rawCommit=git(repo,['cat-file','commit',context.candidate_commit_sha],65536);
  if(objectHash('commit',rawCommit)!==context.candidate_commit_sha)fail('candidate_commit_identity_mismatch');
  const header=rawCommit.toString('utf8').split('\n\n',1)[0].split('\n');
  const parents=header.filter(l=>l.startsWith('parent ')),trees=header.filter(l=>l.startsWith('tree '));
  if(parents.length!==1||parents[0]!=='parent '+context.base_commit_sha||trees.length!==1||!hex(trees[0].slice(5),40))
    fail('candidate_parent_mismatch');
  const diff=git(repo,['diff-tree','--no-commit-id','--raw','-r','-z','--no-renames','--no-ext-diff','--no-textconv',
    context.base_commit_sha,context.candidate_commit_sha,'--'],4096).toString('utf8');
  const expectedDiff=':100644 100644 '+receipt.base_blob_sha+' '+receipt.candidate_blob_sha+' M\0'+bundle.path+'\0';
  if(diff!==expectedDiff)fail('candidate_diff_mismatch');
  const base=readBlob(repo,context.base_commit_sha,bundle.path,131072);
  const artifact=readBlob(repo,context.candidate_commit_sha,bundle.path,143072);
  const prepared=prepareCandidate(base.bytes,bundle);
  if(base.sha!==receipt.base_blob_sha||artifact.sha!==receipt.candidate_blob_sha||!prepared.bytes.equals(artifact.bytes)||
    hash(Buffer.from(prepared.patch))!==receipt.patch_sha256)fail('candidate_patch_mismatch');
  const source=readBlob(repo,context.candidate_commit_sha,context.source_path,65536);
  const contract=readBlob(repo,context.candidate_commit_sha,context.contract_path,16384);
  if(contract.sha256!==context.contract_sha256)fail('unapproved_source_contract');
  return {context,repo,proof,artifact,source,contract,tree:trees[0].slice(5)};
}

const nativeKeys=['schema_version','status','method','function','source_sha256','contract_sha256','query_sha256',
  'verifier_version','verifier_binary_sha256','go_version','expected_solver_sha256','solver_sha256',
  'transcript_sha256','solver_results','scope','evidence_kind','release_authorized'];
function validateNativeReceipt(bytes,bound){
  const r=parseCanonicalJSON(bytes,16384),c=bound.context;
  if(!exact(r,nativeKeys)||r.schema_version!==1||r.status!=='solver_checked'||
    r.method!=='z3_qf_lia_with_int64_overflow_obligations'||r.function!==JSON.parse(bound.contract.bytes.toString('utf8')).function||
    r.source_sha256!==bound.source.sha256||r.contract_sha256!==c.contract_sha256||
    r.verifier_version!=='zev-go-contract-v1'||r.verifier_binary_sha256!==c.verifier_sha256||
    r.expected_solver_sha256!==c.solver_sha256||r.solver_sha256!==c.solver_sha256||
    !hex(r.query_sha256,64)||!hex(r.transcript_sha256,64)||typeof r.go_version!=='string'||
    !/^go[0-9]+\.[0-9]+(?:\.[0-9]+)?$/.test(r.go_version)||
    JSON.stringify(r.solver_results)!=='["sat","unsat","unsat"]'||r.scope!==nativeScope||
    r.evidence_kind!=='unsigned_local_solver_observation'||r.release_authorized!==false)fail('invalid_native_source_receipt');
  return r;
}

function executableIdentity(path,expected){
  if(typeof path!=='string'||!isAbsolute(path)||hash(readBoundedFile(path,128*1024*1024,{executable:true}))!==expected)
    fail('source_prover_identity_mismatch');
}

function observeNative(bound,verifierPath,solverPath){
  executableIdentity(verifierPath,bound.context.verifier_sha256);
  executableIdentity(solverPath,bound.context.solver_sha256);
  const directory=mkdtempSync(join(tmpdir(),'zev-source-evidence-'));
  try{
    const sourcePath=join(directory,'source.go'),contractPath=join(directory,'contract.json');
    writeFileSync(sourcePath,bound.source.bytes,{flag:'wx',mode:0o600});
    writeFileSync(contractPath,bound.contract.bytes,{flag:'wx',mode:0o600});
    const result=spawnSync(verifierPath,['verify-go','-source',sourcePath,'-contract',contractPath,
      '-solver',solverPath,'-solver-sha256',bound.context.solver_sha256],{
      env:{LANG:'C',LC_ALL:'C'},encoding:null,timeout:8000,killSignal:'SIGKILL',maxBuffer:16384,
      stdio:['ignore','pipe','pipe'],cwd:directory});
    if(result.error||result.status!==0||result.signal||result.stderr.length!==0)fail('native_source_verification_failed');
    executableIdentity(verifierPath,bound.context.verifier_sha256);
    executableIdentity(solverPath,bound.context.solver_sha256);
    validateNativeReceipt(result.stdout,bound);
    return result.stdout;
  }finally{rmSync(directory,{recursive:true,force:true});}
}

function sourcePayload(bound,nativeBytes,startedAt,finishedAt){
  const c=bound.context,r=validateNativeReceipt(nativeBytes,bound);
  return JSON.stringify({schema_version:1,evidence_kind:'signed_source_evidence',scope:SOURCE_EVIDENCE_SCOPE,
    repository,cycle_id:c.cycle_id,revision:c.revision,bundle_sha256:c.bundle_sha256,
    base_commit_sha:c.base_commit_sha,candidate_commit_sha:c.candidate_commit_sha,candidate_tree_sha:bound.tree,
    build_attestation_sha256:c.build_attestation_sha256,build_signer_sha256:c.build_signer_sha256,
    build_receipt_sha256:bound.proof.evidence.receipt_sha256,repaired_path:bound.proof.bundle.path,
    artifact_kind:'source_blob',artifact_git_blob_sha:bound.artifact.sha,artifact_sha256:bound.artifact.sha256,
    archive_sha256:bound.proof.receipt.archive_sha256,source_path:c.source_path,source_blob_sha:bound.source.sha,
    source_sha256:bound.source.sha256,contract_path:c.contract_path,contract_blob_sha:bound.contract.sha,
    contract_sha256:c.contract_sha256,verifier_sha256:c.verifier_sha256,solver_sha256:c.solver_sha256,
    verifier_version:r.verifier_version,go_version:r.go_version,query_sha256:r.query_sha256,
    native_receipt_sha256:hash(nativeBytes),native_transcript_sha256:r.transcript_sha256,
    evidence_signer_sha256:c.evidence_signer_sha256,context_sha256:hash(canonical(c)),
    started_at:startedAt,finished_at:finishedAt,expires_at:c.expires_at,
    repaired_source_verified:false,compiled_artifact_verified:false,release_authorized:false});
}

export function createSourceEvidence(options){
  if(process.platform!=='linux')fail('source_evidence_linux_host_required');
  const started=new Date(),bound=bindInputs(options,started);
  // Never sign a supplied native receipt. Candidate bytes are read from Git and
  // the approved native verifier must finish successfully during this call.
  const nativeBytes=observeNative(bound,options.verifierPath,options.solverPath);
  const finished=new Date();
  if(finished.getTime()<started.getTime())fail('source_evidence_clock_changed');
  validateContext(bound.context,finished);
  // The v1 build may expire while the native process runs. Its freshness must
  // still hold at the recorded completion time, before the signing key is read.
  verifySignedPublication(options.handoff,options.buildReceiptBytes,options.buildAttestationBytes,options.buildPublicKeyDer,
    bound.context.build_attestation_sha256,bound.context.build_signer_sha256,finished);
  const keyBytes=readBoundedFile(options.signingKeyPath,8192,{privateFile:true});
  try{
    const key=createPrivateKey(keyBytes);
    if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||
      hash(createPublicKey(key).export({format:'der',type:'spki'}))!==bound.context.evidence_signer_sha256)
      fail('unapproved_source_signer');
    const payload=sourcePayload(bound,nativeBytes,started.toISOString(),finished.toISOString());
    const signature=sign('sha256',Buffer.from(SOURCE_EVIDENCE_DOMAIN+payload),{key,dsaEncoding:'ieee-p1363'}).toString('base64');
    return {schema_version:1,native_receipt_json:nativeBytes.toString('utf8'),envelope:{payload,signature}};
  }finally{keyBytes.fill(0);}
}

function verifiedSourcePacket(options){
  const now=options.now??new Date(),bound=bindInputs(options,now),c=bound.context;
  const packet=parseCanonicalJSON(options.packetBytes);
  if(!exact(packet,['schema_version','native_receipt_json','envelope'])||packet.schema_version!==1||
    typeof packet.native_receipt_json!=='string'||!exact(packet.envelope,['payload','signature'])||
    typeof packet.envelope.payload!=='string'||Buffer.byteLength(packet.envelope.payload)>16384||
    typeof packet.envelope.signature!=='string'||packet.envelope.signature.length!==88)fail('invalid_source_evidence');
  const der=options.evidencePublicKeyDer;
  if(!Buffer.isBuffer(der)||der.length<1||der.length>512||hash(der)!==c.evidence_signer_sha256)fail('unapproved_source_signer');
  const key=createPublicKey({key:der,format:'der',type:'spki'}),signature=Buffer.from(packet.envelope.signature,'base64');
  if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||
    !key.export({format:'der',type:'spki'}).equals(der)||signature.length!==64||signature.toString('base64')!==packet.envelope.signature||
    !verify('sha256',Buffer.from(SOURCE_EVIDENCE_DOMAIN+packet.envelope.payload),{key,dsaEncoding:'ieee-p1363'},signature))
    fail('untrusted_source_evidence');
  const p=JSON.parse(packet.envelope.payload);
  if(!iso(p.started_at)||!iso(p.finished_at)||Date.parse(p.started_at)<Date.parse(c.requested_at)||
    Date.parse(p.finished_at)<Date.parse(p.started_at)||Date.parse(p.finished_at)>now.getTime()||
    Date.parse(p.finished_at)>=Date.parse(c.expires_at))fail('stale_source_evidence');
  if(packet.envelope.payload!==sourcePayload(bound,Buffer.from(packet.native_receipt_json),p.started_at,p.finished_at))
    fail('source_evidence_binding_mismatch');
  const summary=Object.freeze({status:'source_evidence_verified',candidate_commit_sha:c.candidate_commit_sha,
    source_path:c.source_path,repaired_path:bound.proof.bundle.path,artifact_kind:'source_blob',scope:SOURCE_EVIDENCE_SCOPE,
    evidence_sha256:hash(options.packetBytes),repaired_source_verified:false,compiled_artifact_verified:false,release_authorized:false});
  return {summary,bound,payload:Object.freeze(p)};
}

export function verifySourceEvidence(options){
  return verifiedSourcePacket(options).summary;
}

// Read-only handoff to a separately reviewed native build profile. Each call
// authenticates the complete source packet, current context and Git objects.
// Callers receive copies, never a way to mark supplied bytes as verified.
export function readVerifiedSourceEvidence(options){
  const {summary,bound,payload}=verifiedSourcePacket(options);
  return Object.freeze({summary,payload,sourceBytes:Buffer.from(bound.source.bytes),contractBytes:Buffer.from(bound.contract.bytes)});
}
