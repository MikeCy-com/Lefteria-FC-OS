import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {createHash,generateKeyPairSync,sign,verify} from 'node:crypto';
import {PREVIEW_RELEASE_DOMAIN,PREVIEW_HEALTH_DOMAIN,RELEASE_DOMAIN,verifyPreviewReleasePlan,verifyReleasePlan,
  verifyReleaseObservation,inspectPreviewReleasePreflight,inspectReleasePreflight,validatePreviewReleaseManifest}
  from '../../ops/zev/release-control.mjs';
import {inspectCycleLineage,verifyCyclePacket} from '../../ops/zev/cycle-lineage.mjs';
import {signCycleHistory,HISTORY_DOMAIN} from '../../ops/zev/cycle-history.mjs';
import {cycleHistory,cycleReport} from '../src/lib/admin/zev-cycle-history.ts';
import {DOMAIN,FOLLOWUP_DOMAIN} from '../../ops/zev/run-cycle.mjs';
import {inspectPreviewReleaseEvidence,dispatchDeployment,prepareReleaseRecord,recordReleaseObservation} from '../../ops/zev/release-control.mjs';
import {buildReleaseStatus,signReleaseStatus} from '../../ops/zev/preview-release-status.mjs';
import {authorizeReviewedExecution,consumePromotionTicket,executeReviewedRequest,promotionGuard}
  from '../../ops/zev/preview-release-execution.mjs';
import {rewritePreviewEnv,assertPreviewImage,assertPreviewCompose,assertPreviewStack} from '../../ops/zev/preview-host-adapter.mjs';
import {parseWorkerPins} from '../../ops/zev/preview-worker-networks.mjs';
import {REQUIRED_WORKFLOWS,RELEASE_REPOSITORY} from '../../ops/release/verify-exact-ci.mjs';
import {REQUIRED_MAIN_CHECKS} from '../../ops/release/verify-main-protection.mjs';
const h=(s,n=64)=>s.repeat(n),hash=v=>createHash('sha256').update(v).digest('hex');
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const operator=generateKeyPairSync('ec',{namedCurve:'prime256v1'}),monitor=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const der=k=>k.publicKey.export({format:'der',type:'spki'}),pin=k=>hash(der(k));
function signed(v,k,d){const payload=canonical(v);return {payload,signature:sign('sha256',Buffer.from(d+payload),
  {key:k.privateKey,dsaEncoding:'ieee-p1363'}).toString('base64')};}
const now=new Date('2026-01-01T10:00:00.000Z'),later=s=>new Date(now.getTime()+s*1000).toISOString();
const target='lefteria-os-preview',source='https://github.com/'+RELEASE_REPOSITORY;
const prev={release_id:'11111111-1111-4111-8111-111111111111',source_sha:h('a',40),
  images:{api:'sha256:'+h('a'),web:'sha256:'+h('b')},schema_sha256:h('c'),healthy_evidence_sha256:h('5')};
const candidate={release_id:'22222222-2222-4222-8222-222222222222',source_sha:h('d',40),
  images:{api:'sha256:'+h('d'),web:'sha256:'+h('e')},schema_sha256:h('c')};
const manifest={schema_version:1,repository:RELEASE_REPOSITORY,source_sha:candidate.source_sha,platform:'linux/amd64',
  images:Object.fromEntries(['api','web','import'].map(name=>[name,{reference:'lefteria-fc-os-'+name+':'+candidate.source_sha,
    id:candidate.images[name]??'sha256:'+h('f'),archive:'lefteria-fc-os-'+name+'.tar.gz'}]))};
const bytes=Buffer.from(JSON.stringify(manifest));
const plan={schema_version:1,repository:RELEASE_REPOSITORY,...candidate,scope:'academy-mvp',environment:'preview',target_id:target,
  previous:prev,artifact_evidence_sha256:hash(bytes),backup_sha256:h('2'),restore_drill_sha256:h('3'),rollback_rehearsal_sha256:h('4'),
  migration_mode:'none',auto_rollback:true,approved_at:now.toISOString(),expires_at:later(1800),rollback_until:later(3600)};
const proof=()=>verifyPreviewReleasePlan(signed(plan,operator,PREVIEW_RELEASE_DOMAIN),der(operator),pin(operator),now);
test('preview plans and monitoring cannot authorize production or reuse production signature domain',async()=>{
  const p=proof();
  assert.throws(()=>verifyReleasePlan(signed(plan,operator,PREVIEW_RELEASE_DOMAIN),der(operator),pin(operator),target,now));
  assert.throws(()=>verifyPreviewReleasePlan(signed(plan,operator,RELEASE_DOMAIN),der(operator),pin(operator),now));
  await assert.rejects(inspectReleasePreflight(p,{clock:()=>now}));
  const observation={schema_version:1,repository:RELEASE_REPOSITORY,environment:'preview',target_id:target,
    release_id:candidate.release_id,source_sha:candidate.source_sha,images:candidate.images,schema_sha256:candidate.schema_sha256,
    sequence:1,observed_at:now.toISOString(),runtime_verified:true,outbound:'paused',
    health:{api:'healthy',web:'healthy',readiness:'healthy',critical_smoke:'healthy'}};
  assert.equal(verifyReleaseObservation(p,signed(observation,monitor,PREVIEW_HEALTH_DOMAIN),der(monitor),pin(monitor),now).kind,'candidate');
  assert.throws(()=>verifyReleaseObservation(p,signed({...observation,outbound:'enabled'},monitor,PREVIEW_HEALTH_DOMAIN),der(monitor),pin(monitor),now));
});
function fakeGithub({wrongDigest=false,stale=false}={}){
  const workflows=Object.entries(REQUIRED_WORKFLOWS);
  return async url=>{
    const u=new URL(url);let data;
    if(u.pathname.endsWith('/branches/main'))data={name:'main',commit:{sha:stale?prev.source_sha:candidate.source_sha},
      protected:true,protection:{enabled:true,required_status_checks:{enforcement_level:'everyone',contexts:REQUIRED_MAIN_CHECKS}}};
    else if(u.pathname.endsWith('/actions/runs'))data={total_count:workflows.length,workflow_runs:workflows.map(([name],i)=>({
      id:i+1,name,head_sha:candidate.source_sha,event:'push',head_branch:'main',repository:{full_name:RELEASE_REPOSITORY},
      status:'completed',conclusion:'success'}))};
    else if(/\/actions\/runs\/[12]\/jobs$/.test(u.pathname)){
      const n=Number(u.pathname.split('/').at(-2))-1,jobs=workflows[n][1].map(name=>({name,status:'completed',conclusion:'success',head_sha:candidate.source_sha}));
      data={jobs,total_count:jobs.length};
    }else if(u.pathname.includes('/git/ref/tags/'))data={ref:'refs/tags/preview-'+candidate.source_sha,object:{type:'commit',sha:candidate.source_sha}};
    else if(u.pathname.includes('/releases/tags/'))data={tag_name:'preview-'+candidate.source_sha,target_commitish:candidate.source_sha,
      draft:false,prerelease:true,assets:['manifest.json','SHA256SUMS',...Object.values(manifest.images).map(x=>x.archive)].map(name=>({
        name,state:'uploaded',size:name==='manifest.json'?bytes.length:1,digest:'sha256:'+(wrongDigest?h('0'):hash(bytes))}))};
    else throw Error('unexpected GET '+u.pathname);
    return new Response(JSON.stringify(data),{status:200});
  };
}
test('preview preflight binds signed manifest and exact published release to current main checks',async()=>{
  const p=proof();
  assert.equal(validatePreviewReleaseManifest(bytes,candidate).source_sha,candidate.source_sha);
  assert.equal((await inspectPreviewReleasePreflight(p,{manifestBytes:bytes,fetchImpl:fakeGithub(),clock:()=>now})).ready,true);
  for(const options of [{wrongDigest:true},{stale:true}])
    assert.equal((await inspectPreviewReleasePreflight(p,{manifestBytes:bytes,fetchImpl:fakeGithub(options),clock:()=>now})).ready,false);
  await assert.rejects(inspectPreviewReleasePreflight(p,{manifestBytes:Buffer.from(JSON.stringify(manifest)+'\n'),fetchImpl:fakeGithub(),clock:()=>now}));
});
test('image-only environment update preserves every secret and refuses ambiguous values',()=>{
  const env="PREVIEW_SOURCE_SHA='"+prev.source_sha+"'\nPREVIEW_API_IMAGE='"+prev.images.api+"'\nPREVIEW_WEB_IMAGE='"+prev.images.web+
    "'\n# literal gate\nPREVIEW_GATE_HASH='$2b$12$example'\nPREVIEW_OWNER_PASSWORD='keep exactly'\nPREVIEW_IMPORT_IMAGE='sha256:"+h('9')+"'\n";
  const updated=rewritePreviewEnv(env,prev,candidate);
  assert.equal(updated,env.replace(prev.source_sha,candidate.source_sha).replace(prev.images.api,candidate.images.api).replace(prev.images.web,candidate.images.web));
  assert.throws(()=>rewritePreviewEnv(env+"PREVIEW_API_IMAGE='"+prev.images.api+"'\n",prev,candidate));
  assert.throws(()=>rewritePreviewEnv(env.replace(prev.source_sha,candidate.source_sha),prev,candidate));
});
const provider={WebPush__Enabled:'false',LegacyMobileBridge__Enabled:'false',SocialMeta__Enabled:'false',
  Twilio__AccountSid:'',Twilio__AuthToken:'',Twilio__FromNumber:'',WebPush__VapidPublicKey:'',WebPush__VapidPrivateKey:'',
  SocialMeta__AppId:'',SocialMeta__AppSecret:'',SocialMeta__ConfigurationId:'',SocialMeta__CredentialKey:''};
const labels={'org.opencontainers.image.source':source,'org.opencontainers.image.revision':candidate.source_sha};
const config={name:target,networks:{app:{name:target+'_app',internal:true},data:{name:target+'_data',internal:true},public:{}},
  services:{api:{image:candidate.images.api,read_only:true,pull_policy:'never',cap_drop:['ALL'],networks:{app:{},data:{}},
    environment:{...provider,Database__Name:'lefteria_os_preview'}},
    web:{image:candidate.images.web,read_only:true,pull_policy:'never',cap_drop:['ALL'],networks:{app:{}}},
    postgres:{environment:{POSTGRES_DB:'lefteria_os_preview'}},edge:{},migrate:{},import:{}}};
test('compose refuses provider activation, external app network, mutable image or production database',()=>{
  assert.doesNotThrow(()=>assertPreviewCompose(config,candidate));
  assert.doesNotThrow(()=>assertPreviewImage({Id:candidate.images.api,Os:'linux',Architecture:'amd64',Config:{Labels:labels}},candidate.images.api,candidate.source_sha));
  for(const mutate of [v=>v.services.api.environment.Twilio__AuthToken='not allowed',v=>v.networks.data.internal=false,
    v=>v.services.web.image='latest',v=>v.services.postgres.environment.POSTGRES_DB='production',v=>v.services.api.ports=['8080']]){
    const v=structuredClone(config);mutate(v);assert.throws(()=>assertPreviewCompose(v,candidate));
  }
});
function row(service,n,networks,env=[]){
  return {Id:h(n),Image:candidate.images[service],State:{Running:true},Config:{Labels:{...labels,
    'com.docker.compose.project':target,'com.docker.compose.service':service},Env:env},
    HostConfig:{ReadonlyRootfs:true,Privileged:false,PortBindings:{}},Mounts:[],NetworkSettings:{Networks:Object.fromEntries(networks.map(x=>[target+'_'+x,{}]))}};
}
const rows=[row('api','1',['app','data'],Object.entries(provider).map(([k,v])=>k+'='+v)),row('web','2',['app']),
  row('edge','3',['app','public']),row('postgres','4',['data'],['POSTGRES_DB=lefteria_os_preview'])];
const networks=[{Name:target+'_app',Internal:true,Labels:{'com.docker.compose.project':target},Containers:{[rows[0].Id]:{},[rows[1].Id]:{},[rows[2].Id]:{}}},
  {Name:target+'_data',Internal:true,Labels:{'com.docker.compose.project':target},Containers:{[rows[0].Id]:{},[rows[3].Id]:{}}}];
test('runtime inspection refuses foreign or non-isolated project containers and network attachments',()=>{
  assert.equal(assertPreviewStack(rows,networks,candidate).postgres,rows[3].Id);
  assert.throws(()=>assertPreviewStack([...rows,row('api','5',['app'])],networks,candidate));
  for(const Name of ['zev-reader','zev-private','foreign']){
    const foreign=structuredClone(networks);foreign[0].Containers[h('9')]={Name};
    assert.throws(()=>assertPreviewStack(rows,foreign,candidate),/preview_private_network_mismatch/);
  }
  const wrong=structuredClone(rows);wrong[0].Config.Labels['com.docker.compose.project']='production';
  assert.throws(()=>assertPreviewStack(wrong,networks,candidate));
});

const workerCases=[
  ['zev_reader','lf-zev-research-local','zev-reader','zev-web',['inference','outbound']],
  ['zev_repair','lf-zev-research-local','zev-code','zev-repair',['inference']],
  ['zev_voice','lf-zev-private','zev-private','zev-private',['inference']],
  ['zev_pmc','lf-zev-research','zev-pmc','zev-pmc',['external']],
  ['zev_github','lf-zev-github','zev-github','zev-github',['outbound']]
];
const urls='http://172.30.92.3:8080;http://127.0.0.1:8080';
function withWorkers(count=workerCases.length){
  const c=structuredClone(config),core=structuredClone(rows),nets=structuredClone(networks);
  const api=core[0].NetworkSettings.Networks,app=target+'_app',pins={schema_version:1,workers:{}},workers=[];
  c.services.edge.networks={app:{},public:{}};
  for(const name of ['postgres','migrate','import'])c.services[name].networks={data:{}};
  c.services.api.environment.ASPNETCORE_URLS=urls;
  c.services.api.networks.app.ipv4_address='172.30.92.3';
  core[0].Config.Env.push('ASPNETCORE_URLS='+urls,'ASPNETCORE_HTTP_PORTS=8080');
  api[app]={IPAddress:'172.30.92.3',IPAMConfig:{IPv4Address:'172.30.92.3'}};
  for(const [i,[key,project,service,alias,other]] of workerCases.entries()){
    const link=target+'_'+key,name=project+'-'+service+'-1',worker=hash(name),image='sha256:'+hash(service);
    c.networks[key]={internal:true,name:link};
    c.services.api.networks[key]={};
    api[link]={NetworkID:hash(link),EndpointID:hash(link+'-api')};
    const net={Name:link,Internal:true,Driver:'bridge',Id:hash(link),
      Labels:{'com.docker.compose.project':target,'com.docker.compose.network':key},
      Containers:{[core[0].Id]:{Name:target+'-api-1',EndpointID:api[link].EndpointID}}};
    nets.push(net);
    if(i>=count)continue;
    pins.workers[key]={container_id:worker,image_id:image};
    net.Containers[worker]={Name:name,EndpointID:hash(link+'-worker')};
    const attached=Object.fromEntries(other.map(peer=>[project+'_'+peer,{}]));
    attached[link]={NetworkID:net.Id,EndpointID:net.Containers[worker].EndpointID,Aliases:[...new Set([name,service,alias])]};
    const mounts=key==='zev_voice'?['/models','/opt/worker.py','/opt/arithmetic.py','/opt/reasoning.py']:
      ['zev_pmc','zev_github'].includes(key)?['/usr/local/etc/haproxy/haproxy.cfg']:[];
    workers.push({Id:worker,Image:image,Name:'/'+name,State:{Running:true},NetworkSettings:{Networks:attached},
      Config:{User:'65534:65534',Labels:{'com.docker.compose.project':project,'com.docker.compose.service':service}},
      HostConfig:{ReadonlyRootfs:true,Privileged:false,CapDrop:['ALL'],SecurityOpt:['no-new-privileges:true']},
      Mounts:key==='zev_reader'?[{Type:'volume',Name:project+'_creations',RW:true,Destination:'/opt/zev/proposals'}]:
        mounts.map(Destination=>({Type:'bind',Source:'/fixture/'+Destination.split('/').at(-1),Destination,RW:false}))});
  }
  return {c,core,nets,pins,workers};
}
const checkWorkers=f=>assertPreviewStack(f.core,f.nets,candidate,{pins:f.pins,workers:f.workers});
test('only the pinned legacy or complete private-link compose topology is permitted',()=>{
  assert.equal(assertPreviewCompose(config,candidate),false);
  assert.equal(assertPreviewCompose(withWorkers().c,candidate),true);
  for(const mutate of [v=>delete v.networks.zev_reader,v=>v.networks.zev_reader.internal=false,
    v=>v.networks.zev_voice.name=target+'_app',v=>v.services.api.environment.ASPNETCORE_URLS='http://+:8080',
    v=>v.services.api.environment.Kestrel__Endpoints__Other__Url='http://+:9090',
    v=>v.services.api.networks.app.ipv4_address='172.30.92.7',v=>v.services.web.networks.zev_github={},
    v=>v.services.edge.networks.zev_repair={},v=>v.services.postgres.networks.zev_pmc={}]){
    const {c}=withWorkers();mutate(c);assert.throws(()=>assertPreviewCompose(c,candidate));
  }
});
test('pins use only full immutable IDs and unambiguous bounded JSON',()=>{
  const {pins}=withWorkers();
  const encode=p=>Buffer.from(JSON.stringify(p)+'\n');
  assert.deepEqual(parseWorkerPins(encode(pins)),pins);
  for(const mutate of [p=>p.schema_version=2,p=>p.workers.other={},p=>p.workers.zev_voice.container_id='abcd',
    p=>p.workers.zev_repair=p.workers.zev_reader,p=>p.workers.zev_github.image_id='latest',p=>p.enabled=true]){
    const v=structuredClone(pins);mutate(v);assert.throws(()=>parseWorkerPins(encode(v)));
  }
  assert.throws(()=>parseWorkerPins(Buffer.from('{"schema_version":1,"workers":{},"workers":{}}\n')));
  assert.throws(()=>parseWorkerPins(Buffer.alloc(4097)));
});
test('each private link accepts only the API and exactly its pinned interface, including idle links',()=>{
  for(const count of [0,1,5]){
    const f=withWorkers(count);
    const identity=checkWorkers(f);
    assert.match(identity.workers,/^[a-f0-9]{64}$/);
    assert.throws(()=>assertPreviewStack(f.core,f.nets,candidate));
    f.core[0].State.Running=false;
    f.core[0].NetworkSettings.Networks[target+'_app'].IPAddress='';
    for(const net of f.nets)delete net.Containers[f.core[0].Id];
    assert.equal(checkWorkers(f).workers,identity.workers,'a stopped API remains observable for rollback');
  }
  const changed=withWorkers(),previous=checkWorkers(changed);
  const gh=target+'_zev_github';
  changed.nets[6].Id=changed.workers[4].NetworkSettings.Networks[gh].NetworkID=
    changed.core[0].NetworkSettings.Networks[gh].NetworkID=hash('recreated');
  assert.notEqual(checkWorkers(changed).workers,previous.workers);
});
test('reader permits only the complete exact read-only host metrics pair or the legacy layout',()=>{
  const metrics=[
    {Type:'bind',Source:'/proc/meminfo',Destination:'/run/zev-host/meminfo',RW:false},
    {Type:'bind',Source:'/proc/stat',Destination:'/run/zev-host/stat',RW:false}
  ];
  const compose=readFileSync(new URL('../../ops/zev/local-agent/compose.yaml',import.meta.url),'utf8');
  for(const mount of metrics)assert.ok(compose.includes('- '+mount.Source+':'+mount.Destination+':ro'));
  const current=()=>{
    const f=withWorkers();f.workers[0].Mounts.push(...structuredClone(metrics));return f;
  };
  assert.doesNotThrow(()=>checkWorkers(current()),'the installed idle-aware reader must pass preflight');
  assert.doesNotThrow(()=>checkWorkers(withWorkers()),'the exact legacy reader remains valid for rollback');
  for(const mutate of [f=>f.workers[0].Mounts.pop(),f=>f.workers[0].Mounts[1].RW=true,
    f=>f.workers[0].Mounts[1].Source='/fixture/meminfo',
    f=>f.workers[0].Mounts[2].Source='/proc/../proc/stat',
    f=>f.workers[0].Mounts[1].Destination='/run/zev-host/all',
    f=>f.workers[0].Mounts.push({Type:'bind',Source:'/proc',Destination:'/proc',RW:false}),
    f=>f.workers[0].Mounts.push(structuredClone(metrics[0])),
    f=>f.workers[1].Mounts.push(...structuredClone(metrics))]){
    const f=current();mutate(f);assert.throws(()=>checkWorkers(f),String(mutate));
  }
});
test('voice permits only the reviewed lazy runtime module beside its controller or the legacy layout',()=>{
  const runtime={Type:'bind',Source:'/fixture/speech_runtime.py',Destination:'/opt/speech_runtime.py',RW:false};
  const compose=readFileSync(new URL('../../ops/zev/private-voice/compose.yaml',import.meta.url),'utf8');
  assert.ok(compose.includes('./speech_runtime.py:/opt/speech_runtime.py:ro'));
  const current=()=>{
    const f=withWorkers();f.workers[2].Mounts.push(structuredClone(runtime));return f;
  };
  assert.doesNotThrow(()=>checkWorkers(current()),'the installed lazy speech worker must pass preflight');
  assert.doesNotThrow(()=>checkWorkers(withWorkers()),'the exact legacy voice worker remains valid for rollback');
  for(const mutate of [f=>f.workers[2].Mounts.at(-1).RW=true,
    f=>f.workers[2].Mounts.at(-1).Source='/different/speech_runtime.py',
    f=>f.workers[2].Mounts.at(-1).Source='/fixture/other.py',
    f=>f.workers[2].Mounts.at(-1).Destination='/opt/other.py',
    f=>f.workers[2].Mounts.push(structuredClone(runtime)),
    f=>f.workers[2].Mounts.push({Type:'bind',Source:'/fixture',Destination:'/opt',RW:false}),
    f=>f.workers[0].Mounts.push(structuredClone(runtime))]){
    const f=current();mutate(f);assert.throws(()=>checkWorkers(f),String(mutate));
  }
});
test('only the opted-in voice worker may mount the paired read-only Astra client and socket',()=>{
  const overlay=()=>{
    const f=withWorkers(),voice=f.workers[2];
    voice.Config.Env=['ZEV_PUBLIC_ANSWERS=socket'];
    for(const file of ['speech_runtime.py','public_questions.py'])
      voice.Mounts.push({Type:'bind',Source:'/fixture/'+file,Destination:'/opt/'+file,RW:false});
    voice.Mounts.push({Type:'volume',Name:'lf-zev-private_astra_socket',Destination:'/run/zev-astra',RW:false});
    return f;
  };
  assert.doesNotThrow(()=>checkWorkers(overlay()));
  for(const mutate of [v=>v.Config.Env.pop(),v=>v.Config.Env.push('ZEV_PUBLIC_ANSWERS=unknown'),
    v=>v.Mounts.pop(),v=>v.Mounts.splice(-2,1),v=>v.Mounts.splice(-3,1),
    v=>v.Mounts.at(-2).RW=true,v=>v.Mounts.at(-2).Source='/other/public_questions.py',
    v=>v.Mounts.at(-1).RW=true,v=>v.Mounts.at(-1).Name='lf-zev-private_astra_state',
    v=>v.Mounts.at(-1).Destination='/run',v=>v.Mounts.push(structuredClone(v.Mounts.at(-1))),
    v=>v.NetworkSettings.Networks.outbound={}]) {
    const f=overlay();mutate(f.workers[2]);assert.throws(()=>checkWorkers(f),String(mutate));
  }
});
test('reject unpinned, cross-attached, spoofed, privileged or drifting interfaces on the private links',()=>{
  const reader=target+'_zev_reader';
  for(const mutate of [f=>delete f.pins.workers.zev_reader,f=>f.workers.pop(),
    f=>f.workers[0].Id=hash('new'),f=>f.workers[0].Image='sha256:'+hash('new'),
    f=>f.workers[0].Config.Labels['com.docker.compose.project']='other',
    f=>f.workers[3].Config.Labels['com.docker.compose.service']='zev-github',
    f=>f.workers[1].HostConfig.Privileged=true,f=>f.workers[3].HostConfig.PortBindings={8443:[{}]},
    f=>f.workers[2].State.Running=false,f=>f.workers[2].Mounts[0].RW=true,
    f=>f.workers[4].Mounts.push({Type:'bind',Destination:'/var/run/docker.sock'}),
    f=>f.workers[0].Mounts[0].Name='postgres_data',f=>f.workers[0].NetworkSettings.Networks[target+'_data']={},
    f=>f.workers[1].NetworkSettings.Networks[reader]={},f=>f.workers[1].NetworkSettings.Networks.outbound={},
    f=>f.workers[0].NetworkSettings.Networks[reader].Aliases.push('zev-repair'),
    f=>f.workers[0].NetworkSettings.Networks[reader].EndpointID=hash('drift'),
    f=>f.core[1].NetworkSettings.Networks[target+'_app'].Aliases=['zev-web'],
    f=>f.core[0].NetworkSettings.Networks[target+'_app'].IPAddress='172.30.92.2',
    f=>f.core[0].Config.Env.push('URLS=http://+:8080'),f=>f.core[0].HostConfig.ExtraHosts=['zev-web:1.2.3.4'],
    f=>f.nets[2].Internal=false,f=>f.nets[2].Containers[hash('foreign')]={},
    f=>f.nets[1].Containers[f.workers[0].Id]={},f=>delete f.nets[3].Containers[f.core[0].Id],
    f=>delete f.nets[2].Containers[f.workers[0].Id],f=>f.nets[2].Labels['com.docker.compose.network']='other']){
    const f=withWorkers();mutate(f);assert.throws(()=>checkWorkers(f),String(mutate));
  }
});


// The real policy, signature verification, preflight and journal transitions
// are exercised here; only external GitHub reads, SQL and host effects are fakes.
const statusKey=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const statusPrivate=Buffer.from(statusKey.privateKey.export({format:'pem',type:'pkcs8'}));
const healthy={api:'healthy',web:'healthy',readiness:'healthy',critical_smoke:'healthy'};
const sample=(r,sequence,time,failed=false)=>({schema_version:1,repository:RELEASE_REPOSITORY,environment:'preview',
  target_id:target,release_id:r.release_id,source_sha:r.source_sha,images:r.images,schema_sha256:r.schema_sha256,
  sequence,observed_at:time.toISOString(),runtime_verified:true,outbound:'paused',health:{...healthy,api:failed?'failed':'healthy'}});
async function executionFixture({autoRollback=true}={}){
  let at=now;
  const baselineEnvelope=signed(sample(prev,1,now),monitor,PREVIEW_HEALTH_DOMAIN);
  const localPlan={...plan,auto_rollback:autoRollback,previous:{...prev,healthy_evidence_sha256:hash(baselineEnvelope.payload)}};
  const verified=verifyPreviewReleasePlan(signed(localPlan,operator,PREVIEW_RELEASE_DOMAIN),der(operator),pin(operator),now);
  const preflight=await inspectPreviewReleasePreflight(verified,{manifestBytes:bytes,fetchImpl:fakeGithub(),clock:()=>at});
  let observation=verifyReleaseObservation(verified,baselineEnvelope,der(monitor),pin(monitor),now);
  let current=prepareReleaseRecord(verified,preflight,observation,now),executionEnabled=true,sessionAllowed=true,claimCount=0;
  let outstanding=null,block=false;
  const effects=[],receipts=[];
  const clock=()=>at,store={read:async()=>current,compareAndSet:async(before,next)=>{
    if(current!==before)return false;current=next;return true;}};
  const setObservation=(r,sequence,seconds,failed=false)=>{
    at=new Date(later(seconds));
    observation=verifyReleaseObservation(verified,signed(sample(r,sequence,at,failed),monitor,PREVIEW_HEALTH_DOMAIN),
      der(monitor),pin(monitor),at);
  };
  const record=()=>{current=recordReleaseObservation(verified,current,observation,at);};
  function request(action,id='33333333-3333-4333-8333-333333333333'){
    const report=buildReleaseStatus(verified,current,observation,{executionEnabled,monitorEnabled:true,sequence:current.revision+1,now:at});
    const q={request_id:id,release_id:candidate.release_id,plan_sha256:verified.plan_sha256,revision:current.revision,
      report_sequence:report.sequence,action,state:'reviewed',requested_at:new Date(at.getTime()-2000).toISOString(),
      expires_at:new Date(at.getTime()+240000).toISOString(),resolved_at:new Date(at.getTime()-1000).toISOString()};
    const packet={request:q,status:signReleaseStatus(report,statusPrivate,pin(statusKey),pin(operator),pin(monitor))};
    const context={requestId:id,proof:verified,record:current,observation,executionEnabled,monitorEnabled:true,
      statusDer:der(statusKey),statusPin:pin(statusKey),operatorPin:pin(operator),monitorPin:pin(monitor),now:at};
    const confirmation={action,planSha256:verified.plan_sha256};
    return {packet,context,confirmation,authorization:authorizeReviewedExecution(packet,context,confirmation)};
  }
  async function run(authorization,overrides={}){
    return executeReviewedRequest({authorization,proof:verified,preflight,store,clock,
      enabled:async()=>executionEnabled,
      claim:async a=>{
        claimCount++;
        if(block||outstanding||receipts.some(r=>r.request_id===a.request_id))throw Error('already claimed');
        outstanding={request_id:a.request_id,claim_id:'44444444-4444-4444-8444-444444444444',action:a.action,
          release_id:a.release_id,revision:a.revision,plan_sha256:a.plan_sha256,report_sequence:a.sequence,
          report_sha256:a.report_sha256,expires_at:a.expires_at};return outstanding;
      },
      check:async c=>sessionAllowed&&c===outstanding,
      finish:async(c,outcome)=>{
        assert.equal(c,outstanding);outstanding=null;if(outcome==='unconfirmed')block=true;
        const receipt={request_id:c.request_id,release_id:c.release_id,plan_sha256:c.plan_sha256,action:c.action,state:'execution_'+outcome};
        receipts.push(receipt);return receipt;
      },
      makeAdapter:authorizeChange=>({enabled:async()=>executionEnabled,currentObservation:async()=>observation,
        deployApplications:async t=>{assert.equal(await authorizeChange(),true);assert.equal(current.state,'deployment_in_progress');
          assert.equal(t.release_id,candidate.release_id);effects.push('deploy');},
        pauseOutbound:async()=>{assert.equal(current.state,'rollback_in_progress');
          setObservation(candidate,observation.data.sequence+1,(at.getTime()-now.getTime())/1000+1,true);},
        rollbackApplications:async t=>{assert.equal(await authorizeChange(),true);assert.equal(t.release_id,prev.release_id);effects.push('rollback');},
        pauseExecution:async()=>{assert.equal(await authorizeChange(),true);assert.equal(current.state,'hold');effects.push('pause');executionEnabled=false;}}),
      ...overrides});
  }
  return {request,run,store,clock,setObservation,record,effects,receipts,get claimCount(){return claimCount;},
    revoke:()=>{sessionAllowed=false;},get current(){return current;},get proof(){return verified;}};
}
test('reviewed request bridge dispatches exact preview deployment and rollback, but health needs separate evidence',async()=>{
  const f=await executionFixture(),deploy=f.request('deploy');
  const dispatched=await f.run(deploy.authorization);
  assert.equal(dispatched.state,'execution_dispatched');assert.equal(dispatched.runtime_verified,false);
  assert.equal(f.current.state,'deployment_in_progress');
  await assert.rejects(f.run(deploy.authorization));assert.equal(f.claimCount,1);
  for(const [seq,sec] of [[2,30],[3,60],[4,90]]){f.setObservation(candidate,seq,sec,true);f.record();}
  assert.equal(f.current.state,'rollback_required');
  const rollback=f.request('rollback','55555555-5555-4555-8555-555555555555');
  assert.equal((await f.run(rollback.authorization)).state,'execution_dispatched');
  assert.equal(f.current.state,'rollback_in_progress');
  for(const [seq,sec] of [[6,120],[7,150],[8,180]]){f.setObservation(prev,seq,sec,false);f.record();}
  assert.equal(f.current.state,'rolled_back');assert.deepEqual(f.effects,['deploy','rollback']);
});
test('reviewed pause consumes journal revision and disables future actions without claiming application recovery',async()=>{
  const f=await executionFixture(),q=f.request('pause');
  assert.throws(()=>authorizeReviewedExecution({...q.packet,request:{...q.packet.request,state:'pending_review',resolved_at:null}},q.context,q.confirmation));
  assert.throws(()=>authorizeReviewedExecution(q.packet,q.context,{...q.confirmation,action:'deploy'}));
  assert.throws(()=>authorizeReviewedExecution(q.packet,q.context,{...q.confirmation,planSha256:h('0')}));
  assert.equal((await f.run(q.authorization)).state,'execution_paused');
  assert.equal(f.current.state,'hold');assert.deepEqual(f.effects,['pause']);
  await assert.rejects(f.run(q.authorization));assert.equal(f.claimCount,1);
});
test('no effect follows revoked session, forged authorization, ambiguous claim or blocked preflight',async()=>{
  const forged=await executionFixture(),a=forged.request('deploy').authorization;
  await assert.rejects(forged.run({...a}));assert.equal(forged.claimCount,0);
  const revoked=await executionFixture();const r=revoked.request('deploy');revoked.revoke();
  await assert.rejects(revoked.run(r.authorization));assert.deepEqual(revoked.effects,[]);
  assert.equal(revoked.receipts[0].state,'execution_unconfirmed');
  const lost=await executionFixture();await assert.rejects(lost.run(lost.request('deploy').authorization,{claim:async()=>null}));
  assert.deepEqual(lost.effects,[]);assert.equal(lost.receipts.length,0);
  const blocked=await executionFixture();await assert.rejects(blocked.run(blocked.request('deploy').authorization,{preflight:null}));
  assert.deepEqual(blocked.effects,[]);assert.equal(blocked.receipts[0].state,'execution_unconfirmed');
});

function promote(f){
  const {packet,context,confirmation}=f.request('deploy');
  const ticket=Buffer.from('deploy '+context.requestId+' '+confirmation.planSha256+'\n');
  const consumed=new Map();
  const take=bytes=>consumePromotionTicket(bytes,(id,data)=>{
    if(consumed.has(id))return false;
    consumed.set(id,Buffer.from(data));return true;
  });
  const promotion=take(ticket);
  const authorize=(overrides={})=>authorizeReviewedExecution(packet,context,{...confirmation,promotion,...overrides});
  const guard=(overrides={})=>promotionGuard({ticket,proof:f.proof,clock:f.clock,
    enabled:name=>['monitor-enabled','release-promotion-enabled'].includes(name),
    timersActive:()=>true,read:name=>name==='promotion.ticket'?ticket:null,
    currentObservation:async()=>context.observation,...overrides});
  return {ticket,consumed,take,promotion,authorize,guard,packet,context,confirmation};
}
test('one exact protected promotion ticket still requires independent deploy review and signed automatic rollback',async()=>{
  const f=await executionFixture(),p=promote(f),raw=p.ticket.toString();
  assert.deepEqual(p.consumed.get(p.context.requestId),p.ticket);
  for(const input of [raw.trim(),raw+'\n',raw.replace('deploy','pause '),raw.replace('deploy','rollback'),
    raw.replace(p.context.requestId,'00000000-0000-0000-0000-000000000000'),raw.replace(p.confirmation.planSha256,h('x'))])
    assert.throws(()=>consumePromotionTicket(Buffer.from(input),()=>assert.fail('malformed ticket reserved')),/invalid_preview_ticket/);
  assert.throws(()=>p.take(p.ticket),/not_consumed/);
  assert.throws(()=>p.take(Buffer.from(raw.replace(p.confirmation.planSha256,h('0')))),/not_consumed/);
  assert.throws(()=>p.authorize({action:'rollback'}));
  assert.throws(()=>p.authorize({promotion:{...p.promotion,requestId:prev.release_id}}));
  assert.throws(()=>p.authorize({promotion:{...p.promotion,planSha256:h('0')}}));
  const unreviewed={...p.packet,request:{...p.packet.request,state:'pending_review',resolved_at:null}};
  assert.throws(()=>authorizeReviewedExecution(unreviewed,p.context,{...p.confirmation,promotion:p.promotion}));
  const disabled=promote(await executionFixture({autoRollback:false}));
  assert.throws(()=>disabled.authorize(),/preview_promotion_refused/);
  assert.equal(await disabled.guard()(),false);
  assert.equal(f.claimCount,0);
  const result=await f.run(p.authorize(),{enabled:p.guard()});
  assert.equal(result.state,'execution_dispatched');assert.equal(result.runtime_verified,false);
  assert.equal(result.production_authorized,false);
  assert.equal(f.claimCount,1);assert.deepEqual(f.effects,['deploy']);
});
test('promotion rechecks switches, rollback timers, ticket and healthy fallback through dispatch',async()=>{
  const f=await executionFixture(),p=promote(f);
  for(const options of [{timersActive:()=>false},{enabled:name=>name!=='monitor-enabled'},
    {proof:{...f.proof,plan:{...f.proof.plan,rollback_until:later(599)}}},
    {enabled:name=>name!=='release-promotion-enabled'},{read:()=>Buffer.from('replaced')},
    {clock:()=>new Date(later(121))},{clock:()=>new Date(plan.expires_at)}]){
    await assert.rejects(f.run(p.authorize(),{enabled:p.guard(options)}));
  }
  let time=now;
  await assert.rejects(f.run(p.authorize(),{clock:()=>time,enabled:async()=>{
    time=new Date(p.packet.request.expires_at);return true;
  }}));
  assert.equal(f.claimCount,0);
  let latest=p.context.observation;
  const enabled=p.guard({currentObservation:async()=>latest});
  const verified=(seq,failed)=>verifyReleaseObservation(f.proof,
    signed(sample(prev,seq,now,failed),monitor,PREVIEW_HEALTH_DOMAIN),der(monitor),pin(monitor),now);
  latest=verified(3,false);assert.equal(await enabled(),true);
  latest=verified(2,false);assert.equal(await enabled(),false);
  latest=verified(4,false);
  await assert.rejects(f.run(p.authorize(),{enabled,check:async()=>{latest=verified(5,true);return true;}}));
  assert.deepEqual(f.effects,[]);assert.equal(f.receipts[0].state,'execution_unconfirmed');
});
test('a lost promotion claim consumes both ticket and authorization without an automatic retry',async()=>{
  const f=await executionFixture(),p=promote(f),a=p.authorize();
  let attempts=0;
  const options={enabled:p.guard(),claim:async()=>{attempts++;throw Error('uncertain');}};
  await assert.rejects(f.run(a,options),/uncertain/);
  await assert.rejects(f.run(a,options),/not_authorized/);
  assert.throws(()=>p.take(p.ticket),/not_consumed/);
  assert.equal(attempts,1);assert.deepEqual(f.effects,[]);
});


// The complete inspection uses signed runner and monitor fixtures and actual
// release journal transitions. GitHub/SQL/host effects are injected safe fakes.
const lineageRunner=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const lineageCycle='99999999-9999-4999-8999-999999999999';
const oldHead=h('1',40),repairHead=h('2',40),repairMerge=h('3',40),sourceHead=h('4',40),sourceMerge=h('5',40);
const oldBlob=h('6',40),newBlob=h('7',40),repairPath='frontend/src/Foo.ts',sourceBranch='fix/example';
const repairBranch='fix/zev-repair/pr-1078-'+oldHead.slice(0,12)+'-'+newBlob.slice(0,12);
function lineagePacket(domain=DOMAIN){
  const payload=JSON.stringify({schema_version:1,cycle_id:lineageCycle,revision:2,bundle_sha256:h('8'),head_sha:oldHead,
    check_id:'123',path:repairPath,profile:'frontend',image_id:'sha256:'+h('1'),base_blob_sha:oldBlob,candidate_blob_sha:newBlob,
    patch_sha256:h('2'),archive_sha256:h('3'),receipt_sha256:h('4'),state:'profile_passed',exit_code:0,container_removed:true,
    repository_modified:false,full_ci_verified:false,release_authorized:false,finished_at:later(-200)});
  const signature=sign('sha256',Buffer.from(domain+payload),{key:lineageRunner.privateKey,dsaEncoding:'ieee-p1363'}).toString('base64');
  return {schema_version:1,repository:RELEASE_REPOSITORY,cycle_id:lineageCycle,revision:2,source_pull_number:1078,
    source_head_sha:oldHead,check_id:'123',path:repairPath,draft_pull_number:1079,draft_head_sha:repairHead,
    base_branch:sourceBranch,branch:repairBranch,bundle_sha256:h('8'),attestation_sha256:hash(payload),
    report_sha256:hash(payload+'\n'+signature),signer_sha256:pin(lineageRunner),payload,signature,reconciled_at:later(-150)};
}
function lineageGithub(packet,{unmerged=false,badReview=false,badCi=false,badAncestry=false,changedBlob=false,extraPath=false,wrongDigest=false}={}){
  const trees=new Map();
  function tree(entries){
    const sha=createHash('sha1').update(JSON.stringify(entries)).digest('hex');
    trees.set(sha,{sha,truncated:false,tree:entries});return sha;
  }
  const blob=(path,sha)=>({path,mode:'100644',type:'blob',sha});
  const sub=(path,sha)=>({path,mode:'040000',type:'tree',sha});
  function root(sha,extra=false){
    const leaf=tree([blob('Foo.ts',sha),...(extra?[blob('Extra.ts',newBlob)]:[])]);
    return tree([sub('frontend',tree([sub('src',leaf)])),blob('README.md',h('a',40))]);
  }
  const originalTree=root(oldBlob),repairTree=root(newBlob,extraPath),finalTree=root(changedBlob?oldBlob:newBlob);
  const c=(sha,tree,parents)=>({sha,tree:{sha:tree},parents:parents.map(sha=>({sha}))});
  const commits=new Map([
    [oldHead,c(oldHead,originalTree,[])],[repairHead,c(repairHead,repairTree,[oldHead])],
    [repairMerge,c(repairMerge,repairTree,[oldHead,repairHead])],[sourceMerge,c(sourceMerge,finalTree,[prev.source_sha,sourceHead])],
    [candidate.source_sha,c(candidate.source_sha,finalTree,[sourceMerge])]
  ]);
  const repos={full_name:RELEASE_REPOSITORY};
  const evidence={cycle_id:packet.cycle_id,revision:packet.revision,bundle_sha256:packet.bundle_sha256,
    signer_sha256:packet.signer_sha256,attestation_file_sha256:hash(JSON.stringify({payload:packet.payload,signature:packet.signature},null,2)+'\n'),
    signed_payload_sha256:packet.attestation_sha256,receipt_sha256:h('4')};
  const draft={number:1079,state:unmerged?'open':'closed',merged:!unmerged,draft:false,user:{id:10},
    base:{ref:sourceBranch,repo:repos},head:{ref:repairBranch,repo:repos,sha:repairHead},merge_commit_sha:repairMerge,merged_at:later(-100),
    body:'Signed runner evidence: '+JSON.stringify(evidence)};
  const sourcePr={number:1078,state:'closed',merged:true,draft:false,user:{id:11},
    base:{ref:'main',repo:repos},head:{ref:sourceBranch,repo:repos,sha:sourceHead},merge_commit_sha:sourceMerge,merged_at:later(-20)};
  const workflows=Object.entries(REQUIRED_WORKFLOWS),fallback=fakeGithub({wrongDigest});
  return async(url,options)=>{
    assert.equal(options.method,'GET');assert.equal(options.redirect,'error');
    const u=new URL(url),path=u.pathname.slice(('/repos/'+RELEASE_REPOSITORY).length);
    let data;
    if(path==='/check-runs/123')data={id:123,head_sha:oldHead,status:'completed',conclusion:'failure',app:{slug:'github-actions'}};
    else if(path==='/pulls/1079')data=draft;
    else if(path==='/pulls/1078')data=sourcePr;
    else if(path==='/pulls/1079/reviews'||path==='/pulls/1078/reviews'){
      const pr=path.includes('1079')?draft:sourcePr;
      data=[{id:pr.number,user:{id:99,type:'User'},state:'APPROVED',
        commit_id:badReview?oldHead:pr.head.sha,submitted_at:new Date(Date.parse(pr.merged_at)-1000).toISOString()}];
    }else if(path==='/actions/runs'&&u.searchParams.get('event')==='pull_request'){
      const pr=u.searchParams.get('head_sha')===repairHead?draft:sourcePr,offset=pr.number===1079?100:200;
      data={total_count:workflows.length,workflow_runs:workflows.map(([name],i)=>({id:offset+i,name,event:'pull_request',head_sha:pr.head.sha,
        head_branch:pr.head.ref,repository:repos,head_repository:repos,pull_requests:[{number:pr.number,head:{sha:pr.head.sha}}],
        status:'completed',conclusion:badCi?'failure':'success',updated_at:new Date(Date.parse(pr.merged_at)-1000).toISOString()}))};
    }else if(/^\/actions\/runs\/[12]0[01]\/jobs$/.test(path)){
      const n=Number(path.split('/').at(-2)),pr=n<200?draft:sourcePr,jobs=workflows[n%100][1].map(name=>({
        name,status:'completed',conclusion:'success',head_sha:pr.head.sha,completed_at:new Date(Date.parse(pr.merged_at)-1000).toISOString()}));
      data={total_count:jobs.length,jobs};
    }else if(path.startsWith('/git/commits/'))data=commits.get(path.split('/').at(-1));
    else if(path.startsWith('/git/trees/'))data=trees.get(path.split('/').at(-1));
    else if(path.startsWith('/compare/')){
      const [base]=path.slice('/compare/'.length).split('...');
      data={status:badAncestry?'diverged':'ahead',base_commit:{sha:base},merge_base_commit:{sha:base},ahead_by:1,behind_by:0};
    }else return fallback(url,options);
    if(data===undefined)throw Error('unexpected lineage GET '+path);
    return new Response(JSON.stringify(data),{status:200});
  };
}
async function inspectFixture(f,packet,options={},observation=null){
  return inspectCycleLineage({packet,runnerDer:der(lineageRunner),runnerPin:pin(lineageRunner),reviewerId:99,
    releaseEnvelope:signed(f.proof.plan,operator,PREVIEW_RELEASE_DOMAIN),operatorDer:der(operator),operatorPin:pin(operator),
    monitorDer:der(monitor),monitorPin:pin(monitor),observationEnvelope:observation,manifestBytes:bytes,
    readRecord:async()=>f.current,readPacket:async()=>packet,fetchImpl:lineageGithub(packet,options),clock:f.clock});
}
test('exact signed ordinary repair lineage reaches verified preview only after independent runtime confirmation',async()=>{
  const f=await executionFixture(),packet=lineagePacket();
  assert.equal(verifyCyclePacket(packet,der(lineageRunner),pin(lineageRunner),now).payload.candidate_blob_sha,newBlob);
  const waiting=await inspectFixture(f,packet);
  assert.equal(waiting.state,'waiting_runtime');assert.equal(waiting.deployment_authorized,false);
  await f.run(f.request('deploy').authorization);
  for(const [seq,sec] of [[2,30],[3,60],[4,90]]){f.setObservation(candidate,seq,sec,false);f.record();}
  const observation=signed(sample(candidate,4,f.clock(),false),monitor,PREVIEW_HEALTH_DOMAIN);
  const verified=await inspectFixture(f,packet,{},observation);
  assert.equal(verified.state,'verified_preview',JSON.stringify(verified));
  assert.equal(verified.production_authorized,false);
  assert.equal(verified.deployment_authorized,false);
  for(const options of [{unmerged:true},{badReview:true},{badCi:true},{badAncestry:true},{changedBlob:true},{extraPath:true},{wrongDigest:true}]){
    const result=await inspectFixture(f,packet,options,observation);
    assert.equal(result.state,'blocked',JSON.stringify({options,result}));
  }
  assert.throws(()=>verifyCyclePacket(lineagePacket(FOLLOWUP_DOMAIN),der(lineageRunner),pin(lineageRunner),now));
});
test('read-only release evidence cannot replace deployment preflight; recovered previous is not a certified candidate',async()=>{
  const f=await executionFixture(),packet=lineagePacket();
  const evidence=await inspectPreviewReleaseEvidence(f.proof,{manifestBytes:bytes,fetchImpl:fakeGithub(),clock:f.clock});
  assert.equal(evidence.ready,true);
  await assert.rejects(dispatchDeployment({proof:f.proof,preflight:evidence,store:f.store,adapter:{
    enabled:async()=>true,currentObservation:async()=>{throw Error('must not be reached');},deployApplications:async()=>{throw Error('must not be reached');}
  },clock:f.clock}),/deployment_not_approved/);
  await f.run(f.request('deploy').authorization);
  for(const [seq,sec] of [[2,30],[3,60],[4,90]]){f.setObservation(candidate,seq,sec,true);f.record();}
  await f.run(f.request('rollback','55555555-5555-4555-8555-555555555555').authorization);
  for(const [seq,sec] of [[6,120],[7,150],[8,180]]){f.setObservation(prev,seq,sec,false);f.record();}
  const report=await inspectFixture(f,packet,{},signed(sample(prev,8,f.clock(),false),monitor,PREVIEW_HEALTH_DOMAIN));
  assert.equal(report.state,'recovered_previous',JSON.stringify(report));
  assert.equal(report.deployment_authorized,false);
});


test('only actual inspection outputs can be signed into immutable historical reports',async()=>{
  const f=await executionFixture(),packet=lineagePacket();
  const waiting=await inspectFixture(f,packet);
  assert.equal(waiting.state,'waiting_runtime');
  const historyKey=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  const args={report:waiting,packet,keyBytes:Buffer.from(historyKey.privateKey.export({format:'pem',type:'pkcs8'})),
    historyPin:pin(historyKey),runnerPin:pin(lineageRunner),operatorPin:pin(operator),monitorPin:pin(monitor),
    statusPin:h('f'),now:f.clock()};
  const result=signCycleHistory(args);
  assert.equal(verify('sha256',Buffer.from(HISTORY_DOMAIN+result.envelope.payload),
    {key:historyKey.publicKey,dsaEncoding:'ieee-p1363'},Buffer.from(result.envelope.signature,'base64')),true);
  assert.equal(result.row.production_authorized,false);
  assert.equal(cycleHistory({configured:true,reports:[result.row]},f.clock().getTime()).reports.length,1);
  assert.equal(cycleReport({...result.row,state:'verified_preview'},f.clock().getTime()),null);
  assert.equal(cycleReport({...result.row,deployment_authorized:true},f.clock().getTime()),null);
  assert.equal(cycleHistory({configured:true,reports:[result.row,result.row]},f.clock().getTime()),null);
  assert.throws(()=>signCycleHistory({...args,report:{...waiting}}));
  assert.throws(()=>signCycleHistory({...args,packet:{...packet,revision:5}}));
  assert.throws(()=>signCycleHistory({...args,operatorPin:args.historyPin}));
  assert.throws(()=>signCycleHistory({...args,now:new Date(f.clock().getTime()+121000)}));
});
