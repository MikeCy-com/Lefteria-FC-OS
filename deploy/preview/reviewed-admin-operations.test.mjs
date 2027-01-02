import assert from 'node:assert/strict';
import test from 'node:test';
import {readFile} from 'node:fs/promises';
import {entryRouteGroups,generateEdge,reviewedAdminEntries,
  reviewedHiddenAdminEntries} from './generate-edge.mjs';

const contract=JSON.parse(await readFile(
  new URL('../../contracts/openapi.json',import.meta.url),'utf8'));
const repoFile=async path=>readFile(new URL('../../'+path,import.meta.url),'utf8');
const permitted=(method,path,doc=contract)=>entryRouteGroups(doc)
  .some(group=>group.method===method&&new RegExp(group.expression).test(path));

test('fixed WebAdmin contract inventory is reviewed exactly by path, method and security',()=>{
  const guarded=Object.entries(contract.paths).flatMap(([path,operations])=>
    Object.entries(operations).filter(([method,operation])=>path.startsWith('/api/admin/')&&
      JSON.stringify(operation.security)==='[{"WebAdmin":[]}]')
      .map(([method])=>[method,path]));
  const reelOperations=Object.entries(contract.paths).filter(([path])=>path.startsWith('/api/admin/fan-reels'))
    .flatMap(([,verbs])=>Object.values(verbs).map(operation=>operation.operationId)).sort();
  assert.deepEqual(reelOperations,['ListAdminOfficialReels','ListOfficialReelModeration','ModerateOfficialReelComment',
    'PublishOrWithdrawOfficialReel','SaveOfficialReelDraft']);
  assert.deepEqual(Object.entries(contract.paths['/api/admin/social/fan-content/policy'])
    .map(([method,operation])=>[method,operation.operationId]),
    [['get','ReadFanContentPolicy'],['put','WriteFanContentPolicy']]);
  assert.equal(guarded.length,281);
  const reviewed=new Set(reviewedAdminEntries.map(([method,path])=>method+'|'+path));
  assert.equal(reviewed.size,264);
  for (const [method,suffix] of [['GET','subscription-history'],['GET','subscription-plans'],['PUT','subscription-plans']]) {
    const path='/api/admin/footvers/finance/'+suffix;
    assert.ok(reviewed.has(method.toLowerCase()+'|'+path));
    assert.equal(permitted(method,path),true);
  }
  assert.equal(permitted('PUT','/api/admin/footvers/finance/subscription-history'),false);
  assert.equal(permitted('POST','/api/admin/footvers/finance/subscription-plans'),false);
  assert.ok(reviewed.has('get|/api/admin/hub/playerx-progress'));
  assert.ok(reviewed.has('get|/api/admin/settings/providers/playerx'));
  assert.ok(reviewed.has('put|/api/admin/settings/providers/playerx'));
  for(const entry of ['get|/api/admin/website/shop-products','put|/api/admin/website/shop-products/{id}/image','post|/api/admin/website/shop-products/{id}/media'])assert.ok(reviewed.has(entry));
  assert.ok(reviewed.has('post|/api/admin/pos/products/{id}/media'));
  assert.ok(reviewed.has('post|/api/admin/club/media/{slot}'));
  assert.ok(reviewed.has('post|/api/admin/website/sponsorships/{kind}/{id}/media'));
  assert.ok(reviewed.has('post|/api/admin/website/news/{id}/media'));
  assert.ok(reviewed.has('post|/api/admin/website/news-drafts/{id}/media'));
  assert.ok(reviewed.has('post|/api/admin/website/pages/{slug}/media'));
  for(const [method,path] of reviewedAdminEntries){
    assert.equal(JSON.stringify(contract.paths[path]?.[method]?.security),'[{"WebAdmin":[]}]');
    assert.equal(permitted(method.toUpperCase(),
      (path==='/api/admin/club/media/{slot}' ? path.replace('{slot}','logo') :
      path==='/api/admin/website/sponsorships/{kind}/{id}/media' ? path.replace('{kind}','sponsor').replace('{id}','cms-'+'a'.repeat(32)) :
      path==='/api/admin/website/news-drafts/{id}/media' ? path.replace('{id}','draft_'+'a'.repeat(32)) :
      path.replaceAll('{slot}','1').replaceAll('{kind}','content').replaceAll('{agent}','teamwork')
        .replaceAll(/\{[A-Za-z_][A-Za-z0-9_]*\}/g,'11111111-2222-4333-8444-555555555555'))),
      true,method+' '+path);
  }
  assert.equal(new Set(guarded.map(([method,path])=>method+'|'+path)).size,281);
  assert.match(generateEdge(contract,'srv1649602.hstgr.cloud','a'.repeat(64)),
    /handle @entry_get/);
});
test('ZEV engineering exposes only the exact authenticated history, inspection, source, diagnosis and repair operations',()=>{
  const base='/api/admin/zev/engineering';
  for(const [method,path] of [['GET',base],['POST',base+'/inspect'],['POST',base+'/source'],['POST',base+'/diagnose'],['POST',base+'/repair']]){
    assert.ok(permitted(method,path));
    for(const wrong of ['GET','PUT','POST','DELETE','PATCH'].filter(verb=>verb!==method))
      assert.equal(permitted(wrong,path),false);
    assert.equal(permitted(method,path+'/extra'),false);
    assert.equal(permitted(method,path.replace('/admin/','/mobile/')),false);
  }
  const changed=structuredClone(contract);changed.paths[base+'/inspect'].post.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
  const sourceChanged=structuredClone(contract);sourceChanged.paths[base+'/source'].post.security=[];
  assert.throws(()=>entryRouteGroups(sourceChanged),/entry security changed/);
  const diagnosticChanged=structuredClone(contract);diagnosticChanged.paths[base+'/diagnose'].post.security=[];
  assert.throws(()=>entryRouteGroups(diagnosticChanged),/entry security changed/);
  const repairChanged=structuredClone(contract);repairChanged.paths[base+'/repair'].post.security=[];
  assert.throws(()=>entryRouteGroups(repairChanged),/entry security changed/);
});
test('ZEV engineering cycle queue exposes only exact authenticated operations',()=>{
  const base='/api/admin/zev/engineering/cycles';
  for(const [suffix,verbs] of [['',['GET','POST']],['/builds',['GET','POST']],['/control',['POST']],['/dispatch',['POST']],['/follow-up',['POST']],['/publication-approvals',['POST']],['/publications',['GET','POST']]]){
    const path=base+suffix;
    for(const verb of ['GET','POST','PUT','PATCH','DELETE'])assert.equal(permitted(verb,path),verbs.includes(verb));
    for(const verb of verbs){
      assert.equal(permitted(verb,path+'/extra'),false);
      assert.equal(permitted(verb,path.replace('/admin/','/mobile/')),false);
      const changed=structuredClone(contract);changed.paths[path][verb.toLowerCase()].security=[];
      assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
    }
  }
});
test('ZEV scheduled research has only the exact authenticated read and settings routes',()=>{
  const path='/api/admin/zev/research/schedule';
  for(const method of ['GET','PUT']){
    assert.ok(permitted(method,path));
    assert.equal(permitted(method,path+'/claim'),false);
    assert.equal(permitted(method,path.replace('/admin/','/mobile/')),false);
  }
  for(const verb of ['POST','PATCH','DELETE'])assert.equal(permitted(verb,path),false);
  const changed=structuredClone(contract);changed.paths[path].put.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('ZEV research ingress is limited to exact authenticated operations',()=>{
  const base='/api/admin/zev/research';
  for(const [method,path] of [['GET',base],['POST',base+'/search'],['POST',base+'/drafts']]){
    assert.ok(permitted(method,path));
    for(const wrong of ['GET','PUT','POST','DELETE','PATCH'].filter(verb=>verb!==method))
      assert.equal(permitted(wrong,path),false);
    assert.equal(permitted(method,path+'/extra'),false);
    assert.equal(permitted(method,path.replace('/admin/','/mobile/')),false);
  }
  const changed=structuredClone(contract);changed.paths[base+'/search'].post.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('ZEV named debtor report is only available at its exact private GET route',()=>{
  const path='/api/admin/zev/actions/debtors';
  assert.ok(permitted('GET',path));
  for(const verb of ['POST','PUT','PATCH','DELETE'])assert.equal(permitted(verb,path),false);
  assert.equal(permitted('GET',path+'/extra'),false);
  assert.equal(permitted('GET',path.replace('/admin/','/mobile/')),false);
  const changed=structuredClone(contract);changed.paths[path].get.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('ZEV execution accepts only its exact staff read and command routes',()=>{
  const base='/api/admin/zev/actions';
  for(const method of ['GET','POST']){
    assert.ok(permitted(method,base));
    assert.equal(permitted(method,base+'/shell'),false);
    assert.equal(permitted(method,base.replace('/admin/','/mobile/')),false);
  }
  for(const verb of ['PUT','DELETE','PATCH'])assert.equal(permitted(verb,base),false);
  const changed=structuredClone(contract);changed.paths[base].post.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('ZEV self-check only exposes one authenticated read with no source path',()=>{
  const path='/api/admin/zev/self-check';
  assert.ok(permitted('GET',path));
  assert.equal(permitted('GET',path+'/Program.cs'),false);
  assert.equal(permitted('GET',path.replace('/admin/','/mobile/')),false);
  for(const method of ['POST','PUT','PATCH','DELETE'])assert.equal(permitted(method,path),false);
  const changed=structuredClone(contract);changed.paths[path].get.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('ZEV private voice exposes exactly three authenticated POSTs',()=>{
  const base='/api/admin/zev/private-voice';
  for(const operation of ['transcribe','answer','speak']){
    const path=base+'/'+operation;
    assert.ok(permitted('POST',path));
    for(const verb of ['GET','PUT','DELETE','PATCH'])assert.equal(permitted(verb,path),false);
    assert.equal(permitted('POST',path+'/extra'),false);
    assert.equal(permitted('POST',path.replace('/admin/','/mobile/')),false);
    const changed=structuredClone(contract);changed.paths[path].post.security=[];
    assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
  }
  assert.equal(permitted('POST',base+'/execute'),false);
});
test('ZEV passive activity permits only its exact WebAdmin GET, with no sibling or mutation ingress',()=>{
  const path='/api/admin/zev/activity';
  assert.ok(permitted('GET',path));
  for(const method of ['POST','PUT','PATCH','DELETE','HEAD','OPTIONS'])assert.equal(permitted(method,path),false);
  for(const other of [path+'/',path+'/events',path+'/approve',path+'-stream',path.replace('/admin/','/mobile/')])
    assert.equal(permitted('GET',other),false);
  const anonymous=structuredClone(contract);anonymous.paths[path].get.security=[];
  assert.throws(()=>entryRouteGroups(anonymous),/entry security changed/);
  const mutation=structuredClone(contract);mutation.paths[path].post=structuredClone(mutation.paths[path].get);
  assert.throws(()=>entryRouteGroups(mutation),/Unreviewed admin API/);
  const sibling=structuredClone(contract);sibling.paths[path+'/events']={get:structuredClone(sibling.paths[path].get)};
  assert.throws(()=>entryRouteGroups(sibling),/Unreviewed admin API/);
});
test('ZEV brain ingress is limited to five exact authenticated operations',()=>{
  const base='/api/admin/zev/brain';
  for(const [method,path] of [['GET',base],['PUT',base+'/knowledge'],['POST',base+'/plans'],['POST',base+'/web'],['GET',base+'/creations']]){
    assert.ok(permitted(method,path));
    for(const wrong of ['GET','PUT','POST','DELETE','PATCH'].filter(verb=>verb!==method))
      assert.equal(permitted(wrong,path),false);
    assert.equal(permitted(method,path+'/extra'),false);
    assert.equal(permitted(method,path.replace('/admin/','/mobile/')),false);
  }
  assert.equal(permitted('POST',base+'/execute'),false);
  const changed=structuredClone(contract);changed.paths[base].get.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
  const web=structuredClone(contract);web.paths[base+'/web'].post.security=[];
  assert.throws(()=>entryRouteGroups(web),/entry security changed/);
  const feed=structuredClone(contract);feed.paths[base+'/creations'].get.security=[];
  assert.throws(()=>entryRouteGroups(feed),/entry security changed/);
});
test('ZEV monitor ingress is limited to four WebAdmin operations and canonical job IDs',()=>{
  const base='/api/admin/zev/monitor';
  const id='11111111-2222-4333-8444-555555555555';
  const reviewed=[['GET',base],['PUT',base+'/settings'],['POST',base+'/jobs'],['POST',base+'/jobs/'+id+'/cancel']];
  for(const [method,path] of reviewed){
    assert.ok(permitted(method,path),method+' '+path);
    for(const wrong of ['GET','PUT','POST','DELETE','PATCH'].filter(verb=>verb!==method))
      assert.equal(permitted(wrong,path),false,wrong+' '+path);
    assert.equal(permitted(method,path+'/extra'),false);
  }
  assert.equal(permitted('POST',base+'/jobs/not-a-uuid/cancel'),false);
  assert.equal(permitted('POST',base+'/execute'),false);
  assert.equal(permitted('POST',base.replace('/admin/','/mobile/')+'/jobs'),false);
  const changed=structuredClone(contract);
  changed.paths[base].get.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('ZEV release requests expose only exact authenticated request and cancel routes',()=>{
  const base='/api/admin/zev/release-requests';
  const reviewed=[['GET',base],['POST',base],['POST',base+'/cancel']];
  for(const [method,path] of reviewed){
    assert.ok(permitted(method,path),method+' '+path);
    assert.equal(permitted(method,path+'/extra'),false);
    assert.equal(permitted(method,path.replace('/admin/','/mobile/')),false);
  }
  for(const method of ['GET','POST','PUT','PATCH','DELETE'])
    for(const path of [base+'/deploy',base+'/execute',base+'/rollback',base+'/approve'])
      assert.equal(permitted(method,path),false);
  assert.equal(permitted('DELETE',base),false);
  assert.equal(permitted('GET',base+'/cancel'),false);
  const changed=structuredClone(contract);changed.paths[base].post.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('ZEV signed cycle history permits only its exact WebAdmin GET',()=>{
  const path='/api/admin/zev/cycle-history';
  assert.equal(contract.paths[path].get.operationId,'ReadZevCycleHistory');
  assert.ok(permitted('GET',path));
  for(const method of ['POST','PUT','PATCH','DELETE'])assert.equal(permitted(method,path),false);
  for(const bad of [path+'/',path+'/publish',path+'/execute',path.replace('/admin/','/mobile/')])
    assert.equal(permitted('GET',bad),false);
  const changed=structuredClone(contract);changed.paths[path].get.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('ZEV native observations permit only the exact owner-authenticated GET',()=>{
  const path='/api/admin/zev/native-evidence';
  assert.equal(contract.paths[path].get.operationId,'ReadZevNativeEvidence');
  assert.ok(permitted('GET',path));
  for(const method of ['POST','PUT','PATCH','DELETE'])assert.equal(permitted(method,path),false);
  for(const bad of [path+'/',path+'/publish',path+'/execute',path.replace('/admin/','/mobile/')])
    assert.equal(permitted('GET',bad),false);
  const changed=structuredClone(contract);changed.paths[path].get.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('ZEV preview release status allows only the exact authenticated GET',()=>{
  const path='/api/admin/zev/release-status';
  assert.equal(contract.paths[path].get.operationId,'ReadZevReleaseStatus');
  assert.ok(permitted('GET',path));
  for(const method of ['POST','PUT','PATCH','DELETE'])assert.equal(permitted(method,path),false);
  for(const bad of [path+'/',path+'/deploy',path+'/rollback',path.replace('/admin/','/mobile/')])
    assert.equal(permitted('GET',bad),false);
  const changed=structuredClone(contract);changed.paths[path].get.security=[];
  assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
});
test('PlayerX pricing stays on the exact WebAdmin plans endpoint and outside school and mobile ingress',()=>{
  const path='/api/admin/settings/providers/playerx/plans';
  for(const [method,id] of [['GET','ReadPlayerXPlans'],['POST','ManagePlayerXPlans']]){
    assert.equal(contract.paths[path][method.toLowerCase()].operationId,id);
    assert.ok(permitted(method,path));
    for(const bad of [path+'/',path+'/publish',path+'-public',path.replace('/admin/','/mobile/'),'/api/playerx/subscription/center'])
      assert.equal(permitted(method,bad),false,bad);
    for(const security of [[],[{MobileBearer:[]}],[{WebAdmin:[]},{}]]){
      const changed=structuredClone(contract);
      changed.paths[path][method.toLowerCase()].security=security;
      assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
    }
  }
  for(const method of ['PUT','DELETE','PATCH'])assert.equal(permitted(method,path),false);
  assert.ok(permitted('PUT','/api/admin/settings/providers/playerx'));
  assert.ok(permitted('GET','/api/admin/settings/providers/playerx'));
});

test('school ingress has exact methods, learner IDs and managed topics',()=>{
  const root='/api/admin/playerx/';
  for(const [method,path] of [['GET','reading'],['PUT','reading'],['POST','reading/weeks'],['POST','reading/studio'],['GET','agents'],['POST','agents/passing_decisions/runs'],
    ['POST','catalog/search'],['POST','learners/search']])assert.ok(permitted(method,root+path));
  for(const [method,path] of [['POST','reading'],['PUT','reading/answer'],['GET','reading/weeks'],['GET','reading/studio'],['POST','reading/studio/'],['POST','reading/weeks/'],['GET','reading/'],
    ['POST','agents'],['GET','agents/teamwork/runs'],['POST','agents/parent/runs'],
    ['GET','catalog/search'],['GET','learners/search'],['POST','learners/missing/access'],
    ['POST','learners/11111111-2222-4333-8444-555555555555/delete']])assert.ok(!permitted(method,root+path));
});
test('Academy fee editor allows exact authenticated read and publish routes only',()=>{
  const path='/api/admin/academy/registration-pricing';
  for(const method of ['GET','POST']) {
    assert.equal(permitted(method,path),true);
    assert.equal(permitted(method,path+'/other'),false);
  }
  for(const method of ['PUT','DELETE','PATCH']) assert.equal(permitted(method,path),false);
});
test('family report publication uses only the reviewed coach backend routes',()=>{
  for(const [method,path] of [
    ['GET','/api/admin/club/family-report-players'],
    ['POST','/api/admin/club/players/player-1/family-reports']
  ]){
    assert.equal(permitted(method,path),true);
    assert.equal(permitted(method==='GET'?'POST':'GET',path),false);
    assert.equal(permitted(method,path+'/private'),false);
  }
});
test('club administration operations are reached but never wrong verbs, trailing paths or unknown APIs',()=>{
  for(const [method,path] of [
    ['GET','/api/admin/football/audiences'],
    ['GET','/api/admin/football/calendar'],
    ['GET','/api/admin/health'],
    ['POST','/api/admin/assistant/intent'],
    ['GET','/api/admin/pos/sites/ci-allowed/stock-reconciliation'],
    ['GET','/api/admin/pos/cashier/registers/ci-restricted/sellable-stock'],
    ['POST','/api/admin/football/groups'],
    ['POST','/api/admin/football/groups/with-profile'],
    ['PUT','/api/admin/football/groups/ci-group/name'],
    ['GET','/api/admin/website/sponsorships'],
    ['POST','/api/admin/website/sponsorships/draft'],
    ['POST','/api/admin/website/sponsorships/native'],
    ['POST','/api/admin/website/sponsorships/publication'],
    ['GET','/api/admin/football/players'],
    ['GET','/api/admin/football/group-players'],
    ['POST','/api/admin/football/players/search'],
    ['PUT','/api/admin/football/assignments'],
    ['GET','/api/admin/football/territories'],
    ['POST','/api/admin/football/territories'],
    ['GET','/api/admin/football/territories/access'],
    ['PUT','/api/admin/football/territories/access'],
    ['GET','/api/admin/football/territories/metrics'],
    ['GET','/api/admin/access/users'],
    ['POST','/api/admin/access/users'],
    ['POST','/api/admin/academy/office/registrations/enroll'],
    ['POST','/api/admin/access/users/status'],
    ['POST','/api/admin/access/users/role'],
    ['POST','/api/admin/access/users/password'],
    ['GET','/api/admin/marketing/campaign-plans'],
    ['POST','/api/admin/marketing/campaign-plans'],
    ['GET','/api/admin/website/contact-inbox'],
    ['POST','/api/admin/website/contact-inbox'],
    ['POST','/api/public/contact'],
    ['GET','/api/admin/settings/social'],
    ['POST','/api/admin/settings/social/meta/start'],
    ['GET','/api/admin/settings/social/meta/callback'],
    ['POST','/api/admin/settings/social/meta/select'],
    ['POST','/api/admin/settings/social/disconnect'],
    ['GET','/api/admin/marketing/social-plans'],
    ['POST','/api/admin/marketing/social-plans'],
    ['GET','/api/admin/marketing/social-delivery'],
    ['POST','/api/admin/marketing/social-delivery'],
    ['POST','/api/admin/staff/coaches'],
    ['GET','/api/admin/academy/drills'],
    ['POST','/api/admin/academy/drills'],
    ['PUT','/api/admin/academy/drills/11111111-2222-4333-8444-555555555555'],
    ['GET','/api/admin/academy/training/plans'],
    ['POST','/api/admin/academy/training/plans'],
    ['GET','/api/admin/academy/training/plans/11111111-2222-4333-8444-555555555555/drills'],
    ['PUT','/api/admin/academy/training/plans/11111111-2222-4333-8444-555555555555/drills'],
    ['POST','/api/admin/academy/training/plans/11111111-2222-4333-8444-555555555555/drills/approve'],
    ['POST','/api/admin/academy/training/plans/11111111-2222-4333-8444-555555555555/submit'],
    ['GET','/api/admin/academy/training/plans/assigned-groups'],
    ['GET','/api/admin/academy/drills/proposals'],
    ['POST','/api/admin/academy/drills/proposals'],
    ['POST','/api/admin/academy/drills/proposals/linked'],
    ['POST','/api/admin/academy/drills/proposals/11111111-2222-4333-8444-555555555555/apply-revision'],
    ['GET','/api/admin/academy/training/plans/11111111-2222-4333-8444-555555555555/delivery'],
    ['PUT','/api/admin/academy/training/plans/11111111-2222-4333-8444-555555555555/delivery'],
    ['POST','/api/admin/auth/profile/name'],
    ['POST','/api/admin/auth/profile/password'],
    ['GET','/api/admin/auth/profile/contact-email'],
    ['GET','/api/admin/hub/fan-subscriptions/overview'],
    ['GET','/api/admin/hub/classroom-curriculum'],
    ['PUT','/api/admin/hub/classroom-curriculum/11111111-1111-4111-8111-111111111111'],
    ['GET','/api/admin/hub/players/ci-player/learning-position'],
    ['PUT','/api/admin/hub/players/ci-player/learning-position'],
    ['POST','/api/admin/auth/profile/contact-email']
  ]){
    assert.equal(permitted(method,path),true,method+' '+path);
    assert.equal(permitted(method,path+'/extra'),false,method+' '+path+'/extra');
    assert.equal(permitted('OPTIONS',path),false,'unreviewed method '+path);
  }
  for(const method of ['GET','POST','PUT','PATCH','DELETE','OPTIONS']){
    for(const path of ['/api/admin/future','/api/admin/football/unknown',
      '/api/admin/football/territories/unknown','/api/admin/football/group-players/extra',
      '/api/admin/access/users/delete','/api/admin/website/sponsorships/unknown',
      '/api/health/live','/api/openapi/v1.json'])
      assert.equal(permitted(method,path),false,method+' '+path);
  }
  assert.equal(reviewedHiddenAdminEntries.length,126);
  for(const verb of ['GET','PUT','PATCH','DELETE','HEAD','OPTIONS'])
    assert.equal(permitted(verb,'/api/admin/access/users/password'),false);
});
test('only private drill image reads and collection uploads reach the reviewed Academy group',async()=>{
  const source='backend/src/LefteriaFc.Api/Attendance/AdminAcademyDrillEndpoints';
  const group=await repoFile(source+'.cs');
  const endpoints=await repoFile(source+'.Images.cs');
  assert.match(group,/var group=endpoints\.MapGroup\("\/api\/admin\/academy\/drills"\)[^;]*\.RequireAuthorization\(WebAdminServices\.Policy\);/);
  assert.match(group,/MapDrillImages\(group\);/);
  const template='/api/admin/academy/drills/{drillId}/versions/{version}/images';
  const id='417e18ac-651c-4198-8d15-de20ef986652';
  const collection=template.replace('{drillId}',id).replace('{version}','1');
  assert.deepEqual([...endpoints.matchAll(/group\.Map(Get|Post)\("([^"]+)"/g)].map(m=>m.slice(1)),[
    ['Post','/{drillId:guid}/versions/{version:int}/images'],
    ['Get','/{drillId:guid}/versions/{version:int}/images'],
    ['Get','/{drillId:guid}/versions/{version:int}/images/{imageId:guid}']
  ]);
  assert.equal(endpoints.match(/\.ExcludeFromDescription\(\)/g)?.length,3);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,collection),['GET','POST'].includes(method));
    assert.equal(permitted(method,collection+'/'+id),method==='GET');
    for(const invalid of [collection+'/',collection+'/extra',collection+'/'+id+'/extra',
      collection.replace(id,'unknown'),collection.replace('admin','public'),collection.replace('images','videos'),
      ...['0','-1','1.1','10001'].map(n=>collection.replace('/1/','/'+n+'/'))])
      assert.equal(permitted(method,invalid),false,method+' '+invalid);
  }
  assert.equal(permitted('GET',collection.replace('/1/','/10000/')),true);
  const changed=structuredClone(contract);
  changed.paths[template]={get:{security:[{WebAdmin:[]}]}};
  assert.throws(()=>entryRouteGroups(changed),/Unreviewed|Promote/);
});
test('new shift-stock GET is reviewed by exact path, verb and current WebAdmin session',()=>{
  const path='/api/admin/pos/cashier/registers/{registerId}/sellable-stock';
  assert.equal(permitted('GET','/api/admin/pos/cashier/registers/ci-restricted/sellable-stock'),true);
  for(const method of ['POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,'/api/admin/pos/cashier/registers/ci-restricted/sellable-stock'),false);
  }
  for(const suffix of ['/extra','/../../products','/other/stock']){
    assert.equal(permitted('GET','/api/admin/pos/cashier/registers/ci-restricted/sellable-stock'+suffix),false);
  }
  const tampered=structuredClone(contract);
  tampered.paths[path].get.security=[];
  assert.throws(()=>entryRouteGroups(tampered),/Reviewed application entry security changed/);
  const unauthorized=structuredClone(contract);
  delete unauthorized.paths[path].get;
  assert.throws(()=>entryRouteGroups(unauthorized),/Reviewed application entry security changed/);
});

test('stock reconciler proxy permits only the exact hidden authenticated read',()=>{
  const p='/api/admin/pos/sites/site-xyz/stock-reconciliation';
  assert.equal(permitted('GET',p),true);
  for(const verb of ['POST','PUT','PATCH','DELETE','OPTIONS'])
    assert.equal(permitted(verb,p),false);
  assert.equal(permitted('GET',p+'/other'),false);
  assert.equal(permitted('GET','/api/admin/pos/sites/site-xyz/inventory-write'),false);
});
test('new/ambiguous admin APIs require explicit security and route review before publication',()=>{
  const future=structuredClone(contract);
  future.paths['/api/admin/forgotten-unreviewed']={get:{security:[{WebAdmin:[]}]}};
  assert.throws(()=>generateEdge(future,'srv1649602.hstgr.cloud','a'.repeat(64)),
    /Unreviewed admin API/);
  const wrong=structuredClone(contract);
  wrong.paths['/api/admin/football/groups'].post.security=[];
  assert.throws(()=>generateEdge(wrong,'srv1649602.hstgr.cloud','a'.repeat(64)),
    /entry security|Unreviewed/);
});
test('hidden admin routes are pinned to independently authorized source instead of broad prefixes',async()=>{
  const files=[
    'backend/src/LefteriaFc.Api/Football/AdminFootballTerritoryEndpoints.cs',
    'backend/src/LefteriaFc.Api/Football/AdminFootballTerritoryAccessEndpoints.cs',
    'backend/src/LefteriaFc.Api/Audiences/AdminRosterPlayerEndpoints.cs',
    'backend/src/LefteriaFc.Api/WebAdmin/AdminUserDirectoryEndpoints.cs',
    'backend/src/LefteriaFc.Api/Marketing/AcademyIntakeAdminEndpoints.cs',
    'backend/src/LefteriaFc.Api/Crm/AcademyGuardianProofEndpoints.cs',
    'backend/src/LefteriaFc.Api/WebAdmin/AdminSelfServiceEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminTrainingReviewEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminFanSubscriptionAgeEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminTrainingEducationalReleaseEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminTrainingStaffReleaseEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminTrainingCohortReleaseEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminTrainingCohortScheduleEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminTrainingCohortQueueEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminPlayerTrainingProgressEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminScopedTrainingProgressEndpoints.cs',
    'backend/src/LefteriaFc.Api/Hub/AdminHubEndpoints.cs'
  ];
  const sources=await Promise.all(files.map(repoFile));
  for(const source of sources)assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  for(const route of ['/api/admin/football/territories','/api/admin/football/group-players',
    '/api/admin/access/users','/api/admin/academy/intake',
    '/api/admin/academy/office/guardians',
    '/api/admin/auth/profile/name','/api/admin/auth/profile/password',
    '/api/admin/hub/fan-subscription-age','/api/admin/hub/training-reviews','/api/admin/hub/training-educational-release','/api/admin/hub/fan-subscriptions/overview'])
    assert.ok(sources.some(source=>source.includes(route)),'No secured source path '+route);
  const generator=await repoFile('deploy/preview/generate-edge.mjs');
  assert.doesNotMatch(generator,/path_regexp entry_.*\^\/api\/admin\/\[\^\/\]/);
  assert.match(generator,/Unreviewed admin API requires explicit preview route approval/);
  assert.match(generator,/Reviewed application entry security changed/);
});

test('training drill builder permits only reviewed read and write verbs and requires WebAdmin security',()=>{
  const route='/api/admin/academy/training/plans/{planId}/drills';
  const path=route.replace('{planId}','11111111-2222-4333-8444-555555555555');
  for(const verb of ['POST','PATCH','DELETE','HEAD','OPTIONS'])
    assert.equal(permitted(verb,path),false,verb+' '+path);
  for(const method of ['get','put']){
    const tampered=structuredClone(contract);
    tampered.paths[route][method].security=[];
    assert.throws(()=>entryRouteGroups(tampered),/Reviewed application entry security changed/);
  }
});

test('canonical group rename permits only reviewed PUT and enforces WebAdmin source authorization',async()=>{
  const path='/api/admin/football/groups/ci-group/name';
  assert.equal(permitted('PUT',path),true);
  for(const method of ['GET','POST','PATCH','DELETE','OPTIONS'])assert.equal(permitted(method,path),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Audiences/AdminGroupRenameEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('previously missing private workspace routes are explicitly reviewed and reject unlisted verbs',async()=>{
 const groups=[["WebAdmin/AdminPlayerProfileEndpoints.cs",["get /api/admin/football/players/archived","get /api/admin/football/players/{playerId}/private-profile","put /api/admin/football/players/{playerId}/private-profile","get /api/admin/football/players/{playerId}/private-profile/lifecycle","post /api/admin/football/players/{playerId}/private-profile/lifecycle","get /api/admin/football/players/{playerId}/private-profile/photo","post /api/admin/football/players/{playerId}/private-profile/photo","delete /api/admin/football/players/{playerId}/private-profile/photo"]],["WebAdmin/AdminProfilePhotoEndpoints.cs",["get /api/admin/auth/profile/photo","post /api/admin/auth/profile/photo","delete /api/admin/auth/profile/photo"]],["WebAdmin/AdminProviderSettingsEndpoints.cs",["get /api/admin/settings/providers/twilio"]],["Finance/FinanceSupplierPaymentEndpoints.cs",["get /api/admin/finance/supplier-payments","post /api/admin/finance/supplier-payments","post /api/admin/finance/supplier-payments/{requestId}/review"]],["Football/AdminAcademyLocationFinanceEndpoints.cs",["get /api/admin/football/territories/finance","get /api/admin/football/territories/finance/unallocated","post /api/admin/football/territories/finance/allocate"]],["Finance/FinanceSupplierReversalEndpoints.cs",["post /api/admin/finance/supplier-reversals","post /api/admin/finance/supplier-reversals/{reversalId}/review"]],["Finance/FinanceSupplierCreditEndpoints.cs",["post /api/admin/finance/supplier-credits","post /api/admin/finance/supplier-credits/{requestId}/review"]],["Finance/FinanceSupplierBillEndpoints.cs",["get /api/admin/finance/supplier-bills","post /api/admin/finance/supplier-bills","get /api/admin/football/territories/finance/supplier-bills","get /api/admin/football/territories/finance/supplier-payables"]],["Finance/FinanceOverviewEndpoints.cs",["get /api/admin/finance/overview"]],["Pos/AdminPosSiteEndpoints.cs",["get /api/admin/pos/sites","get /api/admin/pos/sites/{locationId}/finance","get /api/admin/pos/sites/{locationId}/sales","post /api/admin/pos/sites/academy-locations","get /api/admin/pos/sites/terminal-setup","post /api/admin/pos/sites/terminals","put /api/admin/pos/sites/terminals/{registerId}/operators","post /api/admin/pos/sites/shifts/{shiftId}/recover-close","get /api/admin/pos/sites/recovery-review-queue","post /api/admin/pos/sites/shifts/{shiftId}/independent-count"]],["Pos/AdminPosVatSettingsEndpoints.cs",["get /api/admin/finance/pos-vat","get /api/admin/finance/pos-vat/assignments","post /api/admin/finance/pos-vat/proposals","get /api/admin/finance/pos-vat/reviews","post /api/admin/finance/pos-vat/proposals/{proposalId}/review"]],["Payabl/AcademyFeeEndpoints.cs",["post /api/admin/finance/payabl/training-fees/{feeId}/cancel","post /api/admin/finance/payabl/training-fees/cancel-player-future"]]];
 const known=new Set(reviewedHiddenAdminEntries.map(([method,path])=>method+' '+path));
 for(const [file,operations] of groups){
   const source=await repoFile('backend/src/LefteriaFc.Api/'+file);
   assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
   assert.match(source,/ExcludeFromDescription\(\)/);
   for(const operation of operations){
     assert.ok(known.has(operation),operation);
     const [method,route]=operation.split(' ');
     const sample=route.replaceAll(/\{[A-Za-z_][A-Za-z0-9_]*\}/g,'11111111-2222-4333-8444-555555555555');
     assert.equal(permitted(method.toUpperCase(),sample),true,operation);
     assert.equal(permitted('OPTIONS',sample),false);
     assert.equal(permitted('PATCH',sample),false);
     assert.equal(permitted(method.toUpperCase(),sample+'/unlisted'),false);
   }
 }
});

test('private development goals route exact reads, creation and updates without broadening access',async()=>{
  const base='/api/admin/club/players/ci-child/development-goals';
  const exact=base+'/11111111-2222-4333-8444-555555555555';
  assert.equal(permitted('GET',base),true);
  assert.equal(permitted('POST',base),true);
  assert.equal(permitted('PATCH',exact),true);
  assert.equal(permitted('GET',base+'/family-sharing'),true);
  const sharing=exact+'/family-sharing';
  for(const method of ['GET','POST','PUT','PATCH','DELETE','OPTIONS']){
    assert.equal(permitted(method,sharing),method==='PUT',method+' '+sharing);
    assert.equal(permitted(method,sharing+'/extra'),false);
  }
  for(const method of ['GET','POST','PUT','PATCH','DELETE','OPTIONS']){
    assert.equal(permitted(method,base+'/extra/path'),false);
    assert.equal(permitted(method,base+'/'),false);
    if(!['GET','POST'].includes(method))assert.equal(permitted(method,base),false);
    if(method!=='PATCH')assert.equal(permitted(method,exact),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/Evaluations/AdminPlayerDevelopmentGoalsEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/VerifyAsync\(playerId, organization_id, true,/);
  assert.match(source,/read_admin_player_development_goals_manager/);
});

test('Fan subscription age review accepts only the exact private POST route',()=>{
  const path='/api/admin/hub/fan-subscription-age';
  assert.equal(permitted('POST',path),true);
  for(const verb of ['GET','PUT','PATCH','DELETE','HEAD','OPTIONS'])
    assert.equal(permitted(verb,path),false);
  for(const suffix of ['/','/verify','/123'])assert.equal(permitted('POST',path+suffix),false);
});

test('educational sharing release is an exact private POST route',async()=>{
  const path='/api/admin/hub/training-educational-release';
  assert.equal(permitted('POST',path),true);
  for(const verb of ['GET','PUT','PATCH','DELETE','HEAD','OPTIONS'])
    assert.equal(permitted(verb,path),false);
  for(const suffix of ['/','/extra','/update'])assert.equal(permitted('POST',path+suffix),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingEducationalReleaseEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('Player 360 educational progress exposes only the exact authorized GET',async()=>{
  const path='/api/admin/hub/players/ci-player/training-progress';
  assert.equal(permitted('GET',path),true);
  for(const method of ['POST','PUT','PATCH','DELETE','HEAD','OPTIONS'])assert.equal(permitted(method,path),false);
  assert.equal(permitted('GET',path+'/extra'),false);
  assert.equal(permitted('GET','/api/admin/hub/players//training-progress'),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminPlayerTrainingProgressEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('Player 360 recorded unit timing exposes only the exact private GET',async()=>{
  const template='/api/admin/hub/players/{playerId}/training-unit-timing';
  const path='/api/admin/hub/players/ci-player/training-unit-timing';
  assert.equal(contract.paths[template],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===template),[['get',template]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),method==='GET');
    assert.equal(permitted(method,path+'/extra'),false);
  }
  assert.equal(permitted('GET','/api/admin/hub/players//training-unit-timing'),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminPlayerTrainingUnitTimingEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
  assert.match(source,/WithName\("ReadAdminPlayerTrainingUnitTiming"\)/);
});

test('Player 360 recorded learning history exposes only the exact private GET',async()=>{
  const template='/api/admin/hub/players/{playerId}/training-unit-history';
  const path='/api/admin/hub/players/ci-player/training-unit-history';
  assert.equal(contract.paths[template],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===template),[['get',template]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),method==='GET');
    assert.equal(permitted(method,path+'/extra'),false);
  }
  assert.equal(permitted('GET','/api/admin/hub/players//training-unit-history'),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminPlayerTrainingUnitHistoryEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
  assert.match(source,/WithName\("ReadAdminPlayerTrainingUnitHistory"\)/);
});

test('one player school calendar exposes only exact private read and save',async()=>{
  const template='/api/admin/hub/players/{playerId}/school-calendar';
  const path='/api/admin/hub/players/ci-player/school-calendar';
  assert.equal(contract.paths[template],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===template),[['get',template],['post',template]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),['GET','POST'].includes(method));
    assert.equal(permitted(method,path+'/extra'),false);
    assert.equal(permitted(method,'/api/admin/hub/players//school-calendar'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingSchoolPlayerCalendarEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
  assert.match(source,/WithName\("ReadAdminTrainingSchoolPlayerCalendar"\)/);
  assert.match(source,/WithName\("SaveAdminTrainingSchoolPlayerCalendar"\)/);
});

test('one player school calendar history exposes only its exact private read',async()=>{
  const template='/api/admin/hub/players/{playerId}/school-calendar-history';
  const path='/api/admin/hub/players/ci-player/school-calendar-history';
  assert.equal(contract.paths[template],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===template),[['get',template]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),method==='GET');
    assert.equal(permitted(method,path+'/extra'),false);
    assert.equal(permitted(method,'/api/admin/hub/players//school-calendar-history'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingSchoolPlayerCalendarHistoryEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
  assert.match(source,/WithName\("ReadAdminTrainingSchoolPlayerCalendarHistory"\)/);
});

test('delegated progress requires exact group and player private GET',async()=>{
  const path='/api/admin/hub/groups/ci-group/players/ci-player/training-progress';
  assert.equal(permitted('GET',path),true);
  for(const method of ['POST','PUT','PATCH','DELETE','HEAD','OPTIONS'])assert.equal(permitted(method,path),false);
  assert.equal(permitted('GET',path+'/extra'),false);
  assert.equal(permitted('GET','/api/admin/hub/groups//players/ci-player/training-progress'),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminScopedTrainingProgressEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('staff release requires exact private POST',async()=>{
  const path='/api/admin/hub/training-staff-release';
  assert.equal(permitted('POST',path),true);
  for(const method of ['GET','PUT','PATCH','DELETE','HEAD','OPTIONS'])assert.equal(permitted(method,path),false);
  assert.equal(permitted('POST',path+'/extra'),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingStaffReleaseEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('cohort editorial queue requires exact private POST',async()=>{
  const path='/api/admin/hub/training-cohort-brief';
  assert.equal(permitted('POST',path),true);
  for(const method of ['GET','PUT','PATCH','DELETE','HEAD','OPTIONS'])assert.equal(permitted(method,path),false);
  assert.equal(permitted('POST',path+'/extra'),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingCohortQueueEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('AI cohort release requires exact private POST',async()=>{
  const path='/api/admin/hub/training-cohort-release';
  assert.equal(permitted('POST',path),true);
  for(const method of ['GET','PUT','PATCH','DELETE','HEAD','OPTIONS'])assert.equal(permitted(method,path),false);
  assert.equal(permitted('POST',path+'/extra'),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingCohortReleaseEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('AI cohort schedule requires exact private POST',async()=>{
  const path='/api/admin/hub/training-cohort-schedule';
  assert.equal(permitted('POST',path),true);
  for(const method of ['GET','PUT','PATCH','DELETE','HEAD','OPTIONS'])assert.equal(permitted(method,path),false);
  assert.equal(permitted('POST',path+'/extra'),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingCohortScheduleEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('sporting publication review has only exact private WebAdmin read and decision routes',async()=>{
  const template='/api/admin/football/players/{playerId}/sporting-publication';
  const path='/api/admin/football/players/ci-player/sporting-publication';
  assert.equal(contract.paths[template],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===template),[['get',template],['post',template]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),['GET','POST'].includes(method));
    assert.equal(permitted(method,path+'/extra'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/WebAdmin/AdminAcademySportingPublicationEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
  assert.match(source,/session\.User\.Role!="super_admin"/);
});

test('School calendar is an exact private read and decision endpoint',async()=>{
  const path='/api/admin/hub/school-calendar';
  assert.equal(contract.paths[path],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===path),[['get',path],['post',path]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),['GET','POST'].includes(method));
    assert.equal(permitted(method,path+'/extra'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingSchoolCalendarEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('school cadence allows only exact private read and save',async()=>{
  const path='/api/admin/hub/school-cadence';
  assert.equal(contract.paths[path],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===path),[['get',path],['post',path]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),['GET','POST'].includes(method));
    assert.equal(permitted(method,path+'/extra'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingSchoolCadenceEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('recorded Player 360 attendance is one exact authenticated read only',async()=>{
  const template='/api/admin/academy/training/players/{playerId}/history';
  const path='/api/admin/academy/training/players/ci-child/history';
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===template),[['get',template]]);
  assert.equal(permitted('GET',path),true);
  for(const method of ['POST','PUT','PATCH','DELETE','HEAD','OPTIONS'])
    assert.equal(permitted(method,path),false);
  assert.equal(permitted('GET',path+'/other'),false);
  const source=await repoFile('backend/src/LefteriaFc.Api/Attendance/AdminAcademyAttendanceEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/WithName\("ReadAdminAcademyPlayerAttendanceHistory"\)\.ExcludeFromDescription\(\)/);
});

test('school assessment allows only exact private read and save',async()=>{
  const path='/api/admin/hub/school-assessment';
  assert.equal(contract.paths[path],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===path),[['get',path],['post',path]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),['GET','POST'].includes(method));
    assert.equal(permitted(method,path+'/extra'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingSchoolAssessmentEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
});

test('school settings history allows only its exact private read',async()=>{
  const path='/api/admin/hub/school-settings-history';
  assert.equal(contract.paths[path],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===path),[['get',path]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),method==='GET');
    assert.equal(permitted(method,path+'/extra'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingSchoolSettingsHistoryEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
  assert.match(source,/WithName\("ReadAdminTrainingSchoolSettingsHistory"\)/);
});

test('school group calendar allows only exact private read and save',async()=>{
  const path='/api/admin/hub/school-group-calendar';
  assert.equal(contract.paths[path],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===path),[['get',path],['post',path]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),['GET','POST'].includes(method));
    assert.equal(permitted(method,path+'/extra'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingSchoolGroupCalendarEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
  assert.match(source,/WithName\("ReadAdminTrainingSchoolGroupCalendar"\)/);
  assert.match(source,/WithName\("SaveAdminTrainingSchoolGroupCalendar"\)/);
});

test('school group calendar history allows only its exact private read',async()=>{
  const path='/api/admin/hub/school-group-calendar-history';
  assert.equal(contract.paths[path],undefined);
  assert.deepEqual(reviewedHiddenAdminEntries.filter(([,p])=>p===path),[['get',path]]);
  for(const method of ['GET','POST','PUT','PATCH','DELETE','HEAD','OPTIONS']){
    assert.equal(permitted(method,path),method==='GET');
    assert.equal(permitted(method,path+'/extra'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/Hub/AdminTrainingSchoolGroupCalendarHistoryEndpoints.cs');
  assert.match(source,/RequireAuthorization\(WebAdminServices\.Policy\)/);
  assert.match(source,/ExcludeFromDescription\(\)/);
  assert.match(source,/WithName\("ReadAdminTrainingSchoolGroupCalendarHistory"\)/);
});

test('private news media upload is exact, owner-authenticated and not a publish route',()=>{
  const path='/api/admin/website/news-drafts/draft_'+'a'.repeat(32)+'/media';
  assert.equal(permitted('POST',path),true);
  for(const method of ['GET','HEAD','PUT','PATCH','DELETE','OPTIONS'])assert.equal(permitted(method,path),false);
  assert.equal(permitted('POST',path+'/extra'),false);
  assert.equal(permitted('POST','/api/admin/website/news-drafts/other/media'),false);
  const tampered=structuredClone(contract);
  tampered.paths['/api/admin/website/news-drafts/{id}/media'].post.security=[];
  assert.throws(()=>entryRouteGroups(tampered),/entry security/);
});

test('published article upload has one reviewed owner-authenticated POST route',()=>{
  const path='/api/admin/website/news/article-1/media';
  assert.equal(permitted('POST',path),true);
  for(const method of ['GET','HEAD','PUT','PATCH','DELETE','OPTIONS'])assert.equal(permitted(method,path),false);
  assert.equal(permitted('POST',path+'/extra'),false);
  assert.equal(permitted('POST','/api/admin/website/news/'+'a'.repeat(129)+'/media'),false);
  const tampered=structuredClone(contract);
  tampered.paths['/api/admin/website/news/{id}/media'].post.security=[];
  assert.throws(()=>entryRouteGroups(tampered),/entry security/);
});

test('sponsor and partner uploads are exact owner-authenticated POST routes',()=>{
  const base='/api/admin/website/sponsorships/';
  for(const kind of ['sponsor','partner']){
    const path=base+kind+'/cms-'+'a'.repeat(32)+'/media';
    assert.equal(permitted('POST',path),true);
    for(const method of ['GET','HEAD','PUT','PATCH','DELETE','OPTIONS'])assert.equal(permitted(method,path),false);
    assert.equal(permitted('POST',path+'/extra'),false);
  }
  assert.equal(permitted('POST',base+'other/id/media'),false);
  assert.equal(permitted('POST',base+'sponsor/'+'a'.repeat(129)+'/media'),false);
  const tampered=structuredClone(contract);
  tampered.paths['/api/admin/website/sponsorships/{kind}/{id}/media'].post.security=[];
  assert.throws(()=>entryRouteGroups(tampered),/entry security/);
});

test('optional staff SMS entry and own preference routes are explicitly reviewed',async()=>{
  for(const [method,path] of [
    ['POST','/api/admin/auth/sms/login'],['POST','/api/admin/auth/sms/verify'],
    ['GET','/api/admin/auth/profile/sms-2fa'],['POST','/api/admin/auth/profile/sms-2fa/request'],
    ['POST','/api/admin/auth/profile/sms-2fa/confirm']
  ]){
    assert.equal(permitted(method,path),true);
    assert.equal(permitted(method==='GET'?'POST':'GET',path),false);
    assert.equal(permitted(method,path+'/other-account'),false);
  }
  const source=await repoFile('backend/src/LefteriaFc.Api/WebAdmin/WebAdminSmsEndpoints.cs');
  assert.equal(source.match(/\.RequireAuthorization\(WebAdminServices\.Policy\)/g)?.length,3);
  assert.equal(source.match(/\.ExcludeFromDescription\(\)/g)?.length,5);
});

test('club image upload permits only the two reviewed profile slots',()=>{
  const base='/api/admin/club/media/';
  for(const slot of ['logo','stadium']){
    assert.equal(permitted('POST',base+slot),true);
    for(const method of ['GET','HEAD','PUT','PATCH','DELETE','OPTIONS'])assert.equal(permitted(method,base+slot),false);
    assert.equal(permitted('POST',base+slot+'/extra'),false);
  }
  assert.equal(permitted('POST',base+'other'),false);
  const tampered=structuredClone(contract);
  tampered.paths['/api/admin/club/media/{slot}'].post.security=[];
  assert.throws(()=>entryRouteGroups(tampered),/entry security/);
});

test('private POS image upload is an exact reviewed catalog-management route',()=>{
  const base='/api/admin/pos/products/';
  const path=base+'prod_'+'a'.repeat(32)+'/media';
  assert.equal(permitted('POST',path),true);
  for(const method of ['GET','HEAD','PUT','PATCH','DELETE','OPTIONS'])assert.equal(permitted(method,path),false);
  assert.equal(permitted('POST',path+'/extra'),false);
  assert.equal(permitted('POST',base+'a'.repeat(81)+'/media'),false);
  assert.equal(permitted('POST',base+'invalid.name/media'),false);
  const tampered=structuredClone(contract);
  tampered.paths['/api/admin/pos/products/{id}/media'].post.security=[];
  assert.throws(()=>entryRouteGroups(tampered),/entry security/);
});

test('public merchandise editor has only the reviewed image-only routes',()=>{
  const base='/api/admin/website/shop-products';
  assert.equal(permitted('GET',base),true);
  assert.equal(permitted('POST',base),false);
  assert.equal(permitted('PUT',base+'/item-1/image'),true);
  assert.equal(permitted('POST',base+'/item-1/media'),true);
  for(const path of [base+'/item-1/image',base+'/item-1/media']){
    for(const method of ['GET','HEAD','PATCH','DELETE','OPTIONS'])assert.equal(permitted(method,path),false);
    assert.equal(permitted('POST',path+'/extra'),false);
  }
  assert.equal(permitted('POST',base+'/item-1/image'),false);
  assert.equal(permitted('PUT',base+'/item-1/media'),false);
  assert.equal(permitted('POST',base+'/'+'a'.repeat(129)+'/media'),false);
  const tampered=structuredClone(contract);
  tampered.paths['/api/admin/website/shop-products/{id}/image'].put.security=[];
  assert.throws(()=>entryRouteGroups(tampered),/entry security/);
});

test('private Academy photo routes use exact group IDs and WebAdmin security',()=>{
  const base='/api/admin/football/academy-group-profiles';
  assert.equal(permitted('GET',base+'/group_1/photo'),true);
  assert.equal(permitted('PUT',base+'/group_1/photo'),true);
  assert.equal(permitted('POST',base+'/group_1/media'),true);
  assert.equal(permitted('POST',base+'/group_1/photo'),false);
  assert.equal(permitted('GET',base+'/group_1/media'),false);
  assert.equal(permitted('PUT',base+'/group_1/media'),false);
  assert.equal(permitted('DELETE',base+'/group_1/photo'),false);
  assert.equal(permitted('POST',base+'/invalid.name/media'),false);
  assert.equal(permitted('POST',base+'/'+'a'.repeat(129)+'/media'),false);
  assert.equal(permitted('POST',base+'/group_1/media/extra'),false);
  const tampered=structuredClone(contract);
  tampered.paths[base+'/{groupId}/photo'].put.security=[];
  assert.throws(()=>entryRouteGroups(tampered),/entry security/);
});

test('FootVers staff routes require the admin cookie and exact moderation identifiers',()=>{
  const id='11111111-2222-4333-8444-555555555555';
  const base='/api/admin/footvers/moderation/posts/';
  const post=base+id;
  assert.equal(permitted('GET',post+'/images/1'),true);
  assert.equal(permitted('GET',post+'/images/5'),false);
  assert.equal(permitted('GET',post+'/video/'+id+'/thumbnail'),true);
  assert.equal(permitted('GET',post+'/video/'+id+'/other'),false);
  assert.equal(permitted('POST',base+'invalid/review'),false);
  assert.equal(permitted('GET',post+'/review'),false);
  assert.equal(permitted('PUT','/api/admin/footvers/settings/extra'),false);
  assert.equal(permitted('POST','/api/admin/football/first-team-profiles/team-1/publication'),false);
  const changed=structuredClone(contract);
  changed.paths['/api/admin/footvers/finance'].put.security=[{Mobile:[]}];
  assert.throws(()=>entryRouteGroups(changed),/entry security/);
});

// Presentation profiles do not create an arbitrary execution endpoint.
test('Catreen team exposes only exact authenticated roster and meeting operations',()=>{
  const base='/api/admin/zev/team';
  for(const [method,path] of [['GET',base],['PUT',base],['POST',base+'/meetings']]){
    assert.ok(permitted(method,path));
    assert.equal(permitted(method,path+'/extra'),false);
    assert.equal(permitted(method,path.replace('/admin/','/mobile/')),false);
    const changed=structuredClone(contract);changed.paths[path][method.toLowerCase()].security=[];
    assert.throws(()=>entryRouteGroups(changed),/entry security changed/);
  }
  for(const path of [base+'/execute',base+'/deploy',base+'/meetings/run'])assert.equal(permitted('POST',path),false);
  assert.equal(permitted('DELETE',base),false);assert.equal(permitted('GET',base+'/meetings'),false);
});
