import test from 'node:test';
import assert from 'node:assert/strict';
import {constants,createCipheriv,createHash,generateKeyPairSync,publicEncrypt,randomBytes} from 'node:crypto';
import {associatedData,decryptHandoff,runnerKeyId} from '../../ops/zev/run-build-dispatch.mjs';
const hash=v=>createHash('sha256').update(v).digest('hex');
test('encrypted runner handoff binds exact bytes, revision and runner key',()=>{
  const {privateKey,publicKey}=generateKeyPairSync('rsa',{modulusLength:3072});
  const bundle={schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',head_sha:'a'.repeat(40),check_id:'2',
    path:'backend/src/Foo.cs',start_line:12,original_lines:['old','line'],replacement_lines:['new'],error_codes:['CS0712']};
  const text=JSON.stringify(bundle)+'\n',key=randomBytes(32),nonce=randomBytes(12);
  const envelope={schema_version:1,cycle_id:'11111111-2222-4333-8444-555555555555',revision:2,
    bundle_sha256:hash(text),key_sha256:runnerKeyId(privateKey)};
  const cipher=createCipheriv('aes-256-gcm',key,nonce);cipher.setAAD(associatedData(envelope));
  const bytes=Buffer.concat([cipher.update(text),cipher.final()]);
  Object.assign(envelope,{wrapped_key:publicEncrypt({key:publicKey,padding:constants.RSA_PKCS1_OAEP_PADDING,oaepHash:'sha256'},key).toString('base64'),
    nonce:nonce.toString('base64'),tag:cipher.getAuthTag().toString('base64'),ciphertext:bytes.toString('base64')});
  assert.deepEqual(decryptHandoff(envelope,privateKey).bundle,bundle);
  assert.equal(decryptHandoff(envelope,privateKey).handoff.bundle_json,text);
  assert.throws(()=>decryptHandoff(envelope,privateKey,true));
  const retestNonce=randomBytes(12);
  const retestCipher=createCipheriv('aes-256-gcm',key,retestNonce);retestCipher.setAAD(associatedData(envelope,true));
  const retestBytes=Buffer.concat([retestCipher.update(text),retestCipher.final()]);
  const retestEnvelope={...envelope,nonce:retestNonce.toString('base64'),tag:retestCipher.getAuthTag().toString('base64'),ciphertext:retestBytes.toString('base64')};
  assert.deepEqual(decryptHandoff(retestEnvelope,privateKey,true).bundle,bundle);
  assert.throws(()=>decryptHandoff(retestEnvelope,privateKey));
  for(const bad of [{...envelope,revision:5},{...envelope,cycle_id:'22222222-2222-4333-8444-555555555555'},
    {...envelope,bundle_sha256:'0'.repeat(64)},{...envelope,tag:Buffer.alloc(16).toString('base64')},
    {...envelope,ciphertext:Buffer.alloc(bytes.length).toString('base64')},{...envelope,key_sha256:'0'.repeat(64)},
    {...envelope,release_authorized:true}])assert.throws(()=>decryptHandoff(bad,privateKey));
});
