import assert from 'node:assert/strict';
import {spawnSync} from 'node:child_process';
import {createHash,generateKeyPairSync} from 'node:crypto';
import {chmodSync,existsSync,mkdirSync,mkdtempSync,readFileSync,rmSync,writeFileSync} from 'node:fs';
import {dirname,join,resolve} from 'node:path';
import {prepareCandidate} from '../../prepare-patch.mjs';
import {buildAttestation} from '../../run-cycle.mjs';
import {createSourceEvidence} from '../../source-evidence.mjs';

export const COMPILER_SHA256='328e7d5a1f90e7d90b553255c1e45ba4196254b2b5fccab2f07bfb5f981faf1f';
export const LINKER_SHA256='b35d073f663d2f22df27e689cebffde722b8df191865efd4e5df0afa3ac9ed6d';
export const GO_SHA256='309fc42328fbde1e2e57f9f464c0114f7c2a87cd9096c054ea7fb258894168c9';
export const tools={verifierPath:process.env.ZEV_NATIVE_PATH,verifierSHA256:process.env.ZEV_NATIVE_SHA256,
  solverPath:process.env.ZEV_Z3_PATH,solverSHA256:process.env.ZEV_Z3_SHA256,compilerPath:process.env.ZEV_GO_COMPILER_PATH};
export const configured=Object.values(tools).every(value=>typeof value==='string'&&value.length>0);
export const realOptions={skip:configured?false:'Configure the native verifier, Z3 and pinned Go compiler for real integration tests.'};
export const hash=bytes=>createHash('sha256').update(bytes).digest('hex');
export const pretty=value=>Buffer.from(JSON.stringify(value,null,2)+'\n');
export const copy=value=>JSON.parse(JSON.stringify(value));
export const blobHash=bytes=>createHash('sha1').update(Buffer.from('blob '+bytes.length+'\0')).update(bytes).digest('hex');
export const refused=(operation,message)=>assert.rejects(async()=>operation(),{name:'Error'},message);
export function write(path,bytes,mode=0o600){
  mkdirSync(dirname(path),{recursive:true,mode:0o700});writeFileSync(path,bytes,{mode});chmodSync(path,mode);
}
export function git(f,args,input){
  const result=spawnSync('git',['-c','core.hooksPath=/dev/null','-c','core.autocrlf=false','-c','core.excludesFile=/dev/null',
    '-c','protocol.allow=never','-C',f.repo,...args],{input,encoding:null,timeout:10000,maxBuffer:2*1024*1024,
    env:{PATH:process.env.PATH,LANG:'C',LC_ALL:'C',GIT_CONFIG_NOSYSTEM:'1',GIT_CONFIG_GLOBAL:'/dev/null',GIT_TERMINAL_PROMPT:'0',
      GIT_AUTHOR_NAME:'ZEV Fixture',GIT_AUTHOR_EMAIL:'fixture@example.test',GIT_COMMITTER_NAME:'ZEV Fixture',
      GIT_COMMITTER_EMAIL:'fixture@example.test',GIT_AUTHOR_DATE:'2026-01-01T00:00:00Z',GIT_COMMITTER_DATE:'2026-01-01T00:00:00Z'}});
  assert.ifError(result.error);assert.equal(result.status,0,'Git fixture failure: '+args[0]+' '+result.stderr.toString('utf8'));
  return result.stdout;
}
const gitText=(f,args)=>git(f,args).toString('utf8').trim();

export function fixture(t,{buildAgeMs=5000}={}){
  const root=mkdtempSync('/tmp/zev-native-build-test-'),repo=join(root,'repo');
  t.after(()=>rmSync(root,{recursive:true,force:true}));mkdirSync(repo,{mode:0o700});
  const f={root,repo,sourcePath:'native/budget.go',contractPath:'native/budget.contract.json',
    repairedPath:'frontend/src/lib/Budget.ts',outputCount:0};
  f.source=readFileSync(new URL('../../native-engine/examples/remaining.go',import.meta.url));
  f.contract=readFileSync(new URL('../../native-engine/examples/remaining.contract.json',import.meta.url));
  f.base=Buffer.from('export function budget(): number {\n  return "1";\n}\n');
  write(join(repo,f.sourcePath),f.source,0o644);write(join(repo,f.contractPath),f.contract,0o644);
  write(join(repo,f.repairedPath),f.base,0o644);
  git(f,['init','--initial-branch=main']);git(f,['add','--all']);git(f,['commit','-m','Fixture: approved baseline']);
  f.baseCommit=gitText(f,['rev-parse','HEAD']);
  f.bundle={schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:f.baseCommit,check_id:'12345',path:f.repairedPath,
    start_line:2,original_lines:['  return "1";'],replacement_lines:['  return 1;'],error_codes:['TS2322']};
  f.prepared=prepareCandidate(f.base,f.bundle);write(join(repo,f.repairedPath),f.prepared.bytes,0o644);
  git(f,['add','--',f.repairedPath]);git(f,['commit','-m','Fixture: approved repair']);
  f.candidateCommit=gitText(f,['rev-parse','HEAD']);
  f.handoff={schema_version:1,cycle_id:'11111111-2222-4333-8444-555555555555',revision:2,
    bundle_sha256:hash(JSON.stringify(f.bundle)),bundle_json:JSON.stringify(f.bundle)};
  f.buildKeys=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  f.sourceKeys=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  f.nativeKeys=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  f.buildPublicKeyDer=f.buildKeys.publicKey.export({format:'der',type:'spki'});
  f.sourcePublicKeyDer=f.sourceKeys.publicKey.export({format:'der',type:'spki'});
  f.nativePublicKeyDer=f.nativeKeys.publicKey.export({format:'der',type:'spki'});
  f.sourceSigningKeyPath=join(root,'source-private.pem');f.nativeSigningKeyPath=join(root,'native-private.pem');
  write(f.sourceSigningKeyPath,f.sourceKeys.privateKey.export({format:'pem',type:'pkcs8'}));
  write(f.nativeSigningKeyPath,f.nativeKeys.privateKey.export({format:'pem',type:'pkcs8'}));
  // Synthetic v1 build data tests authentication compatibility; no Docker build is claimed.
  f.receipt={schema_version:1,head_sha:f.baseCommit,check_id:f.bundle.check_id,path:f.repairedPath,profile:'frontend',
    image_id:'sha256:'+hash('synthetic image'),base_blob_sha:blobHash(f.base),candidate_blob_sha:blobHash(f.prepared.bytes),
    patch_sha256:hash(f.prepared.patch),source_entries:3,source_bytes:f.base.length+f.source.length+f.contract.length,
    archive_bytes:f.base.length+f.source.length+f.contract.length+10240,archive_sha256:hash('synthetic archive'),
    state:'profile_passed',exit_code:0,container_removed:true,repository_modified:false,full_ci_verified:false,release_authorized:false};
  const now=Date.now();f.buildFinishedAt=new Date(now-buildAgeMs);f.buildReceiptBytes=pretty(f.receipt);
  f.buildAttestationBytes=pretty(buildAttestation(f.handoff,f.buildReceiptBytes,f.buildFinishedAt,f.buildKeys.privateKey).envelope);
  f.sourceContext={schema_version:1,repository:f.bundle.repository,cycle_id:f.handoff.cycle_id,revision:f.handoff.revision,
    bundle_sha256:f.handoff.bundle_sha256,base_commit_sha:f.baseCommit,candidate_commit_sha:f.candidateCommit,
    build_attestation_sha256:hash(f.buildAttestationBytes),build_signer_sha256:hash(f.buildPublicKeyDer),source_path:f.sourcePath,
    contract_path:f.contractPath,contract_sha256:hash(f.contract),verifier_sha256:tools.verifierSHA256,solver_sha256:tools.solverSHA256,
    evidence_signer_sha256:hash(f.sourcePublicKeyDer),requested_at:new Date(now-1000).toISOString(),expires_at:new Date(now+480000).toISOString()};
  f.sourceInputs={repo,context:f.sourceContext,handoff:f.handoff,buildReceiptBytes:f.buildReceiptBytes,
    buildAttestationBytes:f.buildAttestationBytes,buildPublicKeyDer:f.buildPublicKeyDer};
  f.sourcePacket=createSourceEvidence({...f.sourceInputs,verifierPath:tools.verifierPath,solverPath:tools.solverPath,
    signingKeyPath:f.sourceSigningKeyPath});
  f.sourcePacketBytes=pretty(f.sourcePacket);
  f.sourceEvidence={...f.sourceInputs,packetBytes:f.sourcePacketBytes,evidencePublicKeyDer:f.sourcePublicKeyDer};
  const requested=Date.now();
  f.context={schema_version:1,repository:f.bundle.repository,profile_id:'go1.27.5-linux-amd64-package-v1',
    candidate_commit_sha:f.candidateCommit,source_evidence_sha256:hash(f.sourcePacketBytes),compiler_sha256:COMPILER_SHA256,
    compiler_version:'go1.27.5',build_signer_sha256:hash(f.nativePublicKeyDer),requested_at:new Date(requested).toISOString(),
    expires_at:new Date(requested+240000).toISOString()};
  return f;
}

export const outputPath=f=>join(f.root,'native-output-'+f.outputCount++);
export function executable(f,name,body){
  const path=join(f.root,name+'.mjs');write(path,'#!'+process.execPath+'\n'+body+'\n',0o700);return path;
}

export function cliFiles(f){
  const files={sourceContext:join(f.root,'source-context.json'),handoff:join(f.root,'handoff.json'),
    receipt:join(f.root,'build-receipt.json'),attestation:join(f.root,'build-attestation.json'),buildKey:join(f.root,'build-public.der'),
    sourcePacket:join(f.root,'source-packet.json'),sourceKey:join(f.root,'source-public.der'),
    context:join(f.root,'native-context.json'),nativeKey:join(f.root,'native-public.der')};
  for(const [key,value] of [['sourceContext',pretty(f.sourceContext)],['handoff',pretty(f.handoff)],
    ['receipt',f.buildReceiptBytes],['attestation',f.buildAttestationBytes],['buildKey',f.buildPublicKeyDer],
    ['sourcePacket',f.sourcePacketBytes],['sourceKey',f.sourcePublicKeyDer],['context',pretty(f.context)],['nativeKey',f.nativePublicKeyDer]])
    write(files[key],value);
  return files;
}

export function consumeRetainedArchive(f,result){
  const toolchain=resolve(dirname(tools.compilerPath),'../../..'),go=join(toolchain,'bin/go');
  const linker=join(dirname(tools.compilerPath),'link'),directory=join(f.root,'consumer');
  assert.equal(hash(readFileSync(go)),GO_SHA256);assert.equal(hash(readFileSync(linker)),LINKER_SHA256);
  const pins=JSON.parse(readFileSync(new URL('../../native-engine/ci/toolchains.json',import.meta.url)));
  assert.equal(pins.go.executable_sha256,GO_SHA256);assert.equal(pins.go.compiler_sha256,COMPILER_SHA256);
  assert.equal(pins.go.linker_sha256,LINKER_SHA256);
  for(const name of ['','cache','tmp','gopath','config'])mkdirSync(join(directory,name),{recursive:true,mode:0o700});
  const env={PATH:'/usr/bin:/bin',LANG:'C',LC_ALL:'C',GOROOT:toolchain,GOOS:'linux',GOARCH:'amd64',GOAMD64:'v1',
    GOEXPERIMENT:'',CGO_ENABLED:'0',GOTOOLCHAIN:'local',GOPROXY:'off',GOSUMDB:'off',GOENV:'off',GOWORK:'off',
    GOFLAGS:'',GO111MODULE:'off',GOTELEMETRY:'off',GOCACHE:join(directory,'cache'),GOTMPDIR:join(directory,'tmp'),
    GOPATH:join(directory,'gopath'),XDG_CONFIG_HOME:join(directory,'config')};
  const run=(command,args,expected=0)=>{
    const r=spawnSync(command,args,{cwd:directory,env,encoding:'utf8',timeout:120000,maxBuffer:8*1024*1024,
      stdio:['ignore','pipe','pipe']});
    assert.ifError(r.error);assert.equal(r.status,expected,r.stderr||r.stdout);return r;
  };
  const harness=`package main
import verified "zev/verified-source"
func main() {
  cases := [...]struct{ limit, used, want int64 }{
    {0,0,0}, {1,0,1}, {1,1,0}, {10,3,7}, {123456789,98765432,24691357},
    {9223372036854775807,0,9223372036854775807},
    {9223372036854775807,9223372036854775806,1},
    {9223372036854775807,9223372036854775807,0},
  }
  for i, c := range cases {
    got := verified.Remaining(c.limit,c.used)
    if got != c.want { panic("retained archive consumer mismatch") }
    println(i,c.limit,c.used,got)
  }
  println("native_artifact_consumer_passed",len(cases))
}
`;
  const main=join(directory,'main.go'),mainArchive=join(directory,'main.a'),compileCfg=join(directory,'importcfg.compile');
  write(main,harness);write(compileCfg,'packagefile zev/verified-source='+result.artifact_file+'\n');
  assert.ok(!readFileSync(main).equals(f.source));assert.ok(!readFileSync(main).includes(Buffer.from('return limit - used')));
  assert.ok(!existsSync(join(result.directory,'.compile')),'Producer source scratch survived retention.');
  const args=['-pack','-p','main','-complete','-nolocalimports','-lang=go1.23','-goversion=go1.27.5',
    '-c=1','-dwarf=false','-l','-trimpath',directory+'=>zev/test-consumer','-importcfg',compileCfg,'-o',mainArchive,main];
  run(tools.compilerPath,args);
  const packages=run(go,['list','-deps','-export','-f','{{if .Export}}{{.Standard}}|{{.ImportPath}}|{{.Export}}{{end}}','runtime'])
    .stdout.trim().split('\n').filter(Boolean).map(line=>{
      const [standard,name,path,...extra]=line.split('|');assert.equal(standard,'true');assert.deepEqual(extra,[]);
      assert.match(name,/^[a-zA-Z0-9_/.]+$/);assert.ok(path.startsWith(join(directory,'cache')+'/'));
      assert.ok(readFileSync(path).length>0);return {name,path};
    });
  assert.ok(packages.some(p=>p.name==='runtime'));
  const linkCfg=join(directory,'importcfg.link'),binary=join(directory,'consumer-linux-amd64');
  write(linkCfg,'packagefile zev/verified-source='+result.artifact_file+'\n'+packages.map(p=>'packagefile '+p.name+'='+p.path+'\n').join(''));
  run(linker,['-importcfg',linkCfg,'-buildmode=exe','-linkmode=internal','-o',binary,mainArchive]);
  const elf=readFileSync(binary);assert.ok(elf.subarray(0,4).equals(Buffer.from([0x7f,0x45,0x4c,0x46])));
  assert.equal(elf[4],2);assert.equal(elf.readUInt16LE(18),62);
  const fn=run('/usr/bin/objdump',['-d','--disassemble=zev/verified-source.Remaining',binary]).stdout;
  const caller=run('/usr/bin/objdump',['-d','--disassemble=main.main',binary]).stdout;
  assert.match(fn,/\bsub\b/);assert.match(fn,/\bret\b/);
  assert.match(caller,/call\s+[^\n]*<zev\/verified-source\.Remaining>/);
  const execution=run(binary,[]);
  assert.equal(execution.stdout,'');
  assert.equal(execution.stderr,'0 0 0 0\n1 1 0 1\n2 1 1 0\n3 10 3 7\n4 123456789 98765432 24691357\n'+
    '5 9223372036854775807 0 9223372036854775807\n6 9223372036854775807 9223372036854775806 1\n'+
    '7 9223372036854775807 9223372036854775807 0\nnative_artifact_consumer_passed 8\n');
  const fake=join(directory,'renamed-source.a'),fakeCfg=join(directory,'importcfg.invalid'),badOutput=join(directory,'invalid.a');
  write(fake,f.source);write(fakeCfg,'packagefile zev/verified-source='+fake+'\n');
  const badArgs=args.map(value=>value===compileCfg?fakeCfg:value===mainArchive?badOutput:value);
  const rejection=run(tools.compilerPath,badArgs,2);assert.match(rejection.stdout+rejection.stderr,/not the start of an archive/);
  assert.ok(!existsSync(badOutput));
  return {cases:8,runtimePackages:packages.length,artifactSHA256:hash(readFileSync(result.artifact_file))};
}
