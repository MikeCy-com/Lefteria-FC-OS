import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import test from 'node:test';
import {bearerRouteGroups,entryRouteGroups} from './generate-edge.mjs';

const contract=JSON.parse(await readFile(new URL('../../contracts/openapi.json',import.meta.url),'utf8'));
const allowed=(groups,method,path)=>groups.some(group=>group.method===method&&new RegExp(group.expression).test(path));
const id='11111111-2222-4333-8444-555555555555';
const mobile='/api/mobile/fan-community/social';
const admin='/api/admin/social/fan-content';
const advertising='/api/admin/marketing/fan-feed-placements';
const mobileRoutes=bearerRouteGroups(contract),adminRoutes=entryRouteGroups(contract);

test('moderation policy exposes only cookie-authenticated GET and PUT',()=>{
  for(const method of ['GET','PUT','POST','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(allowed(adminRoutes,method,admin+'/policy'),['GET','PUT'].includes(method));
    assert.equal(allowed(mobileRoutes,method,admin+'/policy'),false);
    assert.equal(allowed(adminRoutes,method,admin+'/policy/extra'),false);
  }
  const anonymous=structuredClone(contract);
  anonymous.paths[admin+'/policy'].put.security=[];
  assert.throws(()=>entryRouteGroups(anonymous),/security changed/);
});

test('fan community publication and processed media use exact mobile methods',()=>{
  for(const [path,methods] of [
    [mobile+'/capabilities',['GET']],[mobile+'/feed',['GET']],
    [mobile+'/posts/'+id,['GET','PUT','DELETE']],
    [mobile+'/posts/'+id+'/publication',['POST']],
    [mobile+'/posts/'+id+'/video/'+id,['PUT','DELETE']],
    [mobile+'/posts/'+id+'/video/'+id+'/content',['GET']],
    [mobile+'/posts/'+id+'/video/'+id+'/thumbnail',['GET']],
    [mobile+'/posts/'+id+'/images/1',['GET','POST','DELETE']]
  ])for(const method of ['GET','PUT','POST','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(allowed(mobileRoutes,method,path),methods.includes(method),method+' '+path);
    assert.equal(allowed(adminRoutes,method,path),false);
    assert.equal(allowed(mobileRoutes,method,path+'/extra'),false);
  }
});

test('review operations remain cookie-only without raw source or wildcard routes',()=>{
  for(const [method,path] of [
    ['GET',admin+'/posts'],['GET',admin+'/comments'],
    ['POST',admin+'/posts/'+id+'/review'],['POST',admin+'/comments/'+id+'/review'],
    ['GET',admin+'/posts/'+id+'/images/4'],['GET',admin+'/posts/'+id+'/video/'+id+'/content'],
    ['GET',admin+'/posts/'+id+'/video/'+id+'/thumbnail']
  ]){
    assert.equal(allowed(adminRoutes,method,path),true,method+' '+path);
    assert.equal(allowed(mobileRoutes,method,path),false);
    assert.equal(allowed(adminRoutes,method,path+'/extra'),false);
    assert.equal(allowed(adminRoutes,method==='GET'?'PUT':'GET',path),false);
  }
  for(const base of [mobile,admin])for(const path of [
    base+'/posts/not-a-post',base+'/posts/'+id+'/images/0',base+'/posts/'+id+'/images/5',
    base+'/posts/'+id+'/video/'+id+'/source',base+'/posts/'+id+'/video/'+id+'/raw',
    base+'/posts/'+id+'/video/not-a-video/content',base+'/private-all'
  ])for(const method of ['GET','POST','PUT','DELETE']){
    assert.equal(allowed(mobileRoutes,method,path),false,method+' '+path);
    assert.equal(allowed(adminRoutes,method,path),false,method+' '+path);
  }
});

test('fan target kinds are explicit and a new admin operation still needs review',()=>{
  for(const kind of ['fan','official','player'])
    assert.equal(allowed(mobileRoutes,'POST',mobile+'/targets/'+kind+'/'+id+'/relationships'),true);
  assert.equal(allowed(mobileRoutes,'POST',mobile+'/targets/guardian/'+id+'/relationships'),false);
  assert.equal(allowed(mobileRoutes,'POST',mobile+'/targets/player/'+'p'.repeat(129)+'/relationships'),false);
  assert.equal(allowed(mobileRoutes,'PUT',mobile+'/player-links/'+'p'.repeat(129)),false);
  const changed=structuredClone(contract);
  changed.paths[admin+'/private-export']={get:{security:[{WebAdmin:[]}],responses:{200:{description:'unreviewed'}}}};
  assert.throws(()=>entryRouteGroups(changed),/Unreviewed admin API/);
  const anonymous=structuredClone(contract);
  anonymous.paths[admin+'/posts'].get.security=[];
  assert.throws(()=>entryRouteGroups(anonymous),/security changed/);
});

test('fan advertising exposes only reviewed admin actions and exact authenticated playback images',()=>{
  for(const [path,methods] of [
    [advertising,['GET']],[advertising+'/sources',['GET']],
    [advertising+'/'+id,['PUT']],[advertising+'/'+id+'/publication',['POST']],
    [advertising+'/'+id+'/image',['GET','POST','DELETE']]
  ])for(const method of ['GET','PUT','POST','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(allowed(adminRoutes,method,path),methods.includes(method),method+' '+path);
    assert.equal(allowed(mobileRoutes,method,path),false);
    assert.equal(allowed(adminRoutes,method,path+'/extra'),false);
  }
  for(const path of [mobile+'/advertisements',mobile+'/advertisements/'+id+'/image']){
    assert.equal(allowed(mobileRoutes,'GET',path),true);
    assert.equal(allowed(adminRoutes,'GET',path),false);
    for(const method of ['POST','PUT','DELETE','PATCH'])assert.equal(allowed(mobileRoutes,method,path),false);
  }
  for(const path of [advertising+'/not-a-placement',advertising+'/'+id+'/raw',
    advertising+'/'+id+'/private-source',mobile+'/advertisements/not-a-placement/image',
    mobile+'/advertisements/'+id+'/draft',mobile+'/advertisements/'+id+'/publication'])
    for(const method of ['GET','POST','PUT','DELETE']){
      assert.equal(allowed(mobileRoutes,method,path),false,method+' '+path);
      assert.equal(allowed(adminRoutes,method,path),false,method+' '+path);
    }
  const changed=structuredClone(contract);
  changed.paths[advertising+'/unreviewed-export']={get:{security:[{WebAdmin:[]}],responses:{200:{description:'unreviewed'}}}};
  assert.throws(()=>entryRouteGroups(changed),/Unreviewed admin API/);
  const anonymous=structuredClone(contract);
  anonymous.paths[advertising].get.security=[];
  assert.throws(()=>entryRouteGroups(anonymous),/security changed/);
});
