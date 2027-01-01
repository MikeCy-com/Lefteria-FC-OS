#!/usr/bin/env node
// Trusted runner-host entry point. The signing key is never passed to Docker,
// Git, candidate code or the repository. No generic "sign existing receipt" CLI.
import {createHash,createPrivateKey,createPublicKey,sign} from 'node:crypto';
import {lstatSync,readFileSync,writeFileSync} from 'node:fs';
import {join,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {validateBundle} from './prepare-patch.mjs';
import {profileFor,runCandidate} from './run-candidate.mjs';

export const DOMAIN='ZEV_BUILD_ATTESTATION_V1\n';
export const FOLLOWUP_DOMAIN='ZEV_FOLLOWUP_BUILD_ATTESTATION_V1\n';
const hash=v=>createHash('sha256').update(v).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const guid=v=>typeof v==='string'&&v.length===36&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const exact=(v,keys)=>v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const fail=code=>{throw new Error(code);};
const outcome=(state,exit)=>state==='profile_passed'?exit===0:state==='profile_failed'?Number.isInteger(exit)&&exit>=1&&exit<=255:
  ['timed_out','unconfirmed'].includes(state)&&exit===null;
export function validateHandoff(v){
  if(!exact(v,['schema_version','cycle_id','revision','bundle_sha256','bundle_json'])||v.schema_version!==1||!guid(v.cycle_id)||
    ![2,5].includes(v.revision)||!hex(v.bundle_sha256,64)||typeof v.bundle_json!=='string'||
    Buffer.byteLength(v.bundle_json)>32768||hash(v.bundle_json)!==v.bundle_sha256)fail('invalid_cycle_handoff');
  const bundle=validateBundle(JSON.parse(v.bundle_json));
  return {handoff:v,bundle};
}
export function buildAttestation(handoff,receiptBytes,finishedAt,key){
  return signBuild(handoff,receiptBytes,finishedAt,key,DOMAIN);
}
export function buildFollowupAttestation(handoff,receiptBytes,finishedAt,key){
  return signBuild(handoff,receiptBytes,finishedAt,key,FOLLOWUP_DOMAIN);
}
function signBuild(handoff,receiptBytes,finishedAt,key,domain){
  const {bundle}=validateHandoff(handoff);
  if(!Buffer.isBuffer(receiptBytes)||receiptBytes.length<1||receiptBytes.length>32768)fail('invalid_receipt');
  const r=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(receiptBytes));
  if(!exact(r,['schema_version','head_sha','check_id','path','profile','image_id','base_blob_sha','candidate_blob_sha',
      'patch_sha256','source_entries','source_bytes','archive_bytes','archive_sha256','state','exit_code',
      'container_removed','repository_modified','full_ci_verified','release_authorized'])||
    r.schema_version!==1||r.head_sha!==bundle.head_sha||r.check_id!==bundle.check_id||r.path!==bundle.path||
    r.profile!==profileFor(bundle)||typeof r.image_id!=='string'||!r.image_id.startsWith('sha256:')||!hex(r.image_id.slice(7),64)||
    !hex(r.base_blob_sha,40)||!hex(r.candidate_blob_sha,40)||r.base_blob_sha===r.candidate_blob_sha||
    !hex(r.patch_sha256,64)||!hex(r.archive_sha256,64)||!outcome(r.state,r.exit_code)||
    r.container_removed!==true||r.repository_modified!==false||r.full_ci_verified!==false||r.release_authorized!==false||
    !(finishedAt instanceof Date)||!Number.isFinite(finishedAt.getTime()))fail('invalid_receipt');
  const privateKey=key.type==='private'?key:createPrivateKey(key);
  if(privateKey.asymmetricKeyType!=='ec'||privateKey.asymmetricKeyDetails?.namedCurve!=='prime256v1')fail('p256_signing_key_required');
  const payload=JSON.stringify({
    schema_version:1,cycle_id:handoff.cycle_id,revision:handoff.revision,bundle_sha256:handoff.bundle_sha256,
    head_sha:r.head_sha,check_id:r.check_id,path:r.path,profile:r.profile,image_id:r.image_id,
    base_blob_sha:r.base_blob_sha,candidate_blob_sha:r.candidate_blob_sha,patch_sha256:r.patch_sha256,
    archive_sha256:r.archive_sha256,receipt_sha256:hash(receiptBytes),state:r.state,exit_code:r.exit_code,
    container_removed:true,repository_modified:false,full_ci_verified:false,release_authorized:false,finished_at:finishedAt.toISOString()
  });
  const signature=sign('sha256',Buffer.from(domain+payload),{key:privateKey,dsaEncoding:'ieee-p1363'}).toString('base64');
  return {envelope:{payload,signature},signer_sha256:hash(createPublicKey(privateKey).export({format:'der',type:'spki'}))};
}
function readBounded(path,max,privateFile=false){
  const s=lstatSync(path);
  if(!s.isFile()||s.size<1||s.size>max||
    (privateFile&&(typeof process.getuid!=='function'||s.uid!==process.getuid()||(s.mode&0o077)!==0)))fail('invalid_private_input');
  const bytes=readFileSync(path);
  if(bytes.length>max)fail('invalid_private_input');
  return bytes;
}
function main(){
  if(process.platform!=='linux'||process.argv.length!==7||process.argv[2]!=='--execute')
    fail('usage: node ops/zev/run-cycle.mjs --execute TRUSTED_CLONE HANDOFF_JSON LOCAL_IMAGE_ID PRIVATE_KEY_PEM');
  const handoff=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(readBounded(resolve(process.argv[4]),65536)));
  const {bundle}=validateHandoff(handoff);
  const keyPath=resolve(process.argv[6]);
  const keyStat=lstatSync(keyPath);
  if(!keyStat.isFile()||keyStat.uid!==process.getuid()||(keyStat.mode&0o077)!==0||keyStat.size<1||keyStat.size>8192)fail('invalid_private_key_file');
  // Key contents are loaded only after the actual runner reports container cleanup.
  const result=runCandidate(process.argv[3],bundle,process.argv[5]);
  const receiptBytes=readBounded(join(result.directory,'build-receipt.json'),32768);
  const disk=JSON.parse(receiptBytes.toString('utf8'));
  if(JSON.stringify(disk)!==JSON.stringify(result.receipt))fail('receipt_mismatch');
  const keyBytes=readBounded(keyPath,8192,true);
  try{
    const signed=buildAttestation(handoff,receiptBytes,new Date(),createPrivateKey(keyBytes));
    const file=join(result.directory,'build-attestation.json');
    writeFileSync(file,JSON.stringify(signed.envelope,null,2)+'\n',{flag:'wx',mode:0o600});
    process.stdout.write(JSON.stringify({directory:result.directory,attestation:file,signer_sha256:signed.signer_sha256,
      state:result.receipt.state,release_authorized:false})+'\n');
    if(result.receipt.state!=='profile_passed')process.exitCode=1;
  }finally{keyBytes.fill(0);}
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{main();}catch(e){const msg=e instanceof Error?e.message:'';
    process.stderr.write((/^cleanup_unconfirmed:zev-candidate-[0-9a-f]{32}$/.test(msg)?msg:'ZEV cycle run or signing refused.')+' No release authorized.\n');process.exitCode=1;}
}
