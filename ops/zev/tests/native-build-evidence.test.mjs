import assert from 'node:assert/strict';
import childProcess from 'node:child_process';
import {generateKeyPairSync,sign,verify} from 'node:crypto';
import {chmodSync,copyFileSync,existsSync,lstatSync,mkdirSync,readFileSync,readdirSync,rmSync,symlinkSync,writeFileSync} from 'node:fs';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import test from 'node:test';
import {DOMAIN} from '../run-cycle.mjs';
import {verifySignedPublication} from '../publish-repair.mjs';
import {SOURCE_EVIDENCE_DOMAIN,readVerifiedSourceEvidence,verifySourceEvidence} from '../source-evidence.mjs';
import {NATIVE_BUILD_DOMAIN,NATIVE_BUILD_SCOPE,NATIVE_BUILD_PROFILE,createNativeBuildEvidence,verifyNativeBuildEvidence} from '../native-build-evidence.mjs';
import {COMPILER_SHA256,tools,configured,realOptions,hash,pretty,copy,refused,write,
  git,fixture,outputPath,executable,cliFiles,consumeRetainedArchive} from './helpers/native-build-fixture.mjs';

const originalSpawn=childProcess.spawnSync.bind(childProcess);
const cli=fileURLToPath(new URL('../run-native-build-evidence.mjs',import.meta.url));
const build=(f,overrides={})=>createNativeBuildEvidence({sourceEvidence:f.sourceEvidence,context:f.context,
  compilerPath:tools.compilerPath,signingKeyPath:f.nativeSigningKeyPath,outputDirectory:outputPath(f),...overrides});
function evidence(result){
  const packetBytes=readFileSync(result.evidence_file),artifactBytes=readFileSync(result.artifact_file);
  return {packetBytes,artifactBytes,packet:JSON.parse(packetBytes.toString('utf8'))};
}
const verifyEvidence=(f,artifacts,overrides={})=>verifyNativeBuildEvidence({sourceEvidence:f.sourceEvidence,context:f.context,
  packetBytes:artifacts.packetBytes,artifactBytes:artifacts.artifactBytes,buildPublicKeyDer:f.nativePublicKeyDer,...overrides});
function resign(f,artifacts,mutate,{domain=NATIVE_BUILD_DOMAIN,key=f.nativeKeys.privateKey}={}){
  const packet=copy(artifacts.packet),payload=JSON.parse(packet.envelope.payload);mutate(payload);
  packet.envelope.payload=JSON.stringify(payload);
  packet.envelope.signature=sign('sha256',Buffer.from(domain+packet.envelope.payload),{key,dsaEncoding:'ieee-p1363'}).toString('base64');
  return {...artifacts,packet,packetBytes:pretty(packet)};
}
const falseFlags=['compiler_correctness_verified','compiled_semantics_verified','repaired_source_verified','release_authorized'];

test('real compiler and native source tool configuration is required and pinned',()=>{
  if(process.env.ZEV_REQUIRE_REAL_COMPILER==='1'||process.env.ZEV_REQUIRE_REAL_SOLVER==='1'||Object.values(tools).some(Boolean)){
    assert.ok(configured,'Real native build tests require verifier/Z3 paths and hashes plus ZEV_GO_COMPILER_PATH.');
    for(const [path,pin] of [[tools.verifierPath,tools.verifierSHA256],[tools.solverPath,tools.solverSHA256],[tools.compilerPath,COMPILER_SHA256]]){
      assert.match(path,/^\//);assert.match(pin,/^[0-9a-f]{64}$/);assert.ok(lstatSync(path).isFile());
      assert.ok(lstatSync(path).mode&0o111);assert.equal(hash(readFileSync(path)),pin);
    }
    assert.equal(NATIVE_BUILD_PROFILE.compiler_sha256,COMPILER_SHA256);
    assert.equal(NATIVE_BUILD_PROFILE.compiler_version,'go1.27.5');
    assert.equal(NATIVE_BUILD_PROFILE.language_version,'go1.23');
  }
});

test('actual compiler retains a private authenticated Go archive with honest proof scope',realOptions,t=>{
  const f=fixture(t),before=git(f,['status','--porcelain=v1','-z']),result=build(f),artifacts=evidence(result);
  const payload=JSON.parse(artifacts.packet.envelope.payload),sourcePayload=JSON.parse(f.sourcePacket.envelope.payload);
  assert.equal(result.status,'native_build_evidence_created');assert.equal(result.artifact_kind,'go_package_archive');
  assert.equal(result.artifact_file,join(result.directory,'package.a'));assert.equal(result.evidence_file,join(result.directory,'evidence.json'));
  assert.deepEqual(readdirSync(result.directory).sort(),['evidence.json','package.a']);
  assert.equal(lstatSync(result.directory).mode&0o777,0o700);
  assert.equal(lstatSync(result.artifact_file).mode&0o777,0o600);assert.equal(lstatSync(result.evidence_file).mode&0o777,0o600);
  assert.ok(artifacts.packetBytes.equals(pretty(artifacts.packet)));
  assert.equal(artifacts.artifactBytes.subarray(0,8).toString('latin1'),'!<arch>\n');
  assert.ok(artifacts.artifactBytes.length>256&&artifacts.artifactBytes.length<=1024*1024);
  assert.equal(result.artifact_sha256,hash(artifacts.artifactBytes));assert.equal(result.artifact_size,artifacts.artifactBytes.length);
  assert.ok(verify('sha256',Buffer.from(NATIVE_BUILD_DOMAIN+artifacts.packet.envelope.payload),
    {key:f.nativeKeys.publicKey,dsaEncoding:'ieee-p1363'},Buffer.from(artifacts.packet.envelope.signature,'base64')));
  assert.equal(payload.scope,NATIVE_BUILD_SCOPE);assert.equal(payload.evidence_kind,'signed_native_build_evidence');
  assert.equal(payload.candidate_commit_sha,f.candidateCommit);assert.equal(payload.source_evidence_sha256,hash(f.sourcePacketBytes));
  assert.equal(payload.source_sha256,hash(f.source));assert.equal(payload.contract_sha256,hash(f.contract));
  assert.equal(payload.source_path,f.sourcePath);assert.equal(payload.repaired_path,f.repairedPath);
  assert.equal(payload.source_blob_sha,sourcePayload.source_blob_sha);assert.equal(payload.candidate_tree_sha,sourcePayload.candidate_tree_sha);
  assert.equal(payload.compiler_sha256,COMPILER_SHA256);assert.equal(payload.compiler_version,'go1.27.5');
  assert.equal(payload.language_version,'go1.23');assert.equal(payload.import_path,'zev/verified-source');
  assert.equal(payload.target_os,'linux');assert.equal(payload.target_arch,'amd64');assert.equal(payload.goamd64,'v1');
  assert.equal(payload.artifact_name,'package.a');assert.equal(payload.artifact_sha256,hash(artifacts.artifactBytes));
  assert.equal(payload.artifact_size,artifacts.artifactBytes.length);assert.equal(payload.compilation_observed,true);
  for(const flag of falseFlags){assert.equal(result[flag],false);assert.equal(payload[flag],false);}
  const checked=verifyEvidence(f,artifacts);assert.equal(checked.status,'native_build_evidence_verified');
  assert.equal(checked.artifact_provenance_verified,true);assert.equal(checked.compilation_observed,true);
  assert.equal(checked.evidence_sha256,hash(artifacts.packetBytes));
  for(const flag of falseFlags)assert.equal(checked[flag],false);
  assert.ok(git(f,['status','--porcelain=v1','-z']).equals(before));
});

test('a real linked consumer calls the retained archive with no producer source in its input',realOptions,t=>{
  const f=fixture(t),result=build(f),before=readFileSync(result.artifact_file),consumed=consumeRetainedArchive(f,result);
  assert.equal(consumed.cases,8);assert.ok(consumed.runtimePackages>0);
  assert.equal(consumed.artifactSHA256,result.artifact_sha256);assert.ok(readFileSync(result.artifact_file).equals(before));
  assert.equal(verifyEvidence(f,evidence(result)).status,'native_build_evidence_verified');
});

test('the verified-source reader preserves v1 results and exposes only authenticated Git bytes',realOptions,async t=>{
  const f=fixture(t),before=verifySourceEvidence(f.sourceEvidence),read=readVerifiedSourceEvidence(f.sourceEvidence);
  assert.deepEqual(read.summary,before);assert.deepEqual(read.payload,JSON.parse(f.sourcePacket.envelope.payload));
  assert.ok(read.sourceBytes.equals(f.source));assert.ok(read.contractBytes.equals(f.contract));
  write(join(f.repo,f.sourcePath),'invalid working tree source\n',0o644);
  write(join(f.repo,f.contractPath),'invalid working tree contract\n',0o644);
  const dirty=git(f,['status','--porcelain=v1','-z']),result=build(f),artifacts=evidence(result);
  assert.deepEqual(verifySourceEvidence(f.sourceEvidence),before);assert.ok(git(f,['status','--porcelain=v1','-z']).equals(dirty));
  assert.equal(JSON.parse(artifacts.packet.envelope.payload).source_sha256,hash(f.source));
  assert.equal(verifySignedPublication(f.handoff,f.buildReceiptBytes,f.buildAttestationBytes,f.buildPublicKeyDer,
    f.sourceContext.build_attestation_sha256,f.sourceContext.build_signer_sha256).receipt.state,'profile_passed');
  await refused(()=>verifySourceEvidence({...f.sourceEvidence,packetBytes:artifacts.packetBytes}));
  await refused(()=>verifyEvidence(f,artifacts,{packetBytes:f.sourcePacketBytes}));
  await refused(()=>verifySignedPublication(f.handoff,f.buildReceiptBytes,artifacts.packetBytes,f.nativePublicKeyDer,
    hash(artifacts.packetBytes),hash(f.nativePublicKeyDer)));
});

test('native build approval strictly binds source evidence, candidate and fixed compiler profile',realOptions,async t=>{
  const f=fixture(t),sourceFinished=JSON.parse(f.sourcePacket.envelope.payload).finished_at;
  const cases=[
    ['unknown member',c=>{c.target_arch='arm64';}],['missing member',c=>{delete c.compiler_sha256;}],
    ['null member',c=>{c.source_evidence_sha256=null;}],['schema',c=>{c.schema_version=2;}],
    ['repository',c=>{c.repository='different-owner/Lefteria-FC-OS';}],['profile',c=>{c.profile_id='unapproved';}],
    ['candidate',c=>{c.candidate_commit_sha=f.baseCommit;}],['source packet',c=>{c.source_evidence_sha256=hash('different packet');}],
    ['compiler pin',c=>{c.compiler_sha256=hash('different compiler');}],['compiler version',c=>{c.compiler_version='go1.27.4';}],
    ['uppercase pin',c=>{c.compiler_sha256=c.compiler_sha256.toUpperCase();}],
    ['request before source observation',c=>{c.requested_at=new Date(Date.parse(sourceFinished)-1).toISOString();}],
    ['future request',c=>{c.requested_at=new Date(Date.now()+30000).toISOString();}],
    ['expired request',c=>{c.expires_at=new Date(Date.now()-1).toISOString();}],
    ['empty window',c=>{c.expires_at=c.requested_at;}],
    ['long window',c=>{c.expires_at=new Date(Date.parse(c.requested_at)+600001).toISOString();}],
    ['outlives source approval',c=>{c.expires_at=new Date(Date.parse(f.sourceContext.expires_at)+1).toISOString();}],
    ['noncanonical ISO',c=>{c.requested_at=c.requested_at.replace('Z','+00:00');}]
  ];
  for(const [name,mutate] of cases)await t.test(name,async()=>{
    const context=copy(f.context),directory=outputPath(f);mutate(context);
    await refused(()=>build(f,{context,outputDirectory:directory}));assert.ok(!existsSync(directory));
  });
  await t.test('source signature failure',async()=>{
    const packet=copy(f.sourcePacket);packet.envelope.signature=Buffer.alloc(64).toString('base64');
    const bytes=pretty(packet),directory=outputPath(f);
    await refused(()=>build(f,{sourceEvidence:{...f.sourceEvidence,packetBytes:bytes},
      context:{...f.context,source_evidence_sha256:hash(bytes)},outputDirectory:directory}));
    assert.ok(!existsSync(directory));
  });
});

test('output creation is exclusive, outside the clone and cleans only its owned failures',realOptions,async t=>{
  const f=fixture(t);
  for(const kind of ['directory','file','symlink'])await t.test('existing '+kind,async()=>{
    const output=outputPath(f),sentinel=join(f.root,'sentinel-'+kind);write(sentinel,'preserve me\n');
    if(kind==='directory'){mkdirSync(output,{mode:0o700});write(join(output,'sentinel'),'preserve me\n');}
    else if(kind==='file')write(output,'preserve me\n');else symlinkSync(sentinel,output);
    await refused(()=>build(f,{outputDirectory:output}));assert.ok(existsSync(output));
    assert.equal(readFileSync(kind==='directory'?join(output,'sentinel'):output,'utf8'),'preserve me\n');
  });
  const cases=[['inside clone',join(f.repo,'output')],['relative path','relative-output'],
    ['noncanonical path',f.root+'/../'+f.root.split('/').at(-1)+'/output'],['newline path',join(f.root,'line\nbreak')],
    ['semicolon path',join(f.root,'semi;colon')],['equals path',join(f.root,'equals=sign')]];
  for(const [name,outputDirectory] of cases)await t.test(name,async()=>{
    await refused(()=>build(f,{outputDirectory}));assert.ok(!existsSync(outputDirectory));
  });
  await t.test('symlink parent into clone',async()=>{
    const parent=join(f.root,'repo-link');symlinkSync(f.repo,parent);
    await refused(()=>build(f,{outputDirectory:join(parent,'output')}));assert.ok(!existsSync(join(f.repo,'output')));
  });
  await t.test('compiler rejection removes owned output',async()=>{
    const directory=outputPath(f);await refused(()=>build(f,{compilerPath:join(f.root,'missing-compiler'),outputDirectory:directory}));
    assert.ok(!existsSync(directory));
  });
});

test('artifact authentication rejects modified bytes and invalid Go archive structures',realOptions,async t=>{
  const f=fixture(t),artifacts=evidence(build(f));
  const cases=[
    ['source renamed as archive',()=>Buffer.from(f.source)],
    ['oversized artifact',()=>Buffer.alloc(1024*1024+1)],
    ['truncated artifact',b=>b.subarray(0,b.length-1)],
    ['trailing data',b=>Buffer.concat([b,Buffer.from([0])])],
    ['magic',b=>{b[0]^=1;return b;}],
    ['member order',b=>{b.write('_go_.o          ',8,'ascii');return b;}],
    ['nondecimal member length',b=>{b.write('NaN       ',56,'ascii');return b;}],
    ['target architecture',b=>{const p=b.indexOf('linux amd64');assert.ok(p>0);b.write('linux arm64',p,'ascii');return b;}],
    ['compiler object version',b=>{const p=b.indexOf('go1.27.5');assert.ok(p>0);b.write('go1.27.4',p,'ascii');return b;}],
    ['CPU level',b=>{const p=b.indexOf('GOAMD64=v1');assert.ok(p>0);b.write('GOAMD64=v2',p,'ascii');return b;}],
    ['export prefix',b=>{const p=b.indexOf(Buffer.from('\n\n$$B\nu'));assert.ok(p>0);b[p+6]=0x78;return b;}],
    ['object prefix',b=>{const p=b.indexOf(Buffer.from('\0go120ld'));assert.ok(p>0);b[p+7]=0x78;return b;}],
    ['odd-member padding must match pinned Go NUL padding',b=>{
      const size=Number(b.subarray(56,66).toString('ascii').trim());assert.equal(size%2,1);
      assert.equal(b[68+size],0);b[68+size]=10;return b;
    }]
  ];
  for(const [name,mutate] of cases)await t.test(name,async()=>{
    const artifactBytes=mutate(Buffer.from(artifacts.artifactBytes));
    await refused(()=>verifyEvidence(f,artifacts,{artifactBytes}));
    // Even an otherwise valid approved signature cannot label source text or a broken container as this archive format.
    const signed=resign(f,artifacts,p=>{p.artifact_sha256=hash(artifactBytes);p.artifact_size=artifactBytes.length;});
    await refused(()=>verifyEvidence(f,signed,{artifactBytes}));
  });
  await t.test('object code tampering without a new signature',async()=>{
    const bytes=Buffer.from(artifacts.artifactBytes),p=bytes.indexOf(Buffer.from('4829d8c3','hex'));
    assert.ok(p>0);bytes[p]^=1;await refused(()=>verifyEvidence(f,artifacts,{artifactBytes:bytes}));
  });
});

test('native packet authentication requires canonical JSON, approved signer and its own domain',realOptions,async t=>{
  const f=fixture(t),artifacts=evidence(build(f));
  const bytesCases=[
    ['minified JSON',Buffer.from(JSON.stringify(artifacts.packet))],
    ['duplicate member',Buffer.from(artifacts.packetBytes.toString('utf8').replace('"schema_version": 1,','"schema_version": 1,\n  "schema_version": 1,'))],
    ['trailing data',Buffer.concat([artifacts.packetBytes,Buffer.from('{}\n')])],
    ['invalid UTF-8',Buffer.concat([artifacts.packetBytes,Buffer.from([0xff])])],
    ['oversized packet',Buffer.alloc(32769,0x20)]
  ];
  for(const [name,packetBytes] of bytesCases)await t.test(name,async()=>{
    await refused(()=>verifyEvidence(f,artifacts,{packetBytes}));
  });
  const changes=[['unknown member',p=>{p.authorized=true;}],['schema',p=>{p.schema_version=2;}],
    ['null envelope',p=>{p.envelope=null;}],['unknown envelope member',p=>{p.envelope.key='unapproved';}],
    ['signature corruption',p=>{const bytes=Buffer.from(p.envelope.signature,'base64');bytes[0]^=1;p.envelope.signature=bytes.toString('base64');}],
    ['noncanonical signature',p=>{p.envelope.signature=p.envelope.signature.slice(0,-1)+' ';}]];
  for(const [name,mutate] of changes)await t.test(name,async()=>{
    const packet=copy(artifacts.packet);mutate(packet);await refused(()=>verifyEvidence(f,artifacts,{packetBytes:pretty(packet)}));
  });
  await t.test('unapproved public key',async()=>{await refused(()=>verifyEvidence(f,artifacts,{buildPublicKeyDer:f.sourcePublicKeyDer}));});
  await t.test('other key signature',async()=>{
    await refused(()=>verifyEvidence(f,resign(f,artifacts,()=>{},{key:f.sourceKeys.privateKey})));
  });
  for(const [name,domain] of [['source domain',SOURCE_EVIDENCE_DOMAIN],['v1 build domain',DOMAIN]])await t.test(name,async()=>{
    await refused(()=>verifyEvidence(f,resign(f,artifacts,()=>{},{domain})));
  });
});

test('valid signatures cannot escalate proof claims or alter bound provenance',realOptions,async t=>{
  const f=fixture(t),artifacts=evidence(build(f));
  const changes=[
    ...falseFlags.map(flag=>[flag,p=>{p[flag]=true;}]),
    ['remove compilation observation',p=>{p.compilation_observed=false;}],
    ['scope',p=>{p.scope='all_compiled_semantics_verified';}],
    ['artifact kind',p=>{p.artifact_kind='elf_executable';}],['artifact name',p=>{p.artifact_name='other.a';}],
    ['profile',p=>{p.profile_id='unapproved-profile';}],['architecture',p=>{p.target_arch='arm64';}],
    ['OS',p=>{p.target_os='windows';}],['CPU level',p=>{p.goamd64='v3';}],
    ['compiler hash',p=>{p.compiler_sha256=hash('different compiler');}],['compiler version',p=>{p.compiler_version='go1.27.4';}],
    ['language version',p=>{p.language_version='go1.27';}],['package path',p=>{p.import_path='different/package';}],
    ['recipe',p=>{p.recipe_sha256=hash('different recipe');}],
    ['candidate',p=>{p.candidate_commit_sha=f.baseCommit;}],['cycle',p=>{p.cycle_id='aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee';}],
    ['source evidence',p=>{p.source_evidence_sha256=hash('different evidence');}],
    ['source hash',p=>{p.source_sha256=hash('different source');}],['contract hash',p=>{p.contract_sha256=hash('different contract');}],
    ['solver query',p=>{p.query_sha256=hash('different query');}],['build context',p=>{p.native_build_context_sha256=hash('different approval');}],
    ['repair claimed as verified source',p=>{p.source_path=f.repairedPath;}],['unknown field',p=>{p.new_authority=true;}]
  ];
  for(const [name,mutate] of changes)await t.test(name,async()=>{
    await refused(()=>verifyEvidence(f,resign(f,artifacts,mutate)),name);
  });
});

test('signed native observation timestamps and verification expiry are bounded',realOptions,async t=>{
  const f=fixture(t),artifacts=evidence(build(f));
  const cases=[
    ['started before native approval',p=>{p.started_at=new Date(Date.parse(f.context.requested_at)-1).toISOString();}],
    ['finished before start',p=>{p.finished_at=new Date(Date.parse(p.started_at)-1).toISOString();}],
    ['future finish',p=>{p.finished_at=new Date(Date.now()+30000).toISOString();}],
    ['changed expiry',p=>{p.expires_at=new Date(Date.parse(f.context.expires_at)+1).toISOString();}],
    ['noncanonical timestamp',p=>{p.started_at=p.started_at.replace('Z','+00:00');}]
  ];
  for(const [name,mutate] of cases)await t.test(name,async()=>{
    await refused(()=>verifyEvidence(f,resign(f,artifacts,mutate)),name);
  });
  await t.test('expiry is exclusive',async()=>{
    await refused(()=>verifyEvidence(f,artifacts,{now:new Date(f.context.expires_at)}));
  });
  await t.test('creation ignores an injected source historical clock',()=>{
    const result=build(f,{sourceEvidence:{...f.sourceEvidence,now:new Date(0)}});
    assert.equal(result.status,'native_build_evidence_created');assert.equal(verifyEvidence(f,evidence(result)).status,'native_build_evidence_verified');
  });
});

test('compiler identity and file boundaries are independently enforced',realOptions,async t=>{
  const f=fixture(t);
  const bad=join(f.root,'unapproved-compiler');write(bad,'not the reviewed compiler\n',0o700);
  const linked=join(f.root,'linked-compiler');symlinkSync(tools.compilerPath,linked);
  const regular=join(f.root,'nonexecutable-compiler');copyFileSync(tools.compilerPath,regular);chmodSync(regular,0o600);
  for(const [name,compilerPath] of [['wrong executable',bad],['symlink',linked],['nonexecutable',regular],['relative','compile']]){
    await t.test(name,async()=>{
      const directory=outputPath(f);await refused(()=>build(f,{compilerPath,outputDirectory:directory}));assert.ok(!existsSync(directory));
    });
  }
  await t.test('compiler mutation after actual compilation',async st=>{
    const compilerDir=join(f.root,'compiler-copy');mkdirSync(compilerDir,{mode:0o700});
    const copied=join(compilerDir,'compile');copyFileSync(tools.compilerPath,copied);chmodSync(copied,0o700);
    assert.equal(hash(readFileSync(copied)),COMPILER_SHA256);let compiled=false;
    st.mock.method(childProcess,'spawnSync',(command,args,options)=>{
      const result=originalSpawn(command,args,options);
      if(command===copied&&args.includes('-pack')){assert.equal(result.status,0);compiled=true;writeFileSync(copied,'changed after compilation\n');}
      return result;
    });
    const directory=outputPath(f);await refused(()=>build(f,{compilerPath:copied,outputDirectory:directory}));
    assert.ok(compiled);assert.ok(!existsSync(directory));
  });
});

test('negative compiler fault injection fails closed and removes owned output',realOptions,async t=>{
  const f=fixture(t);
  // Only failure paths are injected. Successful artifacts and consumer acceptance always use the real compiler.
  const cases=[
    ['wrong version','version',(command,args,options)=>({...originalSpawn(command,args,options),stdout:Buffer.from('compile version go1.27.4\n')})],
    ['version diagnostic','version',(command,args,options)=>({...originalSpawn(command,args,options),stderr:Buffer.from('private-version-diagnostic\n')})],
    ['compiler nonzero','compile',(command,args,options)=>originalSpawn(command,[...args.slice(0,-1),join(f.root,'missing.go')],options)],
    ['compiler diagnostic','compile',(command,args,options)=>({...originalSpawn(command,args,options),stderr:Buffer.from('private-compiler-diagnostic\n')})],
    ['unexpected stdout','compile',(command,args,options)=>({...originalSpawn(command,args,options),stdout:Buffer.from('unexpected output\n')})],
    ['missing artifact','compile',(command,args,options)=>{const r=originalSpawn(command,args,options);rmSync(args[args.indexOf('-o')+1]);return r;}],
    ['renamed source artifact','compile',(command,args,options)=>{const r=originalSpawn(command,args,options);writeFileSync(args[args.indexOf('-o')+1],f.source);return r;}],
    ['oversized artifact','compile',(command,args,options)=>{const r=originalSpawn(command,args,options);writeFileSync(args[args.indexOf('-o')+1],Buffer.alloc(1024*1024+1));return r;}],
    ['symlink artifact','compile',(command,args,options)=>{
      const r=originalSpawn(command,args,options),path=args[args.indexOf('-o')+1];rmSync(path);symlinkSync(join(f.repo,f.sourcePath),path);return r;
    }],
    ['source changed after compile','compile',(command,args,options)=>{const r=originalSpawn(command,args,options);writeFileSync(args.at(-1),Buffer.concat([f.source,Buffer.from('\n')]));return r;}]
  ];
  for(const [name,phase,fault] of cases)await t.test(name,async st=>{
    let injected=false;
    st.mock.method(childProcess,'spawnSync',(command,args,options)=>{
      if(command===tools.compilerPath&&(phase==='version'?args.includes('-V=full'):args.includes('-pack'))){injected=true;return fault(command,args,options);}
      return originalSpawn(command,args,options);
    });
    const directory=outputPath(f);let error;
    try{build(f,{outputDirectory:directory});}catch(e){error=e;}
    assert.ok(error instanceof Error);assert.ok(injected);assert.ok(!existsSync(directory));
    assert.ok(!error.message.includes('private-compiler-diagnostic'));assert.ok(!error.message.includes('private-version-diagnostic'));
  });
  for(const [name,phase,body,maxElapsed] of [
    ['stdout cap','compile','process.stdout.write("x".repeat(6000));setTimeout(()=>{},30000);',6000],
    ['stderr cap','compile','process.stderr.write("x".repeat(6000));setTimeout(()=>{},30000);',6000],
    ['compiler timeout','compile','setTimeout(()=>{},30000);',11000],
    ['version timeout','version','setTimeout(()=>{},30000);',5000]
  ])await t.test(name,async st=>{
    const marker=join(f.root,name.replaceAll(' ','-')+'.called');
    const helper=executable(f,name.replaceAll(' ','-'),'import {writeFileSync} from "node:fs";\n'+
      'writeFileSync('+JSON.stringify(marker)+',"invoked");\n'+body);
    st.mock.method(childProcess,'spawnSync',(command,args,options)=>{
      if(command===tools.compilerPath&&(phase==='version'?args.includes('-V=full'):args.includes('-pack')))
        return originalSpawn(helper,[],options);
      return originalSpawn(command,args,options);
    });
    const directory=outputPath(f),started=performance.now();await refused(()=>build(f,{outputDirectory:directory}));
    assert.ok(performance.now()-started<maxElapsed);assert.ok(existsSync(marker));assert.ok(!existsSync(directory));
  });
});

test('creation reauthenticates approvals after compile and before signing',realOptions,async t=>{
  for(const kind of ['native context expires','source context expires','v1 build ages out','clock moves backward']){
    await t.test(kind,st=>{
      const f=fixture(st,kind==='v1 build ages out'?{buildAgeMs:86400000-60000}:{}),RealDate=globalThis.Date;
      let start=RealDate.now()+1,finish=start+1000,expires=start+500;
      if(kind==='source context expires'){
        expires=RealDate.parse(f.sourceContext.expires_at);start=expires-500;finish=expires+1;
      }else if(kind==='v1 build ages out'){
        start=f.buildFinishedAt.getTime()+86400000-500;finish=start+501;expires=start+5000;
      }else if(kind==='clock moves backward'){finish=start-1;expires=start+5000;}
      const context={...f.context,requested_at:new RealDate(start).toISOString(),expires_at:new RealDate(expires).toISOString()};
      let clock=start,compiled=false;
      class ControlledDate extends RealDate{
        constructor(...args){super(...(args.length?args:[clock]));}
        static now(){return clock;}
      }
      st.mock.method(childProcess,'spawnSync',(command,args,options)=>{
        const result=originalSpawn(command,args,options);
        if(command===tools.compilerPath&&args.includes('-pack')){assert.equal(result.status,0);compiled=true;clock=finish;}
        return result;
      });
      const directory=outputPath(f);globalThis.Date=ControlledDate;
      try{assert.throws(()=>build(f,{context,outputDirectory:directory}),Error);}
      finally{globalThis.Date=RealDate;}
      assert.ok(compiled,'The regression did not reach actual compilation.');assert.ok(!existsSync(directory));
    });
  }
  await t.test('approval expires while final source reauthentication completes',st=>{
    const f=fixture(st),RealDate=globalThis.Date,start=RealDate.now()+1;
    const context={...f.context,requested_at:new RealDate(start).toISOString(),expires_at:new RealDate(start+500).toISOString()};
    let clocks=0,compiled=false;
    class ControlledDate extends RealDate{
      constructor(...args){super(...(args.length?args:[++clocks===1?start:clocks===2?start+100:start+1000]));}
    }
    st.mock.method(childProcess,'spawnSync',(command,args,options)=>{
      const result=originalSpawn(command,args,options);
      if(command===tools.compilerPath&&args.includes('-pack')){assert.equal(result.status,0);compiled=true;}
      return result;
    });
    const directory=outputPath(f);globalThis.Date=ControlledDate;
    try{assert.throws(()=>build(f,{context,outputDirectory:directory}),Error);}
    finally{globalThis.Date=RealDate;}
    assert.ok(compiled);assert.ok(clocks>=3,'The final completion clock was not checked.');assert.ok(!existsSync(directory));
  });
});

test('signing keys remain private and failures leave no retained artifact or evidence',realOptions,async t=>{
  const f=fixture(t);
  const other=join(f.root,'other-native-private.pem');write(other,f.sourceKeys.privateKey.export({format:'pem',type:'pkcs8'}));
  const publicFile=join(f.root,'public-native-private.pem');write(publicFile,readFileSync(f.nativeSigningKeyPath),0o644);
  const linked=join(f.root,'linked-native-private.pem');symlinkSync(f.nativeSigningKeyPath,linked);
  const invalid=join(f.root,'invalid-native-private.pem');write(invalid,'invalid private key bytes\n');
  for(const [name,signingKeyPath] of [['wrong signer',other],['public permissions',publicFile],['symlink',linked],['invalid PEM',invalid]]){
    await t.test(name,async st=>{
      let compiled=false;
      st.mock.method(childProcess,'spawnSync',(command,args,options)=>{
        const result=originalSpawn(command,args,options);
        if(command===tools.compilerPath&&args.includes('-pack')){assert.equal(result.status,0);compiled=true;}
        return result;
      });
      const directory=outputPath(f);await refused(()=>build(f,{signingKeyPath,outputDirectory:directory}));
      assert.ok(compiled,'Private-key parsing occurred before real compilation.');assert.ok(!existsSync(directory));
    });
  }
  await t.test('non-P256 key even with matching approval hash',async()=>{
    const keys=generateKeyPairSync('ec',{namedCurve:'secp384r1'}),path=join(f.root,'p384-private.pem');
    write(path,keys.privateKey.export({format:'pem',type:'pkcs8'}));const directory=outputPath(f);
    await refused(()=>build(f,{signingKeyPath:path,outputDirectory:directory,
      context:{...f.context,build_signer_sha256:hash(keys.publicKey.export({format:'der',type:'spki'}))}}));
    assert.ok(!existsSync(directory));
  });
  await t.test('failed compilation precedes invalid private-key parsing',async st=>{
    let attempted=false;
    st.mock.method(childProcess,'spawnSync',(command,args,options)=>{
      if(command===tools.compilerPath&&args.includes('-pack')){
        attempted=true;return originalSpawn(command,[...args.slice(0,-1),join(f.root,'missing.go')],options);
      }
      return originalSpawn(command,args,options);
    });
    const directory=outputPath(f);await refused(()=>build(f,{signingKeyPath:invalid,outputDirectory:directory}));
    assert.ok(attempted);assert.ok(!existsSync(directory));
  });
});

function invokeCLI(f,files,operation,tail){
  return originalSpawn(process.execPath,[cli,operation,f.repo,files.sourceContext,files.handoff,files.receipt,
    files.attestation,files.buildKey,files.sourcePacket,files.sourceKey,files.context,...tail],{
    cwd:f.root,encoding:'utf8',timeout:15000,maxBuffer:256*1024,env:{PATH:process.env.PATH,LANG:'C',LC_ALL:'C'}});
}

test('CLI creates and verifies retained evidence using canonical explicit files',realOptions,t=>{
  const f=fixture(t),files=cliFiles(f),directory=outputPath(f),before=git(f,['status','--porcelain=v1','-z']);
  const created=invokeCLI(f,files,'--create',[tools.compilerPath,f.nativeSigningKeyPath,directory]);
  assert.ifError(created.error);assert.equal(created.status,0,created.stderr);assert.equal(created.stderr,'');
  const result=JSON.parse(created.stdout);assert.equal(result.status,'native_build_evidence_created');
  const artifacts=evidence(result);assert.ok(artifacts.packetBytes.equals(pretty(artifacts.packet)));
  assert.equal(verifyEvidence(f,artifacts).status,'native_build_evidence_verified');
  const checked=invokeCLI(f,files,'--verify',[result.artifact_file,result.evidence_file,files.nativeKey]);
  assert.ifError(checked.error);assert.equal(checked.status,0,checked.stderr);assert.equal(checked.stderr,'');
  const summary=JSON.parse(checked.stdout);assert.equal(summary.status,'native_build_evidence_verified');
  for(const flag of falseFlags)assert.equal(summary[flag],false);
  assert.ok(git(f,['status','--porcelain=v1','-z']).equals(before));
  const again=invokeCLI(f,files,'--create',[tools.compilerPath,f.nativeSigningKeyPath,directory]);
  assert.notEqual(again.status,0);assert.ok(readFileSync(result.evidence_file).equals(artifacts.packetBytes));
  assert.ok(readFileSync(result.artifact_file).equals(artifacts.artifactBytes));
});

test('CLI refuses malformed approvals, imported-artifact signing and time overrides',realOptions,async t=>{
  const f=fixture(t);
  const cases=[
    ['minified native context',files=>write(files.context,JSON.stringify(f.context))],
    ['duplicate native context field',files=>write(files.context,pretty(f.context).toString('utf8')
      .replace('"schema_version": 1,','"schema_version": 1,\n  "schema_version": 1,'))],
    ['minified source context',files=>write(files.sourceContext,JSON.stringify(f.sourceContext))],
    ['minified handoff',files=>write(files.handoff,JSON.stringify(f.handoff))],
    ['bad source packet',files=>write(files.sourcePacket,'{}\n')]
  ];
  for(const [name,mutate] of cases)await t.test(name,()=>{
    const files=cliFiles(f),directory=outputPath(f);mutate(files);
    const r=invokeCLI(f,files,'--create',[tools.compilerPath,f.nativeSigningKeyPath,directory]);
    assert.ifError(r.error);assert.notEqual(r.status,0);assert.equal(r.stdout,'');assert.match(r.stderr,/No release authorized/);
    assert.ok(!existsSync(directory));
  });
  await t.test('no imported-artifact signing operation',()=>{
    const files=cliFiles(f),directory=outputPath(f),r=invokeCLI(f,files,'--sign-artifact',[tools.compilerPath,f.nativeSigningKeyPath,directory]);
    assert.ifError(r.error);assert.notEqual(r.status,0);assert.ok(!existsSync(directory));
  });
  await t.test('no command-line clock override',()=>{
    const files=cliFiles(f),directory=outputPath(f),r=invokeCLI(f,files,'--create',
      [tools.compilerPath,f.nativeSigningKeyPath,directory,'--now','2026-01-01T00:00:00.000Z']);
    assert.ifError(r.error);assert.notEqual(r.status,0);assert.ok(!existsSync(directory));
  });
});
