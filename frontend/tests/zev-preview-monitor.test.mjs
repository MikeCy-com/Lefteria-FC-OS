import test from 'node:test';
import assert from 'node:assert/strict';
import {createHash,generateKeyPairSync,sign} from 'node:crypto';
import {previewSchemaDigest,previewSchemaBoundary,previewAuthorizedSchemaBoundary,containerHealth} from '../../ops/zev/preview-host-adapter.mjs';
import {validateBaselineTarget,classifyPreviewHttp,buildPreviewObservation,signPreviewObservation,
  previewMonitorOrigin,localPreviewFetcher} from '../../ops/zev/preview-health-monitor.mjs';
import {STAGING_CHECKS} from '../../ops/release/staging-mvp-preflight.mjs';
import {PREVIEW_RELEASE_DOMAIN,PREVIEW_HEALTH_DOMAIN,verifyPreviewReleasePlan,verifyReleaseObservation} from '../../ops/zev/release-control.mjs';
const h=(s,n=64)=>s.repeat(n),hash=v=>createHash('sha256').update(v).digest('hex');
const canonical=v=>v===null||typeof v!=='object'?JSON.stringify(v):Array.isArray(v)?'['+v.map(canonical).join(',')+']':
  '{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canonical(v[k])).join(',')+'}';
const operator=generateKeyPairSync('ec',{namedCurve:'prime256v1'}),monitor=generateKeyPairSync('ec',{namedCurve:'prime256v1'});
const der=k=>k.publicKey.export({format:'der',type:'spki'}),pin=k=>hash(der(k));
const now=new Date('2026-01-01T10:00:00.000Z'),later=s=>new Date(now.getTime()+s*1000).toISOString();
const baseline={release_id:'11111111-1111-4111-8111-111111111111',source_sha:h('a',40),
  images:{api:'sha256:'+h('a'),web:'sha256:'+h('b')}};
const current={release_id:'22222222-2222-4222-8222-222222222222',source_sha:h('d',40),
  images:{api:'sha256:'+h('d'),web:'sha256:'+h('e')}};
const allHealthy={evidence:STAGING_CHECKS.map(c=>({path:c.path,ok:true,status:Array.isArray(c.status)?c.status[0]:c.status,reason:'matched'}))};
const changed=(index,status,reason='unexpected_http_or_body')=>({evidence:allHealthy.evidence.map((r,i)=>
  i===index?{...r,ok:false,status,reason}:r)});
const dump=(guard,definition='CREATE TABLE public.example (id integer);')=>
  '--\n-- PostgreSQL database dump\n--\n\n\\restrict '+guard+'\n\n'+definition+'\n\n-- PostgreSQL database dump complete\n--\n\n\\unrestrict '+guard+'\n';
test('schema fingerprint ignores only random matching pg_dump outer guards, not schema changes',()=>{
  assert.equal(previewSchemaDigest(dump('abc123')),previewSchemaDigest(dump('def456')));
  assert.notEqual(previewSchemaDigest(dump('abc123')),previewSchemaDigest(dump('abc123','CREATE TABLE public.example (id bigint);')));
  assert.throws(()=>previewSchemaDigest(dump('abc123').replace('\\unrestrict abc123','\\unrestrict different')));
  assert.throws(()=>previewSchemaDigest(dump('abc123').replace('-- PostgreSQL database dump complete','')));
});
test('health classifier distinguishes confirmed failure, security regression and uncertain response',()=>{
  assert.deepEqual(classifyPreviewHttp(allHealthy),{readiness:'healthy',critical_smoke:'healthy'});
  assert.deepEqual(classifyPreviewHttp(changed(1,503)),{readiness:'failed',critical_smoke:'healthy'});
  assert.equal(classifyPreviewHttp(changed(7,200)).critical_smoke,'failed');
  assert.equal(classifyPreviewHttp(changed(1,401)).readiness,'unknown');
  assert.equal(classifyPreviewHttp(changed(1,undefined,'request_failed')).readiness,'unknown');
  assert.equal(classifyPreviewHttp(changed(4,503)).critical_smoke,'unknown');
  assert.deepEqual(classifyPreviewHttp({evidence:[]}),{readiness:'unknown',critical_smoke:'unknown'});
  assert.equal(containerHealth({Running:true,Health:{Status:'starting'}}),'unknown');
  assert.equal(containerHealth({Running:true,Health:{Status:'unhealthy'}}),'failed');
});
test('monitor signature uses independently pinned key and preview-only observation domain',()=>{
  const schema=previewSchemaDigest(dump('abc123'));
  const b=buildPreviewObservation({...baseline,schema_sha256:schema},{api:'healthy',web:'healthy'},allHealthy,1,now);
  const plan={schema_version:1,repository:'MikeCy-com/Lefteria-FC-OS',...current,scope:'academy-mvp',environment:'preview',
    target_id:'lefteria-os-preview',schema_sha256:schema,previous:{...baseline,schema_sha256:schema,healthy_evidence_sha256:hash(canonical(b))},
    artifact_evidence_sha256:h('1'),backup_sha256:h('2'),restore_drill_sha256:h('3'),rollback_rehearsal_sha256:h('4'),
    migration_mode:'none',auto_rollback:true,approved_at:now.toISOString(),expires_at:later(1800),rollback_until:later(3600)};
  const payload=canonical(plan),signature=sign('sha256',Buffer.from(PREVIEW_RELEASE_DOMAIN+payload),
    {key:operator.privateKey,dsaEncoding:'ieee-p1363'}).toString('base64');
  const proof=verifyPreviewReleasePlan({payload,signature},der(operator),pin(operator),now);
  const key=monitor.privateKey.export({format:'pem',type:'pkcs8'}),envelope=signPreviewObservation(b,Buffer.from(key),pin(monitor),pin(operator));
  assert.equal(verifyReleaseObservation(proof,envelope,der(monitor),pin(monitor),now).evidence_sha256,plan.previous.healthy_evidence_sha256);
  assert.throws(()=>signPreviewObservation(b,Buffer.from(key),pin(operator),pin(operator)));
  assert.throws(()=>signPreviewObservation({...b,environment:'production'},Buffer.from(key),pin(monitor),pin(operator)));
  assert.throws(()=>signPreviewObservation({...b,health:{...b.health,api:'maybe'}},Buffer.from(key),pin(monitor),pin(operator)));
  const wrong={payload:envelope.payload,signature:sign('sha256',Buffer.from('ZEV_RELEASE_HEALTH_V1\n'+envelope.payload),
    {key:monitor.privateKey,dsaEncoding:'ieee-p1363'}).toString('base64')};
  assert.throws(()=>verifyReleaseObservation(proof,wrong,der(monitor),pin(monitor),now));
  assert.throws(()=>validateBaselineTarget({...baseline,images:{...baseline.images,web:'latest'}}));
});
test('monitor network adapter refuses non-preview origin and credentials to any other URL without issuing requests',()=>{
  const base='https://preview.lefteriafc.cy:8443',gate='Basic '+Buffer.from('fixture:fixture').toString('base64');
  assert.equal(previewMonitorOrigin(base),base);
  for(const u of ['https://lefteriafc.cy:8443','http://preview.lefteriafc.cy:8443','https://preview.lefteriafc.cy','https://preview.lefteriafc.cy:8443/path'])
    assert.throws(()=>previewMonitorOrigin(u));
  const read=localPreviewFetcher(base,gate);
  assert.throws(()=>read('https://lefteriafc.cy/api/health/live',{method:'GET',headers:{Authorization:gate}}));
  assert.throws(()=>read(base+'/api/payments',{method:'GET',headers:{Authorization:gate}}));
  assert.throws(()=>read(base+'/api/health/live',{method:'POST',headers:{Authorization:gate}}));
});


test('application and monitor schema boundaries fail closed on changed actual schema or lost maintenance exclusion',()=>{
  const expected=previewSchemaDigest(dump('abc123')),postgresId=h('1');
  for(const operation of ['deploy pins','deploy compose','rollback pins','rollback compose','monitor signing']){
    let calls=0,effects=[];
    const invoke=(text,confirm=()=>true)=>previewSchemaBoundary({
      schemaSha256:expected,postgresId,readDump:id=>{assert.equal(id,postgresId);calls++;return text;},confirm},
      ()=>effects.push(operation));
    assert.throws(()=>invoke(dump('drift','CREATE TABLE public.example (id bigint);')),/preview_schema_changed/);
    assert.deepEqual(effects,[]);
    let checks=0;
    assert.throws(()=>invoke(dump('another'),()=>++checks===1),/preview_schema_boundary_unconfirmed/);
    assert.deepEqual(effects,[]);
    assert.throws(()=>invoke(dump('another'),()=>false),/preview_schema_boundary_unconfirmed/);
    assert.deepEqual(effects,[]);
    invoke(dump('random'));
    assert.equal(calls,3);
    assert.deepEqual(effects,[operation]);
  }
});

test('deploy and rollback recheck live authorization after reading the schema before either mutation',async()=>{
  for(const operation of ['deploy pins','deploy compose','rollback pins','rollback compose']){
    let authorized=true,effects=0;
    const input={schemaSha256:previewSchemaDigest(dump('original')),postgresId:h('1'),
      readDump:()=>{authorized=false;return dump('fresh');},confirm:()=>true};
    await assert.rejects(previewAuthorizedSchemaBoundary(input,async()=>authorized,()=>effects++),/preview_schema_boundary_unconfirmed/);
    assert.equal(effects,0,operation);
    await previewAuthorizedSchemaBoundary({...input,readDump:()=>dump('fresh')},async()=>true,()=>effects++);
    assert.equal(effects,1,operation);
  }
});
