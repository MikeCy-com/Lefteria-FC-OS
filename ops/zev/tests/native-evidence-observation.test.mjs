import assert from 'node:assert/strict';
import {test} from 'node:test';
import {verify,generateKeyPairSync} from 'node:crypto';
import {spawnSync} from 'node:child_process';
import {readFileSync} from 'node:fs';
import {join} from 'node:path';
import {nativeObservationFixture} from './helpers/native-observation-fixture.mjs';
import {configured,realOptions,hash,pretty,copy} from './helpers/native-build-fixture.mjs';
import {NATIVE_OBSERVATION_DOMAIN} from '../native-evidence-observation.mjs';

if((process.env.ZEV_REQUIRE_REAL_SOLVER==='1'||process.env.ZEV_REQUIRE_REAL_COMPILER==='1')&&!configured)
  throw Error('Actual verifier, solver and compiler are required for native observation checks.');

test('actual retained archive observation binds source proof, native provenance, dossier and separate signature',realOptions,async t=>{
  const f=nativeObservationFixture(t);const result=await f.observe();const r=result.report;
  assert.equal(Object.keys(r).length,60);assert.equal(r.candidate_commit_sha,f.candidateCommit);
  assert.equal(r.artifact_sha256,hash(readFileSync(f.native.artifact_file)));assert.equal(r.artifact_kind,'go_package_archive');
  assert.equal(r.build_attestation_payload_sha256,f.dossier.attestation_sha256);
  assert.equal(r.build_attestation_file_sha256,hash(f.buildAttestationBytes));
  assert.notEqual(r.build_attestation_payload_sha256,r.build_attestation_file_sha256);
  assert.equal(r.source_path,f.sourcePath);assert.equal(r.repaired_path,f.repairedPath);
  assert.equal(r.source_evidence_sha256,hash(f.sourcePacketBytes));assert.equal(r.native_evidence_sha256,hash(readFileSync(f.native.evidence_file)));
  assert.equal(Date.parse(r.valid_until),Math.min(Date.parse(r.source_expires_at),Date.parse(r.native_expires_at),
    Date.parse(r.build_finished_at)+86400000,Date.parse(r.observed_at)+120000));
  assert.deepEqual([r.source_contract_verified,r.compilation_observed,r.artifact_provenance_verified,
    r.compiler_correctness_verified,r.compiled_semantics_verified,r.repaired_source_verified,r.release_authorized],
    [true,true,true,false,false,false,false]);
  assert.equal(verify('sha256',Buffer.from(NATIVE_OBSERVATION_DOMAIN+result.envelope.payload),
    {key:f.observerKeys.publicKey,dsaEncoding:'ieee-p1363'},Buffer.from(result.envelope.signature,'base64')),true);
  assert.equal(verify('sha256',Buffer.from('ZEV_CYCLE_HISTORY_V1\n'+result.envelope.payload),
    {key:f.observerKeys.publicKey,dsaEncoding:'ieee-p1363'},Buffer.from(result.envelope.signature,'base64')),false);
  for(const name of ['actor_id','source_bytes','signature','payload','signing_key_path','release_id'])assert.ok(!Object.hasOwn(r,name));
});

test('effective expiry is bounded by the original v1 build approaching24 hours',realOptions,async t=>{
  const f=nativeObservationFixture(t,{buildAgeMs:86400000-30000});const {report:r}=await f.observe();
  assert.equal(Date.parse(r.valid_until),Date.parse(r.build_finished_at)+86400000);
  assert.ok(Date.parse(r.valid_until)<Date.parse(r.native_expires_at));
  assert.ok(Date.parse(r.valid_until)-Date.parse(r.observed_at)<30000);
});

test('mismatched and changed dossier bindings refuse before report signing',realOptions,async t=>{
  const f=nativeObservationFixture(t),missing=join(f.root,'never-read-observer-key.pem');
  for(const [field,value] of Object.entries({cycle_id:'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee',revision:5,bundle_sha256:'e'.repeat(64),
    source_head_sha:'c'.repeat(40),draft_head_sha:'d'.repeat(40),path:'frontend/src/lib/Other.ts',check_id:'6789',
    signer_sha256:'a'.repeat(64),attestation_sha256:hash(f.buildAttestationBytes),payload:f.dossier.payload+' ',
    signature:'A'.repeat(86)+'==',report_sha256:'f'.repeat(64)})){
    await t.test(field,async()=>assert.rejects(f.observe({readDossier:()=>({...f.dossier,[field]:value}),signingKeyPath:missing}),
      /native_observation_(dossier_invalid|lineage_mismatch)/));
  }
  for(const field of ['branch','base_branch','check_id','reconciled_at','draft_head_sha','bundle_sha256','signature']){
    await t.test('changed during inspection: '+field,async()=>{
      let reads=0;
      await assert.rejects(f.observe({readDossier:()=>++reads===1?f.dossier:{...f.dossier,[field]:field==='reconciled_at'?
        new Date(Date.parse(f.dossier.reconciled_at)-1).toISOString():field==='draft_head_sha'?'d'.repeat(40):
        field==='bundle_sha256'?'c'.repeat(64):field==='signature'?'A'.repeat(86)+'==':'changed'},signingKeyPath:missing}),
      /native_observation_(dossier_invalid|lineage_changed)/);
    });
  }
  for(const added of ['actor_id','release_authorized'])await assert.rejects(f.observe({readDossier:()=>({...f.dossier,[added]:true}),
    signingKeyPath:missing}),/native_observation_dossier_invalid/);
  await assert.rejects(f.observe({readDossier:()=>({...f.dossier,branch:{unexpected:'object'}}),signingKeyPath:missing}),
    /native_observation_dossier_invalid/);
});

test('actual archive, source, contract, signer and native packet tampering refuse',realOptions,async t=>{
  const f=nativeObservationFixture(t),missing=join(f.root,'never-read-observer-key.pem');
  const changes={
    artifact:i=>{i.artifactBytes=Buffer.from(i.artifactBytes);i.artifactBytes[i.artifactBytes.length-3]^=1;},
    native_packet:i=>{i.packetBytes=Buffer.from(i.packetBytes);i.packetBytes[40]^=1;},
    source_packet:i=>{i.sourceEvidence={...i.sourceEvidence,packetBytes:pretty({...f.sourcePacket,unexpected:true})};},
    candidate:i=>{i.context={...i.context,candidate_commit_sha:'f'.repeat(40)};},
    contract:i=>{i.sourceEvidence={...i.sourceEvidence,context:{...f.sourceContext,contract_sha256:'e'.repeat(64)}};},
    signer:i=>{i.buildPublicKeyDer=generateKeyPairSync('ec',{namedCurve:'prime256v1'}).publicKey.export({format:'der',type:'spki'});},
    expired_context:i=>{i.context={...i.context,expires_at:new Date(Date.now()-1).toISOString()};}
  };
  for(const [name,change] of Object.entries(changes))await t.test(name,async()=>{
    await assert.rejects(f.observe({readEvidence:()=>{const v=f.readEvidence();change(v);return v;},signingKeyPath:missing}),
      error=>error instanceof Error&&!/ENOENT/.test(error.message));
  });
  let reads=0;
  await assert.rejects(f.observe({readEvidence:()=>{const v=f.readEvidence();if(++reads===2)changes.artifact(v);return v;},
    signingKeyPath:missing}),error=>error instanceof Error&&!/ENOENT/.test(error.message));
});

test('separate report purpose, current clock, bounded input and immutable returned metadata',realOptions,async t=>{
  const f=nativeObservationFixture(t);
  await assert.rejects(f.observe({now:new Date(0)}),/native_observation_configuration_invalid/);
  await assert.rejects(f.observe({report:{state:'verified'}}),/native_observation_configuration_invalid/);
  await assert.rejects(f.observe({signerSha256:hash(f.buildPublicKeyDer),signingKeyPath:join(f.root,'not-read')}),/native_observation_signer_reused/);
  await assert.rejects(f.observe({signerSha256:hash(f.sourcePublicKeyDer),signingKeyPath:join(f.root,'not-read')}),/native_observation_signer_reused/);
  await assert.rejects(f.observe({signerSha256:hash(f.nativePublicKeyDer),signingKeyPath:join(f.root,'not-read')}),/native_observation_signer_reused/);
  await assert.rejects(f.observe({signingKeyPath:f.sourceSigningKeyPath}),/native_observation_signer_invalid/);
  await assert.rejects(f.observe({readEvidence:()=>({...f.readEvidence(),artifactBytes:Buffer.alloc(1048577)})}),/native_observation_inputs_invalid/);
  const r=await f.observe();assert.ok(Object.isFrozen(r)&&Object.isFrozen(r.report)&&Object.isFrozen(r.envelope));
  assert.throws(()=>{r.report.release_authorized=true;},TypeError);
  const changed=copy(JSON.parse(r.envelope.payload));changed.release_authorized=true;
  assert.equal(verify('sha256',Buffer.from(NATIVE_OBSERVATION_DOMAIN+JSON.stringify(changed)),
    {key:f.observerKeys.publicKey,dsaEncoding:'ieee-p1363'},Buffer.from(r.envelope.signature,'base64')),false);
});

test('deadline and backward clock are rechecked after the asynchronous dossier read',realOptions,async t=>{
  const f=nativeObservationFixture(t),start=Date.now();let reads=0;
  t.mock.timers.enable({apis:['Date'],now:start});
  await assert.rejects(f.observe({readDossier:()=>{if(++reads===2)t.mock.timers.setTime(start-1);return f.dossier;}}),
    /native_observation_clock_changed/);
  t.mock.timers.reset();reads=0;
  t.mock.timers.enable({apis:['Date'],now:Date.now()});
  await assert.rejects(f.observe({readDossier:()=>{if(++reads===2)t.mock.timers.setTime(Date.parse(f.context.expires_at));return f.dossier;}}),
    /native_observation_expired/);
  t.mock.timers.reset();
});

test('installed observer CLI rejects imported reports, arbitrary targets and clock overrides',()=>{
  const script=new URL('../run-native-evidence-observation.mjs',import.meta.url).pathname;
  for(const args of [[],['--sign','report.json'],['--publish','not-a-cycle','2'],
    ['--publish','11111111-2222-4333-8444-555555555555','2','--now=2000-01-01T00:00:00Z']]){
    const r=spawnSync(process.execPath,[script,...args],{encoding:'utf8',timeout:5000});
    assert.equal(r.status,1);assert.equal(r.stdout,'');
    assert.equal(r.stderr,'ZEV native observation refused or unavailable. No release authorized.\n');
  }
});
