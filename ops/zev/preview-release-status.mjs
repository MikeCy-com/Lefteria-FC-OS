// Separate signed dashboard report. No executable commands or private data.
import {createHash,createPrivateKey,createPublicKey,sign} from 'node:crypto';
import {PREVIEW_TARGET,validateReleaseRecord} from './release-control.mjs';
export const STATUS_DOMAIN='ZEV_PREVIEW_RELEASE_STATUS_V1\n';
const fail=()=>{throw new Error('preview_status_invalid');};
const hash=b=>createHash('sha256').update(b).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const health=v=>v&&Object.keys(v).sort().join(',')==='api,critical_smoke,readiness,web'&&
  Object.values(v).every(x=>['healthy','failed','unknown'].includes(x));
export function buildReleaseStatus(proof,record,observation,{executionEnabled,monitorEnabled,sequence,now=new Date()}){
  const p=proof?.plan;
  if(p?.environment!=='preview'||p.target_id!==PREVIEW_TARGET||!hex(proof.plan_sha256,64)||
    !(now instanceof Date)||!Number.isFinite(now.getTime())||now.getTime()>=Date.parse(p.rollback_until)||
    !Number.isSafeInteger(sequence)||sequence<1||typeof executionEnabled!=='boolean'||typeof monitorEnabled!=='boolean')fail();
  if(record!==null){
    validateReleaseRecord(record);
    if(record.release_id!==p.release_id||record.plan_sha256!==proof.plan_sha256||record.target_id!==PREVIEW_TARGET||
      record.rollback_until!==p.rollback_until||Date.parse(record.updated_at)>now.getTime())fail();
  }
  let projected=null;
  if(observation!==null&&monitorEnabled){
    const o=observation.data,expected=observation.kind==='candidate'?p:p.previous;
    if(observation.plan_sha256!==proof.plan_sha256||!o||o.environment!=='preview'||o.target_id!==PREVIEW_TARGET||
      o.release_id!==expected.release_id||o.source_sha!==expected.source_sha||o.runtime_verified!==true||o.outbound!=='paused'||
      !Number.isSafeInteger(o.sequence)||o.sequence<1||!Number.isFinite(Date.parse(o.observed_at))||
      Date.parse(o.observed_at)>now.getTime()||now.getTime()-Date.parse(o.observed_at)>120000||!health(o.health))fail();
    projected={release_id:o.release_id,source_sha:o.source_sha,sequence:o.sequence,observed_at:o.observed_at,health:{...o.health}};
  }
  return {schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',environment:'preview',target_id:PREVIEW_TARGET,release_id:p.release_id,
    source_sha:p.source_sha,previous_sha:p.previous.source_sha,plan_sha256:proof.plan_sha256,revision:record?.revision??null,
    state:record?.state??'not_prepared',execution_enabled:executionEnabled,auto_rollback:p.auto_rollback,
    rollback_attempted:record?.rollback_attempted??false,approval_expires_at:p.expires_at,rollback_until:p.rollback_until,
    reported_at:now.toISOString(),sequence,observation:projected,production_authorized:false,monitor_enabled:monitorEnabled};
}
export function signReleaseStatus(report,keyBytes,pin,operatorPin,monitorPin){
  if(report?.environment!=='preview'||report.target_id!==PREVIEW_TARGET||report.production_authorized!==false||
    !Buffer.isBuffer(keyBytes)||keyBytes.length<1||keyBytes.length>8192||![pin,operatorPin,monitorPin].every(x=>hex(x,64))||
    new Set([pin,operatorPin,monitorPin]).size!==3)fail();
  const key=createPrivateKey(keyBytes),der=createPublicKey(key).export({format:'der',type:'spki'});
  if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||hash(der)!==pin)fail();
  const payload=canonical(report);if(Buffer.byteLength(payload)>8192)fail();
  return {payload,signature:sign('sha256',Buffer.from(STATUS_DOMAIN+payload),{key,dsaEncoding:'ieee-p1363'}).toString('base64')};
}
