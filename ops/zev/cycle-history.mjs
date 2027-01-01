// Separate historical report signature. The input must be an in-process
// inspection result from the trusted lineage inspector, never imported JSON.
import {createHash,createPrivateKey,createPublicKey,randomUUID,sign} from 'node:crypto';
import {matchesCycleInspection} from './cycle-lineage.mjs';
export const HISTORY_DOMAIN='ZEV_CYCLE_HISTORY_V1\n';
const hash=v=>createHash('sha256').update(v).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const id=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const fail=()=>{throw new Error('cycle_history_refused');};
const stages=['signed_isolated_build','independently_reconciled_publication','exact_pull_ci_and_independent_reviews',
  'exact_reviewed_merge_and_tested_blob','exact_main_ci_protection_and_bundle'];
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';

export function signCycleHistory({report:r,packet:p,keyBytes,historyPin,runnerPin,operatorPin,monitorPin,statusPin,now=new Date()}){
  const pins=[historyPin,runnerPin,operatorPin,monitorPin,statusPin];
  if(!matchesCycleInspection(r,p)||!pins.every(x=>hex(x,64))||new Set(pins).size!==pins.length||
    !Buffer.isBuffer(keyBytes)||keyBytes.length<1||keyBytes.length>8192||!id(r.cycle_id)||![2,5].includes(r.revision)||
    r.cycle_id!==p.cycle_id||r.revision!==p.revision||r.repository!=='MikeCy-com/Lefteria-FC-OS'||r.environment!=='preview'||
    r.deployment_authorized!==false||r.production_authorized!==false||
    ![p.source_pull_number,p.draft_pull_number].every(n=>Number.isSafeInteger(n)&&n>=1&&n<=2147483647)||
    p.source_pull_number===p.draft_pull_number||!hex(p.source_head_sha,40)||!hex(p.draft_head_sha,40)||
    p.source_head_sha===p.draft_head_sha||!hex(p.attestation_sha256,64)||!Number.isFinite(now.getTime())||
    !Number.isFinite(Date.parse(r.checked_at))||Date.parse(r.checked_at)>now.getTime()||now.getTime()-Date.parse(r.checked_at)>120000||
    !Array.isArray(r.stages)||r.stages.length>6||!r.stages.slice(0,5).every((s,i)=>s===stages[i]))fail();
  const plan=r.candidate_sha!==null||r.release_id!==null||r.plan_sha256!==null;
  if((plan&&(!hex(r.candidate_sha,40)||!id(r.release_id)||!hex(r.plan_sha256,64)))||(r.stages.length>=3&&!plan))fail();
  const final=r.state==='verified_preview'||r.state==='recovered_previous';
  if(final){
    if(!plan||r.stages.length!==6||r.stages[5]!==(r.state==='verified_preview'?'candidate_runtime_confirmed':'previous_runtime_recovered')||
      r.reason!==(r.state==='verified_preview'?null:'cycle_candidate_not_certified')||
      !Number.isSafeInteger(r.journal_revision)||r.journal_revision<0||!hex(r.observation_sha256,64)||
      !Number.isFinite(Date.parse(r.observed_at))||Date.parse(r.observed_at)>Date.parse(r.checked_at)||
      Date.parse(r.checked_at)-Date.parse(r.observed_at)>120000)fail();
  }else if(!['blocked','waiting_runtime'].includes(r.state)||typeof r.reason!=='string'||!/^cycle_[a-z_]{1,74}$/.test(r.reason)||
    r.stages.length>5||(r.state==='waiting_runtime'&&(!plan||r.stages.length!==5||
      !['cycle_release_not_prepared','cycle_monitor_unavailable','cycle_runtime_not_confirmed'].includes(r.reason))))fail();
  const key=createPrivateKey(keyBytes),der=createPublicKey(key).export({format:'der',type:'spki'});
  if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||hash(der)!==historyPin)fail();
  const row=Object.freeze({schema_version:1,repository:r.repository,environment:r.environment,report_id:randomUUID(),
    cycle_id:r.cycle_id,revision:r.revision,source_pull_number:p.source_pull_number,draft_pull_number:p.draft_pull_number,
    source_head_sha:p.source_head_sha,draft_head_sha:p.draft_head_sha,attestation_sha256:p.attestation_sha256,
    candidate_sha:r.candidate_sha,release_id:r.release_id,plan_sha256:r.plan_sha256,state:r.state,reason:r.reason,
    stages:r.stages,checked_at:r.checked_at,journal_revision:final?r.journal_revision:null,
    observation_sha256:final?r.observation_sha256:null,observed_at:final?r.observed_at:null,
    deployment_authorized:false,production_authorized:false});
  const payload=canonical(row);
  if(Buffer.byteLength(payload)>8192)fail();
  const envelope={payload,signature:sign('sha256',Buffer.from(HISTORY_DOMAIN+payload),{key,dsaEncoding:'ieee-p1363'}).toString('base64')};
  return {row,envelope};
}
