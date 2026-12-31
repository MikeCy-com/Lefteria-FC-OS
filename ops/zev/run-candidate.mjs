#!/usr/bin/env node
// Trusted operator CLI. Run only on a dedicated, disposable engineering VM
// with an independently reviewed rootless Docker installation and offline image.
import {spawnSync} from 'node:child_process';
import {createHash,randomUUID} from 'node:crypto';
import {chmodSync,closeSync,lstatSync,openSync,readFileSync,readSync,realpathSync,rmSync,statSync,writeFileSync} from 'node:fs';
import {join,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {stagePatch,validateBundle} from './prepare-patch.mjs';

const fail=code=>{throw new Error(code);};
const imageId=v=>typeof v==='string'&&v.length===71&&v.startsWith('sha256:')&&!/[^0-9a-f]/.test(v.slice(7));
const maxArchive=1024*1024*1024;
const maxEntries=30000;
const profiles={
  backend:{
    roots:['backend','global.json','.gitattributes'],
    timeout:12*60*1000,
    commands:[
      'test -d /opt/zev-cache/nuget-feed',
      'dotnet restore backend/src/LefteriaFc.Api/LefteriaFc.Api.csproj --locked-mode --source /opt/zev-cache/nuget-feed',
      'dotnet restore backend/tests/LefteriaFc.PolicyChecks/LefteriaFc.PolicyChecks.csproj --locked-mode --source /opt/zev-cache/nuget-feed',
      'dotnet restore backend/tests/LefteriaFc.Identity.IntegrationTests/LefteriaFc.Identity.IntegrationTests.csproj --locked-mode --source /opt/zev-cache/nuget-feed',
      'dotnet build backend/src/LefteriaFc.Api/LefteriaFc.Api.csproj --no-restore --configuration Release',
      'dotnet build backend/tests/LefteriaFc.Identity.IntegrationTests/LefteriaFc.Identity.IntegrationTests.csproj --no-restore --configuration Release',
      'dotnet run --project backend/tests/LefteriaFc.PolicyChecks --configuration Release --no-restore'
    ]
  },
  frontend:{
    roots:['frontend','contracts','backend','native','wear','ops','scripts','tools','deploy','docs','.github','.nvmrc',
      '.env.example','.gitattributes','global.json','compose.yaml','compose.playerx.yaml','compose.playerx-studio.yaml','README.md','SECURITY.md','AGENTS.md'],
    timeout:15*60*1000,
    commands:[
      'test -d /opt/zev-cache/npm',
      'mkdir -p /work/.npm',
      'cp -R /opt/zev-cache/npm/. /work/.npm/',
      'npm ci --prefix tools/api-client --offline --cache /work/.npm --no-audit --no-fund',
      'cd /work/frontend',
      'npm ci --offline --cache /work/.npm --no-audit --no-fund',
      'npm run check',
      'npm test',
      'npm run build'
    ]
  }
};
export function profileFor(bundle){
  const b=validateBundle(bundle);
  return b.path.startsWith('backend/')?'backend':'frontend';
}

function gitEnv(){
  return {PATH:process.env.PATH??'/usr/bin:/bin',LANG:'C',LC_ALL:'C',
    GIT_CONFIG_NOSYSTEM:'1',GIT_CONFIG_GLOBAL:'/dev/null',GIT_OPTIONAL_LOCKS:'0',GIT_NO_REPLACE_OBJECTS:'1',
    GIT_NO_LAZY_FETCH:'1',GIT_TERMINAL_PROMPT:'0',GIT_PROTOCOL_FROM_USER:'0',
    GIT_CONFIG_COUNT:'1',GIT_CONFIG_KEY_0:'protocol.allow',GIT_CONFIG_VALUE_0:'never'};
}
function git(repo,args,maxBuffer=8*1024*1024){
  const r=spawnSync('git',['--no-pager','--literal-pathspecs','-C',repo,...args],{
    env:gitEnv(),encoding:null,timeout:60000,maxBuffer,stdio:['ignore','pipe','ignore']});
  if(r.error||r.status!==0)fail('snapshot_git_failed');
  return r.stdout;
}

export function inspectTree(raw,roots,target){
  const rows=new TextDecoder('utf-8',{fatal:true}).decode(raw).split('\0');
  if(rows.pop()!==''||rows.length===0||rows.length>maxEntries)fail('invalid_tree');
  let bytes=0;const seen=new Set(),entries=[];
  for(const row of rows){
    const m=/^(100644|100755) blob ([0-9a-f]{40}) +([0-9]+)\t(.+)$/.exec(row);
    if(!m)fail('unsupported_tree_entry'); // no links/submodules
    const path=m[4],size=Number(m[3]),parts=path.split('/');
    if(path.length>512||parts.some(s=>!s||s==='.'||s==='..'||s.toLowerCase()==='.git'||/[\x00-\x1f\x7f\\\p{Cf}]/u.test(s))||
      !roots.some(root=>path===root||path.startsWith(root+'/'))||seen.has(path)||
      !Number.isSafeInteger(size)||size<0||size>maxArchive)fail('unsafe_tree_entry');
    seen.add(path);bytes+=size;
    if(bytes>maxArchive)fail('snapshot_size');
    entries.push({path,mode:m[1],sha:m[2],size});
  }
  if(!seen.has(target))fail('target_missing');
  return {entries,bytes};
}

export function archiveCandidate(repo,b,profile,path){
  validateBundle(b);
  if(profile!==profileFor(b))fail('profile_mismatch');
  const roots=profiles[profile].roots;
  const {entries,bytes}=inspectTree(git(repo,['ls-tree','-r','-l','-z','--full-tree',b.head_sha,'--',...roots]),roots,b.path);
  // A tracked export-ignore/export-subst rule could remove or transform inputs.
  // Do not silently run a different snapshot.
  for(const entry of entries.filter(e=>e.path.endsWith('/.gitattributes')||e.path==='.gitattributes')){
    if(entry.size>65536||/\bexport-(ignore|subst)\b/i.test(git(repo,['cat-file','blob',entry.sha],65536).toString('utf8')))
      fail('unsupported_archive_attributes');
  }
  const available=roots.filter(root=>entries.some(e=>e.path===root||e.path.startsWith(root+'/')));
  git(repo,['archive','--format=tar','--output='+path,b.head_sha,'--',...available],65536);
  const stat=statSync(path);
  if(!stat.isFile()||stat.size<bytes||stat.size>maxArchive+64*1024*1024)fail('snapshot_archive_size');
  const h=createHash('sha256'),fd=openSync(path,'r'),buffer=Buffer.alloc(1024*1024);
  try{for(let n;(n=readSync(fd,buffer,0,buffer.length,null))>0;)h.update(buffer.subarray(0,n));}
  finally{closeSync(fd);}
  return {entryCount:entries.length,sourceBytes:bytes,archiveBytes:stat.size,archiveSha256:h.digest('hex')};
}

export function sandboxScript(profile){
  if(!Object.hasOwn(profiles,profile))fail('unknown_profile');
  return [
    'umask 077','cd /work','tar --no-same-owner --no-same-permissions -xf /inputs/source.tar -C /work',
    'test -f "$1" && test ! -L "$1"',
    'test "$(sha256sum "$1" | cut -d " " -f 1)" = "$2"',
    'test "$(sha256sum /inputs/candidate | cut -d " " -f 1)" = "$3"',
    'cp /inputs/candidate "$1"','test "$(sha256sum "$1" | cut -d " " -f 1)" = "$3"',
    ...profiles[profile].commands
  ].join('\n');
}

export function containerArgs({name,image,archivePath,candidatePath,profile,bundle,receipt}){
  const b=validateBundle(bundle);
  if(profile!==profileFor(b)||!imageId(image)||typeof name!=='string'||name.length!==46||!/^zev-candidate-[0-9a-f]{32}$/.test(name)||
    [archivePath,candidatePath].some(p=>typeof p!=='string'||!p.startsWith('/')||/[:,\r\n]/.test(p))||
    !receipt||receipt.path!==b.path||receipt.head_sha!==b.head_sha||receipt.check_id!==b.check_id||
    [receipt.base_sha256,receipt.candidate_sha256].some(s=>typeof s!=='string'||s.length!==64||/[^0-9a-f]/.test(s))||
    receipt.state!=='patch_applied_untested'||receipt.release_authorized!==false)fail('invalid_container_plan');
  return ['create','--name',name,'--label','org.lefteria.zev=isolated-candidate','--pull','never',
    '--network','none','--read-only','--cap-drop','ALL','--security-opt','no-new-privileges:true',
    '--user','65532:65532','--pids-limit','256','--memory','6g','--memory-swap','6g','--cpus','2',
    '--ipc','private','--cgroupns','private','--shm-size','64m','--ulimit','core=0:0','--no-healthcheck','--log-driver','none',
    '--tmpfs','/work:rw,exec,nosuid,nodev,size=4g,uid=65532,gid=65532,mode=0700',
    '--tmpfs','/tmp:rw,exec,nosuid,nodev,size=512m,uid=65532,gid=65532,mode=0700',
    '--mount','type=bind,source='+archivePath+',target=/inputs/source.tar,readonly',
    '--mount','type=bind,source='+candidatePath+',target=/inputs/candidate,readonly',
    '--env','HOME=/work','--env','TMPDIR=/tmp','--env','CI=true','--env','DOTNET_CLI_HOME=/work',
    '--env','DOTNET_CLI_TELEMETRY_OPTOUT=1','--env','DOTNET_NOLOGO=1','--env','NUGET_PACKAGES=/work/.nuget/packages',
    '--workdir','/work','--entrypoint','/bin/sh',image,'-eu','-c',sandboxScript(profile),'zev-profile',
    '/work/'+b.path,receipt.base_sha256,receipt.candidate_sha256];
}

export function validEngine(info){
  const opts=info?.SecurityOptions;
  return Array.isArray(opts)&&opts.some(s=>typeof s==='string'&&s.split(',').includes('name=rootless'))&&
    opts.some(s=>typeof s==='string'&&s.split(',').includes('name=seccomp')&&s.split(',').includes('profile=builtin'))&&
    String(info.CgroupVersion)==='2'&&info.CgroupDriver==='systemd'&&
    info.MemoryLimit===true&&info.SwapLimit===true&&info.CPUCfsQuota===true&&info.PidsLimit===true;
}

function localDocker(){
  if(process.platform!=='linux'||typeof process.getuid!=='function'||process.getuid()===0)fail('rootless_linux_required');
  const uid=process.getuid(),socket='/run/user/'+uid+'/docker.sock',st=lstatSync(socket);
  if(!st.isSocket()||st.uid!==uid)fail('trusted_local_rootless_socket_required');
  // No remote engine, inherited Docker context, environment credentials, or
  // production socket. The dedicated VM and operator-owned daemon are prerequisites.
  const env={PATH:process.env.PATH??'/usr/bin:/bin',LANG:'C',LC_ALL:'C',HOME:'/nonexistent',
    DOCKER_CONFIG:'/nonexistent',DOCKER_HOST:'unix://'+socket,XDG_RUNTIME_DIR:'/run/user/'+uid};
  return (args,timeout=20000,discard=false)=>spawnSync('docker',['--host','unix://'+socket,...args],{
    env,encoding:'utf8',timeout,maxBuffer:256*1024,stdio:['ignore',discard?'ignore':'pipe','ignore']});
}
export function assertIdleCandidateRunner(){
  const docker=localDocker();
  if(!validEngine(parse(docker(['info','--format','{{json .}}']),'engine_unavailable')))fail('engine_isolation_requirements');
  const existing=docker(['ps','--all','--quiet','--filter','label=org.lefteria.zev=isolated-candidate']);
  if(existing.error||existing.status!==0||existing.stdout.trim()!=='')fail('candidate_cleanup_requires_review');
}
function parse(result,code){
  if(result.error||result.status!==0)fail(code);
  try{return JSON.parse(result.stdout);}catch{fail(code);}
}

export function assessImage(image,metadata){
  // ID is supplied by the independent operator, not by the model or bundle.
  // Review its provenance, contents, cache and environment out of band.
  if(!imageId(image)||metadata?.Id!==image||metadata?.Os!=='linux'||
    Object.keys(metadata.Config?.Volumes??{}).length!==0||!metadata.Config)fail('unapproved_image_metadata');
}

export function classifyRun(start,inspect){
  if(start.error?.code==='ETIMEDOUT')return {state:'timed_out',exit_code:null};
  if(start.error||!inspect||inspect.Status!=='exited'||inspect.OOMKilled!==false||inspect.Error!==''||
    typeof inspect.ExitCode!=='number'||!Number.isInteger(inspect.ExitCode)||inspect.ExitCode<0||inspect.ExitCode>255)
    return {state:'unconfirmed',exit_code:null};
  if(inspect.ExitCode!==0)return {state:'profile_failed',exit_code:inspect.ExitCode};
  if(start.status!==0)return {state:'unconfirmed',exit_code:null};
  return {state:'profile_passed',exit_code:0};
}

export function runCandidate(localRepo,bundle,image){
  const b=validateBundle(bundle),profile=profileFor(b);
  if(!imageId(image))fail('immutable_local_image_id_required');
  const docker=localDocker();
  if(!validEngine(parse(docker(['info','--format','{{json .}}']),'engine_unavailable')))fail('engine_isolation_requirements');
  const imageMetadata=parse(docker(['image','inspect',image,'--format','{{json .}}']),'image_unavailable');
  assessImage(image,imageMetadata);
  const repo=realpathSync(localRepo),staged=stagePatch(repo,b);
  const root=staged.directory,archivePath=join(root,'source.tar'),candidatePath=join(root,'workspace',b.path);
  const name='zev-candidate-'+randomUUID().replaceAll('-','');
  let cleanupNeeded=false;
  try{
    const snapshot=archiveCandidate(repo,b,profile,archivePath);
    // Only the two input files are visible inside the container. Their parent
    // remains private on the host. Container UID is deliberately non-root.
    chmodSync(archivePath,0o444);chmodSync(candidatePath,0o444);
    const args=containerArgs({name,image,archivePath,candidatePath,profile,bundle:b,receipt:staged.receipt});
    cleanupNeeded=true;
    const created=docker(args,30000);
    if(created.error||created.status!==0)fail('container_creation_failed');
    const start=docker(['start','--attach',name],profiles[profile].timeout,true);
    const stateResult=docker(['inspect','--type','container','--format','{{json .State}}',name]);
    let state=null;
    try{state=parse(stateResult,'container_status_unavailable');}catch{/* do not assume success */}
    const outcome=classifyRun(start,state);
    const cleaned=docker(['rm','--force',name],30000);
    if(cleaned.error||cleaned.status!==0)fail('container_cleanup_unconfirmed');
    cleanupNeeded=false;
    const receipt={schema_version:1,head_sha:b.head_sha,check_id:b.check_id,path:b.path,profile,image_id:image,
      base_blob_sha:staged.receipt.base_blob_sha,candidate_blob_sha:staged.receipt.candidate_blob_sha,
      patch_sha256:staged.receipt.patch_sha256,source_entries:snapshot.entryCount,source_bytes:snapshot.sourceBytes,
      archive_bytes:snapshot.archiveBytes,archive_sha256:snapshot.archiveSha256,...outcome,container_removed:true,repository_modified:false,
      full_ci_verified:false,release_authorized:false};
    writeFileSync(join(root,'build-receipt.json'),JSON.stringify(receipt,null,2)+'\n',{flag:'wx',mode:0o600});
    rmSync(archivePath,{force:true});
    chmodSync(candidatePath,0o600);
    return {directory:root,receipt};
  }catch(e){
    if(cleanupNeeded){
      const cleaned=docker(['rm','--force',name],30000);
      if(cleaned.error||cleaned.status!==0){
        // Keep private inputs until operator confirms the container is gone.
        fail('cleanup_unconfirmed:'+name);
      }
    }
    rmSync(root,{recursive:true,force:true});throw e;
  }
}

function main(){
  if(process.argv.length!==6||process.argv[2]!=='--execute')fail('usage: node ops/zev/run-candidate.mjs --execute TRUSTED_CLONE BUNDLE_JSON TRUSTED_LOCAL_IMAGE_ID');
  const file=resolve(process.argv[4]),st=lstatSync(file);
  if(!st.isFile()||st.size<1||st.size>32768)fail('invalid_bundle_file');
  const bytes=readFileSync(file);
  if(bytes.length>32768)fail('invalid_bundle_file');
  const b=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(bytes));
  const result=runCandidate(process.argv[3],b,process.argv[5]);
  process.stdout.write(JSON.stringify(result)+'\n');
  if(result.receipt.state!=='profile_passed')process.exitCode=1;
}
if(process.argv[1]&&pathToFileURL(resolve(process.argv[1])).href===import.meta.url){
  try{main();}catch(e){
    const msg=e instanceof Error?e.message:'';
    process.stderr.write((/^cleanup_unconfirmed:zev-candidate-[0-9a-f]{32}$/.test(msg)?msg:'ZEV isolated profile refused or failed.')+' No release authorized.\n');
    process.exitCode=1;
  }
}
