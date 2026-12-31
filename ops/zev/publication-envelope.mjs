// Encrypted transport only. Authorization remains in the verified database
// lease and independent publisher policy, not in this envelope.
import {constants,createHash,createPublicKey,createPrivateKey,publicEncrypt,privateDecrypt,
  createCipheriv,createDecipheriv,randomBytes} from 'node:crypto';
import {validateHandoff} from './run-cycle.mjs';

const fail=code=>{throw Error(code);};
const hash=v=>createHash('sha256').update(v).digest('hex');
const hex=(v,n)=>typeof v==='string'&&v.length===n&&!/[^0-9a-f]/.test(v);
const guid=v=>typeof v==='string'&&v.length===36&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const exact=(v,k)=>v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===k.length&&k.every(x=>Object.hasOwn(v,x));
const decode=bytes=>new TextDecoder('utf-8',{fatal:true,ignoreBOM:true}).decode(bytes);
const max=131072;
function b64(v,min,max){
  if(typeof v!=='string'||v.length>Math.ceil(max/3)*4)fail('invalid_publication_encoding');
  const bytes=Buffer.from(v,'base64');
  if(bytes.length<min||bytes.length>max||bytes.toString('base64')!==v)fail('invalid_publication_encoding');
  return bytes;
}
function rsaPublic(der){
  if(!Buffer.isBuffer(der)||der.length<1||der.length>512)fail('invalid_publisher_public_key');
  const key=createPublicKey({key:der,format:'der',type:'spki'});
  if(key.asymmetricKeyType!=='rsa'||key.asymmetricKeyDetails?.modulusLength!==3072||
    !key.export({format:'der',type:'spki'}).equals(der))fail('publisher_rsa3072_required');
  return key;
}
export function publisherKeyId(key){
  const k=key?.type==='private'?key:createPrivateKey(key);
  if(k.asymmetricKeyType!=='rsa'||k.asymmetricKeyDetails?.modulusLength!==3072)fail('publisher_rsa3072_required');
  return hash(createPublicKey(k).export({format:'der',type:'spki'}));
}
export function publicationReportHash(envelope){
  if(!exact(envelope,['payload','signature'])||typeof envelope.payload!=='string'||
    Buffer.byteLength(envelope.payload)<1||Buffer.byteLength(envelope.payload)>8192||
    typeof envelope.signature!=='string'||envelope.signature.length!==88)fail('invalid_publication_report');
  b64(envelope.signature,64,64);
  return hash(envelope.payload+'\n'+envelope.signature);
}
function aad(e){return Buffer.from('ZEV_PUBLICATION_HANDOFF_V1\n'+e.cycle_id+'\n'+e.revision+'\n'+
  e.bundle_sha256+'\n'+e.report_sha256+'\n'+e.key_sha256);}
function validateArtifacts(handoff,receiptBytes,attestationBytes){
  const {bundle}=validateHandoff(handoff);
  if(!Buffer.isBuffer(receiptBytes)||receiptBytes.length<1||receiptBytes.length>32768||
    !Buffer.isBuffer(attestationBytes)||attestationBytes.length<1||attestationBytes.length>32768)
    fail('invalid_publication_artifact');
  const receiptText=decode(receiptBytes),attestationText=decode(attestationBytes);
  const receipt=JSON.parse(receiptText),attestation=JSON.parse(attestationText);
  if(!attestationBytes.equals(Buffer.from(JSON.stringify(attestation,null,2)+'\n')))fail('invalid_publication_attestation');
  const report=publicationReportHash(attestation),p=JSON.parse(attestation.payload);
  if(p?.cycle_id!==handoff.cycle_id||p?.revision!==handoff.revision||p?.bundle_sha256!==handoff.bundle_sha256||
    p?.head_sha!==bundle.head_sha||p?.check_id!==bundle.check_id||p?.path!==bundle.path||
    p?.receipt_sha256!==hash(receiptBytes)||p?.state!=='profile_passed'||p?.exit_code!==0||
    p?.release_authorized!==false||p?.full_ci_verified!==false||receipt?.state!=='profile_passed'||receipt?.exit_code!==0)
    fail('publication_artifact_mismatch');
  return {bundle,receiptText,attestationText,report};
}
export function encryptPublicationEnvelope(handoff,receiptBytes,attestationBytes,publicDer){
  const publicKey=rsaPublic(publicDer);
  const {receiptText,attestationText,report}=validateArtifacts(handoff,receiptBytes,attestationBytes);
  const e={schema_version:1,cycle_id:handoff.cycle_id,revision:handoff.revision,bundle_sha256:handoff.bundle_sha256,
    report_sha256:report,key_sha256:hash(publicDer)};
  const plaintext=Buffer.from(JSON.stringify({handoff,receipt_json:receiptText,attestation_json:attestationText}));
  const key=randomBytes(32),nonce=randomBytes(12);
  try{
    if(plaintext.length<1||plaintext.length>max)fail('publication_artifact_size');
    const cipher=createCipheriv('aes-256-gcm',key,nonce);cipher.setAAD(aad(e));
    const ciphertext=Buffer.concat([cipher.update(plaintext),cipher.final()]);
    return {...e,wrapped_key:publicEncrypt({key:publicKey,padding:constants.RSA_PKCS1_OAEP_PADDING,oaepHash:'sha256'},key).toString('base64'),
      nonce:nonce.toString('base64'),tag:cipher.getAuthTag().toString('base64'),ciphertext:ciphertext.toString('base64')};
  }finally{key.fill(0);plaintext.fill(0);}
}
export function decryptPublicationEnvelope(e,privateKey){
  if(!exact(e,['schema_version','cycle_id','revision','bundle_sha256','report_sha256','key_sha256','wrapped_key','nonce','tag','ciphertext'])||
    e.schema_version!==1||!guid(e.cycle_id)||![2,5].includes(e.revision)||!hex(e.bundle_sha256,64)||!hex(e.report_sha256,64)||
    !hex(e.key_sha256,64)||e.key_sha256!==publisherKeyId(privateKey))fail('invalid_publication_envelope');
  const key=privateDecrypt({key:privateKey,padding:constants.RSA_PKCS1_OAEP_PADDING,oaepHash:'sha256'},b64(e.wrapped_key,384,384));
  let plaintext;
  try{
    if(key.length!==32)fail('invalid_publication_key');
    const decipher=createDecipheriv('aes-256-gcm',key,b64(e.nonce,12,12));
    decipher.setAAD(aad(e));decipher.setAuthTag(b64(e.tag,16,16));
    plaintext=Buffer.concat([decipher.update(b64(e.ciphertext,1,max)),decipher.final()]);
    const v=JSON.parse(decode(plaintext));
    if(!exact(v,['handoff','receipt_json','attestation_json'])||typeof v.receipt_json!=='string'||typeof v.attestation_json!=='string')
      fail('invalid_publication_artifact');
    const receiptBytes=Buffer.from(v.receipt_json),attestationBytes=Buffer.from(v.attestation_json);
    const {report}=validateArtifacts(v.handoff,receiptBytes,attestationBytes);
    if(v.handoff.cycle_id!==e.cycle_id||v.handoff.revision!==e.revision||v.handoff.bundle_sha256!==e.bundle_sha256||
      report!==e.report_sha256)fail('publication_envelope_mismatch');
    return {handoff:v.handoff,receiptBytes,attestationBytes};
  }finally{key.fill(0);plaintext?.fill(0);}
}
