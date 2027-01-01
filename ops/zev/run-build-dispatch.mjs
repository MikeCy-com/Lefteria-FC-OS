#!/usr/bin/env node
// Trusted dedicated runner host only. Fixed read-only clone, approved local images,
// restricted database mailbox. Never run this script from a candidate checkout.
import {spawnSync} from 'node:child_process';
import {constants,createHash,createPrivateKey,createPublicKey,privateDecrypt,createDecipheriv} from 'node:crypto';
import {lstatSync,readFileSync,writeFileSync,rmSync} from 'node:fs';
import {join,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {validateHandoff,buildAttestation,buildFollowupAttestation} from './run-cycle.mjs';
import {encryptPublicationEnvelope} from './publication-envelope.mjs';
import {assertIdleCandidateRunner,profileFor,runCandidate} from './run-candidate.mjs';

const fail=code=>{throw Error(code);};
const hash=v=>createHash('sha256').update(v).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const guid=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const exact=(v,k)=>v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const imageId=v=>typeof v==='string'&&v.startsWith('sha256:')&&hex(v.slice(7),64);
const b64=(v,min,max)=>{
  if(typeof v!=='string'||v.length>Math.ceil(max/3)*4)fail('invalid_envelope_encoding');
  const bytes=Buffer.from(v,'base64');
  if(bytes.length<min||bytes.length>max||bytes.toString('base64')!==v)fail('invalid_envelope_encoding');
  return bytes;
};
export function associatedData(e,followup=false){
  return Buffer.from((followup?'ZEV_FOLLOWUP_BUILD_HANDOFF_V1\n':'ZEV_BUILD_HANDOFF_V1\n')+e.cycle_id+'\n'+e.revision+'\n'+e.bundle_sha256+'\n'+e.key_sha256);
}
export function runnerKeyId(key){
  const k=key?.type==='private'?key:createPrivateKey(key);
  if(k.asymmetricKeyType!=='rsa'||k.asymmetricKeyDetails?.modulusLength!==3072)fail('rsa3072_required');
  return hash(createPublicKey(k).export({format:'der',type:'spki'}));
}
export function decryptHandoff(e,privateKey,followup=false){
  if(!exact(e,['schema_version','cycle_id','revision','bundle_sha256','key_sha256','wrapped_key','nonce','tag','ciphertext'])||
    e.schema_version!==1||!guid(e.cycle_id)||![2,5].includes(e.revision)||!hex(e.bundle_sha256,64)||!hex(e.key_sha256,64)||
    e.key_sha256!==runnerKeyId(privateKey))fail('invalid_build_envelope');
  const key=privateDecrypt({key:privateKey,padding:constants.RSA_PKCS1_OAEP_PADDING,oaepHash:'sha256'},b64(e.wrapped_key,384,384));
  let plaintext;
  try{
    if(key.length!==32)fail('invalid_envelope_key');
    const decipher=createDecipheriv('aes-256-gcm',key,b64(e.nonce,12,12));
    decipher.setAAD(associatedData(e,followup));decipher.setAuthTag(b64(e.tag,16,16));
    plaintext=Buffer.concat([decipher.update(b64(e.ciphertext,1,32768)),decipher.final()]);
    if(hash(plaintext)!==e.bundle_sha256)fail('bundle_hash_mismatch');
    const handoff={schema_version:1,cycle_id:e.cycle_id,revision:e.revision,bundle_sha256:e.bundle_sha256,
      bundle_json:new TextDecoder('utf-8',{fatal:true}).decode(plaintext)};
    return validateHandoff(handoff);
  }finally{key.fill(0);plaintext?.fill(0);}
}

const roleProof=String.raw`        SELECT current_user=session_user AND current_database() NOT IN ('postgres','template0','template1')
          AND EXISTS(SELECT 1 FROM pg_roles r WHERE r.rolname=current_user AND r.rolcanlogin
            AND NOT(r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
            AND NOT EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid)
            AND NOT EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid)
            AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid))
          AND NOT has_database_privilege(current_user,current_database(),'CREATE,TEMP')
          AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
            AND has_schema_privilege(current_user,n.oid,'CREATE'))
          AND NOT EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
            WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema'
            AND CASE WHEN c.relkind IN ('r','p','v','m','f') THEN
              has_table_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
              OR has_any_column_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
            WHEN c.relkind='S' THEN has_sequence_privilege(current_user,c.oid,'USAGE,SELECT,UPDATE') ELSE false END)
          AND has_schema_privilege(current_user,'zev','USAGE')
          AND has_function_privilege(current_user,'zev.build_dispatch_claim(text)','EXECUTE')
          AND has_function_privilege(current_user,'zev.build_dispatch_submit_with_artifacts(uuid,integer,uuid,text,text,jsonb)','EXECUTE')
          AND has_function_privilege(current_user,'zev.followup_build_claim(text)','EXECUTE')
          AND has_function_privilege(current_user,'zev.followup_build_submit(uuid,integer,uuid,text,text)','EXECUTE')
          AND NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
            WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef
            AND p.oid NOT IN ('zev.build_dispatch_claim(text)'::regprocedure,
              'zev.build_dispatch_submit_with_artifacts(uuid,integer,uuid,text,text,jsonb)'::regprocedure,'zev.followup_build_claim(text)'::regprocedure,'zev.followup_build_submit(uuid,integer,uuid,text,text)'::regprocedure)
            AND has_schema_privilege(current_user,n.oid,'USAGE') AND has_function_privilege(current_user,p.oid,'EXECUTE'))`;
function privateFile(path,max,read=false){
  const file=resolve(path),s=lstatSync(file);
  if(!s.isFile()||s.uid!==process.getuid()||(s.mode&0o077)!==0||s.size<1||s.size>max)fail('private_file_required');
  if(!read)return file;
  const bytes=readFileSync(file);
  if(bytes.length<1||bytes.length>max)fail('private_file_size');
  return bytes;
}
// SQL arguments are canonical IDs or hex-encoded UTF-8 bytes only. No shell,
// user-supplied SQL, inherited connection settings, or report data in argv.
function database(service,pass){
  const env={PATH:process.env.PATH??'/usr/bin:/bin',LANG:'C',LC_ALL:'C',HOME:'/nonexistent',
    PGSERVICEFILE:service,PGPASSFILE:pass,PGOPTIONS:'-c statement_timeout=10000'};
  const query=expression=>{
    const sql="SELECT CASE WHEN ("+roleProof+") THEN ("+expression+")::text ELSE 'ZEV_ROLE_DENIED' END;\n";
    const result=spawnSync('psql',['-X','--no-password','-qAt','--set=ON_ERROR_STOP=1',
      '--dbname=service=zev-build-runner sslmode=verify-full connect_timeout=5 application_name=lefteria-zev-build-runner','--file=-'],
      {env,input:sql,encoding:'utf8',timeout:20000,maxBuffer:128*1024,stdio:['pipe','pipe','ignore']});
    if(result.error||result.status!==0||result.stdout.trim()==='ZEV_ROLE_DENIED')fail('runner_database_unconfirmed');
    return result.stdout.trim();
  };
  const literal=value=>value===null?'NULL':"convert_from(decode('"+Buffer.from(value,'utf8').toString('hex')+"','hex'),'UTF8')";
  return {
    claim(key){
      if(!hex(key,64))fail('invalid_runner_key');
      let raw=query('zev.build_dispatch_claim('+literal(key)+')'),followup=false;
      if(!raw){raw=query('zev.followup_build_claim('+literal(key)+')');followup=true;}
      if(!raw)return null;
      const v=JSON.parse(raw);
      if(!exact(v,['lease','envelope'])||!guid(v.lease)||!guid(v.envelope?.cycle_id)||![2,5].includes(v.envelope.revision))
        fail('invalid_runner_lease');
      return {...v,followup};
    },
    submit(job,envelope,artifacts=null){
      if(typeof job.followup!=='boolean'||(job.followup&&artifacts!==null)||!guid(job.lease)||!guid(job.envelope?.cycle_id)||![2,5].includes(job.envelope.revision)||
        (envelope!==null&&(!exact(envelope,['payload','signature'])||typeof envelope.payload!=='string'||
          Buffer.byteLength(envelope.payload)<1||Buffer.byteLength(envelope.payload)>8192||typeof envelope.signature!=='string'||envelope.signature.length!==88)))
        fail('invalid_runner_report');
      const args=literal(job.envelope.cycle_id)+'::uuid,'+job.envelope.revision+','+
        literal(job.lease)+'::uuid,'+literal(envelope?.payload??null)+','+literal(envelope?.signature??null);
      const raw=job.followup?query('zev.followup_build_submit('+args+')'):
        query('zev.build_dispatch_submit_with_artifacts('+args+','+literal(artifacts===null?null:JSON.stringify(artifacts))+'::jsonb)');
      if(raw!=='true'&&raw!=='false')fail('runner_submission_unconfirmed');
      return raw==='true';
    }
  };
}
function main(){
  if(process.platform!=='linux'||typeof process.getuid!=='function'||process.getuid()===0||
    ![10,11].includes(process.argv.length)||process.argv[2]!=='--once')fail('usage: --once TRUSTED_CLONE SERVICE_FILE PASS_FILE DECRYPT_KEY SIGN_KEY BACKEND_IMAGE_ID FRONTEND_IMAGE_ID [PUBLISHER_PUBLIC_DER]');
  const [repo,servicePath,passPath,decryptPath,signPath,backend,frontend,publisherPath]=process.argv.slice(3);
  const publisherDer=publisherPath?privateFile(publisherPath,512,true):null;
  if(!imageId(backend)||!imageId(frontend))fail('approved_local_images_required');
  const db=database(privateFile(servicePath,16384),privateFile(passPath,16384));
  privateFile(signPath,8192);
  assertIdleCandidateRunner();
  const keyBytes=privateFile(decryptPath,8192,true);
  let privateKey;
  try{privateKey=createPrivateKey(keyBytes);}finally{keyBytes.fill(0);}
  const job=db.claim(runnerKeyId(privateKey));
  if(!job){process.stdout.write('{"state":"idle"}\n');return;}
  let result,signed,submitted=false,submissionStarted=false;
  try{
    const {handoff,bundle}=decryptHandoff(job.envelope,privateKey,job.followup);
    privateKey=null;
    result=runCandidate(repo,bundle,profileFor(bundle)==='backend'?backend:frontend);
    const receiptBytes=readFileSync(join(result.directory,'build-receipt.json'));
    if(JSON.stringify(JSON.parse(receiptBytes.toString('utf8')))!==JSON.stringify(result.receipt))fail('receipt_mismatch');
    const signingBytes=privateFile(signPath,8192,true);
    try{signed=(job.followup?buildFollowupAttestation:buildAttestation)(handoff,receiptBytes,new Date(),createPrivateKey(signingBytes));}
    finally{signingBytes.fill(0);}
    // Only the optional encrypted package enters the mailbox. Keep the
    // private local artifacts for separately reviewed recovery.
    writeFileSync(join(result.directory,'cycle-handoff.json'),JSON.stringify(handoff,null,2)+'\n',{flag:'wx',mode:0o600});
    const attestationBytes=Buffer.from(JSON.stringify(signed.envelope,null,2)+'\n');
    writeFileSync(join(result.directory,'build-attestation.json'),attestationBytes,{flag:'wx',mode:0o600});
    const artifacts=!job.followup&&publisherDer&&result.receipt.state==='profile_passed'?
      encryptPublicationEnvelope(handoff,receiptBytes,attestationBytes,publisherDer):null;
    submissionStarted=true;
    submitted=db.submit(job,signed.envelope,artifacts);
    if(!submitted)fail('runner_lease_no_longer_current');
    const passed=result.receipt.state==='profile_passed';
    const retain=passed&&!job.followup;
    if(!retain)rmSync(result.directory,{recursive:true,force:true});
    process.stdout.write(JSON.stringify({cycle_id:job.envelope.cycle_id,revision:job.envelope.revision,state:'submitted',
      profile_state:result.receipt.state,followup_test_only:job.followup,release_authorized:false,...(retain?{private_artifacts:result.directory}:{})})+'\n');
  }catch(e){
    // If cleanup or submission is unconfirmed, preserve the lease/artifacts;
    // never claim the candidate ran, and never retry a consumed lease.
    if(!submissionStarted&&!/^cleanup_unconfirmed:/.test(e?.message??'')){
      try{db.submit(job,null);}catch{/* expiry will close the lease */}
      if(result?.directory)rmSync(result.directory,{recursive:true,force:true});
    }
    throw e;
  }finally{privateKey=null;}
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{main();}catch(e){const msg=e instanceof Error?e.message:'';
    process.stderr.write((/^cleanup_unconfirmed:zev-candidate-[0-9a-f]{32}$/.test(msg)?msg:'ZEV build dispatcher refused or unconfirmed.')+' No release authorized.\n');process.exitCode=1;}
}
