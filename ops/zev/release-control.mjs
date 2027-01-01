// Trusted release-control policy. No SSH, Docker socket, shell commands, database
// restore, traffic or provider credentials. Host adapters must be independently
// reviewed and installed by an operator, never supplied by a model.
import {createHash,createPublicKey,verify} from 'node:crypto';
import {readBoundedResponse} from '../release/read-bounded-response.mjs';
import {verifyExactMainCi,RELEASE_REPOSITORY} from '../release/verify-exact-ci.mjs';
import {verifyMainProtection} from '../release/verify-main-protection.mjs';
import {checkProductionAuthorization} from '../release/verify-release-authorization.mjs';

export const RELEASE_DOMAIN='ZEV_RELEASE_PLAN_V1\n';
export const HEALTH_DOMAIN='ZEV_RELEASE_HEALTH_V1\n';
export const PREVIEW_RELEASE_DOMAIN='ZEV_PREVIEW_RELEASE_PLAN_V1\n';
export const PREVIEW_HEALTH_DOMAIN='ZEV_PREVIEW_RELEASE_HEALTH_V1\n';
export const PREVIEW_TARGET='lefteria-os-preview';
const repository=RELEASE_REPOSITORY,root='https://api.github.com/repos/'+repository;
const refuse=code=>{throw new Error(code);};
const hash=(v,algorithm='sha256')=>createHash(algorithm).update(v).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const id=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const exact=(v,k)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const iso=v=>typeof v==='string'&&Number.isFinite(Date.parse(v))&&new Date(v).toISOString()===v;
const tick=v=>{if(!(v instanceof Date)||!Number.isFinite(v.getTime()))refuse('invalid_clock');return v.getTime();};
const image=v=>typeof v==='string'&&v.startsWith('sha256:')&&hex(v.slice(7),64);
const images=v=>exact(v,['api','web'])&&image(v.api)&&image(v.web);
const sameImages=(a,b)=>a?.api===b?.api&&a?.web===b?.web;
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?
  '['+v.map(canonical).join(',')+']':'{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const freeze=v=>{if(v&&typeof v==='object'&&!Object.isFrozen(v)){for(const x of Object.values(v))freeze(x);Object.freeze(v);}return v;};
const plans=new WeakSet(),preflights=new WeakSet(),observations=new WeakSet();
const probes=['api','web','readiness','critical_smoke'];
const planKeys=['schema_version','repository','release_id','scope','environment','target_id','source_sha','images','schema_sha256',
  'previous','artifact_evidence_sha256','backup_sha256','restore_drill_sha256','rollback_rehearsal_sha256',
  'migration_mode','auto_rollback','approved_at','expires_at','rollback_until'];
const previousKeys=['release_id','source_sha','images','schema_sha256','healthy_evidence_sha256'];
const healthKeys=['schema_version','repository','environment','target_id','release_id','source_sha','images','schema_sha256',
  'sequence','observed_at','runtime_verified','outbound','health'];
function verifiedEnvelope(envelope,der,pin,domain){
  if(!exact(envelope,['payload','signature'])||typeof envelope.payload!=='string'||Buffer.byteLength(envelope.payload)<1||
    Buffer.byteLength(envelope.payload)>8192||typeof envelope.signature!=='string'||envelope.signature.length!==88||
    !Buffer.isBuffer(der)||der.length<1||der.length>512||!hex(pin,64)||hash(der)!==pin)refuse('invalid_signed_evidence');
  const key=createPublicKey({key:der,format:'der',type:'spki'}),sig=Buffer.from(envelope.signature,'base64');
  if(key.asymmetricKeyType!=='ec'||key.asymmetricKeyDetails?.namedCurve!=='prime256v1'||
    !key.export({format:'der',type:'spki'}).equals(der)||sig.length!==64||sig.toString('base64')!==envelope.signature||
    !verify('sha256',Buffer.from(domain+envelope.payload),{key,dsaEncoding:'ieee-p1363'},sig))refuse('untrusted_release_evidence');
  const value=JSON.parse(envelope.payload);
  // Canonical sorted JSON excludes duplicate keys and alternate representations.
  if(envelope.payload!==canonical(value))refuse('noncanonical_release_evidence');
  return value;
}
export function verifyReleasePlan(envelope,operatorDer,operatorPin,targetId,now=new Date()){
  return verifyPlan(envelope,operatorDer,operatorPin,targetId,'production',RELEASE_DOMAIN,now);
}
export function verifyPreviewReleasePlan(envelope,operatorDer,operatorPin,now=new Date()){
  return verifyPlan(envelope,operatorDer,operatorPin,PREVIEW_TARGET,'preview',PREVIEW_RELEASE_DOMAIN,now);
}
function verifyPlan(envelope,operatorDer,operatorPin,targetId,environment,domain,now){
  const at=tick(now),p=verifiedEnvelope(envelope,operatorDer,operatorPin,domain);
  if(!exact(p,planKeys)||p.schema_version!==1||p.repository!==repository||!id(p.release_id)||
    !['academy-mvp','full'].includes(p.scope)||p.environment!==environment||(environment==='preview'&&p.scope!=='academy-mvp')||
    (environment==='production'&&targetId===PREVIEW_TARGET)||
    typeof targetId!=='string'||!/^[a-z0-9][a-z0-9_-]{2,63}$/.test(targetId)||p.target_id!==targetId||
    !hex(p.source_sha,40)||!images(p.images)||!hex(p.schema_sha256,64)||!exact(p.previous,previousKeys)||
    !id(p.previous.release_id)||p.previous.release_id===p.release_id||!hex(p.previous.source_sha,40)||
    p.previous.source_sha===p.source_sha||!images(p.previous.images)||sameImages(p.images,p.previous.images)||
    p.previous.schema_sha256!==p.schema_sha256||!hex(p.previous.healthy_evidence_sha256,64)||
    !['artifact_evidence_sha256','backup_sha256','restore_drill_sha256','rollback_rehearsal_sha256'].every(k=>hex(p[k],64))||
    p.migration_mode!=='none'||typeof p.auto_rollback!=='boolean'||!iso(p.approved_at)||!iso(p.expires_at)||!iso(p.rollback_until)||
    Date.parse(p.approved_at)>at||Date.parse(p.expires_at)<=Date.parse(p.approved_at)||
    Date.parse(p.expires_at)-Date.parse(p.approved_at)>30*60000||Date.parse(p.rollback_until)<=Date.parse(p.expires_at)||
    Date.parse(p.rollback_until)-Date.parse(p.approved_at)>2*3600000||at>=Date.parse(p.rollback_until))
    refuse('invalid_release_plan');
  // Plan may be read after the short deployment approval window, but not used
  // to begin deployment then. The separately signed rollback window may remain.
  const proof=freeze({plan:p,plan_sha256:hash(envelope.payload),operator_sha256:operatorPin});
  plans.add(proof);return proof;
}
function activePlan(proof,now){
  if(!plans.has(proof)||tick(now)>=Date.parse(proof.plan.rollback_until))refuse('release_plan_not_current');
  return proof.plan;
}
function deployingPlan(proof,now){
  const p=activePlan(proof,now);
  if(tick(now)>=Date.parse(p.expires_at))refuse('deployment_approval_expired');
  return p;
}
async function exactJson(path,sha,fetchImpl,token){
  const response=await fetchImpl(root+'/contents/'+path+'?ref='+sha,{
    method:'GET',redirect:'error',signal:AbortSignal.timeout(15000),headers:{
      Accept:'application/vnd.github+json','X-GitHub-Api-Version':'2022-11-28',
      ...(token?{Authorization:'Bearer '+token}:{})}});
  if(response?.ok!==true)refuse('release_source_unavailable');
  const f=JSON.parse(await readBoundedResponse(response,262144));
  if(f?.path!==path||f.type!=='file'||f.encoding!=='base64'||!Number.isSafeInteger(f.size)||f.size<1||
    f.size>131072||!hex(f.sha,40)||typeof f.content!=='string')refuse('release_source_invalid');
  const encoded=f.content.replace(/\n/g,''),bytes=Buffer.from(encoded,'base64');
  if(bytes.length!==f.size||bytes.toString('base64')!==encoded||
    hash(Buffer.concat([Buffer.from('blob '+bytes.length+'\0'),bytes]),'sha1')!==f.sha)refuse('release_source_blob_mismatch');
  return JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes));
}
// Always independently re-read exact main, required CI, protection and the
// existing repository-owned five-signoff release decision. Never accept a
// caller-supplied green CI report or edit the existing NO-GO files.
export async function inspectReleasePreflight(proof,{fetchImpl=fetch,token='',clock=()=>new Date()}={}){
  const p=deployingPlan(proof,clock());
  if(p.environment!=='production')refuse('production_preflight_requires_production_plan');
  if(typeof fetchImpl!=='function'||typeof token!=='string'||token.length>1024||/[\r\n]/.test(token))refuse('invalid_read_only_adapter');
  const ci=await verifyExactMainCi(p.source_sha,{fetchImpl,token,requireMainHead:true});
  const manifest=await exactJson('ops/release/go-live-gates.json',p.source_sha,fetchImpl,token);
  const approval=await exactJson('ops/release/operator-release-approval.json',p.source_sha,fetchImpl,token);
  const authorization=checkProductionAuthorization({manifest,approval,ci,sha:p.source_sha,profile:p.scope});
  const protection=await verifyMainProtection(p.source_sha,{fetchImpl,token});
  deployingPlan(proof,clock());
  const result=freeze({ready:authorization.ready===true&&protection.verified===true,plan_sha256:proof.plan_sha256,
    candidate_sha:p.source_sha,checked_at:clock().toISOString(),authorization,protection});
  preflights.add(result);return result;
}
// A preview approval is not a production GO decision. It requires its own
// signature domain, fixed target, exact-main CI and verified published bundle.
// No local report, mutable tag, unreviewed archive or production plan qualifies.
export function validatePreviewReleaseManifest(bytes,expected){
  if(!Buffer.isBuffer(bytes)||bytes.length<1||bytes.length>32768||!hex(expected?.source_sha,40)||!images(expected.images))
    refuse('invalid_preview_manifest_input');
  const m=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes));
  if(!exact(m,['schema_version','repository','source_sha','platform','images'])||m.schema_version!==1||
    m.repository!==repository||m.source_sha!==expected.source_sha||m.platform!=='linux/amd64'||
    !exact(m.images,['api','web','import']))refuse('preview_manifest_mismatch');
  for(const name of ['api','web','import']){
    const row=m.images[name];
    if(!exact(row,['reference','id','archive'])||!image(row.id)||
      row.reference===' '||row.reference!=='lefteria-fc-os-'+name+':'+expected.source_sha||
      row.archive!=='lefteria-fc-os-'+name+'.tar.gz'||(name!=='import'&&row.id!==expected.images[name]))
      refuse('preview_manifest_image_mismatch');
  }
  if(new Set(Object.values(m.images).map(x=>x.id)).size!==3)refuse('preview_image_set_invalid');
  return freeze(m);
}
export async function inspectPreviewReleasePreflight(proof,options={}){
  const clock=options.clock??(()=>new Date());
  deployingPlan(proof,clock());
  const result=await inspectPreviewReleaseEvidence(proof,options);
  deployingPlan(proof,clock());
  preflights.add(result);
  return result;
}
// Audit-only evidence stays inspectable throughout the rollback window.
// It cannot be used as a deployment preflight (no WeakSet authorization).
export async function inspectPreviewReleaseEvidence(proof,{manifestBytes,fetchImpl=fetch,token='',clock=()=>new Date()}={}){
  const p=activePlan(proof,clock());
  if(p.environment!=='preview'||p.target_id!==PREVIEW_TARGET||typeof fetchImpl!=='function'||
    typeof token!=='string'||token.length>1024||/[\r\n]/.test(token))refuse('isolated_preview_plan_required');
  const manifest=validatePreviewReleaseManifest(manifestBytes,p);
  if(hash(manifestBytes)!==p.artifact_evidence_sha256)refuse('preview_manifest_not_approved');
  const tag='preview-'+p.source_sha;
  async function get(path){
    const response=await fetchImpl(root+path,{method:'GET',redirect:'error',signal:AbortSignal.timeout(15000),
      headers:{Accept:'application/vnd.github+json','X-GitHub-Api-Version':'2022-11-28',
        ...(token?{Authorization:'Bearer '+token}:{})}});
    if(response?.ok!==true)refuse('preview_bundle_unavailable');
    return JSON.parse(await readBoundedResponse(response,262144));
  }
  const ci=await verifyExactMainCi(p.source_sha,{fetchImpl,token,requireMainHead:true});
  const protection=await verifyMainProtection(p.source_sha,{fetchImpl,token});
  const ref=await get('/git/ref/tags/'+tag),release=await get('/releases/tags/'+tag);
  const expected=['manifest.json','SHA256SUMS',...Object.values(manifest.images).map(x=>x.archive)].sort();
  const assets=release?.assets;
  const published=ref?.ref==='refs/tags/'+tag&&ref.object?.type==='commit'&&ref.object?.sha===p.source_sha&&
    release?.tag_name===tag&&release.target_commitish===p.source_sha&&release.draft===false&&release.prerelease===true&&
    Array.isArray(assets)&&assets.length===expected.length&&
    JSON.stringify(assets.map(a=>a?.name).sort())===JSON.stringify(expected)&&
    assets.every(a=>a.state==='uploaded'&&Number.isSafeInteger(a.size)&&a.size>0)&&
    assets.find(a=>a.name==='manifest.json')?.size===manifestBytes.length&&
    assets.find(a=>a.name==='manifest.json')?.digest==='sha256:'+p.artifact_evidence_sha256;
  activePlan(proof,clock());
  return freeze({ready:ci.verified===true&&protection.verified===true&&published===true,
    plan_sha256:proof.plan_sha256,candidate_sha:p.source_sha,checked_at:clock().toISOString(),
    authorization:{ready:published===true,environment:'preview',production_authorized:false},protection});
}

function freshPreflight(proof,preflight,now){
  const age=tick(now)-Date.parse(preflight?.checked_at);
  return preflights.has(preflight)&&preflight.ready===true&&preflight.plan_sha256===proof.plan_sha256&&age>=0&&age<=60000;
}
export function verifyReleaseObservation(proof,envelope,monitorDer,monitorPin,now=new Date()){
  const p=activePlan(proof,now),at=tick(now),o=verifiedEnvelope(envelope,monitorDer,monitorPin,
    p.environment==='preview'?PREVIEW_HEALTH_DOMAIN:HEALTH_DOMAIN);
  const candidate=o?.release_id===p.release_id,expected=candidate?p:p.previous;
  if(monitorPin===proof.operator_sha256||!exact(o,healthKeys)||o.schema_version!==1||o.repository!==repository||
    o.environment!==p.environment||o.target_id!==p.target_id||o.release_id!==expected.release_id||
    o.source_sha!==expected.source_sha||!images(o.images)||!sameImages(o.images,expected.images)||
    o.schema_sha256!==expected.schema_sha256||!Number.isSafeInteger(o.sequence)||o.sequence<1||!iso(o.observed_at)||
    Date.parse(o.observed_at)>at||at-Date.parse(o.observed_at)>120000||o.runtime_verified!==true||
    !['paused','enabled','unknown'].includes(o.outbound)||(p.environment==='preview'&&o.outbound!=='paused')||!exact(o.health,probes)||
    !probes.every(k=>['healthy','failed','unknown'].includes(o.health[k])))refuse('observation_not_current_or_exact');
  const result=freeze({plan_sha256:proof.plan_sha256,monitor_sha256:monitorPin,evidence_sha256:hash(envelope.payload),
    kind:candidate?'candidate':'previous',data:o});
  observations.add(result);return result;
}
const healthy=o=>probes.every(k=>o.data.health[k]==='healthy');
const failed=o=>probes.every(k=>o.data.health[k]!=='unknown')&&probes.some(k=>o.data.health[k]==='failed');
const observationMatches=(proof,o,now)=>observations.has(o)&&o.plan_sha256===proof.plan_sha256&&
  tick(now)>=Date.parse(o.data.observed_at)&&tick(now)-Date.parse(o.data.observed_at)<=120000;
const recordKeys=['schema_version','release_id','target_id','rollback_until','plan_sha256','revision','state','monitor_sha256','last_sequence','last_observed_at',
  'last_evidence_sha256','streak','streak_started_at','streak_count','rollback_attempted','updated_at'];
const states=['ready','deployment_in_progress','monitoring','healthy','rollback_required','rollback_in_progress','rolled_back','hold'];
export function validateReleaseRecord(r){
  if(!exact(r,recordKeys)||r.schema_version!==1||!id(r.release_id)||typeof r.target_id!=='string'||
    !/^[a-z0-9][a-z0-9_-]{2,63}$/.test(r.target_id)||!iso(r.rollback_until)||!hex(r.plan_sha256,64)||!Number.isSafeInteger(r.revision)||
    r.revision<0||!states.includes(r.state)||!hex(r.monitor_sha256,64)||!Number.isSafeInteger(r.last_sequence)||r.last_sequence<1||
    !iso(r.last_observed_at)||!hex(r.last_evidence_sha256,64)||!['none','healthy','failed','rollback_healthy'].includes(r.streak)||
    !Number.isSafeInteger(r.streak_count)||r.streak_count<0||r.streak_count>3||
    (r.streak==='none'?(r.streak_count!==0||r.streak_started_at!==null):
      (r.streak_count<1||!iso(r.streak_started_at)||Date.parse(r.streak_started_at)>Date.parse(r.last_observed_at)))||
    typeof r.rollback_attempted!=='boolean'||!iso(r.updated_at)||Date.parse(r.updated_at)<Date.parse(r.last_observed_at)||
    (['rollback_in_progress','rolled_back'].includes(r.state)&&!r.rollback_attempted))refuse('invalid_release_journal');
  return r;
}
function boundRecord(proof,record,now){
  const p=activePlan(proof,now),r=validateReleaseRecord(record);
  if(r.plan_sha256!==proof.plan_sha256||r.release_id!==p.release_id||r.target_id!==p.target_id||
    r.rollback_until!==p.rollback_until||Date.parse(r.updated_at)>tick(now))refuse('release_journal_mismatch');
  return r;
}
export function prepareReleaseRecord(proof,preflight,baseline,now=new Date()){
  const p=deployingPlan(proof,now);
  if(!freshPreflight(proof,preflight,now)||!observationMatches(proof,baseline,now)||baseline.kind!=='previous'||
    !healthy(baseline)||baseline.evidence_sha256!==p.previous.healthy_evidence_sha256)refuse('release_preflight_or_baseline_blocked');
  return freeze(validateReleaseRecord({schema_version:1,release_id:p.release_id,target_id:p.target_id,rollback_until:p.rollback_until,
    plan_sha256:proof.plan_sha256,revision:0,
    state:'ready',monitor_sha256:baseline.monitor_sha256,last_sequence:baseline.data.sequence,
    last_observed_at:baseline.data.observed_at,last_evidence_sha256:baseline.evidence_sha256,
    streak:'none',streak_started_at:null,streak_count:0,rollback_attempted:false,updated_at:now.toISOString()}));
}
function nextRecord(r,patch,now){
  return freeze(validateReleaseRecord({...r,...patch,revision:r.revision+1,updated_at:now.toISOString()}));
}
function noStreak(){return {streak:'none',streak_started_at:null,streak_count:0};}
export function recordReleaseObservation(proof,record,o,now=new Date()){
  const p=activePlan(proof,now),r=boundRecord(proof,record,now);
  if(!observationMatches(proof,o,now)||o.monitor_sha256!==r.monitor_sha256||
    o.data.sequence<=r.last_sequence||Date.parse(o.data.observed_at)<=Date.parse(r.last_observed_at))refuse('replayed_or_stale_monitor_sample');
  if(['ready','rolled_back','hold'].includes(r.state))refuse('release_not_monitoring');
  const delta=Date.parse(o.data.observed_at)-Date.parse(r.last_observed_at);
  const continuous=o.data.sequence===r.last_sequence+1&&delta>=20000&&delta<=120000;
  const sample={last_sequence:o.data.sequence,last_observed_at:o.data.observed_at,last_evidence_sha256:o.evidence_sha256};
  const rollback=r.state==='rollback_in_progress';
  let state=r.state,streak='none';
  if(rollback){
    // No automatic resume of outbound traffic after recovery.
    if(o.kind==='previous'&&healthy(o)&&o.data.outbound==='paused')streak='rollback_healthy';
  }else if(o.kind==='candidate'){
    if(healthy(o)){streak='healthy';state=r.state==='healthy'?'healthy':'monitoring';}
    else if(failed(o)){streak='failed';state='monitoring';}
    else state='monitoring';
  }
  // An unknown, wrong release, monitor gap, or discontinuity cannot accumulate
  // failures or force rollback. A new qualifying sample begins a new streak.
  if(streak==='none')return nextRecord(r,{...sample,state,...noStreak()},now);
  const extend=continuous&&r.streak===streak&&Date.parse(o.data.observed_at)-Date.parse(r.streak_started_at)<=300000;
  const count=extend?Math.min(r.streak_count+1,3):1;
  const started=extend?r.streak_started_at:o.data.observed_at;
  const established=count===3&&Date.parse(o.data.observed_at)-Date.parse(started)>=60000;
  if(established){
    if(streak==='healthy')state='healthy';
    else if(streak==='rollback_healthy')state='rolled_back';
    else if(streak==='failed')state=p.auto_rollback&&!r.rollback_attempted?'rollback_required':'hold';
  }
  return nextRecord(r,{...sample,state,streak,streak_started_at:started,streak_count:count},now);
}
function requireAdapter(adapter,methods){
  if(!adapter||methods.some(k=>typeof adapter[k]!=='function'))refuse('independent_host_adapter_not_provisioned');
}
async function guardEnabled(adapter){
  if(await adapter.enabled()!==true)refuse('release_execution_disabled');
}
async function requireCurrentIntent(store,intent){
  const current=await store.read(intent.release_id);
  if(!current||canonical(current)!==canonical(intent))refuse('release_intent_changed');
}
function requireCurrentMonitor(proof,r,o,kind,now){
  if(!observationMatches(proof,o,now)||o.monitor_sha256!==r.monitor_sha256||o.kind!==kind||
    o.data.sequence<r.last_sequence||(o.data.sequence===r.last_sequence&&o.evidence_sha256!==r.last_evidence_sha256)||
    Date.parse(o.data.observed_at)<Date.parse(r.last_observed_at))refuse('host_state_not_confirmed');
}
const target=(p,v)=>freeze({environment:p.environment,target_id:p.target_id,release_id:v.release_id,
  source_sha:v.source_sha,images:{...v.images},schema_sha256:v.schema_sha256,migration_mode:'none'});
// The store must offer durable atomic compare-and-set. Persist an intent
// before external effects, and NEVER replay an in-progress operation. Its
// success is established only by separately signed runtime observations.
export async function dispatchDeployment({proof,preflight,store,adapter,expectedRevision,clock=()=>new Date()}){
  requireAdapter(store,['read','compareAndSet']);requireAdapter(adapter,['enabled','currentObservation','deployApplications']);
  const p=deployingPlan(proof,clock()),r=boundRecord(proof,await store.read(p.release_id),clock());
  if(r.state!=='ready'||(expectedRevision!==undefined&&r.revision!==expectedRevision)||!freshPreflight(proof,preflight,clock()))refuse('deployment_not_approved');
  await guardEnabled(adapter);
  const baseline=await adapter.currentObservation(proof);
  requireCurrentMonitor(proof,r,baseline,'previous',clock());
  if(!healthy(baseline))refuse('fallback_not_healthy');
  deployingPlan(proof,clock());
  if(!freshPreflight(proof,preflight,clock()))refuse('release_preflight_expired');
  const intent=nextRecord(r,{state:'deployment_in_progress',...noStreak()},clock());
  if(await store.compareAndSet(r,intent)!==true)refuse('deployment_already_claimed');
  await guardEnabled(adapter);
  const stillBaseline=await adapter.currentObservation(proof);
  requireCurrentMonitor(proof,intent,stillBaseline,'previous',clock());
  if(!healthy(stillBaseline))refuse('fallback_not_healthy');
  deployingPlan(proof,clock());
  if(!freshPreflight(proof,preflight,clock()))refuse('release_preflight_expired');
  await requireCurrentIntent(store,intent);
  await guardEnabled(adapter);
  await adapter.deployApplications(target(p,p),p.release_id);
  return intent;
}
export async function dispatchAutomaticRollback({proof,store,adapter,expectedRevision,clock=()=>new Date()}){
  requireAdapter(store,['read','compareAndSet']);requireAdapter(adapter,['enabled','currentObservation','pauseOutbound','rollbackApplications']);
  const p=activePlan(proof,clock()),r=boundRecord(proof,await store.read(p.release_id),clock());
  if(!p.auto_rollback||r.state!=='rollback_required'||(expectedRevision!==undefined&&r.revision!==expectedRevision)||
    r.rollback_attempted||r.streak!=='failed'||r.streak_count!==3||
    tick(clock())-Date.parse(r.last_observed_at)>120000||Date.parse(r.last_observed_at)-Date.parse(r.streak_started_at)<60000)
    refuse('rollback_not_preapproved_or_current');
  await guardEnabled(adapter);
  const current=await adapter.currentObservation(proof);
  requireCurrentMonitor(proof,r,current,'candidate',clock());
  if(!failed(current))refuse('rollback_failure_not_current');
  const intent=nextRecord(r,{state:'rollback_in_progress',rollback_attempted:true,...noStreak()},clock());
  if(await store.compareAndSet(r,intent)!==true)refuse('rollback_already_claimed');
  await guardEnabled(adapter);activePlan(proof,clock());
  const stillFailing=await adapter.currentObservation(proof);
  requireCurrentMonitor(proof,intent,stillFailing,'candidate',clock());
  if(!failed(stillFailing))refuse('rollback_failure_not_current');
  await requireCurrentIntent(store,intent);
  await guardEnabled(adapter);
  await adapter.pauseOutbound(target(p,p),p.release_id);
  const paused=await adapter.currentObservation(proof);
  requireCurrentMonitor(proof,intent,paused,'candidate',clock());
  if(paused.data.outbound!=='paused'||!failed(paused)||paused.data.sequence<=Math.max(current.data.sequence,stillFailing.data.sequence)||
    Date.parse(paused.data.observed_at)<=Math.max(Date.parse(current.data.observed_at),Date.parse(stillFailing.data.observed_at)))refuse('outbound_pause_or_failure_not_confirmed');
  await requireCurrentIntent(store,intent);
  await guardEnabled(adapter);activePlan(proof,clock());
  // Only immutable previous application images, same target and same schema.
  // Never run migrations, restore a database, roll back payments or change DNS.
  await adapter.rollbackApplications(target(p,p.previous),p.release_id);
  return intent;
}

// Preview-only pause: consume the exact journal revision before turning off
// future actions. This never stops running applications, the monitor, or an
// already claimed deployment/rollback. No automatic resume is implemented.
export async function dispatchPreviewPause({proof,store,adapter,expectedRevision,clock=()=>new Date()}){
  requireAdapter(store,['read','compareAndSet']);requireAdapter(adapter,['enabled','pauseExecution']);
  const p=activePlan(proof,clock()),r=boundRecord(proof,await store.read(p.release_id),clock());
  if(p.environment!=='preview'||p.target_id!==PREVIEW_TARGET||!Number.isSafeInteger(expectedRevision)||
    r.revision!==expectedRevision||!['ready','monitoring','healthy','rollback_required','hold'].includes(r.state))
    refuse('preview_pause_not_current');
  await guardEnabled(adapter);activePlan(proof,clock());
  const intent=nextRecord(r,{state:'hold',...noStreak()},clock());
  if(await store.compareAndSet(r,intent)!==true)refuse('preview_pause_already_claimed');
  await requireCurrentIntent(store,intent);await guardEnabled(adapter);activePlan(proof,clock());
  await adapter.pauseExecution(target(p,p),p.release_id);
  return intent;
}
