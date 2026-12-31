#!/usr/bin/env node
// Trusted publication-side operator tool. Never run on the candidate build VM
// or expose its write credential to a model, web API, build or candidate code.
import {createHash} from 'node:crypto';
import {request as httpsRequest} from 'node:https';
import {lstatSync,readFileSync,rmSync} from 'node:fs';
import {join,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {stagePatch,validateBundle} from './prepare-patch.mjs';
import {profileFor} from './run-candidate.mjs';

const repository='MikeCy-com/Lefteria-FC-OS',owner='MikeCy-com',root='/repos/'+repository;
const sha=v=>typeof v==='string'&&v.length===40&&!/[^0-9a-f]/.test(v);
const digest=v=>typeof v==='string'&&v.length===64&&!/[^0-9a-f]/.test(v);
const hash=(bytes,algorithm='sha256')=>createHash(algorithm).update(bytes).digest('hex');
const blobSha=bytes=>hash(Buffer.concat([Buffer.from('blob '+bytes.length+'\0'),bytes]),'sha1');
const fail=code=>{throw new Error(code);};
const exact=(v,keys)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(n,min,max)=>Number.isSafeInteger(n)&&n>=min&&n<=max;
const repoMatches=value=>typeof value==='string'&&value.toLowerCase()===repository.toLowerCase();
const branchPrefix='fix/zev-repair/';
const targetBranch=v=>typeof v==='string'&&v.length<=120&&['feat/','fix/','rewrite/'].some(p=>v.startsWith(p))&&
  !v.startsWith(branchPrefix)&&!v.includes('..')&&v.split('/').every(s=>s.length>0&&
  !s.startsWith('.')&&!s.endsWith('.')&&!s.endsWith('.lock')&&!/[^A-Za-z0-9._-]/.test(s));
const receiptKeys=['schema_version','head_sha','check_id','path','profile','image_id','base_blob_sha','candidate_blob_sha',
  'patch_sha256','source_entries','source_bytes','archive_bytes','archive_sha256','state','exit_code','container_removed',
  'repository_modified','full_ci_verified','release_authorized'];

export function validatePublication(bundle,receipt,staged,candidate,pullNumber){
  const b=validateBundle(bundle);
  if(!number(pullNumber,1,2147483647)||!exact(receipt,receiptKeys)||
    receipt.schema_version!==1||receipt.head_sha!==b.head_sha||receipt.check_id!==b.check_id||receipt.path!==b.path||
    receipt.profile!==profileFor(b)||typeof receipt.image_id!=='string'||!receipt.image_id.startsWith('sha256:')||
    !digest(receipt.image_id.slice(7))||!sha(receipt.base_blob_sha)||!sha(receipt.candidate_blob_sha)||
    !digest(receipt.patch_sha256)||!digest(receipt.archive_sha256)||!number(receipt.source_entries,1,30000)||
    !number(receipt.source_bytes,1,1024*1024*1024)||!number(receipt.archive_bytes,receipt.source_bytes,1088*1024*1024)||
    receipt.state!=='profile_passed'||receipt.exit_code!==0||receipt.container_removed!==true||
    receipt.repository_modified!==false||receipt.full_ci_verified!==false||receipt.release_authorized!==false||
    staged?.state!=='patch_applied_untested'||staged.repository!==repository||staged.head_sha!==b.head_sha||
    staged.path!==b.path||staged.check_id!==b.check_id||staged.repository_modified!==false||
    staged.tests_executed!==false||staged.release_authorized!==false||
    receipt.base_blob_sha!==staged.base_blob_sha||receipt.candidate_blob_sha!==staged.candidate_blob_sha||
    receipt.patch_sha256!==staged.patch_sha256||!Buffer.isBuffer(candidate)||candidate.length<1||candidate.length>143072||
    blobSha(candidate)!==staged.candidate_blob_sha||hash(candidate)!==staged.candidate_sha256)fail('unverified_candidate');
  return b;
}

export function approvalReceipt(bytes,approvedHash){
  if(!Buffer.isBuffer(bytes)||bytes.length<1||bytes.length>32768||!digest(approvedHash)||hash(bytes)!==approvedHash)
    fail('approval_digest_mismatch');
  return JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes));
}

export function repairBranch(pullNumber,b,receipt){
  if(!number(pullNumber,1,2147483647)||!sha(b.head_sha)||!sha(receipt.candidate_blob_sha))fail('invalid_branch_inputs');
  return branchPrefix+'pr-'+pullNumber+'-'+b.head_sha.slice(0,12)+'-'+receipt.candidate_blob_sha.slice(0,12);
}

function sourcePull(p,b,pullNumber){
  if(p?.number!==pullNumber||p.state!=='open'||p.merged===true||p.base?.ref!=='main'||
    !repoMatches(p.base?.repo?.full_name)||!repoMatches(p.head?.repo?.full_name)||p.head?.sha!==b.head_sha||
    !targetBranch(p.head.ref))fail('stale_or_unsupported_source_pr');
  return p.head.ref;
}

function readRef(ref,branch){
  if(!ref||ref.ref!=='refs/heads/'+branch||ref.object?.type!=='commit'||!sha(ref.object.sha))fail('invalid_remote_ref');
  return ref.object.sha;
}

function exactCommit(c,tree,parent,message){
  if(!sha(c?.sha)||c.tree?.sha!==tree||c.message!==message||!Array.isArray(c.parents)||
    c.parents.length!==1||c.parents[0].sha!==parent)fail('branch_commit_mismatch');
  return c.sha;
}

function verifyDraft(p,branch,base,head,baseSha){
  if(!number(p?.number,1,2147483647)||p.state!=='open'||p.draft!==true||p.merged===true||
    !repoMatches(p.head?.repo?.full_name)||!repoMatches(p.base?.repo?.full_name)||
    p.head.ref!==branch||p.head.sha!==head||p.base.ref!==base||p.base.sha!==baseSha)fail('draft_pr_mismatch');
  return p.number;
}

function observedCodes(annotations,b){
  if(!Array.isArray(annotations)||annotations.length>5)fail('annotations_unavailable');
  const end=b.start_line+b.original_lines.length-1,found=new Set();
  for(const a of annotations){
    if(a?.annotation_level!=='failure'||a.path!==b.path||a.start_line!==b.start_line||a.end_line!==end)continue;
    for(const text of [a.title,a.message]){
      if(typeof text!=='string')continue;
      for(const match of text.slice(0,4096).matchAll(/(?<![A-Za-z0-9])(?:CS|TS)[0-9]{4,5}(?![A-Za-z0-9])/g))found.add(match[0]);
    }
  }
  if(!b.error_codes.every(c=>found.has(c)))fail('recorded_failure_not_confirmed');
}

const refPath=branch=>'/git/ref/heads/'+branch.split('/').map(encodeURIComponent).join('/');

// A fixed-origin transport. The injected API in unit tests is a synthetic fake.
export async function publishRepair({bundle,receipt,staged,candidate,pullNumber},api){
  const b=validatePublication(bundle,receipt,staged,candidate,pullNumber);
  const branch=repairBranch(pullNumber,b,receipt);
  const base=sourcePull(await api('GET','/pulls/'+pullNumber),b,pullNumber);
  async function requireCurrent(){
    if(sourcePull(await api('GET','/pulls/'+pullNumber),b,pullNumber)!==base||
      readRef(await api('GET',refPath(base)),base)!==b.head_sha)fail('source_branch_advanced');
  }
  await requireCurrent();
  const check=await api('GET','/check-runs/'+b.check_id);
  if(String(check?.id)!==b.check_id||check.head_sha!==b.head_sha||check.status!=='completed'||
    check.conclusion!=='failure'||check.app?.slug!=='github-actions')fail('recorded_failure_not_confirmed');
  observedCodes(await api('GET','/check-runs/'+b.check_id+'/annotations?per_page=5&page=1'),b);
  const parent=await api('GET','/git/commits/'+b.head_sha);
  if(parent?.sha!==b.head_sha||!sha(parent.tree?.sha))fail('remote_parent_mismatch');
  const file=await api('GET','/contents/'+b.path.split('/').map(encodeURIComponent).join('/')+'?ref='+b.head_sha);
  if(file?.path!==b.path||file.type!=='file'||file.sha!==staged.base_blob_sha)fail('remote_blob_mismatch');
  const listPath='/pulls?state=all&head='+encodeURIComponent(owner+':'+branch)+'&per_page=10';
  const previous=await api('GET',listPath);
  if(!Array.isArray(previous)||previous.length>1)fail('existing_pr_ambiguous');
  if(previous.length&&(!number(previous[0]?.number,1,2147483647)||previous[0].state!=='open'||previous[0].draft!==true||
    previous[0].head?.ref!==branch||previous[0].base?.ref!==base||!repoMatches(previous[0].head?.repo?.full_name)||
    !repoMatches(previous[0].base?.repo?.full_name)))fail('existing_pr_not_reusable');
  const existing=await api('GET',refPath(branch),undefined,true);
  if(existing===null&&previous.length)fail('existing_pr_missing_branch');
  if(existing!==null){
    const current=readRef(existing,branch);
    if(previous.length)verifyDraft(previous[0],branch,base,current,b.head_sha);
  }

  // Recheck the target before the first write. Unattached Git objects may
  // remain after an interrupted request, but no existing ref is ever updated.
  await requireCurrent();
  const blob=await api('POST','/git/blobs',{content:candidate.toString('base64'),encoding:'base64'});
  if(blob?.sha!==staged.candidate_blob_sha)fail('created_blob_mismatch');
  const tree=await api('POST','/git/trees',{base_tree:parent.tree.sha,tree:[{path:b.path,mode:'100644',type:'blob',sha:blob.sha}]});
  if(!sha(tree?.sha)||tree.sha===parent.tree.sha||tree.truncated===true)fail('created_tree_invalid');
  const message='ZEV: reviewed repair candidate for PR #'+pullNumber+'\n\nBase: '+b.head_sha+'\nCandidate blob: '+blob.sha;
  let head;
  if(existing!==null){
    const current=readRef(existing,branch);
    head=exactCommit(await api('GET','/git/commits/'+current),tree.sha,b.head_sha,message);
    if(head!==current)fail('existing_branch_mismatch');
  }else{
    const commit=await api('POST','/git/commits',{message,tree:tree.sha,parents:[b.head_sha]});
    head=exactCommit(commit,tree.sha,b.head_sha,message);
    await requireCurrent();
    const ref=await api('POST','/git/refs',{ref:'refs/heads/'+branch,sha:head});
    if(readRef(ref,branch)!==head)fail('created_ref_mismatch');
  }
  if(readRef(await api('GET',refPath(branch)),branch)!==head)fail('repair_branch_advanced');
  await requireCurrent();
  let draft;
  if(previous.length){
    draft=await api('GET','/pulls/'+previous[0].number);
  }else{
    const latest=await api('GET',listPath);
    if(!Array.isArray(latest)||latest.length>1)fail('existing_pr_ambiguous');
    if(latest.length){
      verifyDraft(latest[0],branch,base,head,b.head_sha);
      draft=latest[0];
    }
    else draft=await api('POST','/pulls',{
      title:'ZEV repair candidate for PR #'+pullNumber,
      head:branch,base,draft:true,
      body:'Stacked repair candidate for PR #'+pullNumber+'.\n\n'+
        'Original head: '+b.head_sha+'\nCandidate commit: '+head+'\n'+
        'Limited offline profile: '+receipt.profile+' (reported passed)\n'+
        'Patch SHA-256: '+receipt.patch_sha256+'\n\n'+
        'The local profile is not full CI or independent release approval. Review the exact diff, rerun required checks, and verify branch protection. Do not merge or deploy automatically.'
    });
  }
  const prNumber=verifyDraft(draft,branch,base,head,b.head_sha);
  // A concurrent base change can make the draft stale after creation. Fail
  // closed; do not delete, retarget, overwrite or silently merge anything.
  await requireCurrent();
  const confirmed=await api('GET','/pulls/'+prNumber);
  if(verifyDraft(confirmed,branch,base,head,b.head_sha)!==prNumber)fail('draft_pr_mismatch');
  if(readRef(await api('GET',refPath(branch)),branch)!==head)fail('repair_branch_advanced');
  return {schema_version:1,repository,source_pr:pullNumber,source_head:b.head_sha,base_branch:base,
    branch,head_sha:head,pr_number:prNumber,pr_url:'https://github.com/'+repository+'/pull/'+prNumber,
    state:'draft_pr_created_or_reused',full_ci_verified:false,release_authorized:false};
}

function githubApi(token){
  if(typeof token!=='string'||token.length<30||token.length>256||!token.startsWith('github_pat_')||/[^A-Za-z0-9_]/.test(token))
    fail('separate_fine_grained_publish_token_required');
  let calls=0;
  const deadline=AbortSignal.timeout(90000);
  return (method,path,body,optional404=false)=>{
    if(++calls>32||!['GET','POST'].includes(method)||typeof path!=='string'||!path.startsWith('/')||
      path.startsWith('//')||/[\r\n]/.test(path))fail('publication_request_limit');
    const payload=body===undefined?undefined:JSON.stringify(body);
    return new Promise((resolve,reject)=>{
      const req=httpsRequest({hostname:'api.github.com',port:443,path:root+path,method,agent:false,
        signal:AbortSignal.any([deadline,AbortSignal.timeout(8000)]),headers:{
          'Authorization':'Bearer '+token,'Accept':'application/vnd.github+json',
          'User-Agent':'Lefteria-ZEV-Reviewed-Publisher/1.0','X-GitHub-Api-Version':'2022-11-28',
          ...(payload===undefined?{}:{'Content-Type':'application/json','Content-Length':Buffer.byteLength(payload)})
        }},res=>{
        if(optional404&&res.statusCode===404){res.destroy();resolve(null);return;}
        if(![200,201].includes(res.statusCode)){res.destroy();reject(new Error('github_request_failed'));return;}
        let size=0;const chunks=[];
        res.on('data',chunk=>{
          size+=chunk.length;
          if(size>1024*1024){res.destroy();reject(new Error('github_response_too_large'));return;}
          chunks.push(chunk);
        });
        res.on('error',()=>reject(new Error('github_response_failed')));
        res.on('end',()=>{try{resolve(JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(Buffer.concat(chunks))));}
          catch{reject(new Error('github_response_invalid'));}});
      });
      req.on('error',()=>reject(new Error('github_request_failed')));
      req.end(payload);
    });
  };
}

function boundedFile(path){
  const p=resolve(path),s=lstatSync(p);
  if(!s.isFile()||s.size<1||s.size>32768)fail('invalid_input_file');
  const bytes=readFileSync(p);
  if(bytes.length>32768)fail('invalid_input_file');
  return bytes;
}

async function main(){
  // The approval digest is an explicit operator acknowledgement, not a signature.
  // Obtain the receipt from a trusted runner, review the candidate and the
  // exact-head CI workflow privileges before enabling the separate credential.
  if(process.platform==='win32'||process.argv.length!==8||process.argv[2]!=='--publish-reviewed')
    fail('usage: node ops/zev/publish-repair.mjs --publish-reviewed TRUSTED_CLONE BUNDLE_JSON BUILD_RECEIPT_JSON ORIGINAL_PR APPROVED_RECEIPT_SHA256');
  const bundle=validateBundle(JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(boundedFile(process.argv[4]))));
  const receipt=approvalReceipt(boundedFile(process.argv[5]),process.argv[7]);
  const raw=process.argv[6];
  if(!/^[1-9][0-9]{0,9}$/.test(raw)||raw.length>10||/[^0-9]/.test(raw))fail('invalid_source_pr');
  const pullNumber=Number(raw);
  if(!number(pullNumber,1,2147483647))fail('invalid_source_pr');
  const api=githubApi(process.env.ZEV_REPAIR_PUBLISH_TOKEN);
  const staged=stagePatch(process.argv[3],bundle);
  try{
    const candidate=readFileSync(join(staged.directory,'workspace',bundle.path));
    const result=await publishRepair({bundle,receipt,staged:staged.receipt,candidate,pullNumber},api);
    process.stdout.write(JSON.stringify(result)+'\n');
  }finally{rmSync(staged.directory,{recursive:true,force:true});}
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{await main();}
  catch{process.stderr.write('ZEV publication refused or unconfirmed. Inspect the deterministic repair branch and existing draft before retrying. No release authorized.\n');process.exitCode=1;}
}
