#!/usr/bin/env node
// Trusted independent reviewer/publisher only. Not a runner or model tool.
// No existing ref is changed; never merge, deploy, or automatically recurse.
import {createHash,createPrivateKey,createPublicKey,sign,verify} from 'node:crypto';
import {spawnSync} from 'node:child_process';
import {lstatSync,readFileSync,rmSync} from 'node:fs';
import {join,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {validateBundle,stagePatch} from './prepare-patch.mjs';
import {profileFor} from './run-candidate.mjs';
import {FOLLOWUP_DOMAIN} from './run-cycle.mjs';
import {githubApi,repairBranch} from './publish-repair.mjs';

export const REVIEW_DOMAIN='ZEV_REVIEWED_FOLLOWUP_PUBLICATION_V1\n';
const repository='MikeCy-com/Lefteria-FC-OS';
const fail=code=>{throw new Error(code);};
const hash=(v,algorithm='sha256')=>createHash(algorithm).update(v).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const id=v=>Number.isSafeInteger(v)&&v>0&&v<=2147483647;
const guid=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const exact=(v,k)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const repo=v=>typeof v==='string'&&v.toLowerCase()===repository.toLowerCase();
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?
  '['+v.map(canonical).join(',')+']':'{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const freeze=v=>{if(v&&typeof v==='object'&&!Object.isFrozen(v)){for(const x of Object.values(v))freeze(x);Object.freeze(v);}return v;};
const iso=v=>typeof v==='string'&&Number.isFinite(Date.parse(v))&&new Date(v).toISOString()===v;
const time=now=>{if(!(now instanceof Date)||!Number.isFinite(now.getTime()))fail('invalid_clock');return now.getTime();};
const safeBranch=v=>typeof v==='string'&&v.length<=120&&['feat/','fix/','rewrite/'].some(p=>v.startsWith(p))&&
  !v.startsWith('fix/zev-repair/')&&!v.startsWith('fix/zev-followup/')&&!v.includes('..')&&
  v.split('/').every(s=>s.length>0&&!s.startsWith('.')&&!s.endsWith('.')&&!s.endsWith('.lock')&&!/[^A-Za-z0-9._-]/.test(s));
const packetKeys=['schema_version','repository','request_id','cycle_id','revision','source_pull_number','source_head_sha',
  'draft_pull_number','draft_head_sha','base_branch','branch','bundle_sha256','prior_bundle_sha256',
  'prior_attestation_sha256','prior_candidate_blob_sha','prior_receipt_sha256','prior_signer_sha256','signer_sha256','payload','signature'];
const verified=new WeakSet(),approved=new WeakSet();
function trustedKey(der,pin){
  if(!Buffer.isBuffer(der)||der.length<1||der.length>512||!hex(pin,64)||hash(der)!==pin)fail('key_pin_mismatch');
  const key=createPublicKey({key:der,format:'der',type:'spki'});
  if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||
    !key.export({format:'der',type:'spki'}).equals(der))fail('p256_key_required');
  return key;
}
function signed(key,domain,payload,signature){
  if(typeof payload!=='string'||Buffer.byteLength(payload)<1||Buffer.byteLength(payload)>8192||
    typeof signature!=='string'||signature.length!==88)fail('invalid_signature_envelope');
  const bytes=Buffer.from(signature,'base64');
  if(bytes.length!==64||bytes.toString('base64')!==signature||
    !verify('sha256',Buffer.from(domain+payload),{key,dsaEncoding:'ieee-p1363'},bytes))fail('signature_not_trusted');
}

export function verifyFollowupReview(packet,bundleText,runnerDer,runnerPin,now=new Date()){
  const tick=time(now);
  if(!exact(packet,packetKeys)||packet.schema_version!==1||packet.repository!==repository||
    !guid(packet.request_id)||!guid(packet.cycle_id)||packet.request_id===packet.cycle_id||
    ![2,5].includes(packet.revision)||!id(packet.source_pull_number)||!id(packet.draft_pull_number)||
    packet.source_pull_number===packet.draft_pull_number||!hex(packet.source_head_sha,40)||!hex(packet.draft_head_sha,40)||
    packet.source_head_sha===packet.draft_head_sha||!safeBranch(packet.base_branch)||
    !hex(packet.prior_candidate_blob_sha,40)||packet.branch!==repairBranch(packet.source_pull_number,
      {head_sha:packet.source_head_sha},{candidate_blob_sha:packet.prior_candidate_blob_sha})||
    !['bundle_sha256','prior_bundle_sha256','prior_attestation_sha256','prior_receipt_sha256','prior_signer_sha256','signer_sha256'].every(k=>hex(packet[k],64))||
    packet.signer_sha256!==runnerPin||packet.prior_signer_sha256!==runnerPin||
    typeof bundleText!=='string'||Buffer.byteLength(bundleText)>32768||hash(bundleText)!==packet.bundle_sha256)fail('review_packet_mismatch');
  signed(trustedKey(runnerDer,runnerPin),FOLLOWUP_DOMAIN,packet.payload,packet.signature);
  const b=validateBundle(JSON.parse(bundleText)),p=JSON.parse(packet.payload);
  if(!hex(p?.candidate_blob_sha,40)||p.candidate_blob_sha===packet.prior_candidate_blob_sha||
    !hex(p.patch_sha256,64)||!hex(p.archive_sha256,64)||!hex(p.receipt_sha256,64)||
    typeof p.image_id!=='string'||!p.image_id.startsWith('sha256:')||!hex(p.image_id.slice(7),64)||
    !iso(p.finished_at)||Date.parse(p.finished_at)<tick-86400000||Date.parse(p.finished_at)>tick+300000||
    b.head_sha!==packet.draft_head_sha)fail('invalid_retest_evidence');
  // Canonical runner payload: no missing, duplicate or unreviewed claims.
  const expected=JSON.stringify({schema_version:1,cycle_id:packet.request_id,revision:packet.revision,
    bundle_sha256:packet.bundle_sha256,head_sha:packet.draft_head_sha,check_id:b.check_id,path:b.path,
    profile:profileFor(b),image_id:p.image_id,base_blob_sha:packet.prior_candidate_blob_sha,
    candidate_blob_sha:p.candidate_blob_sha,patch_sha256:p.patch_sha256,archive_sha256:p.archive_sha256,
    receipt_sha256:p.receipt_sha256,state:'profile_passed',exit_code:0,container_removed:true,
    repository_modified:false,full_ci_verified:false,release_authorized:false,finished_at:p.finished_at});
  if(packet.payload!==expected)fail('retest_binding_mismatch');
  const result=freeze({packet:JSON.parse(canonical(packet)),bundle:b,payload:p,
    packet_sha256:hash(canonical(packet)),runner_sha256:runnerPin});
  verified.add(result);return result;
}
function approvalPayload(proof,issued,expires){
  return JSON.stringify({schema_version:1,action:'publish_followup_draft',packet_sha256:proof.packet_sha256,
    issued_at:issued,expires_at:expires});
}
export function signFollowupReview(proof,explicitDigest,privateKey,now=new Date()){
  const tick=time(now);
  if(!verified.has(proof)||explicitDigest!==proof.packet_sha256||tick<Date.parse(proof.payload.finished_at)||
    tick>Date.parse(proof.payload.finished_at)+86400000)fail('explicit_current_review_required');
  const key=privateKey?.type==='private'?privateKey:createPrivateKey(privateKey);
  const der=createPublicKey(key).export({format:'der',type:'spki'}),pin=hash(der);
  if(pin===proof.runner_sha256)fail('independent_reviewer_key_required');
  trustedKey(der,pin);
  const payload=approvalPayload(proof,now.toISOString(),new Date(tick+15*60000).toISOString());
  return {payload,signature:sign('sha256',Buffer.from(REVIEW_DOMAIN+payload),{key,dsaEncoding:'ieee-p1363'}).toString('base64')};
}
export function authorizeFollowupReview(proof,envelope,reviewerDer,reviewerPin,now=new Date()){
  const tick=time(now);
  if(!verified.has(proof)||reviewerPin===proof.runner_sha256||!exact(envelope,['payload','signature']))
    fail('independent_review_required');
  signed(trustedKey(reviewerDer,reviewerPin),REVIEW_DOMAIN,envelope.payload,envelope.signature);
  const p=JSON.parse(envelope.payload);
  if(!iso(p?.issued_at)||!iso(p?.expires_at)||Date.parse(p.issued_at)<Date.parse(proof.payload.finished_at)||
    Date.parse(p.issued_at)>tick||Date.parse(p.expires_at)<=tick||
    Date.parse(p.expires_at)-Date.parse(p.issued_at)>15*60000||
    tick>Date.parse(proof.payload.finished_at)+86400000||
    envelope.payload!==approvalPayload(proof,p.issued_at,p.expires_at))fail('approval_expired_or_mismatched');
  const result=freeze({proof,reviewer_sha256:reviewerPin,approval_sha256:hash(canonical(envelope)),
    expires_at:p.expires_at});
  approved.add(result);return result;
}
export function followupBranch(proof){
  if(!verified.has(proof))fail('verified_followup_required');
  return 'fix/zev-followup/pr-'+proof.packet.draft_pull_number+'-'+proof.packet.draft_head_sha.slice(0,12)+'-'+proof.payload.candidate_blob_sha.slice(0,12);
}
const refPath=b=>'/git/ref/heads/'+b.split('/').map(encodeURIComponent).join('/');
function priorBody(body,p){
  if(typeof body!=='string'||body.length>16384)return false;
  const lines=body.split('\n').filter(l=>l.startsWith('Signed runner evidence: '));
  if(lines.length!==1)return false;
  try{
    const v=JSON.parse(lines[0].slice('Signed runner evidence: '.length));
    return exact(v,['cycle_id','revision','bundle_sha256','signer_sha256','attestation_file_sha256','signed_payload_sha256','receipt_sha256'])&&
      v.cycle_id===p.cycle_id&&v.revision===p.revision&&v.bundle_sha256===p.prior_bundle_sha256&&
      v.signer_sha256===p.prior_signer_sha256&&v.signed_payload_sha256===p.prior_attestation_sha256&&
      v.receipt_sha256===p.prior_receipt_sha256&&hex(v.attestation_file_sha256,64);
  }catch{return false;}
}
const pullRefs=(v,head,headSha,base,baseSha)=>v?.state==='open'&&v.merged===false&&repo(v.head?.repo?.full_name)&&
  repo(v.base?.repo?.full_name)&&v.head.ref===head&&v.head.sha===headSha&&v.base.ref===base&&
  (baseSha===undefined?hex(v.base.sha,40):v.base.sha===baseSha);
function validRef(v,branch,sha){return v?.ref==='refs/heads/'+branch&&v.object?.type==='commit'&&v.object.sha===sha;}
function candidateBlob(v){return hash(Buffer.concat([Buffer.from('blob '+v.length+'\0'),v]),'sha1');}

// This is an explicit, one-off, separately reviewed operation. There is no
// automatic dispatch, retry, existing-ref mutation, or recursive CI intake.
export async function publishReviewedFollowup({authorization,staged,candidate,livePacket},api,clock=()=>new Date()){
  if(!approved.has(authorization)||typeof livePacket!=='function'||typeof api!=='function')fail('independent_review_required');
  const {proof}=authorization,{packet:p,bundle:b,payload:e}=proof,branch=followupBranch(proof);
  if(!Buffer.isBuffer(candidate)||candidate.length<1||candidate.length>143072||
    staged?.state!=='patch_applied_untested'||staged.repository!==repository||staged.head_sha!==b.head_sha||
    staged.path!==b.path||staged.check_id!==b.check_id||staged.repository_modified!==false||
    staged.tests_executed!==false||staged.release_authorized!==false||
    staged.base_blob_sha!==e.base_blob_sha||staged.candidate_blob_sha!==e.candidate_blob_sha||
    staged.patch_sha256!==e.patch_sha256||candidateBlob(candidate)!==e.candidate_blob_sha||
    hash(candidate)!==staged.candidate_sha256)fail('reviewed_candidate_mismatch');
  const sourcePath='/pulls/'+p.source_pull_number,draftPath='/pulls/'+p.draft_pull_number;
  async function requireCurrent(){
    if(time(clock())>=Date.parse(authorization.expires_at))fail('review_expired');
    const live=await livePacket(p.request_id);
    if(!live||hash(canonical(live))!==proof.packet_sha256)fail('review_revoked_or_changed');
    const s=await api('GET',sourcePath),d=await api('GET',draftPath);
    if(s?.number!==p.source_pull_number||!pullRefs(s,p.base_branch,p.source_head_sha,'main')||
      d?.number!==p.draft_pull_number||d.draft!==true||d.changed_files!==1||
      !pullRefs(d,p.branch,p.draft_head_sha,p.base_branch,p.source_head_sha)||!priorBody(d.body,p))fail('source_or_draft_advanced');
    const checks=await api('GET','/commits/'+p.draft_head_sha+'/check-runs?filter=latest&per_page=100&page=1');
    if(!Array.isArray(checks?.check_runs)||checks.check_runs.length>100||checks.total_count!==checks.check_runs.length||
      checks.check_runs.filter(c=>Number.isSafeInteger(c?.id)&&String(c.id)===b.check_id&&c.head_sha===b.head_sha&&
        c.status==='completed'&&c.conclusion==='failure'&&c.app?.slug==='github-actions').length!==1)
      fail('recorded_failure_not_current');
    if(time(clock())>=Date.parse(authorization.expires_at))fail('review_expired');
  }
  async function post(path,body){await requireCurrent();return api('POST',path,body);}
  await requireCurrent();
  const parent=await api('GET','/git/commits/'+p.draft_head_sha);
  if(parent?.sha!==p.draft_head_sha||!hex(parent.tree?.sha,40)||parent.parents?.length!==1||
    parent.parents[0].sha!==p.source_head_sha)fail('reviewed_parent_mismatch');
  const files=await api('GET',draftPath+'/files?per_page=2&page=1');
  if(!Array.isArray(files)||files.length!==1||files[0].filename!==b.path||files[0].status!=='modified'||
    files[0].sha!==e.base_blob_sha)fail('prior_candidate_mismatch');
  const listPath='/pulls?state=all&head='+encodeURIComponent('MikeCy-com:'+branch)+'&per_page=10';
  const previous=await api('GET',listPath),existing=await api('GET',refPath(branch),undefined,true);
  // A prior or unconfirmed write requires an operator reconciliation, not replay.
  if(!Array.isArray(previous)||previous.length!==0||existing!==null)fail('followup_already_exists_or_unconfirmed');
  const blob=await post('/git/blobs',{content:candidate.toString('base64'),encoding:'base64'});
  if(blob?.sha!==e.candidate_blob_sha)fail('created_blob_mismatch');
  const tree=await post('/git/trees',{base_tree:parent.tree.sha,tree:[{path:b.path,mode:'100644',type:'blob',sha:blob.sha}]});
  if(!hex(tree?.sha,40)||tree.sha===parent.tree.sha||tree.truncated===true)fail('created_tree_invalid');
  const message='ZEV: independently reviewed follow-up for draft #'+p.draft_pull_number+'\n\nReview: '+authorization.approval_sha256;
  const commit=await post('/git/commits',{message,tree:tree.sha,parents:[p.draft_head_sha]});
  if(!hex(commit?.sha,40)||commit.sha===p.draft_head_sha||commit.tree?.sha!==tree.sha||commit.message!==message||
    commit.parents?.length!==1||commit.parents[0].sha!==p.draft_head_sha)fail('created_commit_mismatch');
  const ref=await post('/git/refs',{ref:'refs/heads/'+branch,sha:commit.sha});
  if(!validRef(ref,branch,commit.sha))fail('created_ref_mismatch');
  const marker='Independent follow-up review: '+JSON.stringify({request_id:p.request_id,packet_sha256:proof.packet_sha256,
    approval_sha256:authorization.approval_sha256,reviewer_sha256:authorization.reviewer_sha256});
  const body='One explicitly reviewed follow-up for draft #'+p.draft_pull_number+'.\n\n'+marker+
    '\n\nIsolated retest only; full CI, merge and release are not authorized. No recursive repair dispatch.';
  const draft=await post('/pulls',{title:'ZEV independently reviewed follow-up for #'+p.draft_pull_number,
    head:branch,base:p.branch,draft:true,body});
  const matches=v=>id(v?.number)&&v.number!==p.draft_pull_number&&v.number!==p.source_pull_number&&v.draft===true&&
    pullRefs(v,branch,commit.sha,p.branch,p.draft_head_sha)&&typeof v.body==='string'&&v.body.split('\n').includes(marker);
  if(!matches(draft))fail('followup_draft_unconfirmed');
  await requireCurrent();
  const final=await api('GET','/pulls/'+draft.number);
  if(!matches(final)||final.number!==draft.number||!validRef(await api('GET',refPath(branch)),branch,commit.sha))
    fail('followup_draft_unconfirmed');
  return {state:'reviewed_followup_draft_created',request_id:p.request_id,branch,head_sha:commit.sha,pr_number:draft.number,
    approval_sha256:authorization.approval_sha256,full_ci_verified:false,release_authorized:false};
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
          AND has_function_privilege(current_user,'zev.followup_review_packet(uuid)','EXECUTE')
          AND NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
            WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef
            AND p.oid NOT IN ('zev.followup_review_packet(uuid)'::regprocedure)
            AND has_schema_privilege(current_user,n.oid,'USAGE') AND has_function_privilege(current_user,p.oid,'EXECUTE'))`;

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
  return request=>{
    if(!guid(request))fail('invalid_request');
    const sql="SELECT CASE WHEN ("+roleProof+") THEN zev.followup_review_packet('"+request+"'::uuid)::text ELSE 'ZEV_ROLE_DENIED' END;\n";
    const result=spawnSync('psql',['-X','--no-password','-qAt','--set=ON_ERROR_STOP=1',
      '--dbname=service=zev-followup-review sslmode=verify-full connect_timeout=5 application_name=lefteria-zev-followup-review','--file=-'],
      {env,input:sql,encoding:'utf8',timeout:20000,maxBuffer:65536,stdio:['pipe','pipe','ignore']});
    if(result.error||result.status!==0||result.stdout.trim()==='ZEV_ROLE_DENIED')fail('review_database_unconfirmed');
    return result.stdout.trim()?JSON.parse(result.stdout):null;
  };
}
async function main(){
  const mode=process.argv[2],args=process.argv.slice(3);
  if(process.platform!=='linux'||typeof process.getuid!=='function'||process.getuid()===0||
    !((mode==='--inspect'&&args.length===6)||(mode==='--approve'&&args.length===8)||(mode==='--publish'&&args.length===10)))
    fail('invalid_review_command');
  const [servicePath,passPath,request,bundlePath,runnerPath,runnerPin]=args;
  const db=database(privateFile(servicePath,16384),privateFile(passPath,16384));
  const packet=db(request),bundleText=new TextDecoder('utf-8',{fatal:true}).decode(privateFile(bundlePath,32768,true));
  const proof=verifyFollowupReview(packet,bundleText,privateFile(runnerPath,512,true),runnerPin);
  if(mode==='--inspect'){
    process.stdout.write(JSON.stringify({packet_sha256:proof.packet_sha256,packet:proof.packet,bundle:proof.bundle,
      candidate_blob_sha:proof.payload.candidate_blob_sha,release_authorized:false},null,2)+'\n');return;
  }
  if(mode==='--approve'){
    const keyBytes=privateFile(args[7],8192,true);
    try{const approval=signFollowupReview(proof,args[6],createPrivateKey(keyBytes));
      process.stdout.write(JSON.stringify(approval,null,2)+'\n');}finally{keyBytes.fill(0);}
    return;
  }
  if(process.env.ZEV_REVIEWED_FOLLOWUP_PUBLISH_ENABLED!=='true')fail('reviewed_followup_publication_disabled');
  const [clone,approvalPath,reviewerPath,reviewerPin]=args.slice(6);
  const envelope=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(privateFile(approvalPath,16384,true)));
  const authorization=authorizeFollowupReview(proof,envelope,privateFile(reviewerPath,512,true),reviewerPin);
  const api=githubApi(process.env.ZEV_REPAIR_PUBLISH_TOKEN),staged=stagePatch(clone,proof.bundle);
  try{
    const candidate=readFileSync(join(staged.directory,'workspace',proof.bundle.path));
    const result=await publishReviewedFollowup({authorization,staged:staged.receipt,candidate,livePacket:db},api);
    process.stdout.write(JSON.stringify(result)+'\n');
  }finally{rmSync(staged.directory,{recursive:true,force:true});}
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{await main();}catch{process.stderr.write('ZEV follow-up review refused or unconfirmed. Reconcile any deterministic follow-up branch before further action. No release authorized.\n');process.exitCode=1;}
}
