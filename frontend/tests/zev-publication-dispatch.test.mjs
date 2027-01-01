import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync} from 'node:crypto';
import {buildAttestation} from '../../ops/zev/run-cycle.mjs';
import {encryptPublicationEnvelope,decryptPublicationEnvelope,publisherKeyId,publicationReportHash} from '../../ops/zev/publication-envelope.mjs';
import {verifyPublicationLease,reviewedHeads,guardedPublicationApi} from '../../ops/zev/run-publication-dispatch.mjs';

const hash=v=>createHash('sha256').update(v).digest('hex');
const cycle_id='11111111-2222-4333-8444-555555555555',head='a'.repeat(40);
const bundle={schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:head,check_id:'2',path:'backend/src/Foo.cs',
  start_line:2,original_lines:['old'],replacement_lines:['new'],error_codes:['CS0712']};
const bundle_json=JSON.stringify(bundle)+'\n';
const handoff={schema_version:1,cycle_id,revision:2,bundle_sha256:hash(bundle_json),bundle_json};
const receipt={schema_version:1,head_sha:head,check_id:'2',path:bundle.path,profile:'backend',image_id:'sha256:'+'1'.repeat(64),
  base_blob_sha:'b'.repeat(40),candidate_blob_sha:'c'.repeat(40),patch_sha256:'d'.repeat(64),source_entries:2,
  source_bytes:100,archive_bytes:10240,archive_sha256:'e'.repeat(64),state:'profile_passed',exit_code:0,
  container_removed:true,repository_modified:false,full_ci_verified:false,release_authorized:false};
const now=new Date('2027-01-01T00:00:00Z');
const publisher=generateKeyPairSync('rsa',{modulusLength:3072});
const signer=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const publisherDer=publisher.publicKey.export({format:'der',type:'spki'});
const signerDer=signer.publicKey.export({format:'der',type:'spki'}),signerHash=hash(signerDer);
const receiptBytes=Buffer.from(JSON.stringify(receipt)+'\n');
const signed=buildAttestation(handoff,receiptBytes,now,signer.privateKey);
const attestationBytes=Buffer.from(JSON.stringify(signed.envelope,null,2)+'\n');
const envelope=encryptPublicationEnvelope(handoff,receiptBytes,attestationBytes,publisherDer);
const job={lease:'aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee',envelope,source_pull_number:1078,source_head_sha:head,
  attestation_sha256:hash(signed.envelope.payload),signer_sha256:signerHash,candidate_blob_sha:receipt.candidate_blob_sha,
  receipt_sha256:hash(receiptBytes)};

test('publication transport encrypts the exact signed runner artifacts and binds its recipient',()=>{
  assert.equal(envelope.key_sha256,publisherKeyId(publisher.privateKey));
  assert.equal(envelope.report_sha256,publicationReportHash(signed.envelope));
  assert.equal(Object.hasOwn(envelope,'bundle_json'),false);
  assert.equal(Object.hasOwn(envelope,'payload'),false);
  const decrypted=decryptPublicationEnvelope(envelope,publisher.privateKey);
  assert.deepEqual(decrypted.handoff,handoff);
  assert.deepEqual(decrypted.receiptBytes,receiptBytes);
  assert.deepEqual(decrypted.attestationBytes,attestationBytes);
  for(const changed of [{revision:5},{bundle_sha256:'f'.repeat(64)},{report_sha256:'f'.repeat(64)},
    {key_sha256:'f'.repeat(64)},{tag:Buffer.alloc(16).toString('base64')},{extra:true}])
    assert.throws(()=>decryptPublicationEnvelope({...envelope,...changed},publisher.privateKey));
  assert.throws(()=>encryptPublicationEnvelope(handoff,Buffer.concat([receiptBytes,Buffer.from(' ')]),attestationBytes,publisherDer));
});

test('publisher requires verified report, approved candidate, independent signer pin and reviewed head',()=>{
  const allowed=reviewedHeads([head]);
  const check=(v=job,heads=allowed,at=now)=>verifyPublicationLease(v,publisher.privateKey,signerDer,signerHash,heads,at);
  const proof=check();
  assert.deepEqual(proof.bundle,bundle);
  assert.deepEqual(proof.receipt,receipt);
  assert.equal(proof.evidence.signed_payload_sha256,job.attestation_sha256);
  for(const changed of [{attestation_sha256:'f'.repeat(64)},{receipt_sha256:'f'.repeat(64)},
    {candidate_blob_sha:'f'.repeat(40)},{source_head_sha:'f'.repeat(40)},{signer_sha256:'f'.repeat(64)},{source_pull_number:0}])
    assert.throws(()=>check({...job,...changed}));
  assert.throws(()=>check(job,reviewedHeads(['f'.repeat(40)])));
  assert.throws(()=>check(job,allowed,new Date(now.getTime()+86400001)));
  for(const bad of [[],[head,head],['main'],{heads:[head]}])assert.throws(()=>reviewedHeads(bad));
});

test('publication authority is checked again before each remote mutation',async()=>{
  const calls=[];let current=true,checks=0;
  const api=guardedPublicationApi(async(method,path)=>{calls.push([method,path]);return path;},async()=>{checks++;return current;});
  assert.equal(await api('GET','/pulls/1078'),'/pulls/1078');
  assert.equal(await api('POST','/git/blobs'),'/git/blobs');
  current=false;
  await assert.rejects(api('POST','/git/refs'),/publication_lease_revoked/);
  assert.equal(await api('GET','/pulls/1078'),'/pulls/1078');
  assert.deepEqual(calls,[['GET','/pulls/1078'],['POST','/git/blobs'],['GET','/pulls/1078']]);
  assert.equal(checks,2);
});
