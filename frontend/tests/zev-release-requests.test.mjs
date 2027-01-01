import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync,sign} from 'node:crypto';
import {verifyPreviewReleasePlan,verifyReleaseObservation,PREVIEW_RELEASE_DOMAIN,PREVIEW_HEALTH_DOMAIN} from '../../ops/zev/release-control.mjs';
import {buildReleaseStatus,signReleaseStatus} from '../../ops/zev/preview-release-status.mjs';
import {reviewPreviewRequest} from '../../ops/zev/preview-release-review.mjs';
import {canRequestRelease,releaseRequestCommand,requestMatchesReport,releaseRequests,pendingReleaseRequest,cancellableReleaseRequest,blockingReleaseRequest} from '../src/lib/admin/zev-release-requests.ts';

const h=(s,n=64)=>s.repeat(n),hash=b=>createHash('sha256').update(b).digest('hex');
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const operator=generateKeyPairSync('ec',{namedCurve:'prime256v1'}),monitor=generateKeyPairSync('ec',{namedCurve:'prime256v1'}),
  status=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const der=k=>k.publicKey.export({format:'der',type:'spki'}),pin=k=>hash(der(k));
function signed(v,k,d){const payload=canonical(v);return {payload,signature:sign('sha256',Buffer.from(d+payload),
  {key:k.privateKey,dsaEncoding:'ieee-p1363'}).toString('base64')};}
const now=new Date('2026-01-01T10:00:00.000Z'),later=s=>new Date(now.getTime()+s*1000).toISOString();
const release='11111111-1111-4111-8111-111111111111',previous='22222222-2222-4222-8222-222222222222',
  requestId='33333333-3333-4333-8333-333333333333';
const p={schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',scope:'academy-mvp',environment:'preview',target_id:'lefteria-os-preview',
  release_id:release,source_sha:h('a',40),images:{api:'sha256:'+h('a'),web:'sha256:'+h('b')},schema_sha256:h('c'),
  previous:{release_id:previous,source_sha:h('d',40),images:{api:'sha256:'+h('d'),web:'sha256:'+h('e')},
    schema_sha256:h('c'),healthy_evidence_sha256:h('4')},artifact_evidence_sha256:h('5'),backup_sha256:h('6'),
  restore_drill_sha256:h('7'),rollback_rehearsal_sha256:h('8'),migration_mode:'none',auto_rollback:true,
  approved_at:later(-60),expires_at:later(1740),rollback_until:later(3600)};
const proof=verifyPreviewReleasePlan(signed(p,operator,PREVIEW_RELEASE_DOMAIN),der(operator),pin(operator),now);
const sample={schema_version:1,repository:p.repository,environment:'preview',target_id:p.target_id,
  release_id:previous,source_sha:p.previous.source_sha,images:p.previous.images,schema_sha256:p.schema_sha256,
  sequence:1,observed_at:later(-10),runtime_verified:true,outbound:'paused',
  health:{api:'healthy',web:'healthy',readiness:'healthy',critical_smoke:'healthy'}};
const observation=verifyReleaseObservation(proof,signed(sample,monitor,PREVIEW_HEALTH_DOMAIN),der(monitor),pin(monitor),now);
const record={schema_version:1,release_id:release,target_id:p.target_id,rollback_until:p.rollback_until,
  plan_sha256:proof.plan_sha256,revision:0,state:'ready',monitor_sha256:pin(monitor),last_sequence:1,last_observed_at:sample.observed_at,
  last_evidence_sha256:observation.evidence_sha256,streak:'none',streak_started_at:null,streak_count:0,rollback_attempted:false,updated_at:sample.observed_at};
const options={executionEnabled:true,monitorEnabled:true,sequence:3,now};
const report=buildReleaseStatus(proof,record,observation,options);
const board={configured:true,fresh:true,latest:report,history:[report]};
const row={request_id:requestId,release_id:release,plan_sha256:proof.plan_sha256,revision:0,report_sequence:3,
  action:'deploy',state:'pending_review',requested_at:later(-1),expires_at:later(299),resolved_at:null};
test('requests require explicit current preview report, exact revision and appropriate health',()=>{
  assert.equal(canRequestRelease(board,'deploy',now.getTime()),true);
  assert.equal(canRequestRelease(board,'pause',now.getTime()),true);
  assert.equal(canRequestRelease(board,'rollback',now.getTime()),false);
  const command=releaseRequestCommand(board,'deploy',requestId,now.getTime());
  assert.equal(command.consent,true);
  assert.equal(releaseRequestCommand(null,'deploy',requestId,now.getTime()),null);
  assert.equal(releaseRequestCommand({...board,latest:{...report,revision:null}},'deploy',requestId,now.getTime()),null);
  assert.equal(requestMatchesReport(command,board,now.getTime()),true);
  assert.equal(requestMatchesReport(command,{...board,latest:{...report,sequence:4}},now.getTime()),false);
  assert.equal(canRequestRelease(board,'deploy',now.getTime()+121000),false);
  assert.equal(canRequestRelease({...board,latest:{...report,execution_enabled:false}},'pause',now.getTime()),false);
  assert.equal(canRequestRelease({...board,latest:{...report,state:'deployment_in_progress'}},'pause',now.getTime()),false);
  assert.equal(releaseRequests({enabled:true,requests:[row]}).requests.length,1);
  assert.equal(releaseRequests({enabled:true,requests:[row,row]}),null);
  assert.equal(pendingReleaseRequest(row,now.getTime()+300000),false);
});
test('host review independently checks signed status, local plan, journal and observations; never authorizes execution',()=>{
  const key=Buffer.from(status.privateKey.export({format:'pem',type:'pkcs8'}));
  const packet={request:row,status:signReleaseStatus(report,key,pin(status),pin(operator),pin(monitor))};
  const context={requestId,proof,record,observation,executionEnabled:true,monitorEnabled:true,statusDer:der(status),
    statusPin:pin(status),operatorPin:pin(operator),monitorPin:pin(monitor),now};
  const result=reviewPreviewRequest(packet,context);
  assert.equal(result.execution_authorized,false);
  assert.equal(result.production_authorized,false);
  assert.throws(()=>reviewPreviewRequest({...packet,request:{...row,revision:1}},context));
  assert.throws(()=>reviewPreviewRequest(packet,{...context,executionEnabled:false}));
  assert.throws(()=>reviewPreviewRequest(packet,{...context,observation:null}));
  assert.throws(()=>reviewPreviewRequest(packet,{...context,record:{...record,revision:1}}));
  assert.throws(()=>reviewPreviewRequest({...packet,status:{...packet.status,payload:packet.status.payload+' '}},context));
  assert.throws(()=>reviewPreviewRequest(packet,{...context,now:new Date(later(301))}));
});


test('only unclaimed pending or reviewed requests can be cancelled; uncertain executions block new requests',()=>{
  const reviewed={...row,state:'reviewed',resolved_at:now.toISOString()};
  assert.equal(cancellableReleaseRequest(reviewed,now.getTime()),true);
  const claimed={...reviewed,state:'execution_claimed'};
  assert.equal(cancellableReleaseRequest(claimed,now.getTime()),false);
  assert.equal(blockingReleaseRequest(claimed,now.getTime()+360000),true);
  assert.equal(blockingReleaseRequest({...claimed,state:'execution_unconfirmed'},now.getTime()+360000),true);
  assert.equal(releaseRequests({enabled:true,requests:[{...claimed,state:'execution_dispatched'}]}).requests.length,1);
  assert.equal(releaseRequests({enabled:true,requests:[{...claimed,state:'execution_paused'}]}),null);
});
