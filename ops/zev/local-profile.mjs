// Configuration preparation and scoped observations only. This module cannot
// deploy, grant permissions, create secrets, start a model or call a provider.
import {createHash} from 'node:crypto';
import {posix} from 'node:path';

export const PROFILE_ROOT='/srv/lefteria-os-preview';
export const CAPABILITIES=Object.freeze(['private_voice','web_research','public_cycle','engineering',
  'source_inspection','diagnostics','local_repair','engineering_cycles','pmc_research',
  'scheduled_research','schema_monitor']);
export const API_FLAGS=Object.freeze({
  PREVIEW_ZEV_DEPLOYMENT_PROFILE:'full-local',
  PREVIEW_ZEV_PRIVATE_VOICE_ENABLED:'true',PREVIEW_ZEV_WEB_ENABLED:'true',
  PREVIEW_ZEV_ENGINEERING_ENABLED:'true',PREVIEW_ZEV_GITHUB_RELAY:'true',
  PREVIEW_ZEV_ENGINEERING_SOURCE_ENABLED:'true',PREVIEW_ZEV_ENGINEERING_DIAGNOSTICS_ENABLED:'true',
  PREVIEW_ZEV_ENGINEERING_CYCLES_ENABLED:'true',PREVIEW_ZEV_REPAIR_ENABLED:'true',
  PREVIEW_ZEV_RESEARCH_ENABLED:'true',PREVIEW_ZEV_RESEARCH_RELAY:'true',
  PREVIEW_ZEV_RESEARCH_WORKER_ENABLED:'true',PREVIEW_ZEV_MONITOR_ENABLED:'true',
  PREVIEW_ZEV_BRAIN_ENABLED:'false',PREVIEW_ZEV_AI_REVIEW_ENABLED:'false',PREVIEW_ZEV_PUBLIC_CYCLE:'true'
});
export const API_SETTINGS=Object.freeze({
  PREVIEW_ZEV_DEPLOYMENT_PROFILE:'Zev__DeploymentProfile',
  PREVIEW_ZEV_PRIVATE_VOICE_ENABLED:'Zev__PrivateVoice__Enabled',PREVIEW_ZEV_WEB_ENABLED:'Zev__Web__Enabled',
  PREVIEW_ZEV_WEB_BRIDGE_TOKEN:'Zev__Web__BridgeToken',PREVIEW_ZEV_ACTIVITY_SOURCE:'Zev__Background__ActivitySource',
  PREVIEW_ZEV_ENGINEERING_ENABLED:'Zev__Engineering__Enabled',PREVIEW_ZEV_GITHUB_RELAY:'Zev__Engineering__GitHubRelay',
  PREVIEW_ZEV_ENGINEERING_TOKEN:'Zev__Engineering__Token',PREVIEW_ZEV_ENGINEERING_SOURCE_ENABLED:'Zev__Engineering__SourceEnabled',
  PREVIEW_ZEV_ENGINEERING_DIAGNOSTICS_ENABLED:'Zev__Engineering__DiagnosticsEnabled',
  PREVIEW_ZEV_ENGINEERING_CYCLES_ENABLED:'Zev__Engineering__CyclesEnabled',PREVIEW_ZEV_REPAIR_ENABLED:'Zev__Engineering__RepairEnabled',
  PREVIEW_ZEV_REPAIR_BRIDGE_TOKEN:'Zev__Engineering__RepairBridgeToken',PREVIEW_ZEV_RESEARCH_ENABLED:'Zev__Research__Enabled',
  PREVIEW_ZEV_RESEARCH_RELAY:'Zev__Research__Relay',PREVIEW_ZEV_RESEARCH_WORKER_ENABLED:'Zev__Research__WorkerEnabled',
  PREVIEW_ZEV_RESEARCH_WORKER_CONNECTION:'Zev__Research__WorkerConnection',PREVIEW_ZEV_MONITOR_ENABLED:'Zev__MonitorEnabled',
  PREVIEW_ZEV_MONITOR_CONNECTION:'Zev__MonitorConnection',PREVIEW_ZEV_BRAIN_ENABLED:'Zev__Brain__Enabled',
  PREVIEW_ZEV_AI_REVIEW_ENABLED:'Zev__Engineering__AiReviewEnabled'
});
export const WORKER_PROJECTS=Object.freeze([
  {id:'reader',directory:'local-agent',project:'lf-zev-research-local',profiles:['repair'],
    services:['zev-reader','zev-code','zev-inference','zev-search']},
  {id:'voice',directory:'private-voice',project:'lf-zev-private',profiles:[],services:['model','zev-private']},
  {id:'pmc',directory:'pmc',project:'lf-zev-research',profiles:[],services:['zev-pmc']},
  {id:'github',directory:'github',project:'lf-zev-github',profiles:[],services:['zev-github']}
]);

export class LocalProfileError extends Error {
  constructor(code){super(code);this.code=code;}
}
export const refuse=code=>{throw new LocalProfileError(code);};
export const digest=bytes=>createHash('sha256').update(bytes).digest('hex');
const exact=(v,keys)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const hex=(v,n)=>typeof v==='string'&&new RegExp('^[0-9a-f]{'+n+'}$').test(v);
const image=v=>typeof v==='string'&&/^sha256:[0-9a-f]{64}$/.test(v);
const pinned=v=>typeof v==='string'&&/^[a-z0-9][a-z0-9./:_-]{1,200}@sha256:[0-9a-f]{64}$/.test(v);
const iso=v=>typeof v==='string'&&Number.isFinite(Date.parse(v))&&new Date(v).toISOString()===v;
const integer=(v,min,max)=>Number.isSafeInteger(v)&&v>=min&&v<=max;
const clock=now=>{const value=now?.getTime();if(!Number.isFinite(value))refuse('invalid_clock');return value;};

export function profilePath(value){
  if(typeof value!=='string'||value.length>512||!value.startsWith(PROFILE_ROOT+'/')||
    posix.normalize(value)!==value||!/^\/[A-Za-z0-9_./-]+$/.test(value))refuse('invalid_profile_path');
  return value;
}

// Match the existing preview dotenv contract. Never evaluate shell syntax or
// expand variables. Rewriting preserves all unrelated lines byte for byte.
export function readEnvironment(text,{worker=false}={}){
  if(typeof text!=='string'||text.length<1||text.length>65536||!text.endsWith('\n')||/[\r\0]/.test(text))
    refuse('invalid_environment_file');
  const values=Object.create(null),lines=text.slice(0,-1).split('\n');
  if(lines.length>512)refuse('environment_too_large');
  for(const line of lines){
    if(line===''||/^#[\x20-\x7e]*$/.test(line))continue;
    const m=/^([A-Z][A-Z0-9_]+)=(?:'([^'\\\x00-\x1f\x7f]*)'|([A-Za-z0-9._:/@+,-]*))$/.exec(line);
    if(!m||Object.hasOwn(values,m[1])||!(m[1].startsWith('PREVIEW_')||worker&&m[1].startsWith('ZEV_')))
      refuse('invalid_environment_file');
    values[m[1]]=m[2]??m[3];
  }
  return {values,lines};
}
function rewrite(parsed,change){
  const remaining=new Set(Object.keys(change));
  const rows=parsed.lines.map(line=>{
    const key=line.split('=',1)[0];
    if(!remaining.delete(key))return line;
    return key+"='"+change[key]+"'";
  });
  for(const key of remaining)rows.push(key+"='"+change[key]+"'");
  return rows.join('\n')+'\n';
}
const bridge=v=>typeof v==='string'&&/^[A-Za-z0-9_-]{32,128}$/.test(v);
function connection(raw){
  if(typeof raw!=='string'||raw.length>2048)refuse('worker_connection_required');
  const parts=Object.create(null);
  for(const entry of raw.split(';').filter(Boolean)){
    const m=/^([A-Za-z]+)=([^;\x00-\x1f\x7f]+)$/.exec(entry);
    if(!m||Object.hasOwn(parts,m[1].toLowerCase()))refuse('worker_connection_required');
    parts[m[1].toLowerCase()]=m[2];
  }
  const keys=['host','database','username','password',...(Object.hasOwn(parts,'port')?['port']:[])];
  if(!exact(parts,keys)||parts.host!=='postgres'||parts.database!=='lefteria_os_preview'||
    parts.port!==undefined&&parts.port!=='5432'||!/^[A-Za-z_][A-Za-z0-9_.$-]{0,62}$/.test(parts.username)||
    !/^[\x21-\x7e]{1,128}$/.test(parts.password)||/[;'"\\]/.test(parts.password))refuse('worker_connection_required');
  // The existing grant scripts accept an explicitly supplied role. Its name is
  // not proof of restricted grants, and adopting a profile never renames it.
  if(['postgres','lefteria_os_preview_app','lefteria_os_preview_owner','lefteria_os_preview_admin_auth']
    .includes(parts.username.toLowerCase()))refuse('separate_worker_identities_required');
  return parts;
}
function number(value,min,max,code){
  if(typeof value!=='string'||!/^(?:0|[1-9][0-9]*)(?:\.[0-9]+)?$/.test(value))refuse(code);
  const n=Number(value);if(!Number.isFinite(n)||n<min||n>max)refuse(code);return n;
}
export function memoryMegabytes(value){
  const m=typeof value==='string'&&/^([1-9][0-9]*)([mg])$/.exec(value);
  if(!m)refuse('native_memory_limit_required');
  const n=Number(m[1])*(m[2]==='g'?1024:1);
  if(!integer(n,256,131072))refuse('native_memory_limit_required');return n;
}

export function validateProfileInputs(value,now=new Date()){
  const at=clock(now);
  if(!exact(value,['schema_version','profile','source_sha','worker_root','compose_sha256','reader_image_id',
    'voice_image_id','native_model_sha256','search_config_sha256','capacity'])||value.schema_version!==1||
    value.profile!=='full-local'||!hex(value.source_sha,40)||!image(value.reader_image_id)||!image(value.voice_image_id)||
    !hex(value.native_model_sha256,64)||!hex(value.search_config_sha256,64)||
    !exact(value.compose_sha256,['preview','reader','voice','pmc','github'])||
    !Object.values(value.compose_sha256).every(v=>hex(v,64)))refuse('reviewed_profile_inputs_required');
  profilePath(value.worker_root);
  const c=value.capacity;
  if(!exact(c,['measured_at','valid_until','native_peak_mb','background_start_reserve_mb','evidence_sha256'])||
    !iso(c.measured_at)||!iso(c.valid_until)||Date.parse(c.measured_at)>at||Date.parse(c.valid_until)<=at||
    Date.parse(c.valid_until)-Date.parse(c.measured_at)>86400000||
    !integer(c.native_peak_mb,1,131072)||!integer(c.background_start_reserve_mb,1,131072)||
    !hex(c.evidence_sha256,64))refuse('fresh_capacity_inputs_required');
  return value;
}

export function prepareLocalProfile({apiText,workerText,inputs,now=new Date()}){
  const source=readEnvironment(apiText),worker=readEnvironment(workerText,{worker:true});
  const a=source.values,w=worker.values,p=validateProfileInputs(inputs,now);
  if(a.PREVIEW_SOURCE_SHA!==p.source_sha||!image(a.PREVIEW_API_IMAGE)||!image(a.PREVIEW_WEB_IMAGE)||
    a.PREVIEW_API_IMAGE===a.PREVIEW_WEB_IMAGE)refuse('preview_image_pins_required');
  if(a.PREVIEW_WEB_ADMIN_ENABLED!=='true')refuse('existing_admin_configuration_required');
  if(!['manual','full-local',undefined].includes(a.PREVIEW_ZEV_DEPLOYMENT_PROFILE))refuse('unknown_deployment_profile');
  for(const key of ['PREVIEW_ZEV_BRAIN_ENABLED','PREVIEW_ZEV_AI_REVIEW_ENABLED'])
    if(a[key]!==undefined&&a[key]!=='false')refuse('hosted_selection_conflict');
  const reader=a.PREVIEW_ZEV_WEB_BRIDGE_TOKEN,repair=a.PREVIEW_ZEV_REPAIR_BRIDGE_TOKEN;
  if(!bridge(reader)||!bridge(repair)||reader===repair)refuse('separate_bridge_tokens_required');
  if(typeof a.PREVIEW_ZEV_ENGINEERING_TOKEN!=='string'||
    !/^github_pat_[A-Za-z0-9_]{19,245}$/.test(a.PREVIEW_ZEV_ENGINEERING_TOKEN))refuse('engineering_read_credential_required');
  const monitor=connection(a.PREVIEW_ZEV_MONITOR_CONNECTION),research=connection(a.PREVIEW_ZEV_RESEARCH_WORKER_CONNECTION);
  if(monitor.username===research.username||monitor.password===research.password||
    [a.PREVIEW_APP_PASSWORD,a.PREVIEW_OWNER_PASSWORD].some(v=>v&&(v===monitor.password||v===research.password)))
    refuse('separate_worker_identities_required');
  const activity=a.PREVIEW_ZEV_ACTIVITY_SOURCE;
  // This reviewed preview layout has one API. Scale only through a separately
  // reviewed source-coverage configuration, not by guessing replica identities.
  if(typeof activity!=='string'||!/^[a-z][a-z0-9-]{0,31}$/.test(activity)||
    w.PREVIEW_ZEV_ACTIVITY_SOURCES!==activity)refuse('single_preview_activity_source_required');
  if(!pinned(w.ZEV_LLAMA_IMAGE)||!pinned(w.ZEV_SEARXNG_IMAGE))refuse('reviewed_local_image_digests_required');
  profilePath(w.ZEV_LLAMA_MODEL_FILE);profilePath(w.ZEV_SEARXNG_CONFIG);
  if(!['qwen2.5:3b','qwen2.5-coder:7b','qwen2.5-coder:14b'].includes(w.ZEV_LOCAL_MODEL))refuse('explicit_native_model_alias_required');
  if(p.capacity.native_peak_mb>memoryMegabytes(w.ZEV_LLAMA_MEMORY_LIMIT))refuse('measured_model_exceeds_memory_limit');
  const next={
    PREVIEW_ZEV_WEB_ENABLED:'true',PREVIEW_ZEV_WEB_BRIDGE_TOKEN:reader,PREVIEW_ZEV_REPAIR_BRIDGE_TOKEN:repair,
    PREVIEW_ZEV_PUBLIC_CYCLE:'true',PREVIEW_ZEV_ACTIVITY_SOURCES:activity,
    PREVIEW_ZEV_RESEARCH_INTERVAL_SECONDS:a.PREVIEW_ZEV_RESEARCH_INTERVAL_SECONDS??'60',
    PREVIEW_ZEV_RESEARCH_STORAGE:a.PREVIEW_ZEV_RESEARCH_STORAGE??'compact',
    ZEV_LLAMA_CPU_LIMIT:w.ZEV_LLAMA_CPU_LIMIT??'1.0',ZEV_LLAMA_IDLE_SECONDS:w.ZEV_LLAMA_IDLE_SECONDS??'60',
    ZEV_VOICE_IDLE_SECONDS:w.ZEV_VOICE_IDLE_SECONDS??'180',
    ZEV_BACKGROUND_QUIET_SECONDS:w.ZEV_BACKGROUND_QUIET_SECONDS??'300',
    ZEV_BACKGROUND_MAX_SIGNAL_AGE_SECONDS:w.ZEV_BACKGROUND_MAX_SIGNAL_AGE_SECONDS??'10',
    ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_MB:w.ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_MB??'2048',
    ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_PERCENT:w.ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_PERCENT??'25',
    ZEV_BACKGROUND_START_RESERVE_MB:String(p.capacity.background_start_reserve_mb),
    ZEV_BACKGROUND_MAX_CPU_PERCENT:w.ZEV_BACKGROUND_MAX_CPU_PERCENT??'40',
    ZEV_BACKGROUND_RUNNING_MAX_CPU_PERCENT:w.ZEV_BACKGROUND_RUNNING_MAX_CPU_PERCENT??'80',
    ZEV_BACKGROUND_RETRY_SECONDS:w.ZEV_BACKGROUND_RETRY_SECONDS??'30'
  };
  for(const [key,min,max] of [
    ['PREVIEW_ZEV_RESEARCH_INTERVAL_SECONDS',15,3600],['ZEV_LLAMA_IDLE_SECONDS',1,600],
    ['ZEV_VOICE_IDLE_SECONDS',30,900],['ZEV_BACKGROUND_QUIET_SECONDS',1,86400],
    ['ZEV_BACKGROUND_MAX_SIGNAL_AGE_SECONDS',1,300],['ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_MB',1,131072],
    ['ZEV_BACKGROUND_RETRY_SECONDS',30,300]])
    if(!Number.isInteger(number(next[key],min,max,'invalid_workload_policy')))refuse('invalid_workload_policy');
  number(next.ZEV_LLAMA_CPU_LIMIT,0.1,64,'invalid_workload_policy');
  number(next.ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_PERCENT,0,100,'invalid_workload_policy');
  const start=number(next.ZEV_BACKGROUND_MAX_CPU_PERCENT,0.1,100,'invalid_workload_policy');
  number(next.ZEV_BACKGROUND_RUNNING_MAX_CPU_PERCENT,start,100,'invalid_workload_policy');
  if(!['compact','archive'].includes(next.PREVIEW_ZEV_RESEARCH_STORAGE))refuse('invalid_workload_policy');
  const api=rewrite(source,{...API_FLAGS,PREVIEW_ZEV_ACTIVITY_SOURCE:activity});
  const workers=rewrite(worker,next);
  const binding={source_sha:p.source_sha,api_image_id:a.PREVIEW_API_IMAGE,web_image_id:a.PREVIEW_WEB_IMAGE,
    reader_image_id:p.reader_image_id,voice_image_id:p.voice_image_id,native_model_sha256:p.native_model_sha256,
    inputs_sha256:digest(JSON.stringify(p)),configuration_sha256:digest(api+'\0'+workers)};
  const plan={schema_version:1,profile:'full-local',prepared_at:now.toISOString(),deployment_ready:false,
    capacity_input_valid_until:p.capacity.valid_until,binding,requested:[...CAPABILITIES],hosted_models_selected:false,
    prerequisites:['reviewed_existing_admin_and_worker_grants','existing_database_schedule_selection',
      'isolated_worker_networks','operator_capacity_measurement','explicit_native_and_voice_smokes'],
    workers:WORKER_PROJECTS.map(row=>({...row,compose_file:p.worker_root+'/'+row.directory+'/compose.yaml',pull:'never'})),
    model_functionality:'unverified',database_delegation:'unverified',provider_access:'unverified'};
  return {apiText:api,workerText:workers,api:readEnvironment(api).values,
    worker:readEnvironment(workers,{worker:true}).values,inputs:p,plan};
}

export function assertRuntimeConfiguration(prepared,environment){
  if(!environment||typeof environment!=='object'||Array.isArray(environment))refuse('runtime_configuration_unverified');
  for(const [key,target] of Object.entries(API_SETTINGS))
    if(environment[target]!==prepared.api[key])refuse('profile_not_applied');
  if(environment.WebAdmin__Enabled!=='true'||environment.Zev__PreviewRevision!==prepared.inputs.source_sha)
    refuse('profile_not_applied');
  if(environment.Zev__Engineering__RepairProvider!=='local')refuse('local_repair_selection_required');
}

export function voiceObservation(value){
  const unknown={state:'unknown',reason:'controller_unavailable',scope:'speech_residency',verification:'unverified'};
  if(!exact(value,['controller','model_readiness','speech'])||value.controller!=='ok'||value.model_readiness!=='unverified')return unknown;
  const s=value.speech;
  if(!exact(s,['state','child_pid','asr_loaded','tts_languages','idle_seconds','idle_remaining_seconds','last_error'])||
    !['cold','starting','busy','warm','unavailable'].includes(s.state)||typeof s.asr_loaded!=='boolean'||
    !Array.isArray(s.tts_languages)||s.tts_languages.length>2||new Set(s.tts_languages).size!==s.tts_languages.length||
    !s.tts_languages.every(v=>v==='el'||v==='en')||!integer(s.idle_seconds,30,900)||
    !(s.child_pid===null||integer(s.child_pid,1,2147483647))||
    !(s.idle_remaining_seconds===null||integer(s.idle_remaining_seconds,0,s.idle_seconds))||
    ![null,'timeout','cancelled','worker_exit','model_error'].includes(s.last_error)||
    s.state==='cold'&&(s.child_pid!==null||s.asr_loaded||s.tts_languages.length))return unknown;
  return {state:s.state==='cold'?'cold':s.state==='unavailable'?'unknown':'observed',reason:s.state,
    scope:'speech_residency',verification:'unverified'};
}
export function admissionObservation(value){
  const result={state:'unknown',reason:'admission_unavailable',scope:'background_admission',verification:'unverified'};
  if(!exact(value,['allowed','reason','retry_after_seconds'])||typeof value.allowed!=='boolean'||
    !integer(value.retry_after_seconds,0,3600))return result;
  if(value.allowed&&value.reason==='ready')return {...result,state:'observed',reason:'idle_admission_allowed'};
  if(value.allowed)return result;
  if(['user_requests','quiet_period','memory_pressure','cpu_pressure'].includes(value.reason))
    return {...result,state:'paused',reason:value.reason};
  if(['capacity_unconfigured','activity_unconfigured'].includes(value.reason))return {...result,state:'blocked',reason:value.reason};
  return result;
}

// Only an explicit operator invocation supplies these adapters. Normal API
// self-checks neither import this module nor execute any probe.
export async function inspectLocalProfile(prepared,{inspect,probe,now=()=>new Date()}={}){
  if(typeof inspect!=='function'||typeof probe!=='function')refuse('preflight_adapter_required');
  validateProfileInputs(prepared.inputs,now());
  const before=await inspect(prepared);
  if(!before||!hex(before.identity_sha256,64))refuse('runtime_identity_unverified');
  assertRuntimeConfiguration(prepared,before.api_environment);
  const observations=[];
  for(const [id,read] of [['private_voice',voiceObservation],['public_cycle',admissionObservation]]){
    let value=null;
    try{value=await probe(id,before);}catch{/* Unavailable or busy control plane remains unknown. */}
    const at=now();clock(at);
    observations.push({capability:id,...read(value),observed_at:at.toISOString(),valid_until:new Date(at.getTime()+10000).toISOString()});
  }
  const after=await inspect(prepared);
  if(after?.identity_sha256!==before.identity_sha256)refuse('runtime_changed_during_preflight');
  assertRuntimeConfiguration(prepared,after.api_environment);
  const finished=now();validateProfileInputs(prepared.inputs,finished);
  for(const observation of observations){
    if(Date.parse(observation.valid_until)<=finished.getTime()){
      observation.state='unknown';observation.reason='observation_expired';
    }
  }
  return {schema_version:1,profile:'full-local',scope:'configuration_layout_and_local_control_plane',
    observed_at:finished.toISOString(),valid_until:new Date(Math.min(...observations.map(v=>Date.parse(v.valid_until)),
      Date.parse(prepared.inputs.capacity.valid_until))).toISOString(),deployment_ready:false,
    binding:{...prepared.plan.binding,identity_sha256:before.identity_sha256},
    layout:'verified',observations,model_functionality:'unverified',database_delegation:'unverified',provider_access:'unverified'};
}
