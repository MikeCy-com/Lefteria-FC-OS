#!/usr/bin/env node
// Root-only, explicit local operator entry point. Install independently
// reviewed code; never expose this tool, the socket or private files to a model.
import {spawnSync} from 'node:child_process';
import {join} from 'node:path';
import {CONTROL,previewSchemaFrozen,PREVIEW_ROOT,protectedDirectory,readProtected,previewHostAdapter} from './preview-host-adapter.mjs';
import {verifyPreviewReleasePlan,verifyReleaseObservation,inspectPreviewReleasePreflight} from './release-control.mjs';
import {openPreviewReleaseJournal} from './release-journal.mjs';
import {authorizeReviewedExecution,executeReviewedRequest} from './preview-release-execution.mjs';
const role='lefteria_os_preview_zev_release_execution',project='lefteria-os-preview',database='lefteria_os_preview';
const fail=()=>{throw new Error('preview_execution_refused');};
const read=(name,max=16384)=>readProtected(join(CONTROL,name),max);
const decode=b=>new TextDecoder('utf-8',{fatal:true}).decode(b);
const json=name=>JSON.parse(decode(read(name)));
const guid=v=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const hash=v=>typeof v==='string'&&/^[0-9a-f]{64}$/.test(v);
function enabled(name){try{return decode(read(name,32))==='enabled\n';}catch{return false;}}
function bridgeEnabled(){return enabled('release-execution-bridge-enabled')&&enabled('enabled')&&previewSchemaFrozen();}
function docker(args,{input,password}={}){
  const env={PATH:'/usr/bin:/bin',HOME:'/root',LANG:'C',LC_ALL:'C',...(password?{PGPASSWORD:password}:{})};
  const r=spawnSync('/usr/bin/docker',['--host','unix:///var/run/docker.sock',...args],{env,input,encoding:'utf8',
    timeout:20000,maxBuffer:1024*1024,stdio:['pipe','pipe','pipe']});
  if(r.error||r.status!==0)fail();
  return r.stdout.trim();
}
function dbIdentity(){
  const id=docker(['ps','--no-trunc','--filter','label=com.docker.compose.project='+project,
    '--filter','label=com.docker.compose.service=postgres','--format','{{.ID}}']);
  if(!/^[0-9a-f]{64}$/.test(id))fail();
  const rows=JSON.parse(docker(['container','inspect',id])),v=rows?.[0];
  if(rows.length!==1||v.Id!==id||v.State?.Running!==true||
    v.Config?.Labels?.['com.docker.compose.project']!==project||v.Config?.Labels?.['com.docker.compose.service']!=='postgres'||
    !v.Config?.Env?.includes('POSTGRES_DB='+database)||Object.keys(v.HostConfig?.PortBindings??{}).length!==0||
    Object.keys(v.NetworkSettings?.Networks??{}).join(',')!==project+'_data'||
    !v.Mounts?.some(m=>m.Type==='volume'&&m.Name===project+'_postgres_data'&&m.Destination==='/var/lib/postgresql'))fail();
  const networks=JSON.parse(docker(['network','inspect',project+'_data']));
  if(networks.length!==1||networks[0].Name!==project+'_data'||networks[0].Internal!==true||
    networks[0].Labels?.['com.docker.compose.project']!==project||!Object.hasOwn(networks[0].Containers??{},id))fail();
  return id;
}
const roleProof="current_user=session_user AND current_user='lefteria_os_preview_zev_release_execution' AND current_database()='lefteria_os_preview' AND EXISTS(SELECT 1 FROM pg_roles r WHERE r.rolname=current_user AND r.rolcanlogin AND NOT(r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls) AND NOT EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid) AND NOT EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid) AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid)) AND NOT has_database_privilege(current_user,current_database(),'CREATE,TEMP') AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND has_schema_privilege(current_user,n.oid,'CREATE')) AND NOT EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND CASE WHEN c.relkind IN ('r','p','v','m','f') THEN has_table_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER') OR has_any_column_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,REFERENCES') WHEN c.relkind='S' THEN has_sequence_privilege(current_user,c.oid,'USAGE,SELECT,UPDATE') ELSE false END) AND has_schema_privilege(current_user,'zev','USAGE') AND has_function_privilege(current_user,'zev.host_read_reviewed_preview_release_request(uuid)','EXECUTE') AND has_function_privilege(current_user,'zev.host_claim_preview_release_execution(uuid,text,bigint,text)','EXECUTE') AND has_function_privilege(current_user,'zev.host_check_preview_release_execution(uuid,uuid)','EXECUTE') AND has_function_privilege(current_user,'zev.host_finish_preview_release_execution(uuid,uuid,text)','EXECUTE') AND NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef AND p.oid NOT IN ('zev.host_read_reviewed_preview_release_request(uuid)'::regprocedure,'zev.host_claim_preview_release_execution(uuid,text,bigint,text)'::regprocedure,'zev.host_check_preview_release_execution(uuid,uuid)'::regprocedure,'zev.host_finish_preview_release_execution(uuid,uuid,text)'::regprocedure) AND has_schema_privilege(current_user,n.oid,'USAGE') AND has_function_privilege(current_user,p.oid,'EXECUTE'))";
function query(expression){
  const password=decode(read('release-execution-db-password',256)).trim();
  if(!/^[A-Za-z0-9_+=/-]{20,128}$/.test(password))fail();
  // Callers construct only fixed function expressions below from
  // validated UUID, safe integer, lowercase hex digest and fixed boolean.
  const sql="SET statement_timeout=5000;\nSELECT CASE WHEN ("+roleProof+") THEN ("+expression+")::text ELSE 'ZEV_ROLE_DENIED' END;\n";
  const output=docker(['exec','-i','--env','PGPASSWORD',dbIdentity(),'psql','-X','--no-password','-qAt',
    '--set=ON_ERROR_STOP=1','--host=127.0.0.1','--port=5432','--username='+role,'--dbname='+database,'--file=-'],{input:sql,password});
  if(!output||output==='ZEV_ROLE_DENIED'||output.length>32768)fail();
  return JSON.parse(output);
}
async function main(){
  const [mode,id,action,planSha256]=process.argv.slice(2);
  if(!guid(id)||!((mode==='--inspect'&&process.argv.length===4)||
    (mode==='--execute'&&process.argv.length===6&&['deploy','pause','rollback'].includes(action)&&hash(planSha256))))fail();
  protectedDirectory(CONTROL,true);protectedDirectory(join(CONTROL,'journal'),true);
  if(!bridgeEnabled())fail();
  const host=json('host.json'),status=json('release-status-host.json');
  if(!host||Object.keys(host).sort().join(',')!=='compose_sha256,monitor_sha256,operator_sha256,schema_version'||
    host.schema_version!==1||!status||Object.keys(status).sort().join(',')!=='schema_version,status_sha256'||status.schema_version!==1||
    ![host.compose_sha256,host.operator_sha256,host.monitor_sha256,status.status_sha256].every(hash)||
    new Set([host.operator_sha256,host.monitor_sha256,status.status_sha256]).size!==3)fail();
  const proof=verifyPreviewReleasePlan(json('plan.json'),read('operator.der',512),host.operator_sha256);
  const p=proof.plan,store=openPreviewReleaseJournal(),monitor=read('monitor.der',512);
  const currentObservation=async()=>verifyReleaseObservation(proof,json('observation.json'),monitor,host.monitor_sha256);
  let preflight;
  if(mode==='--execute'&&action==='deploy'){
    if(planSha256!==proof.plan_sha256)fail();
    const token=decode(read('github-read-token',1024)).trim();
    if(!/^github_pat_[A-Za-z0-9_]+$/.test(token))fail();
    const manifestBytes=readProtected(join(PREVIEW_ROOT,'bundles',p.source_sha,'manifest.json'),32768);
    preflight=await inspectPreviewReleasePreflight(proof,{manifestBytes,token});
    if(!preflight.ready)fail();
  }
  const packet=query("zev.host_read_reviewed_preview_release_request('"+id+"'::uuid)");
  const record=store.read(p.release_id),monitorEnabled=enabled('monitor-enabled')&&previewSchemaFrozen();
  let observation=null;
  if(monitorEnabled){try{observation=await currentObservation();}catch{}}
  const authorization=authorizeReviewedExecution(packet,{requestId:id,proof,record,observation,executionEnabled:bridgeEnabled(),
    monitorEnabled,statusDer:read('release-status.der',512),statusPin:status.status_sha256,operatorPin:host.operator_sha256,
    monitorPin:host.monitor_sha256},{action:mode==='--inspect'?packet?.request?.action:action,
      planSha256:mode==='--inspect'?proof.plan_sha256:planSha256});
  if(mode==='--inspect'){
    const {record_snapshot,...result}=authorization;
    process.stdout.write(JSON.stringify({...result,state:'reviewed',execution_authorized:false})+'\n');return;
  }
  const result=await executeReviewedRequest({authorization,proof,preflight,store,enabled:bridgeEnabled,
    makeAdapter:authorizeChange=>previewHostAdapter({proof,composeSha256:host.compose_sha256,currentObservation,authorizeChange}),
    claim:a=>query("zev.host_claim_preview_release_execution('"+id+"'::uuid,'"+action+"',"+a.sequence+",'"+a.report_sha256+"')"),
    check:c=>query("zev.host_check_preview_release_execution('"+id+"'::uuid,'"+c.claim_id+"'::uuid)"),
    finish:(c,outcome)=>query("zev.host_finish_preview_release_execution('"+id+"'::uuid,'"+c.claim_id+"'::uuid,'"+outcome+"')")});
  process.stdout.write(JSON.stringify(result)+'\n');
}
try{await main();}catch{process.stderr.write('ZEV preview execution refused or unconfirmed. Reconcile the durable claim and local journal; never retry an uncertain effect. No production authorization.\n');process.exitCode=1;}
