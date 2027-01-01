import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync,sign,verify} from 'node:crypto';
import {buildReleaseStatus,signReleaseStatus,STATUS_DOMAIN} from '../../ops/zev/preview-release-status.mjs';
import {verifyPreviewReleasePlan,PREVIEW_RELEASE_DOMAIN} from '../../ops/zev/release-control.mjs';
import {zevReleaseBoard,releaseHealthFresh} from '../src/lib/admin/zev-release-status.ts';
const hash=v=>createHash('sha256').update(v).digest('hex'),h=(s,n=64)=>s.repeat(n);
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const operator=generateKeyPairSync('ec',{namedCurve:'prime256v1'}),status=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const der=k=>k.publicKey.export({format:'der',type:'spki'}),pin=k=>hash(der(k));
const now=new Date('2026-01-01T10:00:00.000Z'),later=s=>new Date(now.getTime()+s*1000).toISOString();
const release='11111111-1111-4111-8111-111111111111',previous='22222222-2222-4222-8222-222222222222';
const p={schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',scope:'academy-mvp',environment:'preview',
  target_id:'lefteria-os-preview',release_id:release,source_sha:h('a',40),images:{api:'sha256:'+h('a'),web:'sha256:'+h('b')},
  schema_sha256:h('c'),previous:{release_id:previous,source_sha:h('d',40),images:{api:'sha256:'+h('d'),web:'sha256:'+h('e')},
    schema_sha256:h('c'),healthy_evidence_sha256:h('4')},artifact_evidence_sha256:h('5'),backup_sha256:h('6'),
  restore_drill_sha256:h('7'),rollback_rehearsal_sha256:h('8'),migration_mode:'none',auto_rollback:true,
  approved_at:now.toISOString(),expires_at:later(1800),rollback_until:later(3600)};
const payload=canonical(p),signature=sign('sha256',Buffer.from(PREVIEW_RELEASE_DOMAIN+payload),
  {key:operator.privateKey,dsaEncoding:'ieee-p1363'}).toString('base64');
const proof=verifyPreviewReleasePlan({payload,signature},der(operator),pin(operator),now);
const options={executionEnabled:false,monitorEnabled:false,sequence:1,now};
const report=buildReleaseStatus(proof,null,null,options);
const board={configured:true,fresh:true,latest:report,history:[report]};
test('signed status is a bounded preview projection, not an execution token',()=>{
  const key=Buffer.from(status.privateKey.export({format:'pem',type:'pkcs8'}));
  const envelope=signReleaseStatus(report,key,pin(status),pin(operator),h('9'));
  assert.equal(verify('sha256',Buffer.from(STATUS_DOMAIN+envelope.payload),{key:status.publicKey,dsaEncoding:'ieee-p1363'},Buffer.from(envelope.signature,'base64')),true);
  assert.throws(()=>signReleaseStatus(report,key,pin(operator),pin(operator),h('9')));
  assert.throws(()=>buildReleaseStatus(proof,null,null,{...options,now:new Date(later(3601))}));
  assert.equal(report.production_authorized,false);
  assert.equal(report.observation,null);
});
test('dashboard rejects malformed, wrong-target, duplicate or unsafe reports and expires health',()=>{
  assert.equal(zevReleaseBoard(board,now.getTime()).fresh,true);
  assert.equal(zevReleaseBoard(board,now.getTime()+121000).fresh,false);
  for(const patch of [{environment:'production'},{production_authorized:true},{sequence:'1'},{state:'healthy'},
    {revision:0},{rollback_attempted:true},{plan_sha256:'fake'}]){
    const latest={...report,...patch};
    assert.equal(zevReleaseBoard({...board,latest,history:[latest]},now.getTime()),null);
  }
  assert.equal(zevReleaseBoard({...board,history:[report,report]},now.getTime()),null);
  const live={...report,monitor_enabled:true,observation:{release_id:previous,source_sha:p.previous.source_sha,sequence:2,
    observed_at:now.toISOString(),health:{api:'healthy',web:'healthy',readiness:'healthy',critical_smoke:'healthy'}}};
  const verified=zevReleaseBoard({...board,latest:live,history:[live]},now.getTime());
  assert.equal(releaseHealthFresh(verified,now.getTime()),true);
  assert.equal(releaseHealthFresh(verified,now.getTime()+121000),false);
});
