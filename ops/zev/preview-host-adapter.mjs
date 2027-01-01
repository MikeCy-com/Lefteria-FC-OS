// Fixed local Hostinger preview adapter. Install only from independently reviewed
// tooling as root. No web endpoint, Docker socket mount, generic shell, arbitrary
// sudo dispatch, production path, migration, import or database/edge recreation.
import {spawnSync} from 'node:child_process';
import {createHash,randomUUID} from 'node:crypto';
import {closeSync,fsyncSync,lstatSync,openSync,readFileSync,renameSync,unlinkSync,writeFileSync} from 'node:fs';
import {dirname,join} from 'node:path';
import {setTimeout as delay} from 'node:timers/promises';
import {PREVIEW_TARGET,validatePreviewReleaseManifest} from './release-control.mjs';
import {links,assertWorkerCompose,assertWorkerLinks,parseWorkerPins} from './preview-worker-networks.mjs';

export const PREVIEW_ROOT='/srv/lefteria-os-preview';
export const CONTROL=PREVIEW_ROOT+'/release-control';
const COMPOSE=PREVIEW_ROOT+'/source/deploy/preview/compose.yaml',ENV=PREVIEW_ROOT+'/config/.env';
const REPO='https://github.com/MikeCy-com/Lefteria-FC-OS';
const SOURCE=/^[0-9a-f]{40}$/;
const IMAGE=/^sha256:[0-9a-f]{64}$/;
const ID=/^[0-9a-f]{64}$/;
const fail=code=>{throw new Error(code);};
const hash=b=>createHash('sha256').update(b).digest('hex');
const exact=(v,k)=>v!==null&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const equal=(a,b)=>a?.source_sha===b?.source_sha&&a?.images?.api===b?.images?.api&&a?.images?.web===b?.images?.web;
const sorted=v=>[...v].sort().join(',');
const empty=v=>v==null||(typeof v==='object'&&Object.keys(v).length===0);
const required=['PREVIEW_SOURCE_SHA','PREVIEW_API_IMAGE','PREVIEW_WEB_IMAGE'];
const pausedEnv=['WebPush__Enabled','LegacyMobileBridge__Enabled','SocialMeta__Enabled'];
const noProvider=['Twilio__AccountSid','Twilio__AuthToken','Twilio__FromNumber','WebPush__VapidPublicKey','WebPush__VapidPrivateKey',
  'SocialMeta__AppId','SocialMeta__AppSecret','SocialMeta__ConfigurationId','SocialMeta__CredentialKey'];

function parseEnv(text){
  if(typeof text!=='string'||text.length<1||text.length>65536||!text.endsWith('\n')||/[\r\0]/.test(text))fail('unsafe_preview_env');
  const values=Object.create(null),lines=text.slice(0,-1).split('\n');
  for(const line of lines){
    if(line===''||/^#[\x20-\x7e]*$/.test(line))continue;
    const match=/^(PREVIEW_[A-Z0-9_]+)=(?:'([^'\\\x00-\x1f\x7f]*)'|([A-Za-z0-9._:/@+,-]*))$/.exec(line);
    if(!match||Object.hasOwn(values,match[1]))fail('unsafe_preview_env');
    values[match[1]]=match[2]??match[3];
  }
  if(!required.every(k=>Object.hasOwn(values,k)))fail('preview_image_pins_missing');
  return {values,lines};
}
export function rewritePreviewEnv(text,from,to){
  const {values,lines}=parseEnv(text);
  if(!SOURCE.test(from?.source_sha??'')||!SOURCE.test(to?.source_sha??'')||
    ![from.images?.api,from.images?.web,to.images?.api,to.images?.web].every(v=>typeof v==='string'&&IMAGE.test(v))||
    !equal({source_sha:values.PREVIEW_SOURCE_SHA,images:{api:values.PREVIEW_API_IMAGE,web:values.PREVIEW_WEB_IMAGE}},from))
    fail('preview_env_not_current');
  const change={PREVIEW_SOURCE_SHA:to.source_sha,PREVIEW_API_IMAGE:to.images.api,PREVIEW_WEB_IMAGE:to.images.web};
  // Every unrelated byte (including all existing credentials, import pin,
  // bind addresses, network/provider flags, and gate hash) stays unchanged.
  return lines.map(line=>{const key=line.split('=',1)[0];return Object.hasOwn(change,key)?key+"='"+change[key]+"'":line;}).join('\n')+'\n';
}
export function assertPreviewImage(meta,expected,sha){
  if(meta?.Id!==expected||meta.Os!=='linux'||meta.Architecture!=='amd64'||
    meta.Config?.Labels?.['org.opencontainers.image.source']!==REPO||
    meta.Config?.Labels?.['org.opencontainers.image.revision']!==sha)fail('preview_image_provenance_mismatch');
}
function envMap(entries){
  if(!Array.isArray(entries)||entries.length>512)fail('invalid_runtime_env');
  const out=Object.create(null);
  for(const row of entries){
    if(typeof row!=='string'||!row.includes('='))fail('invalid_runtime_env');
    const i=row.indexOf('='),key=row.slice(0,i);
    if(Object.hasOwn(out,key))fail('ambiguous_runtime_env');out[key]=row.slice(i+1);
  }
  return out;
}
function assertOutboundPaused(values){
  if(!values||pausedEnv.some(k=>values[k]!=='false')||noProvider.some(k=>typeof values[k]!=='string'||values[k]!==''))fail('preview_provider_isolation_unconfirmed');
}
export function assertPreviewCompose(config,expected){
  if(config?.name!==PREVIEW_TARGET||!exact(config.services,['edge','api','web','postgres','migrate','import'])||
    config.networks?.app?.internal!==true||config.networks?.data?.internal!==true||
    config.networks.app.name!==PREVIEW_TARGET+'_app'||config.networks.data.name!==PREVIEW_TARGET+'_data')fail('preview_compose_identity_mismatch');
  // Select the topology only from the operator-pinned Compose configuration.
  // Never downgrade to the old detached checks based on missing live endpoints.
  const linked=!exact(config.networks,['app','data','public']);
  if(linked)assertWorkerCompose(config);
  for(const service of ['api','web']){
    const s=config.services[service],networks=service==='api'?['app','data',...(linked?links:[])]:['app'];
    if(s.image!==expected.images[service]||s.read_only!==true||s.privileged===true||s.build!=null||
      s.pull_policy!=='never'||!empty(s.ports)||s.network_mode!=null||sorted(Object.keys(s.networks??{}))!==sorted(networks)||
      !Array.isArray(s.cap_drop)||!s.cap_drop.includes('ALL'))fail('preview_compose_app_not_isolated');
  }
  if(!empty(config.services.postgres.ports)||config.services.api.environment?.Database__Name!=='lefteria_os_preview'||
    config.services.postgres.environment?.POSTGRES_DB!=='lefteria_os_preview')fail('preview_database_identity_mismatch');
  assertOutboundPaused(config.services.api.environment);
  return linked;
}
export function assertPreviewStack(rows,networks,expected,inventory){
  if(!Array.isArray(rows)||rows.length!==4||!Array.isArray(networks)||networks.length!==2+(inventory?links.length:0))
    fail('preview_stack_not_exact');
  const by=Object.create(null);
  for(const r of rows){
    const labels=r?.Config?.Labels,service=labels?.['com.docker.compose.service'];
    if(!ID.test(r?.Id??'')||labels?.['com.docker.compose.project']!==PREVIEW_TARGET||
      !['edge','postgres','api','web'].includes(service)||Object.hasOwn(by,service)||
      (service==='edge'||service==='postgres')&&r.State?.Running!==true)fail('preview_stack_not_exact');
    by[service]=r;
  }
  for(const service of ['api','web']){
    const r=by[service],expectedNetworks=service==='api'?[PREVIEW_TARGET+'_app',PREVIEW_TARGET+'_data',
      ...(inventory?links.map(k=>PREVIEW_TARGET+'_'+k):[])]:[PREVIEW_TARGET+'_app'];
    if(r.Image!==expected.images[service]||r.Config?.Labels?.['org.opencontainers.image.source']!==REPO||
      r.Config?.Labels?.['org.opencontainers.image.revision']!==expected.source_sha||r.HostConfig?.ReadonlyRootfs!==true||
      r.HostConfig?.Privileged===true||!empty(r.HostConfig?.PortBindings)||
      sorted(Object.keys(r.NetworkSettings?.Networks??{}))!==sorted(expectedNetworks)||
      !Array.isArray(r.Mounts)||r.Mounts.some(m=>!(m.Type==='tmpfs'&&m.Destination==='/tmp')&&
        !(m.Type==='volume'&&m.RW===false&&m.Destination==='/var/lib/lefteria/media')))
      fail('preview_running_app_mismatch');
  }
  if(!empty(by.postgres.HostConfig?.PortBindings)||envMap(by.postgres.Config?.Env).POSTGRES_DB!=='lefteria_os_preview'||
    sorted(Object.keys(by.postgres.NetworkSettings?.Networks??{}))!==PREVIEW_TARGET+'_data')fail('preview_database_identity_mismatch');
  const apiEnv=envMap(by.api.Config?.Env);
  assertOutboundPaused(apiEnv);
  const names=new Set();
  for(const n of networks){
    if(inventory&&links.some(k=>n?.Name===PREVIEW_TARGET+'_'+k))continue;
    const allowed=n?.Name===PREVIEW_TARGET+'_app'?[by.api.Id,by.web.Id,by.edge.Id]:
      n?.Name===PREVIEW_TARGET+'_data'?[by.api.Id,by.postgres.Id]:null;
    if(!allowed||names.has(n.Name)||n.Internal!==true||n.Labels?.['com.docker.compose.project']!==PREVIEW_TARGET||
      !Object.keys(n.Containers??{}).every(id=>allowed.includes(id)))fail('preview_private_network_mismatch');
    names.add(n.Name);
  }
  if(names.size!==2)fail('preview_private_network_mismatch');
  const workers=inventory?assertWorkerLinks(by,networks,apiEnv,inventory):null;
  return Object.freeze({edge:by.edge.Id,postgres:by.postgres.Id,api:by.api.Id,web:by.web.Id,workers});
}
function rootOnly(){
  if(process.platform!=='linux'||typeof process.getuid!=='function'||process.getuid()!==0)fail('preview_operator_required');
}
export function protectedDirectory(path,privateMode=false){
  rootOnly();
  if(typeof path!=='string'||!path.startsWith('/')||path.split('/').some(x=>x==='..'||x==='.'))fail('unsafe_preview_path');
  for(let p=path;;p=dirname(p)){
    const s=lstatSync(p);
    if(!s.isDirectory()||s.uid!==0||(s.mode&0o022)!==0||(p===path&&privateMode&&(s.mode&0o077)!==0))fail('unsafe_preview_directory');
    if(p==='/')break;
  }
}
export function readProtected(path,max,{privateMode=true}={}){
  protectedDirectory(dirname(path),privateMode);
  const stat=lstatSync(path);
  if(!stat.isFile()||stat.uid!==0||(stat.mode&(privateMode?0o077:0o022))!==0||stat.size<1||stat.size>max)fail('unsafe_preview_file');
  const b=readFileSync(path);if(b.length<1||b.length>max)fail('unsafe_preview_file');return b;
}
function decode(b){return new TextDecoder('utf-8',{fatal:true}).decode(b);}
function docker(args,timeout=30000,maxBuffer=1024*1024){
  const r=spawnSync('/usr/bin/docker',['--host','unix:///var/run/docker.sock',...args],{
    env:{PATH:'/usr/bin:/bin',HOME:'/root',LANG:'C',LC_ALL:'C'},cwd:PREVIEW_ROOT,encoding:'utf8',timeout,
    maxBuffer,stdio:['ignore','pipe','pipe']});
  if(r.error||r.status!==0)fail('preview_docker_operation_unconfirmed');
  return r.stdout;
}
function jsonDocker(args){return JSON.parse(docker(args));}
function compose(env,args,timeout){
  return docker(['compose','--project-name',PREVIEW_TARGET,'--project-directory',dirname(COMPOSE),
    '--env-file',env,'--file',COMPOSE,...args],timeout);
}
function inspectCompose(env,expected){
  // Include inactive tools in validation only. Never activate their profiles
  // during the application-only up operation.
  return assertPreviewCompose(JSON.parse(compose(env,['--profile','tools','config','--format','json'])),expected);
}
function readStack(expected,linked){
  const ids=docker(['ps','-a','--no-trunc','--filter','label=com.docker.compose.project='+PREVIEW_TARGET,
    '--format','{{.ID}}']).trim().split('\n');
  if(ids.length!==4||new Set(ids).size!==4||!ids.every(id=>ID.test(id)))fail('preview_stack_not_exact');
  const rows=jsonDocker(['container','inspect',...ids]);
  const names=[PREVIEW_TARGET+'_app',PREVIEW_TARGET+'_data'];
  let inventory;
  if(linked){
    const pins=parseWorkerPins(readProtected(join(CONTROL,'worker-pins.json'),4096));
    const ids=Object.values(pins.workers).map(v=>v.container_id);
    inventory={pins,workers:ids.length?jsonDocker(['container','inspect',...ids]):[]};
    names.push(...links.map(k=>PREVIEW_TARGET+'_'+k));
  }
  const identity=assertPreviewStack(rows,jsonDocker(['network','inspect',...names]),expected,inventory);
  return {rows,identity};
}
function inspectStack(expected,linked){return readStack(expected,linked).identity;}
function inspectImages(expected){
  for(const service of ['api','web']){
    const rows=jsonDocker(['image','inspect',expected.images[service]]);
    if(!Array.isArray(rows)||rows.length!==1)fail('preview_image_unavailable');
    assertPreviewImage(rows[0],expected.images[service],expected.source_sha);
  }
}
// Read-only monitor data. Never print raw Docker inspection, environment or SQL.
// pg_dump uses the existing dedicated preview DB owner socket, schema only;
// this is not a data backup, a grant attestation or permission to migrate.
export function previewSchemaDigest(text){
  if(typeof text!=='string'||text.length<1||text.length>32*1024*1024||!text.endsWith('\n')||
    !text.startsWith('--\n-- PostgreSQL database dump\n--\n')||/[\r\0]/.test(text))fail('preview_schema_dump_invalid');
  const rows=text.split('\n'),starts=[],ends=[];
  for(let i=0;i<rows.length;i++){
    if(/^\\restrict [A-Za-z0-9]+$/.test(rows[i]))starts.push(i);
    if(/^\\unrestrict [A-Za-z0-9]+$/.test(rows[i]))ends.push(i);
  }
  // PostgreSQL 18 emits a random psql restriction key. Exclude only the
  // matching outer header/trailer pair, not any other schema statement.
  if(starts.length||ends.length){
    if(starts.length!==1||ends.length!==1||starts[0]>12||ends[0]<rows.length-12||
      rows[starts[0]].slice('\\restrict '.length)!==rows[ends[0]].slice('\\unrestrict '.length))
      fail('preview_schema_dump_guard_invalid');
  }
  if(!rows.includes('-- PostgreSQL database dump complete'))fail('preview_schema_dump_incomplete');
  return hash(rows.filter((_,i)=>!starts.includes(i)&&!ends.includes(i)).join('\n'));
}
// Explicit operator maintenance exclusion: no DDL, schema restore, migration,
// import or grant change while the marker is present. The marker is not a
// PostgreSQL lock and does not prove that an unrelated root/DB owner complied.
export function previewSchemaFrozen(){
  try{return decode(readProtected(CONTROL+'/schema-freeze',32))==='frozen\n';}catch{return false;}
}
function schemaDump(postgres){
  if(typeof postgres!=='string'||!ID.test(postgres))fail('preview_schema_container_invalid');
  return docker(['exec',postgres,'pg_dump','--no-password','--schema-only',
    '--no-owner','--no-privileges','--lock-wait-timeout=5s','-U','lefteria_os_preview_owner','-d','lefteria_os_preview'],
    45000,32*1024*1024);
}
// The actual host mutation boundaries use this same synchronous guard.
// Injected functions are used only by the synthetic regression tests; the
// installed adapter supplies a fixed local pg_dump and a fixed operation.
function checkPreviewSchemaBoundary({schemaSha256,postgresId,readDump,confirm}){
  if(typeof schemaSha256!=='string'||!/^[0-9a-f]{64}$/.test(schemaSha256)||
    typeof postgresId!=='string'||!ID.test(postgresId)||typeof readDump!=='function'||
    typeof confirm!=='function'||confirm()!==true)fail('preview_schema_boundary_unconfirmed');
  if(previewSchemaDigest(readDump(postgresId))!==schemaSha256)fail('preview_schema_changed');
}
export function previewSchemaBoundary(input,effect){
  if(typeof effect!=='function')fail('preview_schema_boundary_unconfirmed');
  checkPreviewSchemaBoundary(input);
  if(input.confirm()!==true)fail('preview_schema_boundary_unconfirmed');
  return effect();
}
export async function previewAuthorizedSchemaBoundary(input,authorize,effect){
  if(typeof authorize!=='function'||typeof effect!=='function')fail('preview_schema_boundary_unconfirmed');
  checkPreviewSchemaBoundary(input);
  // A bounded pg_dump may take time. Revalidate the live claim/session after
  // the read, and immediately recheck local state before the actual effect.
  if(await authorize()!==true||input.confirm()!==true)fail('preview_schema_boundary_unconfirmed');
  return effect();
}
export function containerHealth(state){
  if(state?.Running===true&&state.Health?.Status==='healthy')return 'healthy';
  if(state?.Running===true&&state.Health?.Status==='unhealthy')return 'failed';
  if(state?.Running===false&&['exited','dead'].includes(state.Status))return 'failed';
  return 'unknown';
}
function verifyPinnedCompose(pin){
  if(typeof pin!=='string'||!/^[0-9a-f]{64}$/.test(pin)||
    hash(readProtected(COMPOSE,65536,{privateMode:false}))!==pin)fail('reviewed_preview_compose_changed');
}
export function readPreviewRuntime(expected,composeSha256){
  rootOnly();verifyPinnedCompose(composeSha256);
  if(!previewSchemaFrozen())fail('preview_schema_freeze_required');
  if(!Array.isArray(expected)||expected.length<1||expected.length>2||
    !expected.every(v=>SOURCE.test(v?.source_sha??'')&&IMAGE.test(v?.images?.api??'')&&IMAGE.test(v?.images?.web??'')))
    fail('preview_expected_release_invalid');
  const bytes=readProtected(ENV,65536),{values}=parseEnv(decode(bytes));
  const candidates=expected.filter(v=>equal(v,{source_sha:values.PREVIEW_SOURCE_SHA,images:{
    api:values.PREVIEW_API_IMAGE,web:values.PREVIEW_WEB_IMAGE}}));
  if(candidates.length!==1||typeof values.PREVIEW_HOST!=='string'||!/^[a-z0-9.-]{3,253}$/.test(values.PREVIEW_HOST))
    fail('preview_runtime_release_unknown');
  const release=candidates[0];
  const linked=inspectCompose(ENV,release);
  inspectImages(release);
  const stack=readStack(release,linked);
  const schema=previewSchemaDigest(schemaDump(stack.identity.postgres));
  if(release.schema_sha256!==undefined&&schema!==release.schema_sha256)fail('preview_schema_changed');
  const health=Object.fromEntries(stack.rows.filter(r=>['api','web'].includes(r.Config.Labels['com.docker.compose.service']))
    .map(r=>[r.Config.Labels['com.docker.compose.service'],containerHealth(r.State)]));
  const snapshot=Object.freeze({release_id:release.release_id,source_sha:release.source_sha,images:Object.freeze({...release.images}),
    schema_sha256:schema,origin:'https://'+values.PREVIEW_HOST+':8443',environment_sha256:hash(bytes),
    identity:stack.identity,health:Object.freeze(health)});
  recheckPreviewIdentity(snapshot,composeSha256);
  return snapshot;
}
function recheckPreviewIdentity(snapshot,composeSha256){
  verifyPinnedCompose(composeSha256);
  if(!previewSchemaFrozen())fail('preview_schema_freeze_required');
  if(hash(readProtected(ENV,65536))!==snapshot.environment_sha256)fail('preview_runtime_changed');
  const latest=readStack(snapshot,snapshot.identity.workers!==null);
  if(Object.keys(snapshot.identity).some(k=>snapshot.identity[k]!==latest.identity[k]))fail('preview_runtime_changed');
  return latest;
}
export function recheckPreviewRuntime(snapshot,composeSha256){
  const before=recheckPreviewIdentity(snapshot,composeSha256);
  const after=previewSchemaBoundary({schemaSha256:snapshot.schema_sha256,postgresId:before.identity.postgres,
    readDump:schemaDump,confirm:()=>{recheckPreviewIdentity(snapshot,composeSha256);return true;}},
    ()=>recheckPreviewIdentity(snapshot,composeSha256));
  const health=rows=>Object.fromEntries(rows.filter(r=>['api','web'].includes(r.Config.Labels['com.docker.compose.service']))
    .map(r=>[r.Config.Labels['com.docker.compose.service'],containerHealth(r.State)]));
  const first=health(before.rows),last=health(after.rows);
  return Object.freeze(Object.fromEntries(['api','web'].map(k=>[k,first[k]===last[k]?last[k]:'unknown'])));
}

function syncDirectory(path){const fd=openSync(path,'r');try{fsyncSync(fd);}finally{closeSync(fd);}}
function enabled(){
  try{return decode(readProtected(CONTROL+'/enabled',32))==='enabled\n';}catch{return false;}
}
export function previewHostAdapter({proof,composeSha256,currentObservation,authorizeChange=async()=>true}){
  rootOnly();
  const p=proof?.plan;
  if(p?.environment!=='preview'||p.target_id!==PREVIEW_TARGET||typeof currentObservation!=='function'||
    typeof composeSha256!=='string'||!/^[0-9a-f]{64}$/.test(composeSha256)||typeof authorizeChange!=='function')fail('isolated_preview_plan_required');
  function verifyCompose(){
    if(hash(readProtected(COMPOSE,65536,{privateMode:false}))!==composeSha256)fail('reviewed_preview_compose_changed');
  }
  function manifest(v){
    const bytes=readProtected(join(PREVIEW_ROOT,'bundles',v.source_sha,'manifest.json'),32768);
    if(v===p&&hash(bytes)!==p.artifact_evidence_sha256)fail('preview_manifest_not_approved');
    validatePreviewReleaseManifest(bytes,v);
  }
  async function apply(from,to,requested,id){
    if(!enabled()||!previewSchemaFrozen()||id!==p.release_id||requested?.environment!=='preview'||requested.target_id!==PREVIEW_TARGET||
      requested.release_id!==to.release_id||requested.schema_sha256!==to.schema_sha256||requested.migration_mode!=='none'||
      !equal(requested,to)||!SOURCE.test(from.source_sha)||!SOURCE.test(to.source_sha)||!SOURCE.test(p.source_sha))
      fail('preview_application_operation_refused');
    verifyCompose();manifest(from);manifest(to);inspectImages(from);inspectImages(to);
    const linked=inspectCompose(ENV,from);
    const before=inspectStack(from,linked),original=readProtected(ENV,65536);
    const updated=rewritePreviewEnv(decode(original),from,to);
    const temporary=join(dirname(ENV),'.zev-app-release-'+randomUUID()+'.env');
    const fd=openSync(temporary,'wx',0o600);let installed=false;
    try{
      try{writeFileSync(fd,updated,'utf8');fsyncSync(fd);}finally{closeSync(fd);}
      if(inspectCompose(temporary,to)!==linked)fail('preview_topology_changed');
      verifyCompose();
      const latest=inspectStack(from,linked);
      if(!enabled()||Object.keys(before).some(k=>before[k]!==latest[k])||
        !readProtected(ENV,65536).equals(original))fail('preview_state_changed');
      if(await authorizeChange()!==true||!enabled()||
        Date.now()>=Date.parse(to===p?p.expires_at:p.rollback_until)||
        !readProtected(ENV,65536).equals(original))fail('preview_execution_authority_changed');
      const stillCurrent=expectedEnv=>{
        verifyCompose();
        const stack=inspectStack(from,linked);
        return enabled()&&previewSchemaFrozen()&&Date.now()<Date.parse(to===p?p.expires_at:p.rollback_until)&&
          Object.keys(before).every(k=>before[k]===stack[k])&&readProtected(ENV,65536).equals(expectedEnv);
      };
      // Persist pins only after a fresh schema-only digest at the actual
      // write boundary. A separately managed schema/grant freeze is mandatory;
      // the digest is not atomic with Docker or arbitrary PostgreSQL DDL.
      await previewAuthorizedSchemaBoundary({schemaSha256:from.schema_sha256,postgresId:before.postgres,
        readDump:schemaDump,confirm:()=>stillCurrent(original)},authorizeChange,()=>{
        renameSync(temporary,ENV);installed=true;syncDirectory(dirname(ENV));
      });
      // Any failure after pin persistence is ambiguous: no silent retry/reset.
      if(await authorizeChange()!==true||!enabled()||Date.now()>=Date.parse(to===p?p.expires_at:p.rollback_until))
        fail('preview_execution_disabled_after_intent');
      await previewAuthorizedSchemaBoundary({schemaSha256:to.schema_sha256,postgresId:before.postgres,
        readDump:schemaDump,confirm:()=>stillCurrent(Buffer.from(updated,'utf8'))},authorizeChange,()=>
        compose(ENV,['up','-d','--no-deps','--no-build','--pull','never','--force-recreate','api','web'],180000));
      const after=inspectStack(to,linked);
      if(after.edge!==before.edge||after.postgres!==before.postgres||after.workers!==before.workers)fail('preview_nonapp_container_changed');
    }finally{if(!installed)unlinkSync(temporary);}
  }
  return Object.freeze({
    enabled:async()=>enabled()&&previewSchemaFrozen(),currentObservation,
    deployApplications:async(target,id)=>apply(p.previous,p,target,id),
    pauseExecution:async(requested,id)=>{
      if(id!==p.release_id||requested?.environment!=='preview'||requested.target_id!==PREVIEW_TARGET||
        requested.release_id!==p.release_id||!equal(requested,p)||!enabled()||await authorizeChange()!==true||
        Date.now()>=Date.parse(p.rollback_until)||!enabled())fail('preview_pause_refused');
      // Remove only the fixed root-owned execution enable file; never alter
      // provider state or stop containers, and never write an enable file.
      unlinkSync(CONTROL+'/enabled');syncDirectory(CONTROL);
      if(enabled())fail('preview_pause_unconfirmed');
    },
    pauseOutbound:async(target,id)=>{
      if(id!==p.release_id||target?.release_id!==p.release_id||!equal(target,p)||!enabled())fail('preview_pause_refused');
      verifyCompose();inspectStack(p,inspectCompose(ENV,p));
      // The preview has no provider egress to enable or disable. Require a
      // genuinely newer independently signed observation, not a fabricated ACK.
      const prior=await currentObservation(proof),deadline=Date.now()+55000;
      if(prior?.data?.outbound!=='paused')fail('preview_outbound_not_paused');
      while(Date.now()<deadline){
        if(!enabled())fail('preview_execution_disabled');
        await delay(1000);
        const next=await currentObservation(proof);
        if(next?.data?.outbound==='paused'&&next.data.sequence>prior.data.sequence&&
          Date.parse(next.data.observed_at)>Date.parse(prior.data.observed_at))return;
      }
      fail('preview_pause_observation_unconfirmed');
    },
    rollbackApplications:async(target,id)=>apply(p,p.previous,target,id)
  });
}
