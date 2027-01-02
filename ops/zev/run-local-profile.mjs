#!/usr/bin/env node
// Explicit, root-operated preview preparation/inspection. No Docker mutation,
// shell dispatch, model call, download, database call or provider request.
import {spawnSync} from 'node:child_process';
import {createHash} from 'node:crypto';
import {constants,closeSync,createReadStream,fstatSync,fsyncSync,lstatSync,mkdirSync,openSync,
  readFileSync,writeFileSync} from 'node:fs';
import {dirname,join} from 'node:path';
import {pathToFileURL} from 'node:url';
import {assertPreviewCompose,assertPreviewImage,assertPreviewStack,protectedDirectory,readProtected} from './preview-host-adapter.mjs';
import {links,parseWorkerPins} from './preview-worker-networks.mjs';
import {LocalProfileError,PROFILE_ROOT,WORKER_PROJECTS,digest,inspectLocalProfile,memoryMegabytes,
  prepareLocalProfile,profilePath,refuse} from './local-profile.mjs';

const CONFIG=PROFILE_ROOT+'/config',CONTROL=PROFILE_ROOT+'/release-control';
const API_ENV=CONFIG+'/.env',WORKER_ENV=CONFIG+'/zev-workers.env';
const INPUT=CONTROL+'/local-profile.json',CAPACITY=CONTROL+'/local-capacity-evidence.json';
const CANDIDATE=CONFIG+'/zev-full-local-candidate';
const COMPOSE=PROFILE_ROOT+'/source/deploy/preview/compose.yaml';
const IMAGE=/^sha256:[0-9a-f]{64}$/,ID=/^[0-9a-f]{64}$/;
const VOICE_MODULES=Object.freeze(['worker.py','speech_runtime.py','arithmetic.py','reasoning.py']);
const decode=b=>new TextDecoder('utf-8',{fatal:true}).decode(b);
const exact=(v,keys)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));

export function privateFileInfo(info,max){
  return info?.isFile()&&info.uid===0&&(info.mode&0o777)===0o600&&info.nlink===1&&info.size>0&&info.size<=max;
}
function privateBytes(path,max){
  profilePath(path);
  if(!privateFileInfo(lstatSync(path),max))refuse('private_operator_file_required');
  return readProtected(path,max);
}
function reviewedBytes(path,max){
  profilePath(path);
  const info=lstatSync(path);
  if(!info.isFile()||info.uid!==0||(info.mode&0o022)!==0||info.nlink!==1)refuse('reviewed_file_required');
  return readProtected(path,max,{privateMode:false});
}
export function parseProfileFile(bytes){
  if(!Buffer.isBuffer(bytes)||bytes.length<1||bytes.length>16384)refuse('profile_inputs_invalid');
  let value;
  try{value=JSON.parse(decode(bytes));}catch{refuse('profile_inputs_invalid');}
  // Match worker-pins.json: compact JSON + one LF excludes duplicate keys.
  if(!bytes.equals(Buffer.from(JSON.stringify(value)+'\n')))refuse('profile_inputs_noncanonical');
  return value;
}
export function voiceModelPins(text){
  const paths=['chat.gguf','el.onnx','el.onnx.json','en.onnx','en.onnx.json',
    'asr/config.json','asr/model.bin','asr/tokenizer.json','asr/vocabulary.txt'];
  const entries=[...text.matchAll(/^([0-9a-f]{64})  models\/([a-z0-9./_-]+)$/gm)];
  if(entries.length!==paths.length||new Set(entries.map(v=>v[2])).size!==paths.length||
    entries.some(v=>!paths.includes(v[2])))refuse('installed_voice_pin_catalog_invalid');
  return Object.fromEntries(entries.map(v=>[v[2],v[1]]));
}
async function fileDigest(path,deadline,max=32*1024**3){
  profilePath(path);protectedDirectory(dirname(path));
  const fd=openSync(path,constants.O_RDONLY|constants.O_NOFOLLOW);
  let info;
  try{info=fstatSync(fd);}catch(error){closeSync(fd);throw error;}
  if(!info.isFile()||info.uid!==0||(info.mode&0o022)!==0||info.nlink!==1||info.size<1||info.size>max){
    closeSync(fd);refuse('reviewed_model_file_required');
  }
  const hash=createHash('sha256');
  const stream=createReadStream(path,{fd,autoClose:true,highWaterMark:1024*1024,
    signal:AbortSignal.timeout(Math.max(1,deadline-Date.now()))});
  for await(const chunk of stream){
    if(Date.now()>=deadline)refuse('preflight_deadline');
    hash.update(chunk);
  }
  const after=lstatSync(path);
  if(after.ino!==info.ino||after.size!==info.size||after.mtimeMs!==info.mtimeMs||after.ctimeMs!==info.ctimeMs)
    refuse('model_file_changed');
  return hash.digest('hex');
}
function assertVoiceSources(workerRoot){
  for(const name of VOICE_MODULES){
    const installed=reviewedBytes(workerRoot+'/private-voice/'+name,262144);
    const reviewed=readFileSync(new URL('./private-voice/'+name,import.meta.url));
    if(digest(installed)!==digest(reviewed))refuse('voice_controller_pin_mismatch');
  }
}

async function loadPrepared(deadline){
  const inputs=parseProfileFile(privateBytes(INPUT,16384));
  const prepared=prepareLocalProfile({apiText:decode(privateBytes(API_ENV,65536)),
    workerText:decode(privateBytes(WORKER_ENV,65536)),inputs});
  const p=prepared.inputs;
  // An operator-supplied measurement record is a prerequisite, not a new
  // attestation or proof of current headroom. It is never printed or invented.
  if(digest(privateBytes(CAPACITY,65536))!==p.capacity.evidence_sha256)refuse('capacity_record_mismatch');
  if(digest(reviewedBytes(COMPOSE,65536))!==p.compose_sha256.preview)refuse('preview_compose_pin_mismatch');
  for(const row of WORKER_PROJECTS){
    const path=p.worker_root+'/'+row.directory+'/compose.yaml';
    if(digest(reviewedBytes(path,65536))!==p.compose_sha256[row.id])refuse('worker_compose_pin_mismatch');
  }
  assertVoiceSources(p.worker_root);
  if(await fileDigest(prepared.worker.ZEV_LLAMA_MODEL_FILE,deadline)!==p.native_model_sha256)
    refuse('native_model_pin_mismatch');
  const voices=voiceModelPins(readFileSync(new URL('./private-voice/download.sh',import.meta.url),'utf8'));
  for(const [name,pin] of Object.entries(voices)){
    if(await fileDigest(p.worker_root+'/private-voice/models/'+name,deadline)!==pin)refuse('voice_model_pin_mismatch');
  }
  if(await fileDigest(prepared.worker.ZEV_SEARXNG_CONFIG+'/settings.yml',deadline,1024*1024)!==p.search_config_sha256)
    refuse('search_configuration_pin_mismatch');
  return prepared;
}
function publishCandidate(prepared){
  protectedDirectory(CONFIG,true);
  // An existing directory is never overwritten. The manifest is written last;
  // an interrupted preparation is not an applicable/complete candidate.
  mkdirSync(CANDIDATE,{mode:0o700});
  for(const [name,bytes] of [['api.env',prepared.apiText],['workers.env',prepared.workerText],
    ['plan.json',JSON.stringify(prepared.plan)+'\n']]){
    const fd=openSync(join(CANDIDATE,name),'wx',0o600);
    try{writeFileSync(fd,bytes);fsyncSync(fd);}finally{closeSync(fd);}
  }
  const fd=openSync(CANDIDATE,'r');try{fsyncSync(fd);}finally{closeSync(fd);}
  const parent=openSync(CONFIG,'r');try{fsyncSync(parent);}finally{closeSync(parent);}
}

function docker(args,deadline,max=1024*1024){
  if(Date.now()>=deadline)refuse('preflight_deadline');
  const result=spawnSync('/usr/bin/docker',['--host','unix:///var/run/docker.sock',...args],{
    env:{PATH:'/usr/bin:/bin',HOME:'/root',LANG:'C',LC_ALL:'C'},cwd:PROFILE_ROOT,encoding:'utf8',
    timeout:Math.min(10000,deadline-Date.now()),maxBuffer:max,stdio:['pipe','pipe','pipe']});
  if(result.error||result.status!==0)refuse('local_inspection_unavailable');
  return result.stdout;
}
function jsonDocker(args,deadline){return JSON.parse(docker(args,deadline));}
function idsFor(project,deadline,count){
  const rows=docker(['ps','-a','--no-trunc','--filter','label=com.docker.compose.project='+project,'--format','{{.ID}}'],deadline)
    .trim().split('\n');
  if(rows.length!==count||new Set(rows).size!==count||!rows.every(id=>ID.test(id)))refuse('profile_container_set_unverified');
  return rows;
}
function envMap(entries){
  if(!Array.isArray(entries)||entries.length>512)refuse('runtime_configuration_unverified');
  const result=Object.create(null);
  for(const row of entries){
    const i=typeof row==='string'?row.indexOf('='):-1;
    if(i<1||Object.hasOwn(result,row.slice(0,i)))refuse('runtime_configuration_unverified');
    result[row.slice(0,i)]=row.slice(i+1);
  }
  return result;
}
function compose(path,env,project,profiles,deadline){
  return jsonDocker(['compose','--project-name',project,'--project-directory',dirname(path),'--env-file',env,
    '--file',path,...profiles.flatMap(name=>['--profile',name]),'config','--format','json'],deadline);
}
function imageMeta(reference,deadline){
  const rows=jsonDocker(['image','inspect',reference],deadline);
  if(!Array.isArray(rows)||rows.length!==1||!IMAGE.test(rows[0]?.Id??'')||rows[0].Os!=='linux'||rows[0].Architecture!=='amd64')
    refuse('local_image_unverified');
  return rows[0];
}
function requireEnv(actual,expected){
  if(!Object.entries(expected).every(([key,value])=>actual[key]===value))refuse('worker_profile_not_applied');
}
const sameArguments=(actual,expected)=>{
  const normalize=value=>value==null?[]:value;
  const a=normalize(actual),e=normalize(expected);
  return Array.isArray(a)&&Array.isArray(e)&&a.every(v=>typeof v==='string')&&
    e.every(v=>typeof v==='string')&&JSON.stringify(a)===JSON.stringify(e);
};
const mounted=(actual,source,destination)=>actual.Mounts?.some(m=>m.Type==='bind'&&
  m.Source===source&&m.Destination===destination&&m.RW===false);

// The real inspector and synthetic regression tests share this validator.
// A matching image alone cannot establish the selected demand/capacity layout.
export function assertSelectedWorker(prepared,project,name,desired,actual,local){
  const p=prepared.inputs,w=prepared.worker;
  if(desired.build||desired.ports?.length||typeof desired.image!=='string')refuse('unexpected_worker_runtime');
  if(!actual||actual.Image!==local.Id||actual.State?.Running!==true||actual.State.Paused||actual.State.Restarting||
    actual.Config?.Labels?.['com.docker.compose.project']!==project||
    actual.Config?.Labels?.['com.docker.compose.service']!==name||
    Object.keys(actual.HostConfig?.PortBindings??{}).length||actual.HostConfig?.Privileged)
    refuse('worker_image_or_process_unverified');
  if(!sameArguments(actual.Config.Cmd,desired.command??local.Config?.Cmd)||
    !sameArguments(actual.Config.Entrypoint,desired.entrypoint??local.Config?.Entrypoint))
    refuse('worker_command_binding_mismatch');
  if(desired.cpus!==undefined&&(!Number.isFinite(Number(desired.cpus))||Number(desired.cpus)<=0||
    actual.HostConfig.NanoCpus!==Math.round(Number(desired.cpus)*1e9)))refuse('worker_cpu_binding_mismatch');
  if(desired.cpu_shares!==undefined&&actual.HostConfig.CpuShares!==Number(desired.cpu_shares))
    refuse('worker_cpu_binding_mismatch');
  if(name==='zev-inference'){
    if(desired.image!==w.ZEV_LLAMA_IMAGE||!local.RepoDigests?.includes(w.ZEV_LLAMA_IMAGE)||
      Number(desired.cpus)!==Number(w.ZEV_LLAMA_CPU_LIMIT)||
      actual.HostConfig.Memory!==memoryMegabytes(w.ZEV_LLAMA_MEMORY_LIMIT)*1024**2||
      actual.HostConfig.MemorySwap!==actual.HostConfig.Memory||
      !mounted(actual,w.ZEV_LLAMA_MODEL_FILE,'/models/chat.gguf'))refuse('native_runtime_binding_mismatch');
  }
  if(name==='zev-search'&&(desired.image!==w.ZEV_SEARXNG_IMAGE||!local.RepoDigests?.includes(w.ZEV_SEARXNG_IMAGE)||
    !mounted(actual,w.ZEV_SEARXNG_CONFIG,'/etc/searxng')))refuse('search_runtime_binding_mismatch');
  if(name==='model'&&!mounted(actual,p.worker_root+'/private-voice/models/chat.gguf','/chat.gguf'))
    refuse('voice_model_binding_mismatch');
  if(name==='zev-private'&&(!mounted(actual,p.worker_root+'/private-voice/models','/models')||
    !VOICE_MODULES.every(file=>mounted(actual,p.worker_root+'/private-voice/'+file,'/opt/'+file))))
    refuse('voice_controller_binding_mismatch');
}
function inspectInstallation(prepared,deadline){
  const p=prepared.inputs,a=prepared.api,w=prepared.worker;
  const expected={source_sha:p.source_sha,images:{api:a.PREVIEW_API_IMAGE,web:a.PREVIEW_WEB_IMAGE}};
  if(digest(reviewedBytes(COMPOSE,65536))!==p.compose_sha256.preview)refuse('preview_compose_pin_mismatch');
  const app=compose(COMPOSE,API_ENV,'lefteria-os-preview',['tools'],deadline);
  if(!assertPreviewCompose(app,expected))refuse('linked_preview_required');
  for(const name of ['api','web'])assertPreviewImage(imageMeta(expected.images[name],deadline),expected.images[name],p.source_sha);
  const pins=parseWorkerPins(privateBytes(CONTROL+'/worker-pins.json',4096));
  if(!exact(pins.workers,links)||pins.workers.zev_reader.image_id!==p.reader_image_id||
    pins.workers.zev_repair.image_id!==p.reader_image_id||pins.workers.zev_voice.image_id!==p.voice_image_id)
    refuse('full_local_worker_pins_required');
  const core=jsonDocker(['container','inspect',...idsFor('lefteria-os-preview',deadline,4)],deadline);
  const workers=jsonDocker(['container','inspect',...Object.values(pins.workers).map(v=>v.container_id)],deadline);
  const networks=jsonDocker(['network','inspect','lefteria-os-preview_app','lefteria-os-preview_data',
    ...links.map(k=>'lefteria-os-preview_'+k)],deadline);
  const identity=assertPreviewStack(core,networks,expected,{pins,workers});
  const find=name=>workers.find(row=>row.Id===pins.workers[name].container_id);
  const reader=find('zev_reader'),voice=find('zev_voice'),repair=find('zev_repair');
  if(!['meminfo','stat'].every(name=>reader.Mounts.some(m=>m.Source==='/proc/'+name&&
    m.Destination==='/run/zev-host/'+name&&m.RW===false)))refuse('demand_worker_layout_required');
  assertVoiceSources(p.worker_root);
  const workerImages=[];
  for(const row of WORKER_PROJECTS){
    const path=p.worker_root+'/'+row.directory+'/compose.yaml';
    if(digest(reviewedBytes(path,65536))!==p.compose_sha256[row.id])refuse('worker_compose_pin_mismatch');
    const cfg=compose(path,WORKER_ENV,row.project,row.profiles,deadline);
    if(cfg.name!==row.project||!exact(cfg.services,row.services))refuse('worker_service_selection_mismatch');
    const running=jsonDocker(['container','inspect',...idsFor(row.project,deadline,row.services.length)],deadline);
    for(const name of row.services){
      const desired=cfg.services[name];
      const local=imageMeta(desired.image,deadline),actual=running.find(v=>v.Config?.Labels?.['com.docker.compose.service']===name);
      assertSelectedWorker(prepared,row.project,name,desired,actual,local);
      workerImages.push([row.project,name,actual.Id,actual.Image]);
    }
  }
  const readerEnv={ZEV_WEB_ENABLED:'true',ZEV_PUBLIC_CYCLE:'true',ZEV_BRIDGE_TOKEN:a.PREVIEW_ZEV_WEB_BRIDGE_TOKEN,
    ZEV_ACTIVITY_SOURCES:a.PREVIEW_ZEV_ACTIVITY_SOURCE,ZEV_LOCAL_MODEL:w.ZEV_LOCAL_MODEL,
    ZEV_RESEARCH_INTERVAL_SECONDS:w.PREVIEW_ZEV_RESEARCH_INTERVAL_SECONDS,ZEV_RESEARCH_STORAGE:w.PREVIEW_ZEV_RESEARCH_STORAGE};
  for(const [key,value] of Object.entries(w))if(key.startsWith('ZEV_BACKGROUND_')||key==='ZEV_LLAMA_IDLE_SECONDS')readerEnv[key]=value;
  requireEnv(envMap(reader.Config.Env),readerEnv);
  requireEnv(envMap(repair.Config.Env),{ZEV_REPAIR_BRIDGE_TOKEN:a.PREVIEW_ZEV_REPAIR_BRIDGE_TOKEN,ZEV_LOCAL_MODEL:w.ZEV_LOCAL_MODEL});
  requireEnv(envMap(voice.Config.Env),{ZEV_VOICE_IDLE_SECONDS:w.ZEV_VOICE_IDLE_SECONDS});
  return {identity_sha256:digest(JSON.stringify({identity,workerImages})),
    api_environment:envMap(core.find(row=>row.Id===identity.api).Config.Env),
    reader_id:reader.Id,voice_id:voice.Id};
}

// Fixed local control endpoints only. No imports from a model package, no
// inference request and no refresh of a speech/inference idle timer.
const PROBE_PREFIX=`import json, os\nfrom urllib.request import build_opener, ProxyHandler, HTTPRedirectHandler, Request\nclass NoRedirect(HTTPRedirectHandler):\n def redirect_request(self,*args,**kwargs): raise ValueError()\n`;
const PROBES={
  private_voice:PROBE_PREFIX+`r=Request('http://127.0.0.1:8090/health')\n`,
  public_cycle:PROBE_PREFIX+`r=Request('http://zev-web:8090/eligibility',headers={'Authorization':'Bearer '+os.environ['ZEV_BRIDGE_TOKEN']})\n`
};
const PROBE_SUFFIX=`with build_opener(ProxyHandler({}),NoRedirect()).open(r,timeout=2) as response:\n data=response.read(8193)\n if response.status!=200 or response.headers.get_content_type()!='application/json' or len(data)>8192: raise ValueError()\nprint(json.dumps(json.loads(data)))\n`;
function probeController(id,snapshot,deadline){
  if(!Object.hasOwn(PROBES,id))refuse('unknown_local_probe');
  const container=id==='private_voice'?snapshot.voice_id:snapshot.reader_id;
  if(!ID.test(container??''))refuse('probe_identity_unverified');
  return JSON.parse(docker(['exec',container,'python','-c',PROBES[id]+PROBE_SUFFIX],Math.min(deadline,Date.now()+4000),16384));
}

// The production CLI and synthetic checks use this same dispatch. Adapters are
// supplied by trusted code only, never by HTTP, JSON, env or a model response.
export async function executeLocalProfile(args,adapters){
  if(args.length!==2||!['--prepare','--preflight'].includes(args[0])||args[1]!=='full-local')refuse('invalid_profile_arguments');
  const prepared=await adapters.load();
  if(args[0]==='--prepare'){
    await adapters.publish(prepared);
    return {profile:'full-local',state:'prepared',deployment_ready:false,requested_capabilities:prepared.plan.requested,
      hosted_models_selected:false,source_sha:prepared.plan.binding.source_sha};
  }
  return inspectLocalProfile(prepared,{inspect:adapters.inspect,probe:adapters.probe,now:adapters.now});
}
async function main(){
  if(process.platform!=='linux'||process.getuid?.()!==0)refuse('preview_operator_required');
  const deadline=Date.now()+120000;
  const result=await executeLocalProfile(process.argv.slice(2),{
    load:()=>loadPrepared(deadline),publish:publishCandidate,
    inspect:prepared=>inspectInstallation(prepared,deadline),probe:(id,snapshot)=>probeController(id,snapshot,deadline)
  });
  process.stdout.write(JSON.stringify(result)+'\n');
}
if(process.argv[1]&&pathToFileURL(process.argv[1]).href===import.meta.url){
  main().catch(error=>{
    const reason=error instanceof LocalProfileError?error.code:'local_profile_unconfirmed';
    process.stderr.write('ZEV local profile refused: '+reason+'. No deployment performed.\n');process.exitCode=1;
  });
}
