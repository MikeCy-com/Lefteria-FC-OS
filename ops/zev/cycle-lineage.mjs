// Read-only evidence chain: ordinary, independently reconciled repair -> exact
// reviewed merge ancestry -> signed preview release -> independently observed
// runtime. This report is NEVER a deployment preflight or approval token.
import {createHash,createPublicKey,verify} from 'node:crypto';
import {DOMAIN} from './run-cycle.mjs';
import {isRepairPath} from './prepare-patch.mjs';
import {inspectPreviewReleaseEvidence,verifyPreviewReleasePlan,verifyReleaseObservation,validateReleaseRecord} from './release-control.mjs';
import {readBoundedResponse} from '../release/read-bounded-response.mjs';
import {REQUIRED_WORKFLOWS} from '../release/verify-exact-ci.mjs';

const REPO='MikeCy-com/Lefteria-FC-OS',ROOT='https://api.github.com/repos/'+REPO;
const fail=code=>{throw new Error(code);};
const hash=(v,algorithm='sha256')=>createHash(algorithm).update(v).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const id=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const number=(v,min=1,max=Number.MAX_SAFE_INTEGER)=>Number.isSafeInteger(v)&&v>=min&&v<=max;
const exact=(v,k)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const repo=v=>typeof v==='string'&&v.toLowerCase()===REPO.toLowerCase();
const time=v=>typeof v==='string'&&Number.isFinite(Date.parse(v));
const branch=v=>typeof v==='string'&&v.length<=120&&/^(feat|fix|rewrite)\//.test(v)&&!v.startsWith('fix/zev-repair/')&&
  !v.includes('..')&&v.split('/').every(s=>s.length>0&&/^[A-Za-z0-9._-]+$/.test(s)&&!s.startsWith('.')&&!s.endsWith('.')&&!s.endsWith('.lock'));
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
// Only reports actually returned by this inspector may be signed in-process.
const inspectedReports=new WeakMap();
export function matchesCycleInspection(report,packet){
  return inspectedReports.has(report)&&inspectedReports.get(report)===canonical(packet);
}
const packetKeys=['schema_version','repository','cycle_id','revision','source_pull_number','source_head_sha','check_id','path',
  'draft_pull_number','draft_head_sha','base_branch','branch','bundle_sha256','attestation_sha256','report_sha256',
  'signer_sha256','payload','signature','reconciled_at'];
const buildKeys=['schema_version','cycle_id','revision','bundle_sha256','head_sha','check_id','path','profile','image_id','base_blob_sha',
  'candidate_blob_sha','patch_sha256','archive_sha256','receipt_sha256','state','exit_code','container_removed','repository_modified',
  'full_ci_verified','release_authorized','finished_at'];

export function verifyCyclePacket(packet,runnerDer,runnerPin,now=new Date()){
  if(!exact(packet,packetKeys)||packet.schema_version!==1||packet.repository!==REPO||!id(packet.cycle_id)||
    ![2,5].includes(packet.revision)||!number(packet.source_pull_number,1,2147483647)||!number(packet.draft_pull_number,1,2147483647)||
    packet.source_pull_number===packet.draft_pull_number||!hex(packet.source_head_sha,40)||!hex(packet.draft_head_sha,40)||
    packet.source_head_sha===packet.draft_head_sha||!branch(packet.base_branch)||!isRepairPath(packet.path)||
    typeof packet.check_id!=='string'||!/^[1-9][0-9]{0,18}$/.test(packet.check_id)||
    !['bundle_sha256','attestation_sha256','report_sha256','signer_sha256'].every(k=>hex(packet[k],64))||
    !time(packet.reconciled_at)||Date.parse(packet.reconciled_at)>now.getTime()+30000||
    !Buffer.isBuffer(runnerDer)||runnerDer.length<1||runnerDer.length>512||!hex(runnerPin,64)||
    hash(runnerDer)!==runnerPin||packet.signer_sha256!==runnerPin||
    typeof packet.payload!=='string'||Buffer.byteLength(packet.payload)<1||Buffer.byteLength(packet.payload)>8192||
    hash(packet.payload)!==packet.attestation_sha256||typeof packet.signature!=='string'||packet.signature.length!==88||
    hash(packet.payload+'\n'+packet.signature)!==packet.report_sha256)fail('cycle_packet_invalid');
  const key=createPublicKey({key:runnerDer,format:'der',type:'spki'}),sig=Buffer.from(packet.signature,'base64');
  if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||
    !key.export({format:'der',type:'spki'}).equals(runnerDer)||sig.length!==64||sig.toString('base64')!==packet.signature||
    !verify('sha256',Buffer.from(DOMAIN+packet.payload),{key,dsaEncoding:'ieee-p1363'},sig))fail('cycle_runner_signature_invalid');
  const p=JSON.parse(packet.payload);
  if(!exact(p,buildKeys)||JSON.stringify(Object.fromEntries(buildKeys.map(k=>[k,p[k]])))!==packet.payload||
    p.schema_version!==1||p.cycle_id!==packet.cycle_id||p.revision!==packet.revision||p.bundle_sha256!==packet.bundle_sha256||
    p.head_sha!==packet.source_head_sha||p.check_id!==packet.check_id||p.path!==packet.path||
    p.profile!==(p.path.startsWith('backend/')?'backend':'frontend')||typeof p.image_id!=='string'||!/^sha256:[0-9a-f]{64}$/.test(p.image_id)||
    !hex(p.base_blob_sha,40)||!hex(p.candidate_blob_sha,40)||p.base_blob_sha===p.candidate_blob_sha||
    !['patch_sha256','archive_sha256','receipt_sha256'].every(k=>hex(p[k],64))||
    p.state!=='profile_passed'||p.exit_code!==0||p.container_removed!==true||p.repository_modified!==false||
    p.full_ci_verified!==false||p.release_authorized!==false||!time(p.finished_at)||
    Date.parse(p.finished_at)>Date.parse(packet.reconciled_at)+300000||
    Date.parse(p.finished_at)>now.getTime()+30000||
    packet.branch!=='fix/zev-repair/pr-'+packet.source_pull_number+'-'+p.head_sha.slice(0,12)+'-'+p.candidate_blob_sha.slice(0,12))
    fail('cycle_build_binding_invalid');
  return {packet,payload:p};
}

function reader(fetchImpl,token){
  if(typeof fetchImpl!=='function'||typeof token!=='string'||token.length>1024||/[\r\n]/.test(token))fail('cycle_reader_invalid');
  let calls=0;
  const deadline=AbortSignal.timeout(90000);
  const bounded=async(url,options={})=>{
    if(++calls>80||typeof url!=='string'||!url.startsWith(ROOT+'/')||url.includes('#')||
      options.method!=='GET'||options.redirect!=='error')fail('cycle_read_scope_refused');
    const response=await fetchImpl(url,{...options,signal:AbortSignal.any([deadline,options.signal??AbortSignal.timeout(15000)])});
    if(response?.ok!==true)fail('cycle_github_unavailable');
    const content=await readBoundedResponse(response,1024*1024);
    return new Response(content,{status:200,headers:{'Content-Type':'application/json'}});
  };
  const get=async path=>JSON.parse(await readBoundedResponse(await bounded(ROOT+path,{method:'GET',redirect:'error',
    headers:{Accept:'application/vnd.github+json','X-GitHub-Api-Version':'2022-11-28',
      ...(token?{Authorization:'Bearer '+token}:{})}}),1024*1024));
  return {get,bounded};
}
function pullIdentity(pr,n,base,head){
  return pr?.number===n&&pr.state==='closed'&&pr.merged===true&&pr.draft===false&&repo(pr.base?.repo?.full_name)&&
    repo(pr.head?.repo?.full_name)&&pr.base.ref===base&&pr.head.ref===head&&hex(pr.head.sha,40)&&
    hex(pr.merge_commit_sha,40)&&number(pr.user?.id)&&time(pr.merged_at);
}
async function exactReview(get,pr,reviewerId){
  // A full first page is ambiguous. The pinned human reviewer must be
  // different from the PR author and approve the exact final reviewed head.
  if(pr.user.id===reviewerId)fail('cycle_review_not_independent');
  const reviews=await get('/pulls/'+pr.number+'/reviews?per_page=100&page=1');
  if(!Array.isArray(reviews)||reviews.length>=100)fail('cycle_review_inventory_unconfirmed');
  const rows=reviews.filter(r=>r?.user?.id===reviewerId);
  if(!rows.length||rows.some(r=>!number(r.id)||!time(r.submitted_at)))fail('cycle_review_missing');
  const latest=rows.sort((a,b)=>Date.parse(b.submitted_at)-Date.parse(a.submitted_at)||b.id-a.id)[0];
  if(latest.user.type!=='User'||latest.state!=='APPROVED'||latest.commit_id!==pr.head.sha||
    Date.parse(latest.submitted_at)>Date.parse(pr.merged_at))fail('cycle_review_not_exact');
  return latest.id;
}
async function exactPullCi(get,pr){
  const runs=await get('/actions/runs?head_sha='+pr.head.sha+'&event=pull_request&per_page=100');
  if(!Array.isArray(runs?.workflow_runs)||!number(runs.total_count,0)||runs.total_count!==runs.workflow_runs.length||
    runs.workflow_runs.length>=100)fail('cycle_pull_ci_inventory_unconfirmed');
  for(const [name,expected] of Object.entries(REQUIRED_WORKFLOWS)){
    const matches=runs.workflow_runs.filter(r=>r?.name===name&&r.event==='pull_request'&&r.head_sha===pr.head.sha&&
      r.head_branch===pr.head.ref&&repo(r.repository?.full_name)&&repo(r.head_repository?.full_name)&&
      number(r.id)&&Array.isArray(r.pull_requests)&&r.pull_requests.some(p=>p?.number===pr.number&&p.head?.sha===pr.head.sha));
    const r=matches.sort((a,b)=>b.id-a.id)[0];
    if(!r||r.status!=='completed'||r.conclusion!=='success'||!time(r.updated_at)||
      Date.parse(r.updated_at)>Date.parse(pr.merged_at))fail('cycle_exact_pull_ci_not_passed');
    const jobs=await get('/actions/runs/'+r.id+'/jobs?per_page=100&filter=latest');
    if(!Array.isArray(jobs?.jobs)||!number(jobs.total_count,0)||jobs.total_count!==jobs.jobs.length||jobs.jobs.length>=100||
      expected.some(name=>{
        const matches=jobs.jobs.filter(j=>j?.name===name);
        return matches.length!==1||matches[0].status!=='completed'||matches[0].conclusion!=='success'||
          (matches[0].head_sha!==undefined&&matches[0].head_sha!==pr.head.sha)||!time(matches[0].completed_at)||
          Date.parse(matches[0].completed_at)>Date.parse(pr.merged_at);
      })||jobs.jobs.some(j=>['failure','cancelled','timed_out','action_required','startup_failure','stale'].includes(j?.conclusion)))
      fail('cycle_exact_pull_ci_not_passed');
  }
}
async function commit(get,sha){
  const c=await get('/git/commits/'+sha);
  if(c?.sha!==sha||!hex(c.tree?.sha,40)||!Array.isArray(c.parents)||c.parents.some(p=>!hex(p?.sha,40)))
    fail('cycle_commit_unconfirmed');
  return c;
}
async function ancestor(get,base,head){
  if(base===head)return;
  const result=await get('/compare/'+base+'...'+head+'?per_page=1&page=1');
  if(result?.status!=='ahead'||result.base_commit?.sha!==base||result.merge_base_commit?.sha!==base||
    !number(result.ahead_by)||result.behind_by!==0)fail('cycle_merge_ancestry_unconfirmed');
}
// Use nonrecursive Git trees rather than Contents API symlink resolution.
// Every path component is pinned by its parent tree and the final mode.
async function readTree(get,sha){
  const v=await get('/git/trees/'+sha);
  if(v?.sha!==sha||v.truncated!==false||!Array.isArray(v.tree)||v.tree.length>10000||
    new Set(v.tree.map(r=>r?.path)).size!==v.tree.length||
    v.tree.some(r=>typeof r?.path!=='string'||!r.path||r.path.includes('/')||!hex(r.sha,40)||
      !['tree','blob','commit'].includes(r.type)||typeof r.mode!=='string'))fail('cycle_tree_unconfirmed');
  return v.tree;
}
async function singlePathRepair(get,original,repair,p){
  let baseTree=original.tree.sha,repairTree=repair.tree.sha;
  const segments=p.path.split('/');
  const siblings=(rows,name)=>canonical(rows.filter(r=>r.path!==name).map(({path,type,mode,sha})=>({path,type,mode,sha}))
    .sort((a,b)=>a.path<b.path?-1:a.path>b.path?1:0));
  for(let i=0;i<segments.length;i++){
    const name=segments[i],before=await readTree(get,baseTree),after=await readTree(get,repairTree);
    const a=before.find(r=>r.path===name),b=after.find(r=>r.path===name);
    if(!a||!b||a.type!==b.type||a.mode!==b.mode||siblings(before,name)!==siblings(after,name))fail('cycle_repair_changed_extra_paths');
    if(i===segments.length-1){
      if(a.type!=='blob'||a.mode!=='100644'||a.sha!==p.base_blob_sha||b.sha!==p.candidate_blob_sha)
        fail('cycle_exact_tested_blob_not_preserved');
      return;
    }
    if(a.type!=='tree'||a.mode!=='040000')fail('cycle_tree_path_changed');
    baseTree=a.sha;repairTree=b.sha;
  }
  fail('cycle_blob_missing');
}
async function treeBlob(get,c,path){
  let tree=c.tree.sha;
  const segments=path.split('/');
  for(let i=0;i<segments.length;i++){
    const rows=(await readTree(get,tree)).filter(r=>r.path===segments[i]);
    if(rows.length!==1)fail('cycle_blob_missing');
    const r=rows[0];
    if(i===segments.length-1){
      if(r.type!=='blob'||r.mode!=='100644')fail('cycle_blob_not_regular');
      return r.sha;
    }
    if(r.type!=='tree'||r.mode!=='040000')fail('cycle_tree_path_changed');
    tree=r.sha;
  }
  fail('cycle_blob_missing');
}

export async function inspectCycleLineage({packet,runnerDer,runnerPin,reviewerId,releaseEnvelope,operatorDer,operatorPin,
  monitorDer,monitorPin,observationEnvelope,manifestBytes,readRecord,readPacket,fetchImpl=fetch,token='',clock=()=>new Date()}){
  const stages=[];
  let candidateSha=null,releaseId=null,planSha256=null;
  const report=(state,reason=null,details={})=>{
    const value=Object.freeze({schema_version:1,repository:REPO,environment:'preview',
      cycle_id:id(packet?.cycle_id)?packet.cycle_id:null,revision:[2,5].includes(packet?.revision)?packet.revision:null,
      candidate_sha:candidateSha,release_id:releaseId,plan_sha256:planSha256,state,reason,
      stages:Object.freeze([...stages]),...details,checked_at:clock().toISOString(),
      deployment_authorized:false,production_authorized:false});
    if(packet&&typeof packet==='object')inspectedReports.set(value,canonical(packet));
    return value;
  };
  try{
    if(!number(reviewerId)||typeof readRecord!=='function'||typeof readPacket!=='function'||
      new Set([runnerPin,operatorPin,monitorPin]).size!==3)fail('cycle_independent_readers_required');
    const {payload:p}=verifyCyclePacket(packet,runnerDer,runnerPin,clock());
    stages.push('signed_isolated_build');
    // Publication proof comes only from the scoped reconciled DB dossier.
    if(canonical(await readPacket())!==canonical(packet))fail('cycle_packet_changed');
    stages.push('independently_reconciled_publication');
    const proof=verifyPreviewReleasePlan(releaseEnvelope,operatorDer,operatorPin,clock()),plan=proof.plan;
    candidateSha=plan.source_sha;releaseId=plan.release_id;planSha256=proof.plan_sha256;
    const {get,bounded}=reader(fetchImpl,token);
    const check=await get('/check-runs/'+packet.check_id);
    if(String(check?.id)!==packet.check_id||check.head_sha!==p.head_sha||check.status!=='completed'||
      check.conclusion!=='failure'||check.app?.slug!=='github-actions')fail('cycle_original_failure_unconfirmed');
    const draft=await get('/pulls/'+packet.draft_pull_number),source=await get('/pulls/'+packet.source_pull_number);
    if(!pullIdentity(draft,packet.draft_pull_number,packet.base_branch,packet.branch)||
      draft.head.sha!==packet.draft_head_sha||!pullIdentity(source,packet.source_pull_number,'main',packet.base_branch)||
      Date.parse(draft.merged_at)>Date.parse(source.merged_at)||Date.parse(source.merged_at)>Date.parse(plan.approved_at))
      fail('cycle_exact_merged_pulls_required');
    const evidence={cycle_id:packet.cycle_id,revision:packet.revision,bundle_sha256:p.bundle_sha256,signer_sha256:runnerPin,
      attestation_file_sha256:hash(JSON.stringify({payload:packet.payload,signature:packet.signature},null,2)+'\n'),
      signed_payload_sha256:packet.attestation_sha256,receipt_sha256:p.receipt_sha256};
    if(typeof draft.body!=='string'||!draft.body.split('\n').includes('Signed runner evidence: '+JSON.stringify(evidence)))
      fail('cycle_draft_attestation_mismatch');
    const draftReview=await exactReview(get,draft,reviewerId),sourceReview=await exactReview(get,source,reviewerId);
    await exactPullCi(get,draft);await exactPullCi(get,source);
    stages.push('exact_pull_ci_and_independent_reviews');
    const original=await commit(get,p.head_sha),repair=await commit(get,draft.head.sha);
    const mergedRepair=await commit(get,draft.merge_commit_sha),mergedSource=await commit(get,source.merge_commit_sha);
    if(repair.parents.length!==1||repair.parents[0].sha!==p.head_sha||
      mergedRepair.parents.length!==2||mergedRepair.parents[0].sha!==p.head_sha||mergedRepair.parents[1].sha!==draft.head.sha||
      mergedSource.parents.length!==2||mergedSource.parents[1].sha!==source.head.sha)
      fail('cycle_merge_commit_history_required');
    await ancestor(get,draft.merge_commit_sha,source.head.sha);
    await ancestor(get,source.merge_commit_sha,plan.source_sha);
    const releaseCommit=await commit(get,plan.source_sha);
    await singlePathRepair(get,original,repair,p);
    if(await treeBlob(get,releaseCommit,p.path)!==p.candidate_blob_sha)fail('cycle_exact_tested_blob_not_preserved');
    stages.push('exact_reviewed_merge_and_tested_blob');
    const evidenceCheck=await inspectPreviewReleaseEvidence(proof,{manifestBytes,fetchImpl:bounded,token,clock});
    if(evidenceCheck.ready!==true)fail('cycle_exact_main_release_not_verified');
    stages.push('exact_main_ci_protection_and_bundle');
    const revision=await readRecord(plan.release_id);
    if(revision===null)return report('waiting_runtime','cycle_release_not_prepared',{draft_review_id:draftReview,source_review_id:sourceReview});
    validateReleaseRecord(revision);
    if(revision.release_id!==plan.release_id||revision.plan_sha256!==proof.plan_sha256||
      revision.target_id!==plan.target_id||revision.rollback_until!==plan.rollback_until||
      revision.monitor_sha256!==monitorPin||Date.parse(revision.updated_at)>clock().getTime())
      fail('cycle_release_journal_mismatch');
    // Read the exact current monitor envelope from the independent monitor,
    // not from a browser or release dispatch receipt.
    if(observationEnvelope===null)return report('waiting_runtime','cycle_monitor_unavailable');
    const envelope=typeof observationEnvelope==='function'?await observationEnvelope():observationEnvelope;
    if(envelope===null)return report('waiting_runtime','cycle_monitor_unavailable');
    const observation=verifyReleaseObservation(proof,envelope,monitorDer,monitorPin,clock());
    if(observation.data.sequence!==revision.last_sequence||observation.evidence_sha256!==revision.last_evidence_sha256||
      observation.data.observed_at!==revision.last_observed_at||revision.streak_count!==3||
      Date.parse(revision.last_observed_at)-Date.parse(revision.streak_started_at)<60000||
      !Object.values(observation.data.health).every(v=>v==='healthy'))
      return report('waiting_runtime','cycle_runtime_not_confirmed',{journal_state:revision.state});
    if(canonical(await readRecord(plan.release_id))!==canonical(revision)||
      canonical(await readPacket())!==canonical(packet))fail('cycle_evidence_changed');
    const main=await get('/branches/main');
    if(main.name!=='main'||main.commit?.sha!==plan.source_sha)fail('cycle_main_advanced');
    if(clock().getTime()>=Date.parse(plan.rollback_until)||clock().getTime()-Date.parse(observation.data.observed_at)>120000)
      fail('cycle_observation_expired');
    if(revision.state==='healthy'&&revision.streak==='healthy'&&observation.kind==='candidate'){
      stages.push('candidate_runtime_confirmed');
      return report('verified_preview',null,{draft_review_id:draftReview,source_review_id:sourceReview,
        journal_revision:revision.revision,observation_sha256:observation.evidence_sha256,observed_at:observation.data.observed_at});
    }
    if(revision.state==='rolled_back'&&revision.rollback_attempted&&revision.streak==='rollback_healthy'&&observation.kind==='previous'){
      stages.push('previous_runtime_recovered');
      return report('recovered_previous','cycle_candidate_not_certified',{journal_revision:revision.revision,
        observation_sha256:observation.evidence_sha256,observed_at:observation.data.observed_at});
    }
    return report('waiting_runtime','cycle_runtime_not_confirmed',{journal_state:revision.state});
  }catch(e){
    // Avoid leaking HTTP response content, private evidence or host paths.
    const reason=typeof e?.message==='string'&&/^cycle_[a-z_]+$/.test(e.message)?e.message:'cycle_evidence_unavailable';
    return report('blocked',reason);
  }
}
