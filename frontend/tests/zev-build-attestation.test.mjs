import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync,verify} from 'node:crypto';
import {DOMAIN,FOLLOWUP_DOMAIN,validateHandoff,buildAttestation,buildFollowupAttestation} from '../../ops/zev/run-cycle.mjs';
import {verifySignedPublication} from '../../ops/zev/publish-repair.mjs';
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

test('signed publisher verifies exact approval, pinned runner key, receipt and current handoff',()=>{
  const {privateKey,publicKey}=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  const der=publicKey.export({format:'der',type:'spki'}),signer=hash(der),receiptBytes=bytes(receipt);
  const {envelope}=buildAttestation(handoff,receiptBytes,now,privateKey);
  const file=v=>Buffer.from(JSON.stringify(v,null,2)+'\n');
  const attestation=file(envelope),approval=hash(attestation);
  const check=(changes={})=>{
    const v={handoff,receiptBytes,attestation,der,approval,signer,at:now,...changes};
    return verifySignedPublication(v.handoff,v.receiptBytes,v.attestation,v.der,v.approval,v.signer,v.at);
  };
  const result=check();
  assert.deepEqual(result.bundle,bundle);assert.deepEqual(result.receipt,receipt);
  assert.equal(result.evidence.signer_sha256,signer);
  assert.equal(result.evidence.signed_payload_sha256,hash(envelope.payload));
  assert.equal(result.evidence.attestation_file_sha256,approval);
  assert.equal(result.evidence.receipt_sha256,hash(receiptBytes));
  for(const changed of [{approval:'0'.repeat(64)},{signer:'0'.repeat(64)},
    {receiptBytes:Buffer.concat([receiptBytes,Buffer.from(' ')])},{handoff:{...handoff,revision:5}},
    {handoff:{...handoff,cycle_id:'22222222-2222-4333-8444-555555555555'}},
    {at:new Date(now.getTime()+86400001)},{at:new Date(now.getTime()-300001)}])
    assert.throws(()=>check(changed));
  const other=generateKeyPairSync('ec',{namedCurve:'prime256v1'}).publicKey.export({format:'der',type:'spki'});
  assert.throws(()=>check({der:other,signer:hash(other)}));
  const tampered=file({...envelope,payload:envelope.payload+' '});
  assert.throws(()=>check({attestation:tampered,approval:hash(tampered)}));
  const noncanonical=Buffer.from(JSON.stringify(envelope));
  assert.throws(()=>check({attestation:noncanonical,approval:hash(noncanonical)}));
  const failed=bytes({...receipt,state:'profile_failed',exit_code:1});
  const failedAttestation=file(buildAttestation(handoff,failed,now,privateKey).envelope);
  assert.throws(()=>check({receiptBytes:failed,attestation:failedAttestation,approval:hash(failedAttestation)}));
});

test('follow-up test attestation cannot be used as ordinary publication evidence',()=>{
  const {privateKey,publicKey}=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
  const der=publicKey.export({format:'der',type:'spki'}),signer=hash(der),receiptBytes=bytes(receipt);
  const {envelope}=buildFollowupAttestation(handoff,receiptBytes,now,privateKey);
  const signature=Buffer.from(envelope.signature,'base64');
  const valid=domain=>verify('sha256',Buffer.from(domain+envelope.payload),{key:publicKey,dsaEncoding:'ieee-p1363'},signature);
  assert.equal(valid(FOLLOWUP_DOMAIN),true);
  assert.equal(valid(DOMAIN),false);
  const attestation=Buffer.from(JSON.stringify(envelope,null,2)+'\n');
  assert.throws(()=>verifySignedPublication(handoff,receiptBytes,attestation,der,hash(attestation),signer,now));
});
