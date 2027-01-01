// Independent isolated-preview monitor: local read-only probes and a separate
// pinned P-256 key. No API credentials, provider operations, deployment, shell
// dispatch, production endpoint, or application access to the Docker socket.
import {createHash,createPrivateKey,createPublicKey,sign} from 'node:crypto';
import {request} from 'node:https';
import {checkServerIdentity} from 'node:tls';
import {STAGING_CHECKS,requireIsolatedStagingOrigin,checkStagingMvp} from '../release/staging-mvp-preflight.mjs';
import {PREVIEW_HEALTH_DOMAIN,PREVIEW_TARGET} from './release-control.mjs';
const repository='MikeCy-com/Lefteria-FC-OS';
const fail=code=>{throw new Error(code);};
const hash=b=>createHash('sha256').update(b).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const id=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const exact=(v,k)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const iso=v=>typeof v==='string'&&Number.isFinite(Date.parse(v))&&new Date(v).toISOString()===v;
const image=v=>typeof v==='string'&&v.startsWith('sha256:')&&hex(v.slice(7),64);
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?
  '['+v.map(canonical).join(',')+']':'{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';

export function validateBaselineTarget(v){
  if(!exact(v,['release_id','source_sha','images'])||!id(v.release_id)||!hex(v.source_sha,40)||
    !exact(v.images,['api','web'])||!image(v.images.api)||!image(v.images.web)||v.images.api===v.images.web)
    fail('preview_baseline_target_invalid');
  return v;
}
function classify(check,row){
  if(row?.ok===true)return 'healthy';
  if(row?.reason==='request_failed'||!Number.isInteger(row?.status))return 'unknown';
  const s=row.status;
  // A local, TLS-authenticated, explicit server error or unexpected successful
  // sensitive/disabled route can be a confirmed failure. Missing, malformed,
  // redirected or gate-challenged responses are not rollback evidence.
  if((check.kind==='deny'||check.kind==='disabled')&&s>=200&&s<300)return 'failed';
  if(s>=500&&s<=599&&!(check.kind==='disabled'&&s===503))return 'failed';
  return 'unknown';
}
export function classifyPreviewHttp(report){
  if(!Array.isArray(report?.evidence)||report.evidence.length!==STAGING_CHECKS.length||
    new Set(report.evidence.map(x=>x?.path)).size!==STAGING_CHECKS.length||
    !STAGING_CHECKS.every(c=>report.evidence.some(x=>x?.path===c.path)))
    return {readiness:'unknown',critical_smoke:'unknown'};
  const values=STAGING_CHECKS.map(c=>classify(c,report.evidence.find(x=>x.path===c.path)));
  const combine=group=>group.includes('unknown')?'unknown':group.includes('failed')?'failed':'healthy';
  return {readiness:combine(values.slice(0,2)),critical_smoke:combine(values.slice(2))};
}
export function buildPreviewObservation(snapshot,containerStates,httpReport,sequence,now=new Date()){
  validateBaselineTarget({release_id:snapshot?.release_id,source_sha:snapshot?.source_sha,images:snapshot?.images});
  if(!hex(snapshot.schema_sha256,64)||!Number.isSafeInteger(sequence)||sequence<1||
    !(now instanceof Date)||!Number.isFinite(now.getTime())||!exact(containerStates,['api','web'])||
    !Object.values(containerStates).every(v=>['healthy','failed','unknown'].includes(v)))fail('preview_observation_invalid');
  const http=classifyPreviewHttp(httpReport);
  return {schema_version:1,repository,environment:'preview',target_id:PREVIEW_TARGET,release_id:snapshot.release_id,
    source_sha:snapshot.source_sha,images:{...snapshot.images},schema_sha256:snapshot.schema_sha256,sequence,
    observed_at:now.toISOString(),runtime_verified:true,outbound:'paused',health:{...containerStates,...http}};
}
export function signPreviewObservation(observation,keyBytes,monitorPin,operatorPin){
  if(!exact(observation,['schema_version','repository','environment','target_id','release_id','source_sha','images',
    'schema_sha256','sequence','observed_at','runtime_verified','outbound','health'])||
    observation.schema_version!==1||observation.repository!==repository||observation.environment!=='preview'||
    observation.target_id!==PREVIEW_TARGET||!id(observation.release_id)||!hex(observation.source_sha,40)||
    !exact(observation.images,['api','web'])||!Object.values(observation.images).every(image)||!hex(observation.schema_sha256,64)||
    !Number.isSafeInteger(observation.sequence)||observation.sequence<1||!iso(observation.observed_at)||
    observation.runtime_verified!==true||observation.outbound!=='paused'||
    !exact(observation.health,['api','web','readiness','critical_smoke'])||
    !Object.values(observation.health).every(v=>['healthy','failed','unknown'].includes(v))||
    !Buffer.isBuffer(keyBytes)||keyBytes.length<1||keyBytes.length>8192||!hex(monitorPin,64)||!hex(operatorPin,64)||
    monitorPin===operatorPin)fail('independent_preview_monitor_required');
  const key=createPrivateKey(keyBytes),der=createPublicKey(key).export({format:'der',type:'spki'});
  if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||hash(der)!==monitorPin)
    fail('preview_monitor_key_mismatch');
  const payload=canonical(observation),signature=sign('sha256',Buffer.from(PREVIEW_HEALTH_DOMAIN+payload),
    {key,dsaEncoding:'ieee-p1363'}).toString('base64');
  return {payload,signature};
}
export function previewMonitorOrigin(raw){
  const origin=requireIsolatedStagingOrigin(raw),u=new URL(origin);
  if(u.port!=='8443')fail('preview_local_tls_port_required');
  return origin;
}
function validGate(value){
  if(typeof value!=='string'||value.length>2048||!/^Basic [A-Za-z0-9+/]+={0,2}$/.test(value))fail('preview_gate_required');
  const encoded=value.slice(6),decoded=Buffer.from(encoded,'base64');
  if(decoded.toString('base64')!==encoded||!decoded.includes(58)||decoded.includes(0)||decoded.includes(10)||decoded.includes(13))
    fail('preview_gate_invalid');
  return value;
}
// Connect to loopback only, retaining the configured preview TLS hostname,
// Host header, certificate verification and SNI. Never follow a redirect,
// use system proxy settings or send gate credentials to a remote address.
export function localPreviewFetcher(origin,gate,deadline=AbortSignal.timeout(25000)){
  const base=previewMonitorOrigin(origin),host=new URL(base).hostname,authorization=validGate(gate);
  return (url,options={})=>{
    const u=new URL(url),path=u.pathname+u.search,check=STAGING_CHECKS.find(c=>c.path===path);
    if(u.origin!==base||u.username||u.password||u.hash||!check||options.method!=='GET'||options.headers?.Authorization!==authorization)
      fail('preview_monitor_request_refused');
    return new Promise((resolve,reject)=>{
      const signal=AbortSignal.any([deadline,options.signal??AbortSignal.timeout(8000)]);
      const req=request({hostname:'127.0.0.1',port:8443,path,method:'GET',servername:host,rejectUnauthorized:true,
        checkServerIdentity:(_,cert)=>checkServerIdentity(host,cert),agent:false,signal,headers:{
          Host:host+':8443',Authorization:authorization,'Cache-Control':'no-store',
          Accept:check.kind==='html'?'text/html':'application/json'}},res=>{
        const status=res.statusCode,headers={'content-type':String(res.headers['content-type']??'')};
        if(!Number.isInteger(status)||status<200||status>599||
          /\bbasic\b/i.test(String(res.headers['www-authenticate']??''))){
          res.destroy();reject(new Error('preview_gate_or_response_unconfirmed'));return;
        }
        const wanted=(Array.isArray(check.status)?check.status:[check.status]).includes(status);
        // Never collect unexpected/private body content. For denial and
        // unexpected statuses only the status code is needed.
        if(!wanted||check.kind==='deny'){
          res.destroy();resolve(new Response(null,{status,headers}));return;
        }
        const limit=check.kind==='html'?1024*1024:8192,chunks=[];let size=0;
        res.on('data',chunk=>{
          size+=chunk.length;
          if(size>limit){res.destroy();reject(new Error('preview_response_too_large'));return;}
          chunks.push(chunk);
        });
        res.on('error',()=>reject(new Error('preview_response_unconfirmed')));
        res.on('aborted',()=>reject(new Error('preview_response_unconfirmed')));
        res.on('end',()=>{try{resolve(new Response(Buffer.concat(chunks),{status,headers}));}catch{reject(new Error('preview_response_unconfirmed'));}});
      });
      req.on('error',()=>reject(new Error('preview_tls_probe_unconfirmed')));req.end();
    });
  };
}
export async function inspectLocalPreviewHttp(origin,gate){
  const base=previewMonitorOrigin(origin),authorization=validGate(gate);
  return checkStagingMvp({origin:base,gateAuthorization:authorization,fetcher:localPreviewFetcher(base,authorization)});
}
