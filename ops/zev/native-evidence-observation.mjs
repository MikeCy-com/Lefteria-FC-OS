// Trusted host observation of actual retained evidence. This module cannot sign
// an imported report or confer build, publication, merge or release authority.
import {createHash,createPrivateKey,createPublicKey,randomUUID,sign} from 'node:crypto';
import {performance} from 'node:perf_hooks';
import {parseCanonicalJSON,readBoundedFile} from './source-evidence.mjs';
import {verifyNativeBuildEvidence} from './native-build-evidence.mjs';

export const NATIVE_OBSERVATION_DOMAIN='ZEV_NATIVE_EVIDENCE_OBSERVATION_V1\n';
export const NATIVE_OBSERVATION_MAX_AGE_MS=120000;
const repository='MikeCy-com/Lefteria-FC-OS';
const hash=b=>createHash('sha256').update(b).digest('hex');
const exact=(v,keys)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const id=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const fail=code=>{throw new Error(code);};
const packetKeys=['schema_version','repository','cycle_id','revision','source_pull_number','source_head_sha','check_id','path',
  'draft_pull_number','draft_head_sha','base_branch','branch','bundle_sha256','attestation_sha256','report_sha256',
  'signer_sha256','payload','signature','reconciled_at'];

function dossier(value){
  if(!exact(value,packetKeys)||value.schema_version!==1||value.repository!==repository||!id(value.cycle_id)||
    !packetKeys.filter(k=>!['schema_version','revision','source_pull_number','draft_pull_number'].includes(k)).every(k=>typeof value[k]==='string')||
    ![2,5].includes(value.revision)||![value.source_pull_number,value.draft_pull_number].every(n=>Number.isSafeInteger(n)&&n>0&&n<=2147483647)||
    value.source_pull_number===value.draft_pull_number||!hex(value.source_head_sha,40)||!hex(value.draft_head_sha,40)||
    value.source_head_sha===value.draft_head_sha||!['bundle_sha256','attestation_sha256','report_sha256','signer_sha256'].every(k=>hex(value[k],64))||
    typeof value.payload!=='string'||Buffer.byteLength(value.payload)>16384||
    typeof value.signature!=='string'||!/^[A-Za-z0-9+/]{86}==$/.test(value.signature)||
    !/^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:[.][0-9]{1,6})?(?:Z|\+00:00)$/.test(value.reconciled_at)||
    !Number.isFinite(Date.parse(value.reconciled_at))||
    hash(value.payload)!==value.attestation_sha256||hash(value.payload+'\n'+value.signature)!==value.report_sha256)
    fail('native_observation_dossier_invalid');
  return structuredClone(value);
}

function snapshot(value){
  if(!exact(value,['sourceEvidence','context','packetBytes','artifactBytes','buildPublicKeyDer'])||
    !exact(value.sourceEvidence,['repo','context','handoff','buildReceiptBytes','buildAttestationBytes','buildPublicKeyDer',
      'packetBytes','evidencePublicKeyDer']))fail('native_observation_inputs_invalid');
  const s=value.sourceEvidence;
  const bytes=(b,max)=>{if(!Buffer.isBuffer(b)||b.length<1||b.length>max)fail('native_observation_inputs_invalid');return Buffer.from(b);};
  return {sourceEvidence:{repo:s.repo,context:structuredClone(s.context),handoff:structuredClone(s.handoff),
    buildReceiptBytes:bytes(s.buildReceiptBytes,32768),buildAttestationBytes:bytes(s.buildAttestationBytes,32768),
    buildPublicKeyDer:bytes(s.buildPublicKeyDer,512),packetBytes:bytes(s.packetBytes,65536),
    evidencePublicKeyDer:bytes(s.evidencePublicKeyDer,512)},context:structuredClone(value.context),
    packetBytes:bytes(value.packetBytes,32768),artifactBytes:bytes(value.artifactBytes,1048576),
    buildPublicKeyDer:bytes(value.buildPublicKeyDer,512)};
}
function fingerprint(input){
  const s=input.sourceEvidence;
  return hash(canonical({repo:s.repo,source_context:s.context,handoff:s.handoff,native_context:input.context,
    bytes:[s.buildReceiptBytes,s.buildAttestationBytes,s.buildPublicKeyDer,s.packetBytes,s.evidencePublicKeyDer,
      input.packetBytes,input.artifactBytes,input.buildPublicKeyDer].map(hash)}));
}
function checked(input,p,now){
  const summary=verifyNativeBuildEvidence({...input,now});
  const s=JSON.parse(parseCanonicalJSON(input.sourceEvidence.packetBytes).envelope.payload);
  const n=JSON.parse(parseCanonicalJSON(input.packetBytes,32768).envelope.payload);
  const envelope=parseCanonicalJSON(input.sourceEvidence.buildAttestationBytes,32768);
  const b=JSON.parse(envelope.payload);
  if(p.cycle_id!==s.cycle_id||p.revision!==s.revision||p.bundle_sha256!==s.bundle_sha256||p.source_head_sha!==s.base_commit_sha||
    p.draft_head_sha!==s.candidate_commit_sha||p.path!==s.repaired_path||p.check_id!==b.check_id||
    p.payload!==envelope.payload||p.signature!==envelope.signature||p.signer_sha256!==s.build_signer_sha256||
    Date.parse(p.reconciled_at)>now.getTime())fail('native_observation_lineage_mismatch');
  return {summary,s,n,b};
}
function reportFor(input,p,proof,pin,stamp){
  const {s,n,b}=proof;
  const until=Math.min(Date.parse(s.expires_at),Date.parse(n.expires_at),Date.parse(b.finished_at)+86400000,
    stamp.getTime()+NATIVE_OBSERVATION_MAX_AGE_MS);
  if(!Number.isFinite(until)||until<=stamp.getTime())fail('native_observation_expired');
  return Object.freeze({schema_version:1,repository,environment:'preview',report_id:randomUUID(),cycle_id:p.cycle_id,
    revision:p.revision,bundle_sha256:p.bundle_sha256,lineage_dossier_sha256:hash(canonical(p)),
    source_pull_number:p.source_pull_number,draft_pull_number:p.draft_pull_number,
    base_commit_sha:s.base_commit_sha,candidate_commit_sha:s.candidate_commit_sha,candidate_tree_sha:s.candidate_tree_sha,
    repaired_path:s.repaired_path,build_attestation_payload_sha256:p.attestation_sha256,
    build_attestation_file_sha256:s.build_attestation_sha256,build_signer_sha256:s.build_signer_sha256,build_finished_at:b.finished_at,
    source_evidence_sha256:n.source_evidence_sha256,source_context_sha256:n.source_context_sha256,
    source_evidence_signer_sha256:s.evidence_signer_sha256,source_path:s.source_path,source_blob_sha:s.source_blob_sha,
    source_sha256:s.source_sha256,contract_path:s.contract_path,contract_blob_sha:s.contract_blob_sha,contract_sha256:s.contract_sha256,
    verifier_sha256:s.verifier_sha256,solver_sha256:s.solver_sha256,query_sha256:s.query_sha256,
    source_checked_at:s.finished_at,source_expires_at:s.expires_at,native_evidence_sha256:hash(input.packetBytes),
    native_build_context_sha256:n.native_build_context_sha256,native_build_signer_sha256:n.native_build_signer_sha256,
    native_built_at:n.finished_at,native_expires_at:n.expires_at,profile_id:n.profile_id,artifact_kind:n.artifact_kind,
    artifact_name:n.artifact_name,artifact_sha256:n.artifact_sha256,artifact_size:n.artifact_size,compiler_version:n.compiler_version,
    compiler_sha256:n.compiler_sha256,recipe_sha256:n.recipe_sha256,target_os:n.target_os,target_arch:n.target_arch,
    goamd64:n.goamd64,import_path:n.import_path,language_version:n.language_version,observed_at:stamp.toISOString(),
    valid_until:new Date(until).toISOString(),observation_signer_sha256:pin,source_contract_verified:true,
    compilation_observed:true,artifact_provenance_verified:true,compiler_correctness_verified:false,
    compiled_semantics_verified:false,repaired_source_verified:false,release_authorized:false});
}

export async function observeNativeEvidence(options){
  if(!exact(options,['readDossier','readEvidence','signingKeyPath','signerSha256'])||typeof options.readDossier!=='function'||
    typeof options.readEvidence!=='function'||!hex(options.signerSha256,64))fail('native_observation_configuration_invalid');
  // No caller-supplied historical clock can authorize a production observation.
  const started=new Date(),elapsedStart=performance.now();
  const p=dossier(await options.readDossier()),first=snapshot(await options.readEvidence());
  checked(first,p,new Date());
  const next=snapshot(await options.readEvidence()),proof=checked(next,p,new Date());
  if(fingerprint(first)!==fingerprint(next))fail('native_observation_evidence_changed');
  const current=dossier(await options.readDossier());
  if(canonical(p)!==canonical(current))fail('native_observation_lineage_changed');
  const stamp=new Date();
  // Also reject backward wall-clock movement hidden by an earlier asynchronous
  // read. Allow only 1 second of monotonic/wall measurement disagreement.
  if(stamp.getTime()<started.getTime()||stamp.getTime()-started.getTime()+1000<performance.now()-elapsedStart||
    Date.parse(proof.n.finished_at)>stamp.getTime())fail('native_observation_clock_changed');
  const pins=[options.signerSha256,proof.s.build_signer_sha256,proof.s.evidence_signer_sha256,proof.n.native_build_signer_sha256];
  if(new Set(pins).size!==pins.length)fail('native_observation_signer_reused');
  const report=reportFor(next,p,proof,options.signerSha256,stamp),payload=canonical(report);
  if(Buffer.byteLength(payload)>8192)fail('native_observation_report_too_large');
  // Read the distinct report key only after actual archive verification, current
  // Git/source checks, both dossier reads and the final expiry bound succeeded.
  const keyBytes=readBoundedFile(options.signingKeyPath,8192,{privateFile:true});
  try{
    const key=createPrivateKey(keyBytes);
    if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||
      hash(createPublicKey(key).export({format:'der',type:'spki'}))!==options.signerSha256)fail('native_observation_signer_invalid');
    const signature=sign('sha256',Buffer.from(NATIVE_OBSERVATION_DOMAIN+payload),{key,dsaEncoding:'ieee-p1363'}).toString('base64');
    const finished=new Date();
    if(finished.getTime()<stamp.getTime()||finished.getTime()>=Date.parse(report.valid_until))fail('native_observation_expired');
    return Object.freeze({report,envelope:Object.freeze({payload,signature})});
  }finally{keyBytes.fill(0);}
}
