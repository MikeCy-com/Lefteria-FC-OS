#!/usr/bin/env node
// Independently installed root-owned status reporter, NOT a host execution API.
import {spawnSync} from 'node:child_process';
import {closeSync,fsyncSync,lstatSync,mkdirSync,openSync,renameSync,rmdirSync,unlinkSync,writeFileSync} from 'node:fs';
import {randomUUID} from 'node:crypto';
import {join} from 'node:path';
import {CONTROL,previewSchemaFrozen,protectedDirectory,readProtected} from './preview-host-adapter.mjs';
import {verifyPreviewReleasePlan,verifyReleaseObservation} from './release-control.mjs';
import {openPreviewReleaseJournal} from './release-journal.mjs';
import {buildReleaseStatus,signReleaseStatus} from './preview-release-status.mjs';
const role='lefteria_os_preview_zev_release_status',project='lefteria-os-preview',database='lefteria_os_preview';
const fail=()=>{throw new Error('preview_status_refused');};
const read=(name,max=16384)=>readProtected(join(CONTROL,name),max);
const decode=b=>new TextDecoder('utf-8',{fatal:true}).decode(b);
const json=name=>JSON.parse(decode(read(name)));
function enabled(name){try{return decode(read(name,32))==='enabled\n';}catch{return false;}}
function exists(name){try{lstatSync(join(CONTROL,name));return true;}catch(e){if(e?.code==='ENOENT')return false;throw e;}}
function syncDir(){const fd=openSync(CONTROL,'r');try{fsyncSync(fd);}finally{closeSync(fd);}}
function atomic(name,value){
  const temp=join(CONTROL,'.status-'+randomUUID()+'.tmp'),fd=openSync(temp,'wx',0o600);let installed=false;
  try{
    try{writeFileSync(fd,JSON.stringify(value)+'\n');fsyncSync(fd);}finally{closeSync(fd);}
    renameSync(temp,join(CONTROL,name));installed=true;syncDir();
  }finally{if(!installed)unlinkSync(temp);}
}
function sequence(){
  if(!exists('release-status-sequence.json'))return 1;
  const v=json('release-status-sequence.json');
  if(!v||Object.keys(v).sort().join(',')!=='schema_version,sequence'||v.schema_version!==1||
    !Number.isSafeInteger(v.sequence)||v.sequence<1||v.sequence>=Number.MAX_SAFE_INTEGER)fail();
  return v.sequence+1;
}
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
const roleProof="current_user=session_user AND current_user='lefteria_os_preview_zev_release_status' AND current_database()='lefteria_os_preview' AND EXISTS(SELECT 1 FROM pg_roles r WHERE r.rolname=current_user AND r.rolcanlogin AND NOT(r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls) AND NOT EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid) AND NOT EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid) AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid)) AND NOT has_database_privilege(current_user,current_database(),'CREATE,TEMP') AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND has_schema_privilege(current_user,n.oid,'CREATE')) AND NOT EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND CASE WHEN c.relkind IN ('r','p','v','m','f') THEN has_table_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER') OR has_any_column_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,REFERENCES') WHEN c.relkind='S' THEN has_sequence_privilege(current_user,c.oid,'USAGE,SELECT,UPDATE') ELSE false END) AND has_schema_privilege(current_user,'zev','USAGE') AND has_function_privilege(current_user,'zev.publish_preview_release_status(text,text)','EXECUTE') AND NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef AND p.oid<>'zev.publish_preview_release_status(text,text)'::regprocedure AND has_schema_privilege(current_user,n.oid,'USAGE') AND has_function_privilege(current_user,p.oid,'EXECUTE'))";
function publish(envelope){
  const password=decode(read('release-status-db-password',256)).trim();
  if(!/^[A-Za-z0-9_+=/-]{20,128}$/.test(password))fail();
  const literal=value=>"convert_from(decode('"+Buffer.from(value,'utf8').toString('hex')+"','hex'),'UTF8')";
  const sql="SELECT CASE WHEN ("+roleProof+") THEN zev.publish_preview_release_status("+literal(envelope.payload)+","+
    literal(envelope.signature)+") ELSE false END;\n";
  const output=docker(['exec','-i','--env','PGPASSWORD',dbIdentity(),'psql','-X','--no-password','-qAt',
    '--set=ON_ERROR_STOP=1','--host=127.0.0.1','--port=5432','--username='+role,'--dbname='+database,'--file=-'],{input:sql,password});
  if(output!=='t')fail();
}
async function main(){
  if(process.argv.length!==3||process.argv[2]!=='--once')fail();
  protectedDirectory(CONTROL,true);
  if(!enabled('release-status-enabled'))fail();
  const lock=join(CONTROL,'.release-status.lock');mkdirSync(lock,{mode:0o700});
  try{
    const host=json('host.json'),status=json('release-status-host.json');
    if(!host||Object.keys(host).sort().join(',')!=='compose_sha256,monitor_sha256,operator_sha256,schema_version'||
      host.schema_version!==1||!status||Object.keys(status).sort().join(',')!=='schema_version,status_sha256'||status.schema_version!==1||
      ![host.operator_sha256,host.monitor_sha256,status.status_sha256].every(x=>typeof x==='string'&&/^[0-9a-f]{64}$/.test(x))||
      new Set([host.operator_sha256,host.monitor_sha256,status.status_sha256]).size!==3)fail();
    const proof=verifyPreviewReleasePlan(json('plan.json'),read('operator.der',512),host.operator_sha256);
    const store=openPreviewReleaseJournal(),record=store.read(proof.plan.release_id),monitorEnabled=enabled('monitor-enabled')&&previewSchemaFrozen();
    let observation=null;
    if(monitorEnabled){
      try{observation=verifyReleaseObservation(proof,json('observation.json'),read('monitor.der',512),host.monitor_sha256);}
      catch{/* No current verified observation. Do not invent health. */}
    }
    const seq=sequence(),report=buildReleaseStatus(proof,record,observation,{executionEnabled:enabled('enabled')&&previewSchemaFrozen(),monitorEnabled,sequence:seq});
    const key=read('release-status-key.pem',8192);let envelope;
    try{envelope=signReleaseStatus(report,key,status.status_sha256,host.operator_sha256,host.monitor_sha256);}
    finally{key.fill(0);}
    atomic('release-status-sequence.json',{schema_version:1,sequence:seq});
    if(!enabled('release-status-enabled'))fail();
    publish(envelope);
    process.stdout.write(JSON.stringify({environment:'preview',state:report.state,sequence:seq,production_authorized:false})+'\n');
  }finally{rmdirSync(lock);syncDir();}
}
try{await main();}catch{process.stderr.write('ZEV preview status report refused or unconfirmed; no release command issued.\n');process.exitCode=1;}
