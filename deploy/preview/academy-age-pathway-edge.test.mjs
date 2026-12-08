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
const root='/api/mobile/hub/training-delivery/';
const reviewed={
  get:[root+'age-pathway','/api/mobile/hub/training-adult-pathway',root+'lesson-state',root+'lesson-continue/state'],
  post:[root+'lesson-start',root+'lesson-continue',root+'lesson-continue/finish']
};
const bypass = [...reviewed.get,...reviewed.post];
const permitted=(groups,method,path)=>groups.some(group=>group.method===method&&new RegExp(group.expression).test(path));

test('Academy age lane is absent in default and admin-only, rejects overlapping contract operations',()=>{
  const base=generateEdge(contract,host,digest);
  const adminOnly=generateEdge(contract,host,digest,{adultEditorial:true});
  assert.doesNotMatch(base,/academy_age_mobile_/u);
  assert.doesNotMatch(adminOnly,/academy_age_mobile_/u);
  assert.match(adminOnly,/@adult_editorial_post/u);
  for(const path of bypass){
    assert.equal(Object.hasOwn(contract.paths,path),false);
    for(const groups of [entryRouteGroups(contract),bearerRouteGroups(contract)])
      for(const method of ['GET','HEAD','POST','PUT','PATCH','DELETE','OPTIONS']) assert.equal(permitted(groups,method,path),false);
    const changed=structuredClone(contract);
    changed.paths[path]={put:{security:[{Mobile:[]}]}};
    for(const option of [false,true]) assert.throws(()=>generateEdge(changed,host,digest,{academyAgePathwayMobile:option}),/overlap requires new route review/);
    const undocumented=structuredClone(contract);
    undocumented.paths[path]={get:{security:[]}};
    assert.throws(()=>generateEdge(undocumented,host,digest),/overlap requires new route review/);
  }
  const normalized=structuredClone(contract);
  const parameter={name:'operation',in:'path',required:true,schema:{type:'string'}};
  normalized.paths[root+'{operation}']={parameters:[parameter],get:{security:[{Mobile:[]}]}};
  assert.throws(()=>generateEdge(normalized,host,digest),/overlap requires new route review/);
  assert.throws(()=>generateEdge(contract,host,digest,{academyAgePathwayMobile:'true'}),/must be explicit/);
});

test('opt-in exposes only exact listed original URIs and preserves independent admin opt-in',()=>{
  const defaults=generateEdge(contract,host,digest);
  const adminOnly=generateEdge(contract,host,digest,{adultEditorial:true});
  const mobileOnly=generateEdge(contract,host,digest,{academyAgePathwayMobile:true});
  const both=generateEdge(contract,host,digest,{academyAgePathwayMobile:true,adultEditorial:true});
  assert.doesNotMatch(mobileOnly,/@adult_editorial_post/u);
  let stripped=both;
  for(const method of Object.keys(reviewed)){
    const lines=both.split('\n'), key='academy_age_mobile_'+method;
    const index=lines.indexOf('  @'+key+' {');
    assert.ok(index>=0);
    const [identifier,verb,normalized,original,end]=lines.slice(index,index+5);
    assert.deepEqual([identifier,verb,end],['  @'+key+' {','    method '+method.toUpperCase(),'  }']);
    const pattern=new RegExp(normalized.replace('    path_regexp '+key+' ',''));
    assert.equal(original,'    vars {http.request.orig_uri} '+reviewed[method].join(' '));
    for(const path of reviewed[method]){
      assert.ok(pattern.test(path));
      for(const other of [path+'/',path+'/extra',path+'x',path.replace('/hub/','//hub/'),
        path.replace('/hub/','/HUB/'),path.replace('/hub/','/hub%2f'),path.replace('/mobile/','/admin/'),
        path+'?foo=bar']){
        assert.equal(pattern.test(other),false,other);
      }
    }
    for(const path of [...reviewed[method==='get'?'post':'get'],root.slice(0,-1),root+'other',
      '/api/mobile/auth/me','/api/admin/hub/training-adult-editorial','/api/public/news']){
      assert.equal(pattern.test(path),false,path);
    }
    const routeStart=lines.indexOf('    handle @'+key+' {');
    assert.ok(routeStart>0&&routeStart<lines.indexOf('    handle @api {'));
    const handler=lines.slice(routeStart,lines.indexOf('    }',routeStart)+1).join('\n')+'\n';
    assert.match(handler,/vars preview_cache_control "private, no-store"\n      reverse_proxy api:8080 \{\n        header_up -Cookie/u);
    assert.doesNotMatch(handler,/Authorization.*-|Access-Control|max-age/u);
    stripped=stripped.replace(lines.slice(index,index+5).join('\n')+'\n','').replace(handler,'');
  }
  assert.match(stripped,/vars preview_cache_control no-store/u);
  stripped=stripped.replace('  vars preview_cache_control no-store\n','')
    .replace('Cache-Control "{http.vars.preview_cache_control}"','Cache-Control "no-store"');
  assert.equal(stripped,adminOnly);
  assert.equal(defaults.includes('Cache-Control "no-store"'),true);
});

test('already merged age handlers are exact hidden tracked Mobile source',async()=>{
  for(const [method,path,name] of [
    ['Get',reviewed.get[1],'MobileTrainingAcademyAdultPathwayEndpoints'],
    ['Get',reviewed.get[2],'MobileTrainingAcademyLessonStateEndpoints'],
    ['Post',reviewed.post[0],'MobileTrainingAcademyLessonStartEndpoints'],
    ['Post',reviewed.post[1],'MobileTrainingAcademyLessonContinuationReadEndpoints'],
    ['Post',reviewed.post[2],'MobileTrainingAcademyLessonContinuationFinishEndpoints']
  ]){
    const fromApi=new URL(`../../backend/src/LefteriaFc.Api/Hub/${name}.cs`,import.meta.url);
    const source=await readFile(fromApi,'utf8');
    assert.ok(source.includes(`Route = "${path}"`)||source.includes(`Map${method}("${path}"`));
    assert.match(source,new RegExp(`Map${method}\\(`));
    assert.match(source,/RequireAuthorization\(IdentityServices\.Policy\)/u);
    assert.match(source,/TrainingGeneration/u);
    assert.match(source,/ExcludeFromDescription\(\)/u);
  }
});

test('CLI validates independent age switch mode and refuses unrestricted values or duplicates',async()=>{
  const directory=await mkdtemp(join(tmpdir(),'lefteria-age-mobile-edge-'));
  const opt='--allow-academy-age-pathway-mobile';
  try{
    const output=join(directory,'Caddyfile');
    const run=(...options)=>spawnSync(process.execPath,[fileURLToPath(new URL('./generate-edge.mjs',import.meta.url)),
      '--contract',fileURLToPath(contractFile),'--host',host,'--output',output,...options],{encoding:'utf8'}).status;
    assert.equal(run(opt,'true'),1);
    assert.equal(run(opt,opt),1);
    assert.equal(run(opt),0);
    assert.equal(run('--check'),1);
    assert.equal(run('--check','--allow-adult-editorial'),1);
    assert.equal(run('--check',opt),0);
    assert.equal(run(opt),1,'No file overwrite');
  }finally{await rm(directory,{force:true,recursive:true});}
});
