#!/usr/bin/env node
// Trusted independent publisher host. Never execute from a candidate checkout.
// The only GitHub writes are the existing one-file stacked-draft publisher.
import {spawnSync} from 'node:child_process';
import {createHash,createPrivateKey} from 'node:crypto';
import {lstatSync,readFileSync,rmSync} from 'node:fs';
import {join,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {decryptPublicationEnvelope,publisherKeyId} from './publication-envelope.mjs';
import {verifySignedPublication,publishRepair,githubApi} from './publish-repair.mjs';
import {stagePatch} from './prepare-patch.mjs';

const fail=code=>{throw Error(code);};
const hash=v=>createHash('sha256').update(v).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const guid=v=>typeof v==='string'&&v.length===36&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const int=v=>Number.isSafeInteger(v)&&v>0&&v<=2147483647;
const exact=(v,k)=>v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const literal=v=>v===null?'NULL':"convert_from(decode('"+Buffer.from(v,'utf8').toString('hex')+"','hex'),'UTF8')";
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
          AND has_function_privilege(current_user,'zev.publication_dispatch_claim(text)','EXECUTE')
          AND has_function_privilege(current_user,'zev.publication_dispatch_check(uuid,integer,uuid)','EXECUTE')
          AND has_function_privilege(current_user,'zev.publication_dispatch_finish(uuid,integer,uuid,integer,text)','EXECUTE')
          AND NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
            WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef
            AND p.oid NOT IN ('zev.publication_dispatch_claim(text)'::regprocedure,
              'zev.publication_dispatch_check(uuid,integer,uuid)'::regprocedure,
              'zev.publication_dispatch_finish(uuid,integer,uuid,integer,text)'::regprocedure)
            AND has_schema_privilege(current_user,n.oid,'USAGE') AND has_function_privilege(current_user,p.oid,'EXECUTE'))`;

export function validatePublicationLease(job){
  if(!exact(job,['lease','envelope','source_pull_number','source_head_sha','attestation_sha256','signer_sha256','candidate_blob_sha','receipt_sha256'])||
    !guid(job.lease)||!guid(job.envelope?.cycle_id)||![2,5].includes(job.envelope.revision)||
    !int(job.source_pull_number)||!hex(job.source_head_sha,40)||!hex(job.attestation_sha256,64)||!hex(job.signer_sha256,64)||
    !hex(job.candidate_blob_sha,40)||!hex(job.receipt_sha256,64))fail('invalid_publication_lease');
  return job;
}
export function reviewedHeads(v){
  if(!Array.isArray(v)||v.length<1||v.length>100||!v.every(h=>hex(h,40))||new Set(v).size!==v.length)
    fail('invalid_reviewed_heads');
  return new Set(v);
}
export function verifyPublicationLease(job,privateKey,signerDer,signerHash,allowedHeads,now=new Date()){
  validatePublicationLease(job);
  if(!hex(signerHash,64)||job.signer_sha256!==signerHash||!allowedHeads.has(job.source_head_sha))
    fail('independent_review_required');
  const {handoff,receiptBytes,attestationBytes}=decryptPublicationEnvelope(job.envelope,privateKey);
  try{
    const proof=verifySignedPublication(handoff,receiptBytes,attestationBytes,signerDer,hash(attestationBytes),signerHash,now);
    if(proof.evidence.cycle_id!==job.envelope.cycle_id||proof.evidence.revision!==job.envelope.revision||
      proof.evidence.bundle_sha256!==job.envelope.bundle_sha256||proof.evidence.signed_payload_sha256!==job.attestation_sha256||
      proof.evidence.receipt_sha256!==job.receipt_sha256||proof.bundle.head_sha!==job.source_head_sha||
      proof.receipt.candidate_blob_sha!==job.candidate_blob_sha)fail('approved_candidate_mismatch');
    return proof;
  }finally{receiptBytes.fill(0);attestationBytes.fill(0);}
}
export function guardedPublicationApi(api,check){
  return async(method,path,body,optional404=false)=>{
    if(method==='POST'&&!await check())fail('publication_lease_revoked');
    return api(method,path,body,optional404);
  };
}
function privateFile(path,max,read=false){
  const file=resolve(path),s=lstatSync(file);
  if(!s.isFile()||s.uid!==process.getuid()||(s.mode&0o077)!==0||s.size<1||s.size>max)fail('private_file_required');
  if(!read)return file;
  const bytes=readFileSync(file);
  if(bytes.length<1||bytes.length>max)fail('private_file_size');
  return bytes;
}
function database(service,pass){
  const env={PATH:process.env.PATH??'/usr/bin:/bin',LANG:'C',LC_ALL:'C',HOME:'/nonexistent',
    PGSERVICEFILE:service,PGPASSFILE:pass,PGOPTIONS:'-c statement_timeout=10000'};
  const query=expression=>{
    const sql="SELECT CASE WHEN ("+roleProof+") THEN ("+expression+")::text ELSE 'ZEV_ROLE_DENIED' END;\n";
    const result=spawnSync('psql',['-X','--no-password','-qAt','--set=ON_ERROR_STOP=1',
      '--dbname=service=zev-publication-worker sslmode=verify-full connect_timeout=5 application_name=lefteria-zev-publication-worker','--file=-'],
      {env,input:sql,encoding:'utf8',timeout:20000,maxBuffer:256*1024,stdio:['pipe','pipe','ignore']});
    if(result.error||result.status!==0||result.stdout.trim()==='ZEV_ROLE_DENIED')fail('publisher_database_unconfirmed');
    return result.stdout.trim();
  };
  const args=job=>{
    validatePublicationLease(job);
    return literal(job.envelope.cycle_id)+'::uuid,'+job.envelope.revision+','+literal(job.lease)+'::uuid';
  };
  const boolean=expression=>{
    const raw=query(expression);
    if(raw!=='true'&&raw!=='false')fail('publisher_database_unconfirmed');
    return raw==='true';
  };
  return {
    claim(key){
      if(!hex(key,64))fail('invalid_publisher_key');
      const raw=query('zev.publication_dispatch_claim('+literal(key)+')');
      return raw?validatePublicationLease(JSON.parse(raw)):null;
    },
    check:job=>boolean('zev.publication_dispatch_check('+args(job)+')'),
    finish(job,result){
      if(result!==null&&(!int(result.pr_number)||result.pr_number===job.source_pull_number||
        !hex(result.head_sha,40)||result.head_sha===job.source_head_sha||result.full_ci_verified!==false||
        result.release_authorized!==false||result.state!=='draft_pr_created_or_reused'))fail('invalid_publisher_result');
      return boolean('zev.publication_dispatch_finish('+args(job)+','+(result?.pr_number??'NULL')+','+
        literal(result?.head_sha??null)+')');
    }
  };
}
async function main(){
  if(process.platform!=='linux'||typeof process.getuid!=='function'||process.getuid()===0||
    process.argv.length!==10||process.argv[2]!=='--once')
    fail('usage: --once TRUSTED_CLONE SERVICE_FILE PASS_FILE DECRYPT_KEY RUNNER_PUBLIC_DER RUNNER_SIGNER_SHA256 REVIEWED_HEADS_JSON');
  const [repo,servicePath,passPath,decryptPath,signerPath,signerHash,reviewPath]=process.argv.slice(3);
  const db=database(privateFile(servicePath,16384),privateFile(passPath,16384));
  const signerDer=privateFile(signerPath,512,true),allowedHeads=reviewedHeads(JSON.parse(privateFile(reviewPath,8192,true).toString('utf8')));
  if(!hex(signerHash,64)||hash(signerDer)!==signerHash)fail('runner_signer_pin_mismatch');
  // Validate the separately provisioned credential before consuming a lease.
  const api=githubApi(process.env.ZEV_REPAIR_PUBLISH_TOKEN);
  const keyBytes=privateFile(decryptPath,8192,true);
  let privateKey;
  try{privateKey=createPrivateKey(keyBytes);}finally{keyBytes.fill(0);}
  const job=db.claim(publisherKeyId(privateKey));
  if(!job){process.stdout.write('{"state":"idle"}\n');return;}
  let staged,reported=false,finishStarted=false;
  try{
    const proof=verifyPublicationLease(job,privateKey,signerDer,signerHash,allowedHeads);
    privateKey=null;
    if(!db.check(job))fail('publication_lease_revoked');
    staged=stagePatch(repo,proof.bundle);
    const candidate=readFileSync(join(staged.directory,'workspace',proof.bundle.path));
    const result=await publishRepair({bundle:proof.bundle,receipt:proof.receipt,staged:staged.receipt,candidate,
      pullNumber:job.source_pull_number,signedProof:proof},guardedPublicationApi(api,()=>db.check(job)));
    finishStarted=true;
    reported=db.finish(job,result);
    if(!reported)fail('publication_report_not_current');
    process.stdout.write(JSON.stringify({cycle_id:job.envelope.cycle_id,revision:job.envelope.revision,
      state:'reported',draft_pull_number:result.pr_number,draft_head_sha:result.head_sha,release_authorized:false})+'\n');
  }catch(e){
    // Remote effects may already exist. Never replay a consumed lease or
    // delete/update remote refs; the deterministic draft must be reconciled.
    if(!finishStarted){try{db.finish(job,null);}catch{/* expiry will close the lease */}}
    throw e;
  }finally{privateKey=null;if(staged?.directory)rmSync(staged.directory,{recursive:true,force:true});}
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{await main();}catch{process.stderr.write('ZEV publication dispatcher refused or unconfirmed. Reconcile the deterministic draft before any retry. No release authorized.\n');process.exitCode=1;}
}
