import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync,sign} from 'node:crypto';
import {PREVIEW_RELEASE_DOMAIN,PREVIEW_HEALTH_DOMAIN,RELEASE_DOMAIN,verifyPreviewReleasePlan,verifyReleasePlan,
  verifyReleaseObservation,inspectPreviewReleasePreflight,inspectReleasePreflight,validatePreviewReleaseManifest}
  from '../../ops/zev/release-control.mjs';
import {rewritePreviewEnv,assertPreviewImage,assertPreviewCompose,assertPreviewStack} from '../../ops/zev/preview-host-adapter.mjs';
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
  const foreign=structuredClone(networks);foreign[0].Containers[h('9')]={};
  assert.throws(()=>assertPreviewStack(rows,foreign,candidate));
  const wrong=structuredClone(rows);wrong[0].Config.Labels['com.docker.compose.project']='production';
  assert.throws(()=>assertPreviewStack(wrong,networks,candidate));
});
