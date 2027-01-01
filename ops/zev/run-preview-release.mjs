#!/usr/bin/env node
// Explicit local operator entry point for the isolated preview ONLY. No caller
// paths or credentials in arguments; use independently installed trusted code.
import {join} from 'node:path';
import {verifyPreviewReleasePlan,verifyReleaseObservation,inspectPreviewReleasePreflight,
  prepareReleaseRecord,recordReleaseObservation,dispatchDeployment,dispatchAutomaticRollback} from './release-control.mjs';
import {openPreviewReleaseJournal} from './release-journal.mjs';
import {CONTROL,previewSchemaFrozen,PREVIEW_ROOT,protectedDirectory,readProtected,previewHostAdapter} from './preview-host-adapter.mjs';

const read=(name,max=16384)=>readProtected(join(CONTROL,name),max);
const json=name=>JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(read(name)));
const fail=()=>{throw new Error('preview_release_refused');};
async function main(){
  const mode=process.argv[2];
  if(process.argv.length!==3||!['--prepare','--deploy','--record','--rollback','--status','--tick'].includes(mode))fail();
  protectedDirectory(CONTROL,true);protectedDirectory(join(CONTROL,'journal'),true);
  const host=json('host.json');
  if(!host||Object.keys(host).sort().join(',')!=='compose_sha256,monitor_sha256,operator_sha256,schema_version'||
    host.schema_version!==1||!['compose_sha256','monitor_sha256','operator_sha256'].every(k=>
      typeof host[k]==='string'&&/^[0-9a-f]{64}$/.test(host[k]))||host.operator_sha256===host.monitor_sha256)fail();
  const proof=verifyPreviewReleasePlan(json('plan.json'),read('operator.der',512),host.operator_sha256);
  const p=proof.plan,monitor=read('monitor.der',512),store=openPreviewReleaseJournal();
  const currentObservation=async()=>verifyReleaseObservation(proof,json('observation.json'),monitor,host.monitor_sha256);
  const adapter=previewHostAdapter({proof,composeSha256:host.compose_sha256,currentObservation});
  let result;
  if(mode==='--prepare'||mode==='--deploy'){
    if(!previewSchemaFrozen())fail();
    // A read-only repo token is kept in a private host file, never printed.
    const token=new TextDecoder('utf-8',{fatal:true}).decode(read('github-read-token',1024)).trim();
    if(!token||!/^github_pat_[A-Za-z0-9_]+$/.test(token))fail();
    const manifestBytes=readProtected(join(PREVIEW_ROOT,'bundles',p.source_sha,'manifest.json'),32768);
    const preflight=await inspectPreviewReleasePreflight(proof,{manifestBytes,token});
    if(!preflight.ready)fail();
    if(mode==='--prepare'){
      const baseline=verifyReleaseObservation(proof,json('baseline-observation.json'),monitor,host.monitor_sha256);
      result=prepareReleaseRecord(proof,preflight,baseline);
      if(!store.create(result))fail();
    }else result=await dispatchDeployment({proof,preflight,store,adapter});
  }else if(mode==='--record'||mode==='--tick'){
    const record=store.read(p.release_id);
    if(mode==='--tick'&&(!previewSchemaFrozen()||!record||['ready','hold','rolled_back'].includes(record.state))){
      result=record;
    }else{
      if(!previewSchemaFrozen())fail();
      const observation=await currentObservation();
      if(mode==='--tick'&&observation.data.sequence===record?.last_sequence&&observation.evidence_sha256===record.last_evidence_sha256){
        result=record;
      }else{
        result=recordReleaseObservation(proof,record,observation);
        if(!store.compareAndSet(record,result))fail();
      }
      // Never deploy from a timer. Only the exact preapproved rollback can be
      // requested, after a durable failure streak and another live observation.
      if(mode==='--tick'&&result.state==='rollback_required'&&await adapter.enabled())
        result=await dispatchAutomaticRollback({proof,store,adapter});
    }
  }else if(mode==='--rollback')result=await dispatchAutomaticRollback({proof,store,adapter});
  else result=store.read(p.release_id);
  // Only minimized state metadata, never Docker config, credentials or body.
  process.stdout.write(JSON.stringify({environment:'preview',release_id:p.release_id,
    state:result?.state??'not_prepared',revision:result?.revision??null,production_authorized:false})+'\n');
}
try{await main();}catch{process.stderr.write('ZEV isolated preview operation refused or unconfirmed; inspect the durable journal before further action. No production authorization.\n');process.exitCode=1;}
