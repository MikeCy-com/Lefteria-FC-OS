#!/usr/bin/env node
// Run only from independently reviewed tooling. Never mount a workspace,
// credentials or a Docker socket into the twin itself.
import {readFileSync,openSync,writeFileSync,fsyncSync,closeSync} from 'node:fs';
import {join} from 'node:path';
import {CONTROL,readProtected,protectedDirectory} from './preview-host-adapter.mjs';
import {exerciseTwin} from './twin-cycle.mjs';
import {withTwin} from './twin-docker.mjs';
import {readTwinRequest,twinReport,digest} from './twin-report.mjs';

const read=file=>readProtected(join(CONTROL,file),2048);
const enabled=()=>read('twin-enabled').equals(Buffer.from('enabled\n'));
const refuse=()=>{throw Error('twin_request_refused');};
async function main(){
  const mode=process.argv[2];
  const ci=mode==='--ci'&&process.env.GITHUB_ACTIONS==='true'&&process.env.GITHUB_EVENT_NAME==='pull_request';
  if(process.platform!=='linux'||process.argv.length!==3||!ci&&mode!=='--once')refuse();
  if(!ci){
    protectedDirectory(CONTROL,true);
    if(!enabled())refuse();
  }
  const bytes=ci?readFileSync(0):read('twin.request');
  const pair=readTwinRequest(bytes);
  const result=await withTwin(pair,exerciseTwin,undefined,{prepareCiSchema:ci});
  const report=twinReport(pair,result),sha=digest(report);
  if(!ci){
    if(!enabled()||!bytes.equals(read('twin.request')))refuse();
    const fd=openSync(join(CONTROL,'twin-'+sha+'.json'),'wx',0o600);
    try{writeFileSync(fd,report);fsyncSync(fd);}finally{closeSync(fd);}
    const dir=openSync(CONTROL,'r');
    try{fsyncSync(dir);}finally{closeSync(dir);}
  }
  console.log(JSON.stringify({scope:'disposable_os_twin',state:result.state,
    previous:pair.previous.source_sha,candidate:pair.candidate.source_sha,
    schema_preparation:ci?'previous_then_candidate':'previous_only',
    before_and_after_preserved:true,separate_restore_verified:true,
    rollback_rehearsal_sha256:ci?null:sha,execution_authorized:false}));
}
try{await main();}
catch(error){
  const code=/^twin_[a-z_]{1,70}$/.test(error?.message)?error.message:'twin_unconfirmed';
  console.error('ZEV isolated rehearsal failed ('+code+'). No release authorized. Check isolated resources.');
  process.exitCode=1;
}
