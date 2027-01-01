// Trusted offline host: compile an authenticated source snapshot with one
// reviewed recipe and retain the resulting Go archive with signed provenance.
import childProcess from 'node:child_process';
import {createHash,createPrivateKey,createPublicKey,sign,verify} from 'node:crypto';
import {lstatSync,mkdirSync,realpathSync,rmSync,writeFileSync} from 'node:fs';
import {dirname,isAbsolute,join,relative,resolve} from 'node:path';
import {parseCanonicalJSON,readBoundedFile,readVerifiedSourceEvidence} from './source-evidence.mjs';
import {verifySignedPublication} from './publish-repair.mjs';

export const NATIVE_BUILD_DOMAIN='ZEV_NATIVE_BUILD_EVIDENCE_V1\n';
export const NATIVE_BUILD_SCOPE='observed_go_package_archive_from_authenticated_source; source_contract_only; no_compiler_equivalence; repaired_source_not_verified';
export const NATIVE_BUILD_PROFILE=Object.freeze({
  id:'go1.27.5-linux-amd64-package-v1',artifact_kind:'go_package_archive',artifact_name:'package.a',
  target_os:'linux',target_arch:'amd64',goamd64:'v1',import_path:'zev/verified-source',language_version:'go1.23',
  compiler_version:'go1.27.5',compiler_sha256:'328e7d5a1f90e7d90b553255c1e45ba4196254b2b5fccab2f07bfb5f981faf1f'
});
const profile=NATIVE_BUILD_PROFILE,repository='MikeCy-com/Lefteria-FC-OS';
const artifactMax=1024*1024,outputMax=4096,compilerTimeout=8000;
const hash=b=>createHash('sha256').update(b).digest('hex');
const fail=code=>{throw new Error(code);};
const exact=(v,keys)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const hex=(s,n)=>typeof s==='string'&&s.length===n&&!/[^0-9a-f]/.test(s);
const iso=s=>typeof s==='string'&&Number.isFinite(Date.parse(s))&&new Date(s).toISOString()===s;
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const environment=Object.freeze({LANG:'C',LC_ALL:'C',GOOS:'linux',GOARCH:'amd64',GOAMD64:'v1',
  GOEXPERIMENT:'',CGO_ENABLED:'0',GOTOOLCHAIN:'local',GOPROXY:'off',GOSUMDB:'off',GOENV:'off',GOWORK:'off',
  GOFLAGS:'',GOTELEMETRY:'off',GOMAXPROCS:'1',GOMEMLIMIT:'128MiB'});
const fixedFlags=Object.freeze(['-pack','-p',profile.import_path,'-complete','-nolocalimports',
  '-lang='+profile.language_version,'-goversion='+profile.compiler_version,'-c=1','-dwarf=false']);
const recipeDigest=hash(canonical({profile_id:profile.id,environment,
  arguments:[...fixedFlags,'-trimpath','$WORK=>'+profile.import_path,'-o','$WORK/package.a','$WORK/source.go'],
  compiler_timeout_ms:compilerTimeout,output_max_bytes:outputMax,artifact_max_bytes:artifactMax}));
const contextKeys=['schema_version','repository','profile_id','candidate_commit_sha','source_evidence_sha256',
  'compiler_sha256','compiler_version','build_signer_sha256','requested_at','expires_at'];

function validateContext(value,source,now){
  if(!exact(value,contextKeys)||value.schema_version!==1||value.repository!==repository||value.profile_id!==profile.id||
    !hex(value.candidate_commit_sha,40)||!['source_evidence_sha256','compiler_sha256','build_signer_sha256'].every(k=>hex(value[k],64))||
    value.compiler_sha256!==profile.compiler_sha256||value.compiler_version!==profile.compiler_version||
    !iso(value.requested_at)||!iso(value.expires_at)||!(now instanceof Date)||!Number.isFinite(now.getTime()))
    fail('invalid_native_build_context');
  if(value.candidate_commit_sha!==source.summary.candidate_commit_sha||value.source_evidence_sha256!==source.summary.evidence_sha256)
    fail('native_build_source_binding_mismatch');
  const start=Date.parse(value.requested_at),end=Date.parse(value.expires_at);
  if(start<Date.parse(source.payload.finished_at)||start>now.getTime()||end<=now.getTime()||end<=start||
    end-start>600000||end>Date.parse(source.payload.expires_at))fail('stale_native_build_context');
  return Object.freeze({...value});
}

function compilerIdentity(path){
  if(typeof path!=='string'||!isAbsolute(path)||hash(readBoundedFile(path,128*1024*1024,{executable:true}))!==profile.compiler_sha256)
    fail('unapproved_native_compiler');
}

// This validates the bounded archive container and expected target headers. It
// is not an object-code correctness proof or a substitute for the signature.
function archiveIdentity(bytes){
  if(!Buffer.isBuffer(bytes)||bytes.length<256||bytes.length>artifactMax||bytes.subarray(0,8).toString('latin1')!=='!<arch>\n')
    fail('invalid_native_archive');
  let offset=8;
  const objectHeader='go object linux amd64 '+profile.compiler_version+' GOAMD64=v1 X:';
  for(const name of ['__.PKGDEF','_go_.o']){
    const header=bytes.subarray(offset,offset+60);
    if(header.length!==60||header.subarray(58).toString('latin1')!=='`\n'||
      header.subarray(0,16).toString('latin1').trim()!==name||
      !/^[1-9][0-9]* *$/.test(header.subarray(48,58).toString('latin1')))fail('invalid_native_archive');
    const size=Number(header.subarray(48,58).toString('latin1').trim());
    if(!Number.isSafeInteger(size)||size<128||size>artifactMax||offset+60+size>bytes.length)fail('invalid_native_archive');
    const member=bytes.subarray(offset+60,offset+60+size),lineEnd=member.indexOf(10);
    const line=member.subarray(0,lineEnd).toString('latin1');
    if(lineEnd<1||lineEnd>512||!line.startsWith(objectHeader)||!/^[a-zA-Z0-9,:=._ -]+$/.test(line))
      fail('native_archive_target_mismatch');
    const body=member.subarray(lineEnd+1);
    if(name==='__.PKGDEF'?!body.subarray(0,7).equals(Buffer.from('\n\n$$B\nu')):
      !body.subarray(0,12).equals(Buffer.from('\n\n!\n\0go120ld')))fail('invalid_native_archive');
    offset+=60+size;
    // This pinned Go compiler writes NUL padding for odd-sized ar members.
    if(size%2){if(bytes[offset]!==0)fail('invalid_native_archive');offset++;}
  }
  if(offset!==bytes.length)fail('invalid_native_archive');
  return Object.freeze({sha256:hash(bytes),size:bytes.length});
}

function compile(source,compilerPath,work){
  compilerIdentity(compilerPath);
  const version=childProcess.spawnSync(compilerPath,['-V=full'],{cwd:work,env:{...environment},encoding:null,
    timeout:2000,killSignal:'SIGKILL',maxBuffer:512,stdio:['ignore','pipe','pipe']});
  if(version.error||version.status!==0||version.signal||!Buffer.isBuffer(version.stdout)||!Buffer.isBuffer(version.stderr)||
    version.stderr.length||version.stdout.toString('utf8')!=='compile version '+profile.compiler_version+'\n')
    fail('native_compiler_version_mismatch');
  const input=join(work,'source.go'),output=join(work,profile.artifact_name);
  writeFileSync(input,source.sourceBytes,{flag:'wx',mode:0o600});
  const result=childProcess.spawnSync(compilerPath,[...fixedFlags,'-trimpath',work+'=>'+profile.import_path,'-o',output,input],{
    cwd:work,env:{...environment},encoding:null,timeout:compilerTimeout,killSignal:'SIGKILL',maxBuffer:outputMax,
    stdio:['ignore','pipe','pipe']});
  if(result.error||result.status!==0||result.signal||!Buffer.isBuffer(result.stdout)||!Buffer.isBuffer(result.stderr)||
    result.stdout.length||result.stderr.length)fail('native_compilation_failed');
  compilerIdentity(compilerPath);
  // The trusted compiler writes only into this invocation's private scratch
  // directory. The size limit is checked before reading its completed output.
  const bytes=readBoundedFile(output,artifactMax);
  archiveIdentity(bytes);
  if(!readBoundedFile(input,65536,{privateFile:true}).equals(source.sourceBytes))fail('native_build_source_changed');
  return bytes;
}

function ownedOutputDirectory(outputDirectory,repo){
  if(typeof outputDirectory!=='string'||!isAbsolute(outputDirectory)||outputDirectory!==resolve(outputDirectory)||
    /[\0\r\n;=]/.test(outputDirectory))fail('invalid_native_output_directory');
  const parent=realpathSync(dirname(outputDirectory));
  if(parent!==dirname(outputDirectory))fail('native_output_symlink_refused');
  const rel=relative(realpathSync(repo),outputDirectory);
  if(!rel||(!rel.startsWith('../')&&rel!=='..'&&!isAbsolute(rel)))fail('native_output_must_be_outside_repository');
  // No recursive mkdir, reuse or overwrite. A pre-existing file, directory or
  // symlink is rejected before any compiler process or signing-key read.
  mkdirSync(outputDirectory,{mode:0o700});
  return lstatSync(outputDirectory);
}

function removeOwnedDirectory(directory,identity){
  if(!identity)return;
  let current;
  try{current=lstatSync(directory);}catch(error){if(error.code==='ENOENT')return;throw error;}
  if(current.isDirectory()&&current.dev===identity.dev&&current.ino===identity.ino)rmSync(directory,{recursive:true,force:true});
}

function payloadFor(context,source,artifact,startedAt,finishedAt){
  const p=source.payload;
  return JSON.stringify({schema_version:1,evidence_kind:'signed_native_build_evidence',scope:NATIVE_BUILD_SCOPE,
    repository,cycle_id:p.cycle_id,revision:p.revision,bundle_sha256:p.bundle_sha256,
    base_commit_sha:p.base_commit_sha,candidate_commit_sha:p.candidate_commit_sha,candidate_tree_sha:p.candidate_tree_sha,
    repaired_path:p.repaired_path,build_attestation_sha256:p.build_attestation_sha256,build_signer_sha256:p.build_signer_sha256,
    source_evidence_sha256:source.summary.evidence_sha256,source_context_sha256:p.context_sha256,
    source_evidence_signer_sha256:p.evidence_signer_sha256,source_path:p.source_path,source_blob_sha:p.source_blob_sha,
    source_sha256:p.source_sha256,contract_path:p.contract_path,contract_blob_sha:p.contract_blob_sha,contract_sha256:p.contract_sha256,
    verifier_sha256:p.verifier_sha256,solver_sha256:p.solver_sha256,query_sha256:p.query_sha256,
    artifact_kind:profile.artifact_kind,artifact_name:profile.artifact_name,artifact_sha256:artifact.sha256,artifact_size:artifact.size,
    profile_id:profile.id,target_os:profile.target_os,target_arch:profile.target_arch,goamd64:profile.goamd64,
    import_path:profile.import_path,language_version:profile.language_version,compiler_version:profile.compiler_version,
    compiler_sha256:profile.compiler_sha256,recipe_sha256:recipeDigest,native_build_signer_sha256:context.build_signer_sha256,
    native_build_context_sha256:hash(canonical(context)),started_at:startedAt,finished_at:finishedAt,expires_at:context.expires_at,
    compilation_observed:true,compiler_correctness_verified:false,compiled_semantics_verified:false,
    repaired_source_verified:false,release_authorized:false});
}

function signedPacket(context,payload,keyPath){
  const keyBytes=readBoundedFile(keyPath,8192,{privateFile:true});
  try{
    const key=createPrivateKey(keyBytes);
    if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||
      hash(createPublicKey(key).export({format:'der',type:'spki'}))!==context.build_signer_sha256)fail('unapproved_native_build_signer');
    const signature=sign('sha256',Buffer.from(NATIVE_BUILD_DOMAIN+payload),{key,dsaEncoding:'ieee-p1363'}).toString('base64');
    return {schema_version:1,envelope:{payload,signature}};
  }finally{keyBytes.fill(0);}
}

export function createNativeBuildEvidence(options){
  if(process.platform!=='linux'||process.arch!=='x64')fail('native_build_linux_amd64_host_required');
  const started=new Date();
  // Caller-supplied historical time cannot authorize a production build.
  const source=readVerifiedSourceEvidence({...options.sourceEvidence,now:started});
  const context=validateContext(options.context,source,started),directory=options.outputDirectory;
  let owned,complete=false;
  try{
    owned=ownedOutputDirectory(directory,options.sourceEvidence.repo);
    if(!owned.isDirectory()||owned.uid!==process.getuid()||(owned.mode&0o777)!==0o700)
      fail('native_output_private_directory_required');
    const work=join(directory,'.compile');mkdirSync(work,{mode:0o700});
    const bytes=compile(source,options.compilerPath,work),artifact=archiveIdentity(bytes);
    const artifactFile=join(directory,profile.artifact_name),evidenceFile=join(directory,'evidence.json');
    writeFileSync(artifactFile,bytes,{flag:'wx',mode:0o600});
    rmSync(work,{recursive:true});
    const checkedAt=new Date();
    if(checkedAt.getTime()<started.getTime())fail('native_build_clock_changed');
    // Reauthenticate the packet, immutable objects and v1 build freshness at
    // completion. The private key is read only after this check succeeds.
    const current=readVerifiedSourceEvidence({...options.sourceEvidence,now:checkedAt});
    if(JSON.stringify(current.payload)!==JSON.stringify(source.payload)||!current.sourceBytes.equals(source.sourceBytes)||
      !current.contractBytes.equals(source.contractBytes))fail('native_build_source_changed');
    if(!readBoundedFile(artifactFile,artifactMax,{privateFile:true}).equals(bytes))fail('native_build_artifact_changed');
    // Include time spent rereading Git/evidence in the final freshness check.
    // The native context cannot outlive the authenticated source context.
    const finished=new Date();
    if(finished.getTime()<checkedAt.getTime())fail('native_build_clock_changed');
    validateContext(context,current,finished);
    const input=options.sourceEvidence;
    verifySignedPublication(input.handoff,input.buildReceiptBytes,input.buildAttestationBytes,input.buildPublicKeyDer,
      source.payload.build_attestation_sha256,source.payload.build_signer_sha256,finished);
    const payload=payloadFor(context,source,artifact,started.toISOString(),finished.toISOString());
    const packet=signedPacket(context,payload,options.signingKeyPath);
    writeFileSync(evidenceFile,JSON.stringify(packet,null,2)+'\n',{flag:'wx',mode:0o600});
    complete=true;
    return Object.freeze({status:'native_build_evidence_created',directory,artifact_file:artifactFile,evidence_file:evidenceFile,
      candidate_commit_sha:context.candidate_commit_sha,artifact_kind:profile.artifact_kind,artifact_sha256:artifact.sha256,
      artifact_size:artifact.size,compilation_observed:true,compiler_correctness_verified:false,compiled_semantics_verified:false,
      repaired_source_verified:false,release_authorized:false});
  }finally{if(!complete)removeOwnedDirectory(directory,owned);}
}

export function verifyNativeBuildEvidence(options){
  const now=options.now??new Date(),source=readVerifiedSourceEvidence({...options.sourceEvidence,now});
  const context=validateContext(options.context,source,now),artifact=archiveIdentity(options.artifactBytes);
  const packet=parseCanonicalJSON(options.packetBytes,32768);
  if(!exact(packet,['schema_version','envelope'])||packet.schema_version!==1||!exact(packet.envelope,['payload','signature'])||
    typeof packet.envelope.payload!=='string'||Buffer.byteLength(packet.envelope.payload)>16384||
    typeof packet.envelope.signature!=='string'||packet.envelope.signature.length!==88)fail('invalid_native_build_evidence');
  const der=options.buildPublicKeyDer;
  if(!Buffer.isBuffer(der)||der.length<1||der.length>512||hash(der)!==context.build_signer_sha256)fail('unapproved_native_build_signer');
  const key=createPublicKey({key:der,format:'der',type:'spki'}),signature=Buffer.from(packet.envelope.signature,'base64');
  if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||
    !key.export({format:'der',type:'spki'}).equals(der)||signature.length!==64||signature.toString('base64')!==packet.envelope.signature||
    !verify('sha256',Buffer.from(NATIVE_BUILD_DOMAIN+packet.envelope.payload),{key,dsaEncoding:'ieee-p1363'},signature))
    fail('untrusted_native_build_evidence');
  const p=JSON.parse(packet.envelope.payload);
  if(!iso(p.started_at)||!iso(p.finished_at)||Date.parse(p.started_at)<Date.parse(context.requested_at)||
    Date.parse(p.finished_at)<Date.parse(p.started_at)||Date.parse(p.finished_at)>now.getTime()||
    Date.parse(p.finished_at)>=Date.parse(context.expires_at))fail('stale_native_build_evidence');
  if(packet.envelope.payload!==payloadFor(context,source,artifact,p.started_at,p.finished_at))fail('native_build_binding_mismatch');
  return Object.freeze({status:'native_build_evidence_verified',candidate_commit_sha:context.candidate_commit_sha,
    source_path:source.payload.source_path,repaired_path:source.payload.repaired_path,artifact_kind:profile.artifact_kind,
    artifact_sha256:artifact.sha256,artifact_size:artifact.size,evidence_sha256:hash(options.packetBytes),scope:NATIVE_BUILD_SCOPE,
    compilation_observed:true,artifact_provenance_verified:true,compiler_correctness_verified:false,compiled_semantics_verified:false,
    repaired_source_verified:false,release_authorized:false});
}
