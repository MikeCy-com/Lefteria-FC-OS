import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {spawnSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';
import test from 'node:test';
import {API_FLAGS,API_SETTINGS,CAPABILITIES,PROFILE_ROOT,admissionObservation,assertRuntimeConfiguration,
  inspectLocalProfile,prepareLocalProfile,profilePath,readEnvironment,voiceObservation} from '../local-profile.mjs';
import {assertSelectedWorker,executeLocalProfile,parseProfileFile,privateFileInfo,voiceModelPins} from '../run-local-profile.mjs';

const NOW=new Date('2027-01-02T12:00:00.000Z');
const sha=character=>character.repeat(64);
const image=character=>'sha256:'+sha(character);
const secretReader='reader_fixture_only_'+'a'.repeat(32),secretRepair='repair_fixture_only_'+'b'.repeat(32);
const connection=(role,password)=>`Host=postgres;Database=lefteria_os_preview;Username=lefteria_os_preview_zev_${role};Password=${password.repeat(32)}`;
function fixture(){
  return {
    now:NOW,
    apiText:[
      '# Retain unrelated preview permissions and credentials exactly.',
      "PREVIEW_SOURCE_SHA='"+'a'.repeat(40)+"'",
      "PREVIEW_API_IMAGE='"+image('b')+"'","PREVIEW_WEB_IMAGE='"+image('c')+"'",
      "PREVIEW_WEB_ADMIN_ENABLED='true'","PREVIEW_ZEV_DEPLOYMENT_PROFILE='manual'",
      "PREVIEW_ZEV_WEB_BRIDGE_TOKEN='"+secretReader+"'","PREVIEW_ZEV_REPAIR_BRIDGE_TOKEN='"+secretRepair+"'",
      "PREVIEW_ZEV_ENGINEERING_TOKEN='github_pat_"+'x'.repeat(32)+"'",
      "PREVIEW_ZEV_MONITOR_CONNECTION='"+connection('monitor','m')+"'",
      "PREVIEW_ZEV_RESEARCH_WORKER_CONNECTION='"+connection('research','r')+"'",
      "PREVIEW_ZEV_ACTIVITY_SOURCE='api'","PREVIEW_ZEV_PUBLIC_CYCLE='false'",
      "PREVIEW_ZEV_RELEASE_REQUESTS_ENABLED='true'","PREVIEW_ZEV_RELEASE_STATUS_ENABLED='true'",
      "PREVIEW_TRAINING_HUB_DELIVERY_ENABLED='false'","PREVIEW_GATE_HASH='$2a$14$synthetic_literal'",''
    ].join('\n'),
    workerText:[
      '# Existing worker limits are operator inputs, not invented capacity.',
      "ZEV_LLAMA_IMAGE='ghcr.io/fixture/llama@sha256:"+sha('d')+"'",
      "ZEV_SEARXNG_IMAGE='docker.io/fixture/search@sha256:"+sha('e')+"'",
      "ZEV_LLAMA_MODEL_FILE='"+PROFILE_ROOT+"/models/native.gguf'",
      "ZEV_SEARXNG_CONFIG='"+PROFILE_ROOT+"/workers/search'",
      "ZEV_LLAMA_MEMORY_LIMIT='8g'","ZEV_LOCAL_MODEL='qwen2.5-coder:7b'",
      "PREVIEW_ZEV_ACTIVITY_SOURCES='api'","ZEV_BACKGROUND_RETRY_SECONDS='45'",''
    ].join('\n'),
    inputs:{schema_version:1,profile:'full-local',source_sha:'a'.repeat(40),worker_root:PROFILE_ROOT+'/workers/zev',
      compose_sha256:{preview:sha('1'),reader:sha('2'),voice:sha('3'),pmc:sha('4'),github:sha('5')},
      reader_image_id:image('6'),voice_image_id:image('7'),native_model_sha256:sha('8'),search_config_sha256:sha('9'),
      capacity:{measured_at:'2027-01-02T11:00:00.000Z',valid_until:'2027-01-03T11:00:00.000Z',
        native_peak_mb:7000,background_start_reserve_mb:7200,evidence_sha256:sha('f')}}
  };
}
function set(input,part,key,value){
  const rows=input[part].trimEnd().split('\n').filter(row=>!row.startsWith(key+'='));
  if(value!==undefined)rows.push(key+"='"+value+"'");input[part]=rows.join('\n')+'\n';
}
const prepared=()=>prepareLocalProfile(fixture());
function runtime(p){
  return {...Object.fromEntries(Object.entries(API_SETTINGS).map(([key,target])=>[target,p.api[key]])),
    Zev__Engineering__RepairProvider:'local',WebAdmin__Enabled:'true',Zev__PreviewRevision:p.inputs.source_sha};
}
const cold=()=>({controller:'ok',model_readiness:'unverified',speech:{state:'cold',child_pid:null,asr_loaded:false,
  tts_languages:[],idle_seconds:180,idle_remaining_seconds:null,last_error:null}});
const admission=()=>({allowed:false,reason:'user_requests',retry_after_seconds:30});
const snapshot=p=>({identity_sha256:sha('a'),api_environment:runtime(p)});
const refuses=(fn,code)=>assert.throws(fn,error=>error.code===code&&error.message===code);

test('full-local prepares real flags, a repair profile, matched sources and operator-supplied capacity',()=>{
  const p=prepared();
  for(const [key,value] of Object.entries(API_FLAGS))assert.equal(p.api[key],value,key);
  assert.equal(p.worker.PREVIEW_ZEV_WEB_ENABLED,'true');
  assert.equal(p.worker.PREVIEW_ZEV_PUBLIC_CYCLE,'true');
  assert.equal(p.worker.PREVIEW_ZEV_WEB_BRIDGE_TOKEN,secretReader);
  assert.equal(p.worker.PREVIEW_ZEV_REPAIR_BRIDGE_TOKEN,secretRepair);
  assert.equal(p.worker.PREVIEW_ZEV_ACTIVITY_SOURCES,p.api.PREVIEW_ZEV_ACTIVITY_SOURCE);
  assert.equal(p.worker.ZEV_BACKGROUND_START_RESERVE_MB,'7200');
  assert.equal(p.worker.ZEV_BACKGROUND_RETRY_SECONDS,'45');
  assert.deepEqual(p.plan.workers[0].profiles,['repair']);
  assert.deepEqual(p.plan.workers[0].services,['zev-reader','zev-code','zev-inference','zev-search']);
  assert.deepEqual(p.plan.requested,CAPABILITIES);
  assert.equal(p.plan.deployment_ready,false);
  assert.equal(p.plan.model_functionality,'unverified');
  assert.equal(p.plan.database_delegation,'unverified');
  assert.equal(p.plan.provider_access,'unverified');
});

test('preparation preserves unrelated credentials and existing publication/release authorities byte-for-byte',()=>{
  const f=fixture(),p=prepareLocalProfile(f);
  for(const line of f.apiText.split('\n').filter(row=>row.startsWith('#')||
    /^(PREVIEW_GATE_HASH|PREVIEW_TRAINING_HUB_DELIVERY_ENABLED|PREVIEW_ZEV_RELEASE_)/.test(row)))
    assert.ok(p.apiText.split('\n').includes(line));
  assert.ok(!p.apiText.includes('PREVIEW_ZEV_BUILD_DISPATCH_ENABLED'));
  assert.ok(!p.apiText.includes('PREVIEW_ZEV_PUBLICATION_DISPATCH_ENABLED'));
  assert.ok(!p.apiText.includes('PREVIEW_ZEV_RELEASE_EXECUTION_ENABLED'));
  const publicPlan=JSON.stringify(p.plan);
  for(const secret of [secretReader,secretRepair,'github_pat_','m'.repeat(32),'r'.repeat(32),'Host=postgres'])
    assert.ok(!publicPlan.includes(secret));
});

test('local repair requires no hosted key and incompatible hosted selections block preparation',()=>{
  const p=prepared();
  assert.equal(p.api.PREVIEW_ZEV_BRAIN_ENABLED,'false');assert.equal(p.api.PREVIEW_ZEV_AI_REVIEW_ENABLED,'false');
  assert.equal(p.plan.hosted_models_selected,false);
  assert.ok(!p.apiText.includes('API_KEY'));
  for(const key of ['PREVIEW_ZEV_BRAIN_ENABLED','PREVIEW_ZEV_AI_REVIEW_ENABLED']){
    const f=fixture();set(f,'apiText',key,'true');refuses(()=>prepareLocalProfile(f),'hosted_selection_conflict');
  }
});

test('missing or shared bridge tokens never produce an enabled candidate',()=>{
  for(const value of [undefined,'x'.repeat(31),secretReader]){
    const f=fixture();set(f,'apiText','PREVIEW_ZEV_REPAIR_BRIDGE_TOKEN',value);
    refuses(()=>prepareLocalProfile(f),'separate_bridge_tokens_required');
  }
});

test('delegated DB connections must be explicit, private preview identities and separately credentialed',()=>{
  for(const value of [undefined,connection('monitor','m'),connection('other','m'),
    connection('research','r').replace('lefteria_os_preview','postgres'),
    connection('research','r').replace('Host=postgres','Host=example.invalid'),
    connection('research','r')+';Pooling=false']){
    const f=fixture();set(f,'apiText','PREVIEW_ZEV_RESEARCH_WORKER_CONNECTION',value);
    assert.throws(()=>prepareLocalProfile(f),error=>['worker_connection_required','separate_worker_identities_required'].includes(error.code));
  }
});

test('existing dedicated database roles need no invented name prefix or password replacement',()=>{
  const f=fixture();
  set(f,'apiText','PREVIEW_ZEV_MONITOR_CONNECTION',
    'Host=postgres;Database=lefteria_os_preview;Username=existing_monitor;Password=Existing!$@#%=+[]{}');
  set(f,'apiText','PREVIEW_ZEV_RESEARCH_WORKER_CONNECTION',
    'Host=postgres;Database=lefteria_os_preview;Username=ExistingResearch;Password=Other:?(),.~-+_/=;Port=5432');
  const p=prepareLocalProfile(f);
  assert.ok(p.api.PREVIEW_ZEV_MONITOR_CONNECTION.includes('Username=existing_monitor;'));
  assert.ok(p.api.PREVIEW_ZEV_RESEARCH_WORKER_CONNECTION.includes('Username=ExistingResearch;'));
  assert.equal(p.plan.database_delegation,'unverified');
});

test('owner, runtime and admin identities cannot be reused as dedicated worker identities',()=>{
  for(const name of ['postgres','lefteria_os_preview_owner','lefteria_os_preview_app','lefteria_os_preview_admin_auth']){
    const f=fixture();set(f,'apiText','PREVIEW_ZEV_MONITOR_CONNECTION',
      'Host=postgres;Database=lefteria_os_preview;Username='+name+';Password=synthetic-only');
    refuses(()=>prepareLocalProfile(f),'separate_worker_identities_required');
  }
});

test('both activity declarations are explicit and match the reviewed single-API topology',()=>{
  for(const [part,key,value] of [
    ['apiText','PREVIEW_ZEV_ACTIVITY_SOURCE',undefined],['workerText','PREVIEW_ZEV_ACTIVITY_SOURCES',undefined],
    ['apiText','PREVIEW_ZEV_ACTIVITY_SOURCE','API'],['workerText','PREVIEW_ZEV_ACTIVITY_SOURCES','api,api2'],
    ['workerText','PREVIEW_ZEV_ACTIVITY_SOURCES','api2']]){
    const f=fixture();set(f,part,key,value);refuses(()=>prepareLocalProfile(f),'single_preview_activity_source_required');
  }
});

test('unreviewed images, unknown aliases and missing or stale capacity remain blocked',()=>{
  const cases=[
    f=>{f.inputs.native_model_sha256='unknown';},
    f=>{f.inputs.capacity=null;},
    f=>{f.inputs.capacity.valid_until=NOW.toISOString();},
    f=>{f.inputs.capacity.measured_at='2027-01-02T12:00:01.000Z';},
    f=>{f.inputs.capacity.native_peak_mb=9000;},
    f=>set(f,'workerText','ZEV_LLAMA_IMAGE','llama:latest'),
    f=>set(f,'workerText','ZEV_LOCAL_MODEL','some-other-model'),
    f=>set(f,'workerText','ZEV_LLAMA_MEMORY_LIMIT',undefined)
  ];
  for(const change of cases){const f=fixture();change(f);assert.throws(()=>prepareLocalProfile(f));}
});

test('invalid resource policy and clock inputs do not become optimistic defaults',()=>{
  for(const [key,value] of [['ZEV_BACKGROUND_RETRY_SECONDS','1'],['ZEV_BACKGROUND_MIN_AVAILABLE_MEMORY_MB','0'],
    ['ZEV_BACKGROUND_RUNNING_MAX_CPU_PERCENT','30'],['ZEV_LLAMA_CPU_LIMIT','Infinity'],
    ['ZEV_VOICE_IDLE_SECONDS','0'],['ZEV_LLAMA_IDLE_SECONDS','0']]){
    const f=fixture();set(f,'workerText',key,value);refuses(()=>prepareLocalProfile(f),'invalid_workload_policy');
  }
  const f=fixture();f.now=new Date('invalid');refuses(()=>prepareLocalProfile(f),'invalid_clock');
});

test('speech idle bounds match the actual controller configuration',()=>{
  for(const seconds of ['29','901']){
    const f=fixture();set(f,'workerText','ZEV_VOICE_IDLE_SECONDS',seconds);
    refuses(()=>prepareLocalProfile(f),'invalid_workload_policy');
  }
  for(const seconds of ['30','900']){
    const f=fixture();set(f,'workerText','ZEV_VOICE_IDLE_SECONDS',seconds);
    assert.equal(prepareLocalProfile(f).worker.ZEV_VOICE_IDLE_SECONDS,seconds);
  }
});

test('dotenv parsing rejects duplicate/ambiguous data and never evaluates quoted shell text',()=>{
  for(const text of ['PREVIEW_A=x\nPREVIEW_A=y\n','PREVIEW_A="x"\n','PREVIEW_A=$(id)\n','OTHER_A=x\n','PREVIEW_A=x\r\n'])
    refuses(()=>readEnvironment(text),'invalid_environment_file');
  assert.equal(readEnvironment("PREVIEW_A='$(do_not_execute) $literal'\n").values.PREVIEW_A,'$(do_not_execute) $literal');
});

test('profile paths cannot escape the explicitly isolated preview root',()=>{
  for(const value of ['/etc/passwd',PROFILE_ROOT+'/../production/models',PROFILE_ROOT+'//models',
    'relative/model',PROFILE_ROOT+'/models/./file',PROFILE_ROOT+'/models/a\n'])
    refuses(()=>profilePath(value),'invalid_profile_path');
  assert.equal(profilePath(PROFILE_ROOT+'/models/native.gguf'),PROFILE_ROOT+'/models/native.gguf');
});

test('private operator files require a single root-owned regular file with exact 0600 permissions',()=>{
  const valid={isFile:()=>true,uid:0,mode:0o100600,nlink:1,size:100};
  assert.equal(privateFileInfo(valid,1024),true);
  for(const patch of [{isFile:()=>false},{uid:65534},{mode:0o100640},{mode:0o100400},{nlink:2},{size:0},{size:1025}])
    assert.equal(privateFileInfo({...valid,...patch},1024),false);
});

test('canonical private input rejects duplicate keys, alternate representation and oversized data',()=>{
  const value=fixture().inputs;
  assert.deepEqual(parseProfileFile(Buffer.from(JSON.stringify(value)+'\n')),value);
  for(const bytes of [Buffer.from('{"profile":"manual","profile":"full-local"}\n'),
    Buffer.from(JSON.stringify(value,null,2)+'\n'),Buffer.from('x'.repeat(16385))])assert.throws(()=>parseProfileFile(bytes));
});

test('voice artifact pin catalog reuses exactly the reviewed provisioning checksums without downloading',()=>{
  const source=readFileSync(new URL('../private-voice/download.sh',import.meta.url),'utf8');
  const pins=voiceModelPins(source);
  assert.equal(Object.keys(pins).length,9);assert.ok(pins['chat.gguf']);assert.ok(pins['asr/model.bin']);
  assert.throws(()=>voiceModelPins(source+'\n'+sha('a')+'  models/unexpected.bin\n'));
});

test('preview web liveness does not render the homepage and restart the API quiet period',()=>{
  const compose=readFileSync(new URL('../../../deploy/preview/compose.yaml',import.meta.url),'utf8');
  const web=compose.split('\n  web:')[1].split('\n  api:')[0];
  assert.ok(web.includes("fetch('http://127.0.0.1:3000/robots.txt',{redirect:'error'})"));
  const route=readFileSync(new URL('../../../frontend/src/routes/robots.txt/+server.ts',import.meta.url),'utf8');
  assert.match(route,/text\/plain/);
  assert.doesNotMatch(route,/\bfetch\b|\/api\//);
});

test('every API profile setting is wired through preview Compose and defaults remain explicit',()=>{
  const compose=readFileSync(new URL('../../../deploy/preview/compose.yaml',import.meta.url),'utf8');
  for(const [key,target] of Object.entries(API_SETTINGS))assert.ok(compose.includes(target+': "${'+key+':'),target);
  assert.ok(compose.includes('Zev__DeploymentProfile: "${PREVIEW_ZEV_DEPLOYMENT_PROFILE:-manual}"'));
  assert.ok(compose.includes('Zev__Engineering__RepairProvider: "local"'));
  assert.ok(!compose.includes('Zev__PublicCycleEnabled'));
});

test('current API flags must match the candidate; local repair cannot silently use a hosted provider',()=>{
  const p=prepared(),env=runtime(p);assertRuntimeConfiguration(p,env);
  refuses(()=>assertRuntimeConfiguration(p,{...env,Zev__Web__Enabled:'false'}),'profile_not_applied');
  refuses(()=>assertRuntimeConfiguration(p,{...env,Zev__Engineering__RepairProvider:'openai'}),'local_repair_selection_required');
  refuses(()=>assertRuntimeConfiguration(p,{...env,Zev__PreviewRevision:'b'.repeat(40)}),'profile_not_applied');
});

function selectedWorker(name){
  const p=prepared(),native=name==='zev-inference';
  const project=native?'lf-zev-research-local':'lf-zev-private';
  const desired={image:native?p.worker.ZEV_LLAMA_IMAGE:'lf-private-voice:v1',cpus:native?1:0.7,cpu_shares:128,
    command:native?['--ctx-size','4096','--parallel','1','--sleep-idle-seconds','60']:['python','/opt/worker.py']};
  const local={Id:image('d'),RepoDigests:[p.worker.ZEV_LLAMA_IMAGE],Config:{Entrypoint:['/entrypoint']}};
  const actual={Image:local.Id,State:{Running:true,Paused:false,Restarting:false},
    Config:{Labels:{'com.docker.compose.project':project,'com.docker.compose.service':name},
      Cmd:[...desired.command],Entrypoint:['/entrypoint']},
    HostConfig:{NanoCpus:desired.cpus*1e9,CpuShares:128,Memory:8*1024**3,MemorySwap:8*1024**3,Privileged:false,PortBindings:{}},
    Mounts:native?[{Type:'bind',Source:p.worker.ZEV_LLAMA_MODEL_FILE,Destination:'/models/chat.gguf',RW:false}]:
      ['models','worker.py','speech_runtime.py','arithmetic.py','reasoning.py'].map(file=>({Type:'bind',
        Source:p.inputs.worker_root+'/private-voice/'+file,Destination:file==='models'?'/models':'/opt/'+file,RW:false}))};
  return {p,project,name,desired,actual,local};
}
const validateWorker=({p,project,name,desired,actual,local})=>assertSelectedWorker(p,project,name,desired,actual,local);

test('the installed native command and CPU budget must match the reviewed Compose selection',()=>{
  validateWorker(selectedWorker('zev-inference'));
  for(const change of [
    actual=>{actual.Config.Cmd[1]='8192';},
    actual=>{actual.Config.Cmd[3]='2';},
    actual=>{actual.Config.Cmd=actual.Config.Cmd.slice(0,4);},
    actual=>{actual.Config.Entrypoint=['/different-entrypoint'];},
    actual=>{actual.HostConfig.NanoCpus=2e9;},
    actual=>{actual.HostConfig.CpuShares=1024;}
  ]){
    const f=selectedWorker('zev-inference');change(f.actual);
    assert.throws(()=>validateWorker(f),error=>['worker_command_binding_mismatch','worker_cpu_binding_mismatch'].includes(error.code));
  }
});

test('voice controller mounts use the checked model directory and reviewed module sources',()=>{
  validateWorker(selectedWorker('zev-private'));
  for(const destination of ['/models','/opt/worker.py','/opt/speech_runtime.py','/opt/arithmetic.py','/opt/reasoning.py']){
    const f=selectedWorker('zev-private');
    f.actual.Mounts.find(m=>m.Destination===destination).Source=PROFILE_ROOT+'/different/'+destination.split('/').at(-1);
    refuses(()=>validateWorker(f),'voice_controller_binding_mismatch');
  }
  const f=selectedWorker('zev-private');f.actual.Mounts[0].RW=true;
  refuses(()=>validateWorker(f),'voice_controller_binding_mismatch');
});

test('voice residency is never model readiness and malformed residency is unknown',()=>{
  assert.equal(voiceObservation(cold()).state,'cold');
  assert.equal(voiceObservation(cold()).verification,'unverified');
  for(const value of [null,{...cold(),model_readiness:'ready'},
    {...cold(),speech:{...cold().speech,asr_loaded:true}},
    {...cold(),speech:{...cold().speech,child_pid:999}},
    {...cold(),speech:{...cold().speech,extra:'private'}}])assert.equal(voiceObservation(value).state,'unknown');
});

test('idle admission distinguishes waiting, configuration block and missing evidence without claiming model readiness',()=>{
  assert.equal(admissionObservation(admission()).state,'paused');
  assert.equal(admissionObservation({allowed:false,reason:'capacity_unconfigured',retry_after_seconds:30}).state,'blocked');
  assert.equal(admissionObservation({allowed:true,reason:'ready',retry_after_seconds:30}).state,'observed');
  for(const value of [null,{allowed:true,reason:'user_requests',retry_after_seconds:30},
    {allowed:true,reason:'ready',retry_after_seconds:30,extra:true},
    {allowed:false,reason:'stale_load',retry_after_seconds:30}])assert.equal(admissionObservation(value).state,'unknown');
});

test('explicit preflight binds observations to a stable deployment and keeps functionality unverified',async()=>{
  const p=prepared();let inspections=0;const calls=[];
  const report=await inspectLocalProfile(p,{now:()=>NOW,inspect:async()=>{inspections++;return snapshot(p);},
    probe:async id=>{calls.push(id);return id==='private_voice'?cold():admission();}});
  assert.equal(inspections,2);assert.deepEqual(calls,['private_voice','public_cycle']);
  assert.equal(report.binding.source_sha,p.inputs.source_sha);assert.equal(report.binding.identity_sha256,sha('a'));
  assert.equal(report.layout,'verified');assert.equal(report.deployment_ready,false);
  assert.deepEqual(report.observations.map(v=>v.state),['cold','paused']);
  assert.ok(report.observations.every(v=>v.verification==='unverified'));
  assert.equal(report.model_functionality,'unverified');assert.equal(report.database_delegation,'unverified');
  assert.equal(report.provider_access,'unverified');
  for(const secret of [secretReader,secretRepair,'Host=postgres','github_pat_'])assert.ok(!JSON.stringify(report).includes(secret));
});

test('busy voice timeout is unknown and never causes a retry, wake, restart or failure claim',async()=>{
  const p=prepared(),calls=[];
  const report=await inspectLocalProfile(p,{now:()=>NOW,inspect:async()=>snapshot(p),probe:async id=>{
    calls.push(id);if(id==='private_voice')throw new Error('do not expose private provider details');return admission();
  }});
  assert.deepEqual(calls,['private_voice','public_cycle']);
  assert.equal(report.observations[0].state,'unknown');assert.equal(report.observations[0].reason,'controller_unavailable');
  assert.ok(!JSON.stringify(report).includes('private provider details'));
});

test('wrong or changed deployment identity cannot produce a preflight result',async()=>{
  const p=prepared();let calls=0;
  await assert.rejects(inspectLocalProfile(p,{now:()=>NOW,inspect:async()=>({...snapshot(p),identity_sha256:sha(++calls===1?'a':'b')}),
    probe:async()=>null}),error=>error.code==='runtime_changed_during_preflight');
  let probes=0;
  await assert.rejects(inspectLocalProfile(p,{now:()=>NOW,inspect:async()=>({...snapshot(p),api_environment:{}}),
    probe:async()=>{probes++;}}),error=>error.code==='profile_not_applied');
  assert.equal(probes,0);
});

test('observations that expire during final identity verification become unknown',async()=>{
  const p=prepared();let at=NOW,inspections=0;
  const report=await inspectLocalProfile(p,{now:()=>at,inspect:async()=>{
    if(++inspections===2)at=new Date(NOW.getTime()+15000);return snapshot(p);
  },probe:async id=>id==='private_voice'?cold():admission()});
  assert.ok(report.observations.every(v=>v.state==='unknown'&&v.reason==='observation_expired'));
  assert.ok(Date.parse(report.valid_until)<=Date.parse(report.observed_at));assert.equal(report.deployment_ready,false);
});

test('production prepare dispatch writes candidates only and never inspects or probes a service',async()=>{
  const p=prepared();let loads=0,writes=0;
  const result=await executeLocalProfile(['--prepare','full-local'],{load:async()=>{loads++;return p;},
    publish:async value=>{writes++;assert.equal(value,p);},inspect:()=>assert.fail('unexpected Docker'),probe:()=>assert.fail('unexpected probe')});
  assert.equal(loads,1);assert.equal(writes,1);assert.equal(result.state,'prepared');assert.equal(result.deployment_ready,false);
  assert.ok(!JSON.stringify(result).includes(secretReader));
});

test('production preflight dispatch does not write or activate candidates',async()=>{
  const p=prepared();let writes=0;
  const result=await executeLocalProfile(['--preflight','full-local'],{load:async()=>p,publish:async()=>{writes++;},
    inspect:async()=>snapshot(p),probe:async()=>null,now:()=>NOW});
  assert.equal(writes,0);assert.equal(result.deployment_ready,false);
});

test('unknown CLI arguments are rejected before private reads and never echoed',async()=>{
  for(const args of [[],['--deploy','full-local'],['--prepare','hosted'],['--prepare','full-local','private-value']]){
    await assert.rejects(executeLocalProfile(args,{load:()=>assert.fail('unexpected read')}),
      error=>error.code==='invalid_profile_arguments'&&!error.message.includes('private-value'));
  }
  const result=spawnSync(process.execPath,[fileURLToPath(new URL('../run-local-profile.mjs',import.meta.url)),'--unknown','private-value'],
    {encoding:'utf8',timeout:5000});
  assert.equal(result.status,1);assert.equal(result.stdout,'');
  assert.ok(!result.stderr.includes('private-value'));assert.match(result.stderr,/No deployment performed/);
});
