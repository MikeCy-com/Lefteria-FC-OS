// Trusted one-shot bridge from an independently reviewed request to the
// existing signed preview release policy. No shell, timer, production action,
// automatic enable, or database restore capability.
import {reviewPreviewRequest} from './preview-release-review.mjs';
import {dispatchDeployment,dispatchAutomaticRollback,dispatchPreviewPause} from './release-control.mjs';
const approved=new WeakSet();
const fail=code=>{throw new Error(code);};
const keys=(v,k)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).sort().join(',')===k;
const id=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';

// A protected filesystem event may forward exactly one deployment. It cannot
// choose the action or replace the independent database review and claim.
export function consumePromotionTicket(bytes,reserve){
  if(!Buffer.isBuffer(bytes)||bytes.length!==109)fail('invalid_preview_ticket');
  const match=/^deploy ([0-9a-f-]{36}) ([0-9a-f]{64})\n$/.exec(bytes.toString('utf8'));
  if(!match||!id(match[1]))fail('invalid_preview_ticket');
  if(reserve(match[1],bytes)!==true)fail('preview_ticket_not_consumed');
  return Object.freeze({requestId:match[1],action:'deploy',planSha256:match[2]});
}

// The host supplies a signature-verified observation on every call, including
// after the schema checks. Do not accept older, conflicting or unhealthy samples.
export function promotionGuard({proof,ticket,read,enabled,timersActive,currentObservation,clock=()=>new Date()}){
  let last;
  return async()=>{
    const p=proof.plan;
    if(p.auto_rollback!==true||!timersActive()||!enabled('monitor-enabled')||!enabled('release-promotion-enabled')||
      !read('promotion.ticket',128).equals(ticket))return false;
    const o=await currentObservation(),now=clock().getTime(),age=now-Date.parse(o.data.observed_at);
    // Reserve ten minutes for both three-minute Compose operations, monitoring,
    // three failed observations spanning a minute and the outbound pause check.
    if(!(age>=0&&age<=120000&&now<Date.parse(p.expires_at)&&Date.parse(p.rollback_until)-now>=600000)||
      o.kind!=='previous'||o.plan_sha256!==proof.plan_sha256||!Object.values(o.data.health).every(v=>v==='healthy')||
      last&&(o.data.sequence<last.data.sequence||Date.parse(o.data.observed_at)<Date.parse(last.data.observed_at)||
        o.data.sequence===last.data.sequence&&o.evidence_sha256!==last.evidence_sha256))return false;
    last=o;
    return true;
  };
}

export function authorizeReviewedExecution(packet,context,{action,planSha256,promotion}){
  const q=packet?.request,now=context.now??new Date(),tick=now.getTime();
  if(promotion!==undefined&&(promotion?.requestId!==context.requestId||promotion?.planSha256!==planSha256||
    promotion?.action!=='deploy'||action!=='deploy'||context.proof?.plan?.auto_rollback!==true||
    context.record?.rollback_attempted!==false))fail('preview_promotion_refused');
  if(!q||q.state!=='reviewed'||!Number.isFinite(tick)||!Number.isFinite(Date.parse(q.resolved_at))||
    Date.parse(q.resolved_at)<Date.parse(q.requested_at)||Date.parse(q.resolved_at)>tick||
    Date.parse(q.resolved_at)>=Date.parse(q.expires_at)||q.action!==action||q.plan_sha256!==planSha256||
    context.proof?.plan_sha256!==planSha256)fail('explicit_reviewed_request_required');
  // Reuse the exact report signature, local plan, journal and monitor checks.
  const review=reviewPreviewRequest({...packet,request:{...q,state:'pending_review',resolved_at:null}},{...context,now});
  const result=Object.freeze({...review,record_snapshot:canonical(context.record)});
  approved.add(result);return result;
}
function claimMatches(c,a){
  return keys(c,'action,claim_id,expires_at,plan_sha256,release_id,report_sequence,report_sha256,request_id,revision')&&
    id(c.claim_id)&&c.request_id===a.request_id&&c.action===a.action&&c.release_id===a.release_id&&
    c.plan_sha256===a.plan_sha256&&c.revision===a.revision&&c.report_sequence===a.sequence&&
    c.report_sha256===a.report_sha256&&Date.parse(c.expires_at)===Date.parse(a.expires_at);
}
export async function executeReviewedRequest({authorization:a,proof,preflight,store,makeAdapter,enabled,claim,check,finish,clock=()=>new Date()}){
  const tick=()=>clock().getTime();
  const live=()=>tick()<Date.parse(a.expires_at);
  if(!approved.delete(a)||proof?.plan?.environment!=='preview'||proof.plan.target_id!=='lefteria-os-preview'||
    proof.plan.release_id!==a.release_id||proof.plan_sha256!==a.plan_sha256||
    ![makeAdapter,enabled,claim,check,finish].every(f=>typeof f==='function')||
    !live()||await enabled()!==true||canonical(await store.read(a.release_id))!==a.record_snapshot||!live())
    fail('preview_execution_not_authorized');
  // Commit a unique claim before any host mutation. If the receipt is lost,
  // stop; never retry the claim or the operation.
  const c=await claim(a);
  if(!claimMatches(c,a))fail('preview_execution_claim_unconfirmed');
  const permit=async()=>live()&&await enabled()===true&&await check(c)===true&&live()&&await enabled()===true&&live();
  const expectedState={deploy:'deployment_in_progress',rollback:'rollback_in_progress',pause:'hold'}[a.action];
  const authorizeChange=async()=>{
    if(await permit()!==true)return false;
    const r=await store.read(a.release_id);
    return r?.release_id===a.release_id&&r.plan_sha256===a.plan_sha256&&
      r.revision===a.revision+1&&r.state===expectedState;
  };
  let result;
  try{
    if(await permit()!==true||canonical(await store.read(a.release_id))!==a.record_snapshot)fail('preview_execution_authority_changed');
    const base=makeAdapter(authorizeChange);
    if(!base||typeof base.enabled!=='function')fail('preview_executor_unavailable');
    const adapter={...base,enabled:async()=>await permit()===true&&await base.enabled()===true};
    const args={proof,store,adapter,expectedRevision:a.revision,clock};
    if(a.action==='deploy')result=await dispatchDeployment({...args,preflight});
    else if(a.action==='rollback')result=await dispatchAutomaticRollback(args);
    else if(a.action==='pause')result=await dispatchPreviewPause(args);
    else fail('preview_action_not_allowed');
    if(result?.release_id!==a.release_id||result.plan_sha256!==a.plan_sha256||
      result.revision!==a.revision+1||result.state!==expectedState)fail('preview_execution_receipt_mismatch');
  }catch{
    // One conservative result only. An absent/ambiguous completion receipt
    // remains blocking. No retry or claim reset is permitted.
    try{await finish(c,'unconfirmed');}catch{}
    fail('preview_execution_unconfirmed');
  }
  const outcome=a.action==='pause'?'paused':'dispatched';
  const receipt=await finish(c,outcome);
  if(receipt?.request_id!==a.request_id||receipt.release_id!==a.release_id||
    receipt.plan_sha256!==a.plan_sha256||receipt.action!==a.action||receipt.state!=='execution_'+outcome)
    fail('preview_execution_receipt_unconfirmed');
  return {request_id:a.request_id,release_id:a.release_id,action:a.action,state:receipt.state,
    runtime_verified:false,production_authorized:false};
}
