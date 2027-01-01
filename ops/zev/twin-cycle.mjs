// Disposable exercise only. No deployment preflight, external trust roots or
// persistent journal. Only the archive digest and final state leave this run.
import {generateKeyPairSync,randomUUID,sign} from 'node:crypto';
import {RELEASE_REPOSITORY} from '../release/verify-exact-ci.mjs';
import {PREVIEW_TARGET,PREVIEW_RELEASE_DOMAIN,PREVIEW_HEALTH_DOMAIN,verifyPreviewReleasePlan,
  verifyReleaseObservation,validateReleaseRecord,recordReleaseObservation,dispatchAutomaticRollback} from './release-control.mjs';
import {checkedPair,digest} from './twin-report.mjs';

const canonical=value=>JSON.stringify(value,(_,v)=>v&&typeof v==='object'&&!Array.isArray(v)
  ?Object.fromEntries(Object.keys(v).sort().map(key=>[key,v[key]])):v);
const scope={schema_version:1,repository:RELEASE_REPOSITORY,environment:'preview',target_id:PREVIEW_TARGET};
const schema=digest('disposable twin: unchanged synthetic schema');
const placeholder=digest('disposable twin: fixture only');

function ephemeralSigner(){
  const {publicKey,privateKey}=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  const der=publicKey.export({format:'der',type:'spki'});
  return {der,pin:digest(der),envelope(domain,data){
    const payload=canonical(data);
    const signature=sign('sha256',Buffer.from(domain+payload),{key:privateKey,dsaEncoding:'ieee-p1363'});
    return {payload,signature:signature.toString('base64')};
  }};
}

// Begin directly in monitoring, bound to the signed previous observation.
// The exercise has no reason to construct or claim a deployment approval.
function monitoringJournal(proof,baseline){
  const p=proof.plan;
  let current=Object.freeze(validateReleaseRecord({schema_version:1,release_id:p.release_id,target_id:p.target_id,
    rollback_until:p.rollback_until,plan_sha256:proof.plan_sha256,revision:0,state:'monitoring',
    monitor_sha256:baseline.monitor_sha256,last_sequence:baseline.data.sequence,last_observed_at:baseline.data.observed_at,
    last_evidence_sha256:baseline.evidence_sha256,streak:'none',streak_started_at:null,streak_count:0,
    rollback_attempted:false,updated_at:baseline.data.observed_at}));
  return {
    read:id=>id===p.release_id?current:null,
    compareAndSet(expected,next){
      if(current!==expected)return false;
      current=next;
      return true;
    },
    record(observation,now){current=recordReleaseObservation(proof,current,observation,now);}
  };
}

export async function exerciseTwin({previous,candidate,adapter}){
  const pair=checkedPair(structuredClone({previous,candidate}));
  for(const build of Object.values(pair)){
    Object.freeze(build.images);
    Object.freeze(build);
  }
  const isolation=async()=>{
    if(await adapter.isolated()!==true)throw Error('twin_isolation_unconfirmed');
  };
  const switchTo=async build=>{
    await isolation();
    await adapter.switchTo(build);
  };
  const probe=async(build,healthy)=>{
    await isolation();
    // Strict false means the injected API outage with known image and DB
    // identity and a healthy web tier. Ambiguous probes must throw.
    if(await adapter.probe(build)!==healthy)throw Error('twin_unexpected_health');
    await isolation();
  };
  await switchTo(pair.previous);
  await probe(pair.previous,true);
  const backup_sha256=await adapter.seedAndBackup();
  if(typeof backup_sha256!=='string'||!/^[a-f0-9]{64}$/.test(backup_sha256))throw Error('twin_invalid_backup');

  // Expired virtual epoch, 30 seconds per fresh measurement. The schema
  // marker and missing prior drill evidence are local fixture values only.
  let sequence=0;
  const clock=()=>new Date(Date.UTC(2000,0,1)+sequence*30000);
  const operator=ephemeralSigner(),monitor=ephemeralSigner();
  const release=build=>({...build,release_id:randomUUID(),schema_sha256:schema});
  const before=release(pair.previous),after=release(pair.candidate);
  function observation(build,healthy){
    sequence++;
    const api=healthy?'healthy':'failed';
    return {...scope,...build,observed_at:clock().toISOString(),sequence,runtime_verified:true,outbound:'paused',
      health:{api,web:'healthy',readiness:api,critical_smoke:api}};
  }
  const baseline=observation(before,true);
  const plan={...scope,...after,scope:'academy-mvp',previous:{...before,healthy_evidence_sha256:digest(canonical(baseline))},
    artifact_evidence_sha256:digest(canonical(pair)),backup_sha256,restore_drill_sha256:placeholder,
    rollback_rehearsal_sha256:placeholder,migration_mode:'none',auto_rollback:true,approved_at:clock().toISOString(),
    expires_at:new Date(+clock()+900000).toISOString(),rollback_until:new Date(+clock()+3600000).toISOString()};
  const proof=verifyPreviewReleasePlan(operator.envelope(PREVIEW_RELEASE_DOMAIN,plan),operator.der,operator.pin,clock());
  const verify=data=>verifyReleaseObservation(proof,monitor.envelope(PREVIEW_HEALTH_DOMAIN,data),monitor.der,monitor.pin,clock());
  const store=monitoringJournal(proof,verify(baseline));
  async function sample(build,healthy){
    await probe(build,healthy);
    return verify(observation(build===pair.previous?before:after,healthy));
  }
  const failed=()=>sample(pair.candidate,false);
  await switchTo(pair.candidate);
  store.record(await sample(pair.candidate,true),clock());
  await isolation();
  await adapter.writeAfterUpgrade();
  await isolation();
  await adapter.injectFailure();
  for(let i=0;i<3;i++)store.record(await failed(),clock());

  // The policy rechecks the outage before and after the pause. Outbound
  // must already be disabled for the entire lifetime of this environment.
  await dispatchAutomaticRollback({proof,store,clock,expectedRevision:store.read(after.release_id).revision,
    adapter:{
      enabled:()=>adapter.isolated(),
      currentObservation:failed,
      pauseOutbound:isolation,
      rollbackApplications:async target=>{
        if(target.release_id!==before.release_id||target.source_sha!==before.source_sha||
          target.images.api!==before.images.api||target.images.web!==before.images.web||
          target.schema_sha256!==schema||target.migration_mode!=='none')throw Error('twin_invalid_rollback_target');
        await switchTo(pair.previous);
      }
    }});
  for(let i=0;i<3;i++)store.record(await sample(pair.previous,true),clock());
  const {state}=store.read(after.release_id);
  if(state!=='rolled_back'||await adapter.verifyRecovery()!==true)throw Error('twin_recovery_unconfirmed');
  await isolation();
  return {backup_sha256,state};
}
