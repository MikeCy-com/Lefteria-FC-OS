// Independent host-side request review. No execution, enabling, pause or rollback command.
import {createHash,createPublicKey,verify} from 'node:crypto';
import {STATUS_DOMAIN,buildReleaseStatus} from './preview-release-status.mjs';

const fail=()=>{throw new Error('preview_request_review_refused');};
const hash=b=>createHash('sha256').update(b).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const id=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const keys=(v,k)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).sort().join(',')===k;
const number=(v,min)=>Number.isSafeInteger(v)&&v>=min;
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';

export function verifyReviewStatus(envelope,publicDer,statusPin){
  if(!keys(envelope,'payload,signature')||typeof envelope.payload!=='string'||Buffer.byteLength(envelope.payload)<1||
    Buffer.byteLength(envelope.payload)>8192||typeof envelope.signature!=='string'||envelope.signature.length!==88||
    !Buffer.isBuffer(publicDer)||publicDer.length>512||!hex(statusPin,64)||hash(publicDer)!==statusPin)fail();
  const key=createPublicKey({key:publicDer,format:'der',type:'spki'});
  const signature=Buffer.from(envelope.signature,'base64');
  if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||
    !key.export({format:'der',type:'spki'}).equals(publicDer)||signature.length!==64||
    signature.toString('base64')!==envelope.signature||
    !verify('sha256',Buffer.from(STATUS_DOMAIN+envelope.payload),{key,dsaEncoding:'ieee-p1363'},signature))fail();
  const report=JSON.parse(envelope.payload);
  if(canonical(report)!==envelope.payload||!keys(report,'approval_expires_at,auto_rollback,environment,execution_enabled,monitor_enabled,observation,plan_sha256,previous_sha,production_authorized,release_id,reported_at,repository,revision,rollback_attempted,rollback_until,schema_version,sequence,source_sha,state,target_id'))fail();
  return report;
}
function eligible(report,action,now){
  if(!report||report.schema_version!==1||report.repository!=='MikeCy-com/Lefteria-FC-OS'||
    report.environment!=='preview'||report.target_id!=='lefteria-os-preview'||report.production_authorized!==false||
    report.execution_enabled!==true||!number(report.revision,0)||!number(report.sequence,1)||
    !id(report.release_id)||!hex(report.source_sha,40)||!hex(report.previous_sha,40)||report.source_sha===report.previous_sha||
    !hex(report.plan_sha256,64)||!Number.isFinite(Date.parse(report.reported_at))||
    Date.parse(report.reported_at)>now||now-Date.parse(report.reported_at)>120000||!(Date.parse(report.rollback_until)>now))return false;
  if(action==='pause')return ['ready','monitoring','healthy','rollback_required','hold'].includes(report.state);
  const o=report.observation;
  if(report.monitor_enabled!==true||!keys(o,'health,observed_at,release_id,sequence,source_sha')||!id(o.release_id)||
    !number(o.sequence,1)||!keys(o.health,'api,critical_smoke,readiness,web')||!Number.isFinite(Date.parse(o.observed_at))||
    Date.parse(o.observed_at)>now||now-Date.parse(o.observed_at)>120000)return false;
  const health=Object.values(o.health);
  return action==='deploy'?report.state==='ready'&&Date.parse(report.approval_expires_at)>now&&o.release_id!==report.release_id&&
    o.source_sha===report.previous_sha&&health.every(s=>s==='healthy'):
    action==='rollback'&&report.state==='rollback_required'&&report.auto_rollback===true&&report.rollback_attempted===false&&
    o.release_id===report.release_id&&o.source_sha===report.source_sha&&health.every(s=>s==='healthy'||s==='failed')&&health.includes('failed');
}
export function reviewPreviewRequest(packet,{requestId,proof,record,observation,executionEnabled,monitorEnabled,
  statusDer,statusPin,operatorPin,monitorPin,now=new Date()}){
  const tick=now.getTime();
  if(!Number.isFinite(tick)||!keys(packet,'request,status')||!id(requestId)||
    ![statusPin,operatorPin,monitorPin].every(p=>hex(p,64))||new Set([statusPin,operatorPin,monitorPin]).size!==3)fail();
  const q=packet.request;
  if(!keys(q,'action,expires_at,plan_sha256,release_id,report_sequence,request_id,requested_at,resolved_at,revision,state')||
    q.request_id!==requestId||!id(q.release_id)||!hex(q.plan_sha256,64)||!number(q.revision,0)||!number(q.report_sequence,1)||
    !['deploy','pause','rollback'].includes(q.action)||q.state!=='pending_review'||q.resolved_at!==null||
    !Number.isFinite(Date.parse(q.requested_at))||!Number.isFinite(Date.parse(q.expires_at))||Date.parse(q.requested_at)>tick||
    Date.parse(q.expires_at)<=tick||Date.parse(q.expires_at)-Date.parse(q.requested_at)>300000)fail();
  const report=verifyReviewStatus(packet.status,statusDer,statusPin);
  if(!record||record.revision!==q.revision||report.revision!==q.revision||report.release_id!==q.release_id||
    report.plan_sha256!==q.plan_sha256||report.sequence<q.report_sequence||
    !eligible(report,q.action,tick))fail();
  const local=buildReleaseStatus(proof,record,observation,{executionEnabled,monitorEnabled,sequence:report.sequence,now});
  const bound=['release_id','plan_sha256','source_sha','previous_sha','revision','state','approval_expires_at','rollback_until','auto_rollback','rollback_attempted'];
  if(bound.some(k=>local[k]!==report[k])||!eligible(local,q.action,tick))fail();
  return {request_id:q.request_id,release_id:q.release_id,action:q.action,plan_sha256:q.plan_sha256,revision:q.revision,
    sequence:report.sequence,report_sha256:hash(packet.status.payload),expires_at:q.expires_at,
    source_sha:report.source_sha,previous_sha:report.previous_sha,production_authorized:false,execution_authorized:false};
}
