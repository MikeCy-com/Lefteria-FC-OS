#!/usr/bin/env node
// Trusted installed preview host inspector. Read-only inspection; separate opt-in append-only report publication.
// No release execution, review acceptance, GitHub writes, timer or enable changes.
import {spawnSync} from 'node:child_process';
import {join} from 'node:path';
import {CONTROL,previewSchemaFrozen,PREVIEW_ROOT,protectedDirectory,readProtected} from './preview-host-adapter.mjs';
import {openPreviewReleaseJournal} from './release-journal.mjs';
import {verifyPreviewReleasePlan} from './release-control.mjs';
import {inspectCycleLineage} from './cycle-lineage.mjs';
import {signCycleHistory} from './cycle-history.mjs';
const role='lefteria_os_preview_zev_cycle_lineage',project='lefteria-os-preview',database='lefteria_os_preview';
const fail=()=>{throw new Error('cycle_lineage_refused');};
const read=(name,max=16384)=>readProtected(join(CONTROL,name),max);
const decode=b=>new TextDecoder('utf-8',{fatal:true}).decode(b);
const json=name=>JSON.parse(decode(read(name)));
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
const roleProof="current_user=session_user AND current_user='lefteria_os_preview_zev_cycle_lineage' AND current_database()='lefteria_os_preview' AND EXISTS(SELECT 1 FROM pg_roles r WHERE r.rolname=current_user AND r.rolcanlogin AND NOT(r.rolsuper OR r.rolinherit OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls) AND NOT EXISTS(SELECT 1 FROM pg_auth_members m WHERE m.member=r.oid) AND NOT EXISTS(SELECT 1 FROM pg_database d WHERE d.datdba=r.oid) AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspowner=r.oid)) AND NOT has_database_privilege(current_user,current_database(),'CREATE,TEMP') AND NOT EXISTS(SELECT 1 FROM pg_namespace n WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND has_schema_privilege(current_user,n.oid,'CREATE')) AND NOT EXISTS(SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND CASE WHEN c.relkind IN ('r','p','v','m','f') THEN has_table_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER') OR has_any_column_privilege(current_user,c.oid,'SELECT,INSERT,UPDATE,REFERENCES') WHEN c.relkind='S' THEN has_sequence_privilege(current_user,c.oid,'USAGE,SELECT,UPDATE') ELSE false END) AND has_schema_privilege(current_user,'zev','USAGE') AND has_function_privilege(current_user,'zev.cycle_lineage_packet(uuid,integer)','EXECUTE') AND NOT EXISTS(SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE n.nspname !~ '^pg_' AND n.nspname<>'information_schema' AND p.prosecdef AND p.oid NOT IN ('zev.cycle_lineage_packet(uuid,integer)'::regprocedure) AND has_schema_privilege(current_user,n.oid,'USAGE') AND has_function_privilege(current_user,p.oid,'EXECUTE'))";
const publisherRole='lefteria_os_preview_zev_cycle_history';
const publisherProof=roleProof.replaceAll(role,publisherRole).replaceAll('zev.cycle_lineage_packet(uuid,integer)','zev.publish_cycle_history(text,text)');
function query(expression,publish=false){
  const identity=publish?publisherRole:role,proof=publish?publisherProof:roleProof;
  const password=decode(read(publish?'cycle-history-db-password':'cycle-lineage-db-password',256)).trim();
  if(!/^[A-Za-z0-9_+=/-]{20,128}$/.test(password))fail();
  // Caller constructs only the fixed read function below from
  // validated UUID, safe integer, lowercase hex digest and fixed boolean.
  const sql="SET statement_timeout=5000;\nSELECT CASE WHEN ("+proof+") THEN ("+expression+")::text ELSE 'ZEV_ROLE_DENIED' END;\n";
  const output=docker(['exec','-i','--env','PGPASSWORD',dbIdentity(),'psql','-X','--no-password','-qAt',
    '--set=ON_ERROR_STOP=1','--host=127.0.0.1','--port=5432','--username='+identity,'--dbname='+database,'--file=-'],{input:sql,password});
  if(!output||output==='ZEV_ROLE_DENIED'||output.length>32768)fail();
  return JSON.parse(output);
}
async function main(){
  const [mode,id,revision]=process.argv.slice(2);
  if(process.argv.length!==5||!['--inspect','--publish'].includes(mode)||!/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(id??'')||
    id==='00000000-0000-0000-0000-000000000000'||!['2','5'].includes(revision))fail();
  protectedDirectory(CONTROL,true);
  if(decode(read('cycle-lineage-enabled',32))!=='enabled\n'||
    (mode==='--publish'&&decode(read('cycle-history-enabled',32))!=='enabled\n'))fail();
  const host=json('host.json'),config=json('cycle-lineage-host.json');
  if(!host||Object.keys(host).sort().join(',')!=='compose_sha256,monitor_sha256,operator_sha256,schema_version'||
    host.schema_version!==1||!config||Object.keys(config).sort().join(',')!=='reviewer_id,runner_sha256,schema_version'||
    config.schema_version!==1||!Number.isSafeInteger(config.reviewer_id)||config.reviewer_id<1||
    ![host.operator_sha256,host.monitor_sha256,config.runner_sha256].every(x=>typeof x==='string'&&/^[0-9a-f]{64}$/.test(x))||
    new Set([host.operator_sha256,host.monitor_sha256,config.runner_sha256]).size!==3)fail();
  const token=decode(read('github-read-token',1024)).trim();
  if(!/^github_pat_[A-Za-z0-9_]+$/.test(token))fail();
  const releaseEnvelope=json('plan.json'),operatorDer=read('operator.der',512);
  const proof=verifyPreviewReleasePlan(releaseEnvelope,operatorDer,host.operator_sha256);
  const manifestBytes=readProtected(join(PREVIEW_ROOT,'bundles',proof.plan.source_sha,'manifest.json'),32768);
  const store=openPreviewReleaseJournal();
  const readPacket=()=>query("zev.cycle_lineage_packet('"+id+"'::uuid,"+revision+")");
  const packet=readPacket();
  if(packet?.cycle_id!==id||packet?.revision!==Number(revision))fail();
  const report=await inspectCycleLineage({packet,runnerDer:read('cycle-runner.der',512),runnerPin:config.runner_sha256,
    reviewerId:config.reviewer_id,releaseEnvelope,operatorDer,operatorPin:host.operator_sha256,monitorDer:read('monitor.der',512),
    monitorPin:host.monitor_sha256,observationEnvelope:()=>{
      try{if(previewSchemaFrozen()&&decode(read('monitor-enabled',32))==='enabled\n')return json('observation.json');}catch{}
      return null;
    },manifestBytes,readRecord:id=>store.read(id),readPacket,token});
  if(mode==='--publish'){
    // Sign only the result of this invocation, using a distinct host key.
    // The scoped SQL publisher rechecks the live cycle/revision/dossier.
    if(decode(read('cycle-history-enabled',32))!=='enabled\n')fail();
    const history=json('cycle-history-host.json'),status=json('release-status-host.json');
    if(!history||Object.keys(history).sort().join(',')!=='history_sha256,schema_version'||history.schema_version!==1||
      !status||Object.keys(status).sort().join(',')!=='schema_version,status_sha256'||status.schema_version!==1)fail();
    const keyBytes=read('cycle-history-key.pem',8192);
    let signed;
    try{signed=signCycleHistory({report,packet,keyBytes,historyPin:history.history_sha256,runnerPin:config.runner_sha256,
      operatorPin:host.operator_sha256,monitorPin:host.monitor_sha256,statusPin:status.status_sha256});}
    finally{keyBytes.fill(0);}
    const literal=value=>"convert_from(decode('"+Buffer.from(value,'utf8').toString('hex')+"','hex'),'UTF8')";
    if(decode(read('cycle-history-enabled',32))!=='enabled\n'||query("zev.publish_cycle_history("+
      literal(signed.envelope.payload)+","+literal(signed.envelope.signature)+")",true)!==true)fail();
    process.stdout.write(JSON.stringify({report_id:signed.row.report_id,state:signed.row.state,published:true,production_authorized:false})+'\n');
  }else process.stdout.write(JSON.stringify(report)+'\n');
  if(report.state!=='verified_preview')process.exitCode=1;
}
try{await main();}catch{process.stderr.write('ZEV cycle lineage inspection refused or unavailable. No release authorized.\n');process.exitCode=1;}
