import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync,sign} from 'node:crypto';
import {PREVIEW_RELEASE_DOMAIN,PREVIEW_HEALTH_DOMAIN,RELEASE_DOMAIN,verifyPreviewReleasePlan,verifyReleasePlan,
  verifyReleaseObservation,inspectPreviewReleasePreflight,inspectReleasePreflight,validatePreviewReleaseManifest}
  from '../../ops/zev/release-control.mjs';
import {prepareReleaseRecord,recordReleaseObservation} from '../../ops/zev/release-control.mjs';
import {buildReleaseStatus,signReleaseStatus} from '../../ops/zev/preview-release-status.mjs';
import {authorizeReviewedExecution,executeReviewedRequest} from '../../ops/zev/preview-release-execution.mjs';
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


// The real policy, signature verification, preflight and journal transitions
// are exercised here; only external GitHub reads, SQL and host effects are fakes.
const statusKey=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const statusPrivate=Buffer.from(statusKey.privateKey.export({format:'pem',type:'pkcs8'}));
const healthy={api:'healthy',web:'healthy',readiness:'healthy',critical_smoke:'healthy'};
const sample=(r,sequence,time,failed=false)=>({schema_version:1,repository:RELEASE_REPOSITORY,environment:'preview',
  target_id:target,release_id:r.release_id,source_sha:r.source_sha,images:r.images,schema_sha256:r.schema_sha256,
  sequence,observed_at:time.toISOString(),runtime_verified:true,outbound:'paused',health:{...healthy,api:failed?'failed':'healthy'}});
async function executionFixture(){
  let at=now;
  const baselineEnvelope=signed(sample(prev,1,now),monitor,PREVIEW_HEALTH_DOMAIN);
  const localPlan={...plan,previous:{...prev,healthy_evidence_sha256:hash(baselineEnvelope.payload)}};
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
