import test from 'node:test';
import assert from 'node:assert/strict';
import {readFanAdDraft,readFanAdCreative,readFanAdvertisementPage,fanAdImagePath,leaseFanAdvertisements,liveFanAdvertisements,fanAdvertisementDeadline,insertFanAdvertisements,fanAdvertisementHref} from '../src/lib/mobile/fan-advertisements.ts';
import {readFanAdPlacement,readFanAdPlacements,readFanAdSources,fanAdStatus} from '../src/lib/admin/fan-advertisements.ts';
import {cyprusLocal,cyprusInstant} from '../src/lib/admin/social-plan-time.ts';
import {mixFanFeed} from '../src/lib/mobile/fan-social-feed.ts';
import {readMixPage} from '../src/lib/mobile/fan-feed-mix.ts';
import {projectFanPublications} from '../src/lib/mobile/fan-club-publications.ts';
import {createMobileAuthController} from '../src/lib/mobile/controller.ts';
import {createMobileSessionStorage} from '../src/lib/mobile/session.ts';

const owner='lefteria_fc',id='aaaaaaaa-1111-4111-8111-111111111111',second='bbbbbbbb-2222-4222-8222-222222222222';
const time='2026-12-19T10:00:00Z';
const draft=(changes={})=>({source_kind:'sponsor',source_id:'approved-partner',starts_at:'2026-12-19T09:00:00Z',ends_at:'2026-12-20T09:00:00Z',every_n:3,priority:0,...changes});
const creative=(changes={})=>({source_kind:'sponsor',source_id:'approved-partner',organization_id:owner,title:'Δίπλα στη Λευτεριά',summary:'Εγκεκριμένη συνεργασία',image_url:'/api/uploads/sponsors/approved.jpg',website:'https://example.test/partner',price_eur:null,provider:null,media_url:null,...changes});
const ad=(changes={})=>({id,organization_id:owner,revision:2,...draft(),creative:creative(),...changes});
const secondCampaign=(changes={})=>ad({id:second,source_id:'other-partner',creative:creative({source_id:'other-partner'}),...changes});
const page=(items=[ad()])=>({items,server_time:time,refresh_after_seconds:30});
const placement=(changes={})=>({id,organization_id:owner,revision:2,draft:draft(),published:draft(),published_revision:2,published_at:time,updated_at:time,draft_has_image:false,published_has_image:false,draft_creative:creative(),published_creative:creative(),...changes});

test('placement contracts reject wrong owner, unsafe media, mismatched source receipts and unbounded rows',()=>{
  assert.equal(readFanAdPlacement(placement(),owner).published_revision,2);
  assert.throws(()=>readFanAdPlacement(placement(), 'lefteria_fc_academy'));
  assert.throws(()=>readFanAdPlacement(placement({published_revision:3}),owner));
  assert.throws(()=>readFanAdPlacement(placement({published:null}),owner));
  assert.throws(()=>readFanAdPlacement(placement({draft_creative:creative({source_id:'other'})}),owner));
  assert.throws(()=>readFanAdPlacements({items:[placement(),placement()]},owner));
  assert.throws(()=>readFanAdSources({items:Array.from({length:601},()=>creative())},owner));
  assert.throws(()=>readFanAdSources({items:[creative({organization_id:'lefteria_fc_academy'})]},owner));
  const unsafe=readFanAdCreative(creative({website:'javascript:alert(1)',image_url:'/api/admin/private/image'}),owner);
  assert.equal(unsafe.website,null);assert.equal(unsafe.image_url,null);
  assert.match(fanAdvertisementHref(unsafe),/^\/app\?/);
  assert.throws(()=>readFanAdCreative(creative({source_kind:'reel',source_id:id,provider:'direct',media_url:'https://evil.example/clip.mp4'}),owner));
});

test('schedule validates limits and uses Cyprus time independent of device timezone and daylight-saving ambiguity',()=>{
  for(const changes of [{every_n:2},{every_n:21},{priority:101},{ends_at:time,starts_at:time},{ends_at:'2028-01-01T00:00:00Z'},{starts_at:'2026-12-19T09:00:00'},{source_id:''}])assert.throws(()=>readFanAdDraft(draft(changes)));
  assert.equal(cyprusInstant('2026-12-19T12:00'),'2026-12-19T10:00:00.000Z');
  assert.equal(cyprusLocal(new Date('2026-07-19T10:00:00Z')),'2026-07-19T13:00');
  assert.equal(cyprusInstant('2026-03-29T03:30'),null,'Nonexistent spring-forward time is not silently shifted');
  assert.equal(cyprusInstant('2026-10-25T03:30'),null,'Ambiguous fall-back time is not guessed');
  assert.equal(fanAdStatus(placement({published_creative:null}),Date.parse(time)),'Η πηγή δεν είναι διαθέσιμη');
  assert.equal(fanAdStatus(placement({published:draft({starts_at:'2026-12-20T08:00:00Z'})}),Date.parse(time)),'Προγραμματισμένη');
});

test('mobile projection accepts only active server-filtered advertisements and exact protected-image paths',()=>{
  const uploaded=ad({creative:creative({image_url:fanAdImagePath(id,2)})});
  assert.equal(readFanAdvertisementPage(page([uploaded])).items[0].creative.image_url,fanAdImagePath(id,2));
  assert.equal(readFanAdvertisementPage(page([ad({creative:creative({image_url:fanAdImagePath(second,2)})})])).items[0].creative.image_url,null);
  for(const item of [ad({starts_at:'2026-12-19T10:00:01Z'}),ad({ends_at:time}),ad({revision:0}),ad({creative:creative({organization_id:'lefteria_fc_academy'})})])assert.throws(()=>readFanAdvertisementPage(page([item])));
  assert.throws(()=>readFanAdvertisementPage({...page(),refresh_after_seconds:60}));
  assert.throws(()=>readFanAdvertisementPage(page([ad(),ad()])));
  const bothOrganizations=Array.from({length:200},(_,index)=>{const organization=index<100?owner:'lefteria_fc_academy';return ad({id:'99999999-9999-4999-8999-'+String(index).padStart(12,'0'),organization_id:organization,creative:creative({organization_id:organization})});});
  assert.equal(readFanAdvertisementPage(page(bothOrganizations)).items.length,200,'Both authorized organizations can supply their100 published placements');
  assert.throws(()=>readFanAdvertisementPage(page([...bothOrganizations,ad()])),'The combined projection remains bounded at200');
  const product=creative({source_kind:'product',source_id:'kit',website:'https://example.test/ignore',price_eur:35});
  const target=new URL(fanAdvertisementHref(product),'https://club.example');
  assert.equal(target.origin,'https://club.example');assert.equal(target.pathname,'/app');
  assert.equal(target.searchParams.get('tab'),'home');assert.equal(target.searchParams.get('publication'),'product:lefteria_fc:kit');
  const academyProduct=creative({source_kind:'product',source_id:'kit:yellow&view=mine#x',organization_id:'lefteria_fc_academy'});
  const exact=new URL(fanAdvertisementHref(academyProduct),'https://club.example');
  assert.equal(exact.searchParams.get('publication'),'product:lefteria_fc_academy:kit:yellow&view=mine#x');
  assert.equal(exact.searchParams.size,2);assert.equal(exact.hash,'');
  assert.equal(new URL(fanAdvertisementHref(creative()),'https://club.example').searchParams.get('publication'),'sponsor:lefteria_fc:approved-partner');
  const reel=readFanAdCreative(creative({source_kind:'reel',source_id:id,provider:'youtube',media_url:'https://www.youtube.com/watch?v=abcdefghijk'}),owner);
  assert.equal(new URL(fanAdvertisementHref(reel),'https://club.example').searchParams.get('reel'),id);
});

test('monotonic authorization lease expires at30s and known end even after delayed replies or device clock rollback',()=>{
  const parsed=readFanAdvertisementPage(page()),lease=leaseFanAdvertisements(parsed,100,300);
  assert.equal(liveFanAdvertisements(lease,30099).length,1);assert.equal(liveFanAdvertisements(lease,30100).length,0);
  const original=Date.now;Date.now=()=>Date.parse('2001-01-01T00:00:00Z');
  try{assert.equal(liveFanAdvertisements(lease,30100).length,0);}finally{Date.now=original;}
  assert.equal(liveFanAdvertisements(leaseFanAdvertisements(parsed,100,40000),40000).length,0,'Late network receipt cannot extend the prior authority');
  const expiring=leaseFanAdvertisements(readFanAdvertisementPage(page([ad({ends_at:'2026-12-19T10:00:05Z'})])),100,300);
  assert.equal(fanAdvertisementDeadline(expiring,300),5100);assert.equal(liveFanAdvertisements(expiring,5100).length,0);
  assert.equal(fanAdvertisementDeadline(expiring,5100),30100,'Expired items do not create an immediate repeating timer');
  const delayedNearEnd=leaseFanAdvertisements(readFanAdvertisementPage(page([ad({ends_at:'2026-12-19T10:00:05Z'})])),100,6100);
  assert.equal(liveFanAdvertisements(delayedNearEnd,6100).length,0,'A six-second reply cannot revive a placement that ended five seconds after the server snapshot');
  assert.equal(liveFanAdvertisements(null,500).length,0);
});

test('equal-cadence campaigns rotate deterministically and priority selects first without starving another campaign',()=>{
  const organic=Array.from({length:12},(_,index)=>({key:'organic-'+index,kind:'organic'}));
  const advertisements=[secondCampaign(),ad()],result=insertFanAdvertisements(organic,advertisements);
  assert.deepEqual(result.filter(row=>row.kind==='advertisement').map(row=>row.advertisement.id),[id,second,id,second]);
  const prioritized=insertFanAdvertisements(organic,[ad(),secondCampaign({priority:100})]);
  assert.deepEqual(prioritized.filter(row=>row.kind==='advertisement').map(row=>row.advertisement.id),[second,id,second,id]);
  assert.deepEqual(result.filter(row=>row.kind==='organic'),organic);
  assert.equal(new Set(result.map(row=>row.key)).size,result.length);
});

test('a second placement ID cannot reset the same creative cooldown',()=>{
  const organic=Array.from({length:12},(_,index)=>({key:'organic-'+index,kind:'organic'}));
  const result=insertFanAdvertisements(organic,[ad({every_n:6}),ad({id:second,every_n:6})]);
  assert.deepEqual(result.filter(row=>row.kind==='advertisement').map(row=>Number(row.key.split(':').at(-1))),[6,12]);
});

test('mixed 3/4 cadence preserves a global three-organic-card gap, stable append prefixes and withdrawal reconciliation',()=>{
  const organic=Array.from({length:24},(_,index)=>({key:'organic-'+index,kind:'organic'})),advertisements=[ad(),secondCampaign({every_n:4})];
  const result=insertFanAdvertisements(organic,advertisements),inserted=result.filter(row=>row.kind==='advertisement');
  assert.deepEqual(new Set(inserted.map(row=>row.advertisement.id)),new Set([id,second]));
  const positions=inserted.map(row=>Number(row.key.split(':').at(-1)));
  assert.ok(positions.every((value,index)=>value-(positions[index-1]??0)>=3),'Different campaign cadences cannot flood consecutive organic cards');
  for(const item of advertisements){const own=inserted.filter(row=>row.advertisement.id===item.id).map(row=>Number(row.key.split(':').at(-1)));assert.ok(own.every((value,index)=>value-(own[index-1]??0)>=item.every_n));}
  const prefix=insertFanAdvertisements(organic.slice(0,9),advertisements);assert.deepEqual(result.slice(0,prefix.length),prefix);
  const afterWithdrawal=insertFanAdvertisements(organic,[advertisements[1]]);assert.equal(afterWithdrawal.some(row=>row.kind==='advertisement'&&row.advertisement.id===id),false);
  assert.deepEqual(insertFanAdvertisements(organic,[]),organic);
});

test('community withdrawal has no automatic sponsor fallback; independent sponsor directory and shop remain',()=>{
  const publications=projectFanPublications([{owner,articles:[],sections:{organization_id:owner,gallery:[],sponsors:[{id:'approved-partner',organization_id:owner,name:'Συνεργάτης',description:'',logo_url:null,banner_url:null,website:'https://example.test',display_order:0}],products:[{id:'kit',organization_id:owner,name:'Εμφάνιση',description:'',image_url:null,price:35,in_stock:true,sizes:[]}],events:[]}}]).items;
  assert.equal(publications.some(item=>item.kind==='sponsor'),true,'The sponsor directory source stays available');
  const posts=Array.from({length:6},(_,index)=>({id:'post-'+index,author:{member_id:id},images:[],video:null,created_at:time}));
  const defaults={reels:5,stories:5,photos:5,events:5,products:5,fixtures:5,polls:3,
    freshness:5,variety:7,club_share:5,ad_gap:3,ads_enabled:true};
  const session={seed:0,policy:readMixPage({server_time:time,defaults,items:[]})};
  const input={posts,publications,reels:[],preview:null,view:'for-you',advertisements:[ad()],session};
  const pending=mixFanFeed({...input,session:{seed:0,policy:null}});
  assert.equal(pending.some(row=>row.kind==='advertisement'||row.kind==='publication'&&row.publication.kind==='product'),false);
  const mixed=mixFanFeed(input);assert.ok(mixed.some(row=>row.kind==='advertisement'));assert.ok(mixed.some(row=>row.kind==='publication'&&row.publication.kind==='product'));
  assert.equal(mixed.some(row=>row.kind==='publication'&&row.publication.kind==='sponsor'),false);
  const withdrawn=mixFanFeed({...input,advertisements:[]});assert.equal(withdrawn.some(row=>row.kind==='advertisement'),false);
  assert.equal(withdrawn.some(row=>row.kind==='publication'&&row.publication.kind==='sponsor'),false);
  for(const changes of [{view:'mine'},{author:id},{official:owner},{view:'following',followedOfficials:[]}])assert.equal(mixFanFeed({...input,...changes}).some(row=>row.kind==='advertisement'),false);
  assert.ok(mixFanFeed({...input,view:'following',followedOfficials:[owner]}).some(row=>row.kind==='advertisement'));
  const order=withdrawn.map(row=>row.key).reverse(),reordered=mixFanFeed({...input,organicOrder:order});
  assert.deepEqual(reordered.filter(row=>row.kind!=='advertisement').map(row=>row.key),order);
  assert.equal(reordered[3].kind,'advertisement','Ad cadence is applied after persisted organic ordering');
});

function client(handler){
  const values=new Map([['mobile_token','fan-a']]);let role='fan';
  const storage=createMobileSessionStorage({getItem:key=>values.get(key)??null,setItem:(key,value)=>values.set(key,value),removeItem:key=>values.delete(key)});
  const controller=createMobileAuthController({baseUrl:'https://club.example',storage,fetch:async(input,init)=>{
    const request=new Request(input,init),url=new URL(request.url);
    if(url.pathname.endsWith('/auth/me'))return Response.json({id,role,available_roles:[role],current_role_available:true,phone:'+35799123456',name:'Φίλαθλος',platform:'Web/PWA',created_at:time});
    return handler(request,url);
  }});return {controller,values,setRole:value=>role=value};
}
test('fan ad feed and uploaded image use tracked auth, no-store, exact revision and current-role checks',async()=>{
  const requests=[];const bytes=new Uint8Array(20);bytes.set([0xff,0xd8,0xff]);
  const {controller,values,setRole}=client(async(request,url)=>{assert.equal(request.headers.get('authorization'),'Bearer fan-a');assert.equal(request.cache,'no-store');requests.push(url);
    return url.pathname.endsWith('/image')?new Response(bytes,{headers:{'content-type':'image/jpeg'}}):Response.json(page());});
  await controller.bootstrap();assert.equal((await controller.getFanAdvertisements()).items.length,1);assert.equal((await controller.getFanAdvertisementImage(id,2)).size,bytes.length);
  assert.equal(requests[1].searchParams.get('revision'),'2');await assert.rejects(controller.getFanAdvertisementImage(id,0));
  const before=requests.length;controller.logout();setRole('parent');values.set('mobile_token','parent');await controller.bootstrap();await assert.rejects(controller.getFanAdvertisements());assert.equal(requests.length,before);controller.logout();
});
test('an advertisement receipt resolving after role loss is discarded rather than renewing the feed',async()=>{
  const start=Promise.withResolvers(),release=Promise.withResolvers();const {controller}=client(async()=>{start.resolve();await release.promise;return Response.json(page());});
  await controller.bootstrap();const pending=controller.getFanAdvertisements();await start.promise;controller.logout();release.resolve();await assert.rejects(pending,error=>error.status===401);
});
