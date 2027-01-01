#!/usr/bin/env node
// Trusted local operator review only. No automation, shell, deployment or write to host control files.
import {spawnSync} from 'node:child_process';
import {join} from 'node:path';
import {CONTROL,previewSchemaFrozen,protectedDirectory,readProtected} from './preview-host-adapter.mjs';
import {verifyPreviewReleasePlan,verifyReleaseObservation} from './release-control.mjs';
import {openPreviewReleaseJournal} from './release-journal.mjs';
import {reviewPreviewRequest} from './preview-release-review.mjs';
const role='lefteria_os_preview_zev_release_review',project='lefteria-os-preview',database='lefteria_os_preview';
const fail=()=>{throw new Error('preview_review_refused');};
const read=(name,max=16384)=>readProtected(join(CONTROL,name),max);
const decode=b=>new TextDecoder('utf-8',{fatal:true}).decode(b);
const json=name=>JSON.parse(decode(read(name)));
function enabled(name){try{return decode(read(name,32))==='enabled\n';}catch{return false;}}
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
const roleProof="current_user=session_user AND current_user='lefteria_os_preview_zev_release_review' AND current_database()='lefteria_os_preview' AND EXISTS(SELECT 1 FROM pg_roles r WHERE r.rolname=current_user AND r.rolcanlogin AND NOT(r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls) AND NOT EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid) AND NOT EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid) AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid)) AND NOT has_database_privilege(current_user,current_database(),'CREATE,TEMP') AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND has_schema_privilege(current_user,n.oid,'CREATE')) AND NOT EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND CASE WHEN c.relkind IN ('r','p','v','m','f') THEN has_table_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER') OR has_any_column_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,REFERENCES') WHEN c.relkind='S' THEN has_sequence_privilege(current_user,c.oid,'USAGE,SELECT,UPDATE') ELSE false END) AND has_schema_privilege(current_user,'zev','USAGE') AND has_function_privilege(current_user,'zev.host_read_preview_release_request(uuid)','EXECUTE') AND has_function_privilege(current_user,'zev.host_review_preview_release_request(uuid,bigint,text,boolean)','EXECUTE') AND NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef AND p.oid NOT IN ('zev.host_read_preview_release_request(uuid)'::regprocedure,'zev.host_review_preview_release_request(uuid,bigint,text,boolean)'::regprocedure) AND has_schema_privilege(current_user,n.oid,'USAGE') AND has_function_privilege(current_user,p.oid,'EXECUTE'))";
function query(expression){
  const password=decode(read('release-review-db-password',256)).trim();
  if(!/^[A-Za-z0-9_+=/-]{20,128}$/.test(password))fail();
  // Callers construct only the two fixed function expressions below from
  // validated UUID, safe integer, lowercase hex digest and fixed boolean.
  const sql="SELECT CASE WHEN ("+roleProof+") THEN ("+expression+")::text ELSE 'ZEV_ROLE_DENIED' END;\n";
  const output=docker(['exec','-i','--env','PGPASSWORD',dbIdentity(),'psql','-X','--no-password','-qAt',
    '--set=ON_ERROR_STOP=1','--host=127.0.0.1','--port=5432','--username='+role,'--dbname='+database,'--file=-'],{input:sql,password});
  if(!output||output==='ZEV_ROLE_DENIED'||output.length>32768)fail();
  return JSON.parse(output);
}
async function main(){
  const [mode,id]=process.argv.slice(2);
  if(process.argv.length!==4||!['--inspect','--accept','--decline'].includes(mode)||
    typeof id!=='string'||!/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(id)||
    id==='00000000-0000-0000-0000-000000000000')fail();
  protectedDirectory(CONTROL,true);
  if(!enabled('release-review-enabled'))fail();
  const host=json('host.json'),status=json('release-status-host.json');
  if(!host||Object.keys(host).sort().join(',')!=='compose_sha256,monitor_sha256,operator_sha256,schema_version'||
    host.schema_version!==1||!status||Object.keys(status).sort().join(',')!=='schema_version,status_sha256'||status.schema_version!==1||
    ![host.operator_sha256,host.monitor_sha256,status.status_sha256].every(x=>typeof x==='string'&&/^[0-9a-f]{64}$/.test(x))||
    new Set([host.operator_sha256,host.monitor_sha256,status.status_sha256]).size!==3)fail();
  const packet=query("zev.host_read_preview_release_request('"+id+"'::uuid)");
  const proof=verifyPreviewReleasePlan(json('plan.json'),read('operator.der',512),host.operator_sha256);
  const store=openPreviewReleaseJournal(),record=store.read(proof.plan.release_id);
  const monitorEnabled=enabled('monitor-enabled')&&previewSchemaFrozen(),executionEnabled=enabled('enabled')&&previewSchemaFrozen();
  let observation=null;
  if(monitorEnabled){
    try{observation=verifyReleaseObservation(proof,json('observation.json'),read('monitor.der',512),host.monitor_sha256);}
    catch{/* Unknown, not permission to deploy or roll back. */}
  }
  const result=reviewPreviewRequest(packet,{requestId:id,proof,record,observation,executionEnabled,monitorEnabled,
    statusDer:read('release-status.der',512),statusPin:status.status_sha256,operatorPin:host.operator_sha256,monitorPin:host.monitor_sha256});
  if(mode==='--inspect'){
    process.stdout.write(JSON.stringify({...result,state:'pending_review'})+'\n');return;
  }
  if(!enabled('release-review-enabled')||!enabled('enabled')||!previewSchemaFrozen())fail();
  const current=store.read(proof.plan.release_id);
  if(!current||current.revision!==result.revision||current.state!==record.state||
    JSON.stringify(current)!==JSON.stringify(record))fail();
  const resolved=query("zev.host_review_preview_release_request('"+id+"'::uuid,"+result.sequence+",'"+
    result.report_sha256+"',"+(mode==='--accept'?'true':'false')+")");
  if(resolved?.request_id!==id||resolved.state!==(mode==='--accept'?'reviewed':'declined'))fail();
  // This is an acknowledgment only. A separate local operator action and
  // all existing signed-plan/execution/preflight gates still apply.
  process.stdout.write(JSON.stringify({request_id:id,state:resolved.state,reviewed_sequence:result.sequence,reviewed_report_sha256:result.report_sha256,execution_authorized:false,production_authorized:false})+'\n');
}
try{await main();}catch{process.stderr.write('ZEV preview request review refused or unconfirmed; refresh request and host evidence. No release command issued.\n');process.exitCode=1;}
