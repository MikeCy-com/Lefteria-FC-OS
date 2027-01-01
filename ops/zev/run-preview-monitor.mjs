#!/usr/bin/env node
// Run only from independently reviewed, root-owned installed tooling.
// The monitor is read-only against the preview runtime and publishes only
// bounded signed health evidence, never credentials, body text or schema SQL.
import {closeSync,fsyncSync,lstatSync,mkdirSync,openSync,renameSync,rmdirSync,unlinkSync,writeFileSync} from 'node:fs';
import {createHash,randomUUID} from 'node:crypto';
import {join} from 'node:path';
import {CONTROL,protectedDirectory,readProtected,readPreviewRuntime,recheckPreviewRuntime} from './preview-host-adapter.mjs';
import {verifyPreviewReleasePlan,verifyReleaseObservation} from './release-control.mjs';
import {validateBaselineTarget,buildPreviewObservation,signPreviewObservation,inspectLocalPreviewHttp} from './preview-health-monitor.mjs';
const fail=code=>{throw new Error(code);};
const read=(name,max=16384)=>readProtected(join(CONTROL,name),max);
const decode=b=>new TextDecoder('utf-8',{fatal:true}).decode(b);
const json=name=>JSON.parse(decode(read(name)));
const hash=b=>createHash('sha256').update(b).digest('hex');
function syncDir(){const fd=openSync(CONTROL,'r');try{fsyncSync(fd);}finally{closeSync(fd);}}
function exists(name){try{lstatSync(join(CONTROL,name));return true;}catch(e){if(e?.code==='ENOENT')return false;throw e;}}
function atomic(name,value){
  const temp=join(CONTROL,'.monitor-'+randomUUID()+'.tmp'),fd=openSync(temp,'wx',0o600);let installed=false;
  try{
    try{writeFileSync(fd,JSON.stringify(value)+'\n');fsyncSync(fd);}finally{closeSync(fd);}
    renameSync(temp,join(CONTROL,name));installed=true;syncDir();
  }finally{if(!installed)unlinkSync(temp);}
}
function sequence(){
  if(!exists('monitor-sequence.json')){
    if(exists('observation.json')||exists('baseline-observation.json'))fail('preview_monitor_sequence_missing');
    return 1;
  }
  const v=json('monitor-sequence.json');
  if(!v||Object.keys(v).sort().join(',')!=='schema_version,sequence'||v.schema_version!==1||
    !Number.isSafeInteger(v.sequence)||v.sequence<1||v.sequence>=Number.MAX_SAFE_INTEGER)fail('preview_monitor_sequence_invalid');
  return v.sequence+1;
}
async function main(){
  const mode=process.argv[2];
  if(process.argv.length!==3||!['--baseline','--once'].includes(mode))fail('preview_monitor_arguments');
  protectedDirectory(CONTROL,true);
  if(decode(read('monitor-enabled',32))!=='enabled\n')fail('preview_monitor_disabled');
  const lock=join(CONTROL,'.monitor.lock');
  // Never recover an abandoned lock automatically.
  mkdirSync(lock,{mode:0o700});
  try{
    const start=Date.now(),host=json('host.json');
    if(!host||Object.keys(host).sort().join(',')!=='compose_sha256,monitor_sha256,operator_sha256,schema_version'||
      host.schema_version!==1||!['compose_sha256','monitor_sha256','operator_sha256'].every(k=>
        typeof host[k]==='string'&&/^[0-9a-f]{64}$/.test(host[k]))||host.operator_sha256===host.monitor_sha256)
      fail('preview_monitor_host_invalid');
    const proof=mode==='--once'?verifyPreviewReleasePlan(json('plan.json'),read('operator.der',512),host.operator_sha256):null;
    const expected=proof?[proof.plan,proof.plan.previous]:[validateBaselineTarget(json('baseline-target.json'))];
    const snapshot=readPreviewRuntime(expected,host.compose_sha256);
    const gate=decode(read('preview-gate-authorization',2048)).trim();
    const http=await inspectLocalPreviewHttp(snapshot.origin,gate);
    const health=recheckPreviewRuntime(snapshot,host.compose_sha256),now=new Date();
    if(now.getTime()-start>110000||decode(read('monitor-enabled',32))!=='enabled\n'||
      decode(read('schema-freeze',32))!=='frozen\n')fail('preview_monitor_sample_expired');
    // A changed Docker health state during the sample is unknown, not failure.
    const stable=Object.fromEntries(['api','web'].map(k=>[k,health[k]===snapshot.health[k]?health[k]:'unknown']));
    const seq=sequence(),observation=buildPreviewObservation(snapshot,stable,http,seq,now);
    if(!proof&&Object.values(observation.health).some(v=>v!=='healthy'))fail('preview_baseline_not_healthy');
    const key=read('monitor-key.pem',8192);let envelope;
    try{envelope=signPreviewObservation(observation,key,host.monitor_sha256,host.operator_sha256);}
    finally{key.fill(0);}
    const publicDer=read('monitor.der',512);
    if(hash(publicDer)!==host.monitor_sha256)fail('preview_monitor_public_pin_mismatch');
    if(proof)verifyReleaseObservation(proof,envelope,publicDer,host.monitor_sha256,now);
    // Persist sequence before publishing. A crash can skip a sequence; that
    // gap breaks the failure streak. It must never replay a signed sample.
    atomic('monitor-sequence.json',{schema_version:1,sequence:seq});
    if(!proof)atomic('baseline-observation.json',envelope);
    atomic('observation.json',envelope);
    process.stdout.write(JSON.stringify({environment:'preview',release_id:observation.release_id,sequence:seq,
      evidence_sha256:hash(envelope.payload),schema_sha256:observation.schema_sha256,
      health:observation.health,production_authorized:false})+'\n');
  }finally{rmdirSync(lock);syncDir();}
}
try{await main();}catch{process.stderr.write('ZEV isolated preview observation unconfirmed; no new signed evidence emitted.\n');process.exitCode=1;}
