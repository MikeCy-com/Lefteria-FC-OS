#!/usr/bin/env node
// Fixed installed preview host: actual retained artifact -> separately signed
// observation -> opt-in scoped append-only publisher. No release actions.
import {spawnSync} from 'node:child_process';
import {join,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {CONTROL,PREVIEW_ROOT,protectedDirectory,readProtected} from './preview-host-adapter.mjs';
import {parseCanonicalJSON} from './source-evidence.mjs';
import {observeNativeEvidence} from './native-evidence-observation.mjs';
const role='lefteria_os_preview_zev_cycle_lineage',project='lefteria-os-preview',database='lefteria_os_preview';
const fail=()=>{throw new Error('native_observation_host_refused');};
const read=(name,max=16384)=>readProtected(join(CONTROL,name),max);
const decode=b=>new TextDecoder('utf-8',{fatal:true}).decode(b);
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
const publisherRole='lefteria_os_preview_zev_native_evidence';
const publisherProof=roleProof.replaceAll(role,publisherRole).replaceAll('zev.cycle_lineage_packet(uuid,integer)','zev.publish_native_evidence(text,text)');
function query(expression,publish=false){
  const identity=publish?publisherRole:role,proof=publish?publisherProof:roleProof;
  const password=decode(read(publish?'native-evidence-db-password':'cycle-lineage-db-password',256)).trim();
  if(!/^[A-Za-z0-9_+=/-]{20,128}$/.test(password))fail();
  // Caller constructs only the fixed read function below from
  // validated UUID, safe integer, lowercase hex digest and fixed boolean.
  const sql="SET statement_timeout=5000; SET TimeZone='UTC';\nSELECT CASE WHEN ("+proof+") THEN ("+expression+")::text ELSE 'ZEV_ROLE_DENIED' END;\n";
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
  const enabled=()=>decode(read('native-evidence-enabled',32))==='enabled\n';
  if(!enabled())fail();
  const configBytes=read('native-evidence-host.json'),config=parseCanonicalJSON(configBytes,16384);
  if(!config||Object.keys(config).sort().join(',')!=='observation_sha256,schema_version'||config.schema_version!==1||
    typeof config.observation_sha256!=='string'||!/^[0-9a-f]{64}$/.test(config.observation_sha256))fail();
  const directory=join(CONTROL,'native-evidence',id,'r'+revision),repo=join(PREVIEW_ROOT,'native-evidence','source');
  protectedDirectory(directory,true);protectedDirectory(repo);
  const file=(name,max)=>readProtected(join(directory,name),max);
  const json=(name,max)=>parseCanonicalJSON(file(name,max),max);
  const readDossier=()=>{
    const packet=query("zev.cycle_lineage_packet('"+id+"'::uuid,"+revision+")");
    if(packet?.cycle_id!==id||packet?.revision!==Number(revision))fail();
    return packet;
  };
  const readEvidence=()=>({sourceEvidence:{repo,context:json('source-context.json',16384),handoff:json('handoff.json',65536),
    buildReceiptBytes:file('build-receipt.json',32768),buildAttestationBytes:file('build-attestation.json',32768),
    buildPublicKeyDer:file('build-public.der',512),packetBytes:file('source-evidence.json',65536),
    evidencePublicKeyDer:file('source-public.der',512)},context:json('native-context.json',16384),
    packetBytes:file('native-evidence.json',32768),artifactBytes:file('package.a',1048576),buildPublicKeyDer:file('native-public.der',512)});
  const signed=await observeNativeEvidence({readDossier,readEvidence,signingKeyPath:join(CONTROL,'native-evidence-key.pem'),
    signerSha256:config.observation_sha256});
  if(!enabled()||!configBytes.equals(read('native-evidence-host.json')))fail();
  if(mode==='--publish'){
    const literal=value=>"convert_from(decode('"+Buffer.from(value,'utf8').toString('hex')+"','hex'),'UTF8')";
    if(query('zev.publish_native_evidence('+literal(signed.envelope.payload)+','+literal(signed.envelope.signature)+')',true)!==true)fail();
  }
  process.stdout.write(JSON.stringify({report_id:signed.report.report_id,cycle_id:id,revision:Number(revision),
    observed_at:signed.report.observed_at,valid_until:signed.report.valid_until,published:mode==='--publish',
    artifact_provenance_verified:true,compiled_semantics_verified:false,release_authorized:false})+'\n');
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{await main();}catch{
    process.stderr.write('ZEV native observation refused or unavailable. No release authorized.\n');process.exitCode=1;
  }
}
