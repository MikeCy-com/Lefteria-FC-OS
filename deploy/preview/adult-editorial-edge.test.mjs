import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { generateEdge, entryRouteGroups, bearerRouteGroups } from './generate-edge.mjs';

const contractFile=new URL('../../contracts/openapi.json',import.meta.url);
const contract=JSON.parse(await readFile(contractFile,'utf8'));
const host='srv1649602.hstgr.cloud';
const digest='a'.repeat(64);
const paths=['/api/admin/hub/training-adult-editorial','/api/admin/hub/training-adult-publication'];
const match=(entries,method,path)=>entries.some(e=>e.method===method&&new RegExp(e.expression).test(path));

test('adult editorial has no default route and is not included in generic or Bearer entries',()=>{
  const edge=generateEdge(contract,host,digest);
  assert.doesNotMatch(edge,/adult_editorial_post|training-adult/);
  assert.match(edge,/handle @api \{[\s\S]*?respond "" 404/);
  for(const path of paths){
    for(const groups of [entryRouteGroups(contract),bearerRouteGroups(contract)]){
      for(const method of ['GET','HEAD','POST','PUT','PATCH','DELETE','OPTIONS']) assert.equal(match(groups,method,path),false);
    }
    const tampered=structuredClone(contract);
    tampered.paths[path]={post:{security:[{WebAdmin:[]}]}};
    assert.throws(()=>generateEdge(tampered,host,digest,{adultEditorial:true}),/Unreviewed admin API/);
  }
  assert.throws(()=>generateEdge(contract,host,digest,{adultEditorial:'true'}),/must be explicit/);
});

test('opt-in adds only two exact cookie POST routes and keeps other policy byte-identical',()=>{
  const normal=generateEdge(contract,host,digest);
  const optional=generateEdge(contract,host,digest,{adultEditorial:true});
  const matcher=optional.match(/^  @adult_editorial_post \{\n    method POST\n    path_regexp adult_editorial_post ([^\n]+)\n    #[^\n]+\n    vars \{http\.request\.orig_uri\} ([^\n]+)\n  \}\n/m);
  const handler=optional.match(/^    handle @adult_editorial_post \{\n[\s\S]*?^    \}\n/m);
  assert.ok(matcher&&handler);
  assert.ok(optional.indexOf(handler[0])<optional.indexOf('handle @api {'));
  const pattern=new RegExp(matcher[1]);
  assert.deepEqual(matcher[2].split(' '),paths);
  for(const path of paths){
    assert.ok(pattern.test(path));
    for(const variant of [path+'/',path+'/extra',path+'x',path.replace('/hub/','//hub/'),
      path.replace('/hub/','/HUB/'),path.replace('/hub/','/hub%2f'),path.replace('/admin/','/mobile/')]){
      assert.equal(pattern.test(variant),false,variant);
    }
  }
  for(const path of ['/api/admin/hub','/api/admin/hub/training-adult','/api/admin/hub/training-adult-lesson',
    '/api/mobile/hub/training-delivery/lesson-continue','/api/mobile/hub/training-adult']){
    assert.equal(pattern.test(path),false,path);
  }
  assert.match(handler[0],/reverse_proxy api:8080 \{\n        header_up -Authorization/);
  assert.doesNotMatch(handler[0],/header_up .*Cookie|Access-Control|Cache-Control.*max-age/);
  assert.match(optional,/Cache-Control "no-store"/);
  assert.equal(optional.replace(matcher[0],'').replace(handler[0],''),normal);
});

test('opted-in paths are pinned to exact hidden WebAdmin application handlers',async()=>{
  for(const [index,name] of ['AdminTrainingAdultEditorialEndpoints','AdminTrainingAdultPublicationEndpoints'].entries()){
    const source=await readFile(new URL(`../../backend/src/LefteriaFc.Api/Hub/${name}.cs`,import.meta.url),'utf8');
    assert.ok(source.includes(`Route = "${paths[index]}"`));
    assert.match(source,/MapPost\(Route, Execute\)/);
    assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
    assert.match(source,/Cookies\[WebAdminServices\.CookieName\]/);
    assert.match(source,/session\.User\.Role != "super_admin"/);
    assert.match(source,/academy:write/);
    assert.match(source,/"lefteria_fc_academy"/);
    assert.match(source,/request\.QueryString\.HasValue/);
    assert.match(source,/ExcludeFromDescription\(\)/);
  }
});

test('command-line opt-in is flag-only, refuses duplicates, and check must use the same setting',async()=>{
  const directory=await mkdtemp(join(tmpdir(),'lefteria-adult-editorial-edge-'));
  try{
    const output=join(directory,'Caddyfile');
    const run=(...options)=>spawnSync(process.execPath,[fileURLToPath(new URL('./generate-edge.mjs',import.meta.url)),
      '--contract',fileURLToPath(contractFile),'--host',host,'--output',output,...options],{encoding:'utf8'}).status;
    assert.equal(run('--allow-adult-editorial','true'),1);
    assert.equal(run('--allow-adult-editorial','--allow-adult-editorial'),1);
    assert.equal(run('--allow-adult-editorial'),0);
    assert.equal(run('--check'),1);
    assert.equal(run('--check','--allow-adult-editorial'),0);
    assert.equal(run('--allow-adult-editorial'),1,'No overwriting existing files');
  }finally{await rm(directory,{force:true,recursive:true});}
});
