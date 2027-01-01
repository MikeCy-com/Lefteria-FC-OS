import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync,sign} from 'node:crypto';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {openReleaseJournal} from '../../ops/zev/release-journal.mjs';
import {RELEASE_DOMAIN,HEALTH_DOMAIN,verifyReleasePlan,verifyReleaseObservation,inspectReleasePreflight,prepareReleaseRecord,
  recordReleaseObservation,dispatchDeployment,dispatchAutomaticRollback} from '../../ops/zev/release-control.mjs';
import {MVP_REQUIRED_GATES} from '../../ops/release/check-go-live.mjs';
import {REQUIRED_WORKFLOWS,RELEASE_REPOSITORY} from '../../ops/release/verify-exact-ci.mjs';
import {REQUIRED_MAIN_CHECKS} from '../../ops/release/verify-main-protection.mjs';
const h=(s,n=64)=>s.repeat(n),hash=(v,alg='sha256')=>createHash(alg).update(v).digest('hex');
const canon=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canon).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canon(v[k])).join(',')+'}';
const operator=generateKeyPairSync('ec',{namedCurve:'prime256v1'}),monitor=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const der=k=>k.publicKey.export({format:'der',type:'spki'}),pin=k=>hash(der(k));
function signed(v,k,d){const payload=canon(v);return {payload,signature:sign('sha256',Buffer.from(d+payload),
  {key:k.privateKey,dsaEncoding:'ieee-p1363'}).toString('base64')};}
const now=new Date('2026-01-01T10:00:00.000Z'),later=s=>new Date(now.getTime()+s*1000);
const previous={release_id:'11111111-1111-4111-8111-111111111111',source_sha:h('a',40),
  images:{api:'sha256:'+h('a'),web:'sha256:'+h('b')},schema_sha256:h('c')};
const candidate={release_id:'22222222-2222-4222-8222-222222222222',source_sha:h('d',40),
  images:{api:'sha256:'+h('d'),web:'sha256:'+h('e')},schema_sha256:h('c')};
const health=(v,seq,at,value='healthy',outbound='enabled')=>({schema_version:1,repository:RELEASE_REPOSITORY,
  environment:'production',target_id:'lefteria-prod',release_id:v.release_id,source_sha:v.source_sha,images:v.images,
  schema_sha256:v.schema_sha256,sequence:seq,observed_at:at.toISOString(),runtime_verified:true,outbound,
  health:{api:value,web:'healthy',readiness:'healthy',critical_smoke:'healthy'}});
const baseline=health(previous,1,now);
const plan={schema_version:1,repository:RELEASE_REPOSITORY,...candidate,scope:'academy-mvp',environment:'production',target_id:'lefteria-prod',
  previous:{...previous,healthy_evidence_sha256:hash(canon(baseline))},artifact_evidence_sha256:h('1'),backup_sha256:h('2'),
  restore_drill_sha256:h('3'),rollback_rehearsal_sha256:h('4'),migration_mode:'none',auto_rollback:true,
  approved_at:now.toISOString(),expires_at:later(1800).toISOString(),rollback_until:later(3600).toISOString()};
const proof=(p=plan,at=now)=>verifyReleasePlan(signed(p,operator,RELEASE_DOMAIN),der(operator),pin(operator),'lefteria-prod',at);
const obs=(p,v,at)=>verifyReleaseObservation(p,signed(v,monitor,HEALTH_DOMAIN),der(monitor),pin(monitor),at);
const roles=['club_owner','finance_officer','privacy_officer','infrastructure_operator','hub_editor'];
const date='2025-12-31';
const manifest={schema_version:1,target_repository:RELEASE_REPOSITORY,gates:MVP_REQUIRED_GATES.map(id=>({
  id,description:'Test-only verified evidence',priority:'P0',status:'verified',release_sha:candidate.source_sha,
  verified_at:date,evidence:['https://audit.testdomain.org/evidence/'+id]}))};
const approval={schema_version:1,scope:'academy-mvp',status:'approved',candidate_sha:candidate.source_sha,decision_at:date,
  change_ticket:'https://audit.testdomain.org/change',signoffs:roles.map((role,i)=>({role,name:'Reviewer '+i,signed_at:date,
    evidence_url:'https://audit.testdomain.org/approval/'+i}))};
function fakeGitHub({blocked=false,stale=false}={}){
  const workflows=Object.entries(REQUIRED_WORKFLOWS),calls=[];
  const fetchImpl=async url=>{
    calls.push(url);const u=new URL(url);let data;
    if(u.pathname.endsWith('/branches/main'))data={name:'main',commit:{sha:stale?previous.source_sha:candidate.source_sha},
      protected:true,protection:{enabled:true,required_status_checks:{enforcement_level:'everyone',contexts:REQUIRED_MAIN_CHECKS}}};
    else if(u.pathname.endsWith('/actions/runs'))data={total_count:workflows.length,workflow_runs:workflows.map(([name],i)=>({
      id:i+1,name,head_sha:candidate.source_sha,event:'push',head_branch:'main',repository:{full_name:RELEASE_REPOSITORY},
      status:'completed',conclusion:'success'}))};
    else if(/\/actions\/runs\/[12]\/jobs$/.test(u.pathname)){
      const n=Number(u.pathname.split('/').at(-2))-1,jobs=workflows[n][1].map(name=>({name,status:'completed',conclusion:'success',head_sha:candidate.source_sha}));
      data={jobs,total_count:jobs.length};
    }else if(u.pathname.includes('/contents/')){
      const path=u.pathname.split('/contents/')[1];
      assert.equal(u.searchParams.get('ref'),candidate.source_sha);
      const value=path.endsWith('go-live-gates.json')?manifest:blocked?{...approval,status:'blocked'}:approval;
      const bytes=Buffer.from(JSON.stringify(value));
      data={path,type:'file',encoding:'base64',size:bytes.length,content:bytes.toString('base64'),
        sha:hash(Buffer.concat([Buffer.from('blob '+bytes.length+'\0'),bytes]),'sha1')};
    }else throw Error('unexpected GitHub request');
    return new Response(JSON.stringify(data),{status:200});
  };return {fetchImpl,calls};
}
async function ready(p=proof()){
  const preflight=await inspectReleasePreflight(p,{...fakeGitHub(),clock:()=>now});
  assert.equal(preflight.ready,true);
  return {preflight,record:prepareReleaseRecord(p,preflight,obs(p,baseline,now),now)};
}
function memoryStore(record){
  let r=record;return {read:async()=>r,compareAndSet:async(expected,next)=>{
    if(r!==expected)return false;r=next;return true;}};
}
test('release plan requires immutable signed images, compatible schema and independent target',()=>{
  assert.equal(proof().plan.source_sha,candidate.source_sha);
  for(const p of [{...plan,migration_mode:'apply'},{...plan,previous:{...plan.previous,schema_sha256:h('f')}},
    {...plan,images:{...plan.images,web:'latest'}},{...plan,target_id:'other-host'}])assert.throws(()=>proof(p));
  assert.throws(()=>verifyReleasePlan(signed(plan,monitor,HEALTH_DOMAIN),der(monitor),pin(monitor),'lefteria-prod',now));
  assert.throws(()=>verifyReleaseObservation(proof(),signed(baseline,operator,HEALTH_DOMAIN),der(operator),pin(operator),now));
});
test('existing NO-GO decision, stale main and fabricated preflight cannot authorize deployment',async()=>{
  const p=proof();
  for(const options of [{blocked:true},{stale:true}]){
    const report=await inspectReleasePreflight(p,{...fakeGitHub(options),clock:()=>now});
    assert.equal(report.ready,false);
    assert.throws(()=>prepareReleaseRecord(p,report,obs(p,baseline,now),now));
  }
  assert.throws(()=>prepareReleaseRecord(p,{ready:true,plan_sha256:p.plan_sha256,checked_at:now.toISOString()},obs(p,baseline,now),now));
});
test('deployment writes durable intent before adapter invocation, cannot be replayed',async()=>{
  const p=proof(),{preflight,record}=await ready(p),store=memoryStore(record),calls=[];
  const adapter={enabled:async()=>true,currentObservation:async()=>obs(p,baseline,now),deployApplications:async(target,key)=>{
    assert.equal((await store.read()).state,'deployment_in_progress');
    assert.equal(target.release_id,candidate.release_id);assert.equal(target.migration_mode,'none');assert.equal(key,candidate.release_id);
    calls.push(target);
  }};
  await dispatchDeployment({proof:p,preflight,store,adapter,clock:()=>now});
  await assert.rejects(dispatchDeployment({proof:p,preflight,store,adapter,clock:()=>now}));
  assert.equal(calls.length,1);
});
test('three fresh consecutive confirmed failures request one application-only rollback and require verified recovery',async()=>{
  const p=proof(),{preflight,record}=await ready(p),store=memoryStore(record);
  await dispatchDeployment({proof:p,preflight,store,clock:()=>now,adapter:{enabled:async()=>true,
    currentObservation:async()=>obs(p,baseline,now),deployApplications:async()=>{}}});
  let r=await store.read();
  for(const [seq,sec] of [[2,30],[3,60],[4,90]]){
    const at=later(sec),next=recordReleaseObservation(p,r,obs(p,health(candidate,seq,at,'failed'),at),at);
    assert.equal(await store.compareAndSet(r,next),true);r=next;
  }
  assert.equal(r.state,'rollback_required');
  let paused=false,rollbacks=0;
  const clock=()=>later(paused?91:90);
  const adapter={enabled:async()=>true,currentObservation:async()=>{
    const at=clock();return obs(p,health(candidate,paused?5:4,at,'failed',paused?'paused':'enabled'),at);
  },pauseOutbound:async()=>{assert.equal((await store.read()).state,'rollback_in_progress');paused=true;},
  rollbackApplications:async(target,key)=>{assert.equal(target.release_id,previous.release_id);assert.deepEqual(target.images,previous.images);
    assert.equal(target.schema_sha256,previous.schema_sha256);assert.equal(target.migration_mode,'none');assert.equal(key,candidate.release_id);rollbacks++;}};
  await dispatchAutomaticRollback({proof:p,store,adapter,clock});
  await assert.rejects(dispatchAutomaticRollback({proof:p,store,adapter,clock}));
  assert.equal(rollbacks,1);r=await store.read();
  for(const [seq,sec] of [[6,120],[7,150],[8,180]]){
    const at=later(sec),next=recordReleaseObservation(p,r,obs(p,health(previous,seq,at,'healthy','paused'),at),at);
    assert.equal(await store.compareAndSet(r,next),true);r=next;
  }
  assert.equal(r.state,'rolled_back');assert.equal(r.rollback_attempted,true);
});
test('unknown health, stale samples, monitor gaps and missing pause prevent rollback',async()=>{
  const p=proof(),{preflight,record}=await ready(p),store=memoryStore(record);
  await dispatchDeployment({proof:p,preflight,store,clock:()=>now,adapter:{enabled:async()=>true,
    currentObservation:async()=>obs(p,baseline,now),deployApplications:async()=>{}}});
  let r=await store.read();
  for(const [seq,sec,value] of [[2,30,'failed'],[3,60,'unknown'],[5,90,'failed'],[6,120,'failed']]){
    const at=later(sec);r=recordReleaseObservation(p,r,obs(p,health(candidate,seq,at,value),at),at);
  }
  assert.notEqual(r.state,'rollback_required');
  assert.throws(()=>recordReleaseObservation(p,r,obs(p,health(candidate,6,later(120),'failed'),later(120)),later(120)));
  const at=later(150),readyRollback=recordReleaseObservation(p,r,obs(p,health(candidate,7,at,'failed'),at),at);
  assert.equal(readyRollback.state,'rollback_required');
  const rs=memoryStore(readyRollback);let calls=0;
  const adapter={enabled:async()=>true,currentObservation:async()=>obs(p,health(candidate,7,at,'failed'),at),
    pauseOutbound:async()=>{},rollbackApplications:async()=>{calls++;}};
  await assert.rejects(dispatchAutomaticRollback({proof:p,store:rs,adapter,clock:()=>at}));
  assert.equal(calls,0);assert.equal((await rs.read()).state,'rollback_in_progress');
});

test('owner-only target journal serializes release IDs and refuses stale compare-and-set',
  {skip:process.platform!=='linux'||typeof process.getuid!=='function'||process.getuid()===0},async()=>{
    const p=proof(),{record}=await ready(p),dir=mkdtempSync(join(tmpdir(),'zev-release-journal-'));
    try{
      const store=openReleaseJournal(dir,'lefteria-prod');
      assert.equal(store.create(record),true);
      assert.deepEqual(store.read(record.release_id),record);
      const competing={...record,release_id:'33333333-3333-4333-8333-333333333333',plan_sha256:h('f')};
      assert.equal(store.create(competing),false);
      const intent={...record,revision:1,state:'deployment_in_progress'};
      assert.equal(store.compareAndSet(store.read(record.release_id),intent),true);
      assert.equal(store.compareAndSet(record,intent),false);
      assert.throws(()=>openReleaseJournal(dir,'different-target').read(record.release_id));
    }finally{rmSync(dir,{recursive:true,force:true});}
  });
