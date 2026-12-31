import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync,verify} from 'node:crypto';
import {DOMAIN,validateHandoff,buildAttestation} from '../../ops/zev/run-cycle.mjs';
const hash=v=>createHash('sha256').update(v).digest('hex');
const sha='a'.repeat(40),path='backend/src/Foo.cs',cycle_id='11111111-2222-4333-8444-555555555555';
const bundle={schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:sha,check_id:'2',path,start_line:2,
  original_lines:['old'],replacement_lines:['new'],error_codes:['CS0712']};
const bundle_json=JSON.stringify(bundle)+'\n';
const handoff={schema_version:1,cycle_id,revision:2,bundle_sha256:hash(bundle_json),bundle_json};
const receipt={schema_version:1,head_sha:sha,check_id:'2',path,profile:'backend',image_id:'sha256:'+'1'.repeat(64),
  base_blob_sha:'b'.repeat(40),candidate_blob_sha:'c'.repeat(40),patch_sha256:'d'.repeat(64),
  source_entries:2,source_bytes:100,archive_bytes:10240,archive_sha256:'e'.repeat(64),state:'profile_passed',
  exit_code:0,container_removed:true,repository_modified:false,full_ci_verified:false,release_authorized:false};
const bytes=v=>Buffer.from(JSON.stringify(v)+'\n');
const now=new Date('2026-12-31T12:00:00Z');
test('handoff binds exact original JSON bytes to cycle/revision',()=>{
  assert.deepEqual(validateHandoff(handoff).bundle,bundle);
  for(const bad of [{...handoff,bundle_json:bundle_json+' '},{...handoff,revision:3},{...handoff,cycle_id:'wrong'},
    {...handoff,approved:true},{...handoff,bundle_sha256:'0'.repeat(64)}])assert.throws(()=>validateHandoff(bad));
});
test('P-256 attestation binds runner receipt and rejects tampering or invalid state',()=>{
  const {privateKey,publicKey}=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  const {envelope,signer_sha256}=buildAttestation(handoff,bytes(receipt),now,privateKey);
  const payload=JSON.parse(envelope.payload),signature=Buffer.from(envelope.signature,'base64');
  assert.equal(signature.length,64);
  assert.equal(payload.cycle_id,cycle_id);assert.equal(payload.bundle_sha256,handoff.bundle_sha256);
  assert.equal(payload.receipt_sha256,hash(bytes(receipt)));assert.equal(payload.full_ci_verified,false);
  assert.equal(payload.release_authorized,false);
  assert.equal(signer_sha256,hash(publicKey.export({format:'der',type:'spki'})));
  const check=text=>verify('sha256',Buffer.from(DOMAIN+text),{key:publicKey,dsaEncoding:'ieee-p1363'},signature);
  assert.equal(check(envelope.payload),true);
  assert.equal(check(envelope.payload+' '),false);
  assert.equal(check(envelope.payload.replace(cycle_id,'22222222-2222-4333-8444-555555555555')),false);
  assert.equal(Object.hasOwn(payload,'bundle_json'),false);
  for(const bad of [{...receipt,exit_code:1},{...receipt,container_removed:false},{...receipt,head_sha:'0'.repeat(40)},
    {...receipt,profile:'frontend'},{...receipt,release_authorized:true},{...receipt,log:'untrusted'},
    {...receipt,state:'timed_out',exit_code:0}])assert.throws(()=>buildAttestation(handoff,bytes(bad),now,privateKey));
  assert.equal(JSON.parse(buildAttestation(handoff,bytes({...receipt,state:'timed_out',exit_code:null}),now,privateKey).envelope.payload).state,'timed_out');
  const wrong=generateKeyPairSync('ec',{namedCurve:'secp384r1'}).privateKey;
  assert.throws(()=>buildAttestation(handoff,bytes(receipt),now,wrong),/p256/);
});
