import test from 'node:test';
import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {mkdtempSync,mkdirSync,readFileSync,rmSync,symlinkSync,writeFileSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {archiveCandidate,assessImage,classifyRun,containerArgs,inspectTree,profileFor,sandboxScript,validEngine} from '../../ops/zev/run-candidate.mjs';

const path='backend/src/Foo.cs',sha='a'.repeat(40),image='sha256:'+'b'.repeat(64),digest='c'.repeat(64);
const fixture=(extra={})=>({schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:sha,check_id:'2',path,
  start_line:2,original_lines:['old'],replacement_lines:['new'],error_codes:['CS0712'],...extra});
const line=(path=fixture().path,size=4,mode='100644',type='blob')=>mode+' '+type+' '+sha+' '+size+'\t'+path+'\0';
const receipt={path,head_sha:sha,check_id:'2',base_sha256:digest,candidate_sha256:'d'.repeat(64),state:'patch_applied_untested',release_authorized:false};
const plan={name:'zev-candidate-'+'e'.repeat(32),image,archivePath:'/tmp/zev/source.tar',candidatePath:'/tmp/zev/candidate',profile:'backend',bundle:fixture(),receipt};

test('fixed profiles derive only from allowed changed file and cannot accept caller commands',()=>{
  assert.equal(profileFor(fixture()),'backend');
  assert.equal(profileFor(fixture({path:'frontend/src/Foo.ts',error_codes:['TS2322']})),'frontend');
  assert.match(sandboxScript('backend'),/dotnet build backend\/src\/LefteriaFc.Api/);
  assert.match(sandboxScript('backend'),/dotnet run --project backend\/tests\/LefteriaFc.PolicyChecks/);
  assert.match(sandboxScript('frontend'),/npm ci --offline/);
  assert.match(sandboxScript('frontend'),/npm test/);
  assert.match(sandboxScript('frontend'),/npm run build/);
  assert.throws(()=>sandboxScript('arbitrary'),/unknown_profile/);
  assert.throws(()=>containerArgs({...plan,profile:'frontend'}),/invalid_container_plan/);
  assert.throws(()=>containerArgs({...plan,image:'node:latest'}),/invalid_container_plan/);
});

test('tree preflight rejects links, special modes, duplicate paths and unsafe or oversized snapshots',()=>{
  const roots=['backend','global.json'];
  const good=inspectTree(Buffer.from(line()+line('global.json',8)),roots,path);
  assert.equal(good.bytes,12);assert.equal(good.entries.length,2);
  for(const raw of [line(path,4,'120000'),line(path,4,'160000','commit'),line('backend/../Foo.cs'),line('backend/.Git/config'),
    line('backend//Foo.cs'),line('backend/src/Foo.cs\nx'),line('backend/src/Foo.cs\\x'),line('frontend/src/Foo.ts'),
    line()+line(),line(path,1024*1024*1024+1),line('backend/Other.cs'),line().slice(0,-1)]){
    assert.throws(()=>inspectTree(Buffer.from(raw),roots,path));
  }
});

test('container command has bounded offline execution, non-root and read-only input mounts',()=>{
  const args=containerArgs(plan);
  const has=(flag,value)=>assert.equal(args[args.indexOf(flag)+1],value,flag);
  assert.equal(args[0],'create');
  has('--network','none');has('--pull','never');has('--user','65532:65532');
  has('--cap-drop','ALL');has('--security-opt','no-new-privileges:true');
  has('--memory','6g');has('--memory-swap','6g');has('--pids-limit','256');has('--cpus','2');
  has('--entrypoint','/bin/sh');has('--cgroupns','private');has('--log-driver','none');
  assert.ok(args.includes('--read-only'));assert.ok(!args.includes('--privileged'));
  assert.ok(!args.includes('--publish'));assert.ok(!args.includes('--env-file'));
  const mounts=args.flatMap((x,i)=>x==='--mount'?[args[i+1]]:[]);
  assert.deepEqual(mounts,[
    'type=bind,source=/tmp/zev/source.tar,target=/inputs/source.tar,readonly',
    'type=bind,source=/tmp/zev/candidate,target=/inputs/candidate,readonly']);
  assert.deepEqual(args.slice(-3),['/work/'+path,digest,'d'.repeat(64)]);
  for(const bad of [{...plan,archivePath:'/tmp/a,readonly=false'},{...plan,name:'other'},
    {...plan,receipt:{...receipt,release_authorized:true}},{...plan,receipt:{...receipt,head_sha:'f'.repeat(40)}}])
    assert.throws(()=>containerArgs(bad),/invalid_container_plan/);
});

test('runner refuses non-rootless or unbounded engines and mutable or volume-bearing images',()=>{
  const info={SecurityOptions:['name=rootless','name=seccomp,profile=builtin'],CgroupVersion:'2',CgroupDriver:'systemd',
    MemoryLimit:true,SwapLimit:true,CPUCfsQuota:true,PidsLimit:true};
  assert.equal(validEngine(info),true);
  for(const bad of [{...info,SecurityOptions:['name=seccomp']},{...info,SecurityOptions:['name=rootless']},{...info,SecurityOptions:['name=rootless','name=seccomp,profile=unconfined']},
    {...info,CgroupVersion:'1'},{...info,CgroupDriver:'none'},{...info,MemoryLimit:false},{...info,SwapLimit:false},
    {...info,CPUCfsQuota:false},{...info,PidsLimit:false}])assert.equal(validEngine(bad),false);
  assert.doesNotThrow(()=>assessImage(image,{Id:image,Os:'linux',Config:{Volumes:null}}));
  for(const meta of [{Id:'sha256:'+'d'.repeat(64),Os:'linux',Config:{}},{Id:image,Os:'windows',Config:{}},
    {Id:image,Os:'linux',Config:{Volumes:{'/data':{}}}},{Id:image,Os:'linux'}])
    assert.throws(()=>assessImage(image,meta),/unapproved_image_metadata/);
});

test('only an observed clean exit can pass the limited profile; timeout and unknown never pass',()=>{
  const exited={Status:'exited',ExitCode:0,OOMKilled:false,Error:''};
  assert.deepEqual(classifyRun({status:0},exited),{state:'profile_passed',exit_code:0});
  assert.equal(classifyRun({status:1},{...exited,ExitCode:1}).state,'profile_failed');
  assert.equal(classifyRun({status:0},{...exited,OOMKilled:true}).state,'unconfirmed');
  assert.equal(classifyRun({status:0},{...exited,Error:'runtime error'}).state,'unconfirmed');
  assert.equal(classifyRun({status:0},{...exited,Status:'running'}).state,'unconfirmed');
  assert.equal(classifyRun({status:1},exited).state,'unconfirmed');
  assert.equal(classifyRun({error:{code:'ETIMEDOUT'}},exited).state,'timed_out');
  assert.equal(classifyRun({status:0},null).state,'unconfirmed');
  assert.equal(classifyRun({status:0},{Status:'exited',ExitCode:0}).state,'unconfirmed');
});

test('actual Git archive uses immutable tracked source, excludes worktree data, rejects symlinks and export rules',{skip:process.platform==='win32'},t=>{
  const dir=mkdtempSync(join(tmpdir(),'zev-archive-fixture-'));
  t.after(()=>rmSync(dir,{recursive:true,force:true}));
  const repo=join(dir,'repo'),archive=join(dir,'snapshot.tar');
  mkdirSync(join(repo,'backend/src'),{recursive:true});
  const env={PATH:process.env.PATH??'/usr/bin:/bin',LANG:'C',GIT_CONFIG_NOSYSTEM:'1',GIT_CONFIG_GLOBAL:'/dev/null',
    GIT_AUTHOR_NAME:'Synthetic Fixture',GIT_AUTHOR_EMAIL:'fixture@example.invalid',
    GIT_COMMITTER_NAME:'Synthetic Fixture',GIT_COMMITTER_EMAIL:'fixture@example.invalid'};
  const git=(...args)=>{
    const r=spawnSync('git',['-C',repo,...args],{env,encoding:'utf8',timeout:8000});
    assert.equal(r.status,0,r.stderr);return r.stdout.trim();
  };
  writeFileSync(join(repo,path),'before\nold\nafter\n');
  writeFileSync(join(repo,'global.json'),'{}');
  writeFileSync(join(repo,'.gitattributes'),'');
  writeFileSync(join(repo,'private.txt'),'exclude from backend archive\n');
  git('init','--initial-branch=main');git('add','.');git('commit','-m','synthetic snapshot');
  const head=git('rev-parse','HEAD');
  writeFileSync(join(repo,path),'dirty working copy\n');
  const snapshot=archiveCandidate(repo,fixture({head_sha:head}),'backend',archive);
  assert.equal(snapshot.entryCount,3);assert.ok(snapshot.archiveBytes>=snapshot.sourceBytes);
  assert.match(snapshot.archiveSha256,/^[0-9a-f]{64}$/);
  const raw=readFileSync(archive);
  assert.ok(raw.includes(Buffer.from('before\nold\nafter\n')));
  assert.ok(!raw.includes(Buffer.from('dirty working copy')));
  assert.ok(!raw.includes(Buffer.from('exclude from backend archive')));
  symlinkSync('Foo.cs',join(repo,'backend/src/Link.cs'));
  git('add','backend/src/Link.cs');git('commit','-m','synthetic symlink');
  assert.throws(()=>archiveCandidate(repo,fixture({head_sha:git('rev-parse','HEAD')}),'backend',join(dir,'bad.tar')),/unsupported_tree_entry/);
  git('rm','backend/src/Link.cs');
  writeFileSync(join(repo,'.gitattributes'),'backend/src/Foo.cs export-ignore\n');
  git('add','.gitattributes');git('commit','-m','synthetic export rule');
  assert.throws(()=>archiveCandidate(repo,fixture({head_sha:git('rev-parse','HEAD')}),'backend',join(dir,'bad.tar')),/unsupported_archive_attributes/);
});
