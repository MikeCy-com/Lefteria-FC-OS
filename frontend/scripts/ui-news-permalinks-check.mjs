import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'node:http';
import { setTimeout as delay } from 'node:timers/promises';
import { chromium } from 'playwright';

const club='lefteria_fc', academy='lefteria_fc_academy';
const sameTitle='Συνθετική δημοσίευση δίδυμη';
const row=(owner,id,title,created_at,content,public_slug=null)=>({
  organization_id:owner,id,title,created_at,content,public_slug,excerpt:'',category:'News',image_url:null
});
const older=row(club,'older--%opaque',sameTitle,'2026-03-04T10:00:00Z','Synthetic exact older story');
const newer=row(club,'newer--opaque',sameTitle,'2026-03-04T16:00:00Z','Synthetic exact newer story');
const permanent=row(academy,'stored-academy-id','Συνθετική ακαδημία','2026-03-03T10:00:00Z',
  'Synthetic exact Academy edition','academy-permanent-permalink');
const records=[older,newer,permanent];
const calls=[];
const upstream=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  const owner=url.searchParams.get('organization_id');
  const selector=url.pathname.startsWith('/api/public/news/')?
    decodeURIComponent(url.pathname.slice('/api/public/news/'.length)):null;
  calls.push({path:url.pathname,owner,selector,offset:url.searchParams.get('offset'),
    credentials:!!(req.headers.authorization||req.headers.cookie)});
  function reply(status,result){
    res.writeHead(status,{'content-type':'application/json'}).end(JSON.stringify(result));
  }
  if(url.pathname==='/api/public/site')
    return reply(200,{organization_id:owner,club:null,news:[],fixtures:[],academy_groups:[]});
  if(url.pathname==='/api/public/sections')
    return reply(200,{organization_id:owner,players:[],staff:[],standings:[],sponsors:[],partners:[],gallery:[],events:[],products:[]});
  if(url.pathname==='/api/public/news'){
    // Deep legacy edition metadata. Feed reads must never attempt offset pages.
    return reply(200,{items:records.filter(value=>value.organization_id===owner),total:20100});
  }
  if(selector==='upstream-offline--newer--opaque')return reply(503,{});
  if(selector==='foreign--newer--opaque')return reply(200,permanent);
  const match=records.find(value=>(!owner||owner===value.organization_id)&&
    (selector===value.id||selector===value.public_slug||(value===permanent&&selector==='academy-historic-alias')));
  return reply(match?200:404,match??{});
});
const start=async server=>{
  server.listen(0,'127.0.0.1');
  await once(server,'listening');
  return 'http://127.0.0.1:'+server.address().port;
};
let app,browser,logs='';
try{
  const api=await start(upstream);
  const probe=createServer();
  const origin=await start(probe);
  const port=new URL(origin).port;
  await new Promise(resolve=>probe.close(resolve));
  app=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',port,'--strictPort'],{
    cwd:new URL('../',import.meta.url),env:{...process.env, INTERNAL_API_ORIGIN:api, HOST:'127.0.0.1'},
    stdio:['ignore','pipe','pipe']
  });
  for(const pipe of [app.stdout,app.stderr])pipe.on('data',data=>{logs=(logs+data).slice(-6000)});
  const feedUrl=origin+'/app/fan-feed.json';
  let cold;
  for(let i=0;i<120&&!cold;i++){
    try { cold=await fetch(feedUrl,{headers:{cookie:'fixture=synthetic',authorization:'Synthetic browser token'}}); }
    catch { await delay(500); }
  }
  assert.equal(cold?.status,200,logs);
  const expected=['/api/public/news:'+academy,'/api/public/news:'+club,
    '/api/public/sections:'+academy,'/api/public/sections:'+club].sort();
  const checkFeed=async response=>{
    assert.equal(response.status,200);
    const feed=await response.json();
    assert.deepEqual(feed.items.map(({id,articleSlug})=>[id,articleSlug]),[
      [newer.id,undefined],[older.id,undefined],[permanent.id,permanent.public_slug]]);
    assert.deepEqual(calls.map(x=>x.path+':'+x.owner).sort(),expected);
    assert.ok(calls.every(x=>!x.credentials&&(x.path.endsWith('/sections')||x.offset==='0')));
    calls.length=0;
  };
  await checkFeed(cold);
  await checkFeed(await fetch(feedUrl));
  const detail=async(selector,owner=club)=>{
    calls.length=0;
    return fetch(origin+'/news/'+encodeURIComponent(selector)+'?organization_id='+owner,{redirect:'manual'});
  };
  const selectors=()=>calls.filter(x=>x.selector!==null).map(x=>x.selector);
  assert.equal((await detail(older.id)).status,200);
  assert.deepEqual(selectors(),[older.id]);
  assert.equal((await detail('old-title--'+newer.id)).status,307);
  assert.deepEqual(selectors(),['old-title--'+newer.id,newer.id]);
  const alias=await detail('academy-historic-alias',academy);
  assert.equal(alias.status,301);
  assert.equal(alias.headers.get('location'),'/news/'+permanent.public_slug+'?organization_id='+academy);
  assert.deepEqual(selectors(),['academy-historic-alias']);
  for(const selector of ['upstream-offline--newer--opaque','foreign--newer--opaque','unknown--unmatched']){
    const response=await detail(selector);
    assert.equal(response.status,selector.startsWith('upstream-offline')?503:404);
    assert.equal(response.headers.get('location'),null);
    assert.doesNotMatch(await response.text(),/Synthetic exact/);
    assert.deepEqual(selectors(),selector.startsWith('unknown')?[selector,'unmatched']:[selector]);
  }
  browser=await chromium.launch();
  for (const width of [390, 1440]) {
    const guest = await browser.newContext({ viewport: { width, height: 900 }, locale: 'el-GR' });
    try {
      const privateReads = [];
      await guest.route('**/api/mobile/**', route => {
        privateReads.push(new URL(route.request().url()).pathname);
        return route.fulfill({ status: 403, json: {} });
      });
      const page = await guest.newPage();
      await page.goto(origin + '/app');
      const feed = page.getByTestId('mobile-club-preview');
      const cards = feed.getByTestId('fan-publication-link');
      await cards.nth(2).waitFor();
      assert.equal(await feed.getByRole('search').count(), 0);
      if (width === 390) {
        const snap = await feed.getByRole('region', { name: 'Δημοσιεύσεις συλλόγου' })
          .evaluate(element => getComputedStyle(element).scrollSnapType);
        assert.equal(snap, 'y mandatory');
        const frame = await feed.locator('.feed-viewport').boundingBox();
        const tabs = await page.getByTestId('bottom-nav').boundingBox();
        assert.ok(frame && tabs && frame.y + frame.height <= tabs.y + 1, 'Scrolling cards must end above the app tabs');
      }
      await cards.nth(2).click();
      await page.getByTestId('mobile-public-article').getByText(permanent.content, { exact: true }).waitFor();
      await page.goBack();
      await cards.first().waitFor();
      await feed.getByRole('link', { name: 'Βίντεο συλλόγου' }).click();
      await page.getByTestId('login-intended-tab').getByText('Βίντεο συλλόγου').waitFor();
      assert.equal(new URL(page.url()).searchParams.get('return_channel'), 'reels');
      await page.goto(origin + '/app?tab=home&channel=members&view=private&member_id=discard');
      await page.getByTestId('login-intended-tab').getByText('Κερκίδα').waitFor();
      assert.equal(new URL(page.url()).search, '?return_tab=home&return_channel=members');
      assert.deepEqual(privateReads, []);
    } finally { await guest.close(); }
  }
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900},locale:'el-GR'});
    try {
      await context.addInitScript(()=>localStorage.setItem('mobile_token','isolated-news-fan'));
      await context.route('**/api/mobile/auth/me',route=>route.fulfill({json:{
        id:'11111111-1111-4111-8111-111111111111',phone:'+35799123456',
        role:'fan',name:'Isolated fan',platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',
        available_roles:['fan'],current_role_available:true,avatar_url:null,team_id:null,
        academy_group_ids:[],linked_player_ids:[]
      }}));
      const fanReads=new Map([
        ['/api/mobile/fan-community/social/feed',{items:[],next_offset:null}],
        ['/api/mobile/fan-community/social/advertisements',{items:[],server_time:new Date().toISOString(),refresh_after_seconds:30}],
        ['/api/mobile/fan-reels',{items:[],next_offset:null}]
      ]);
      await context.route(url=>url.origin===origin && fanReads.has(url.pathname),route=>{
        assert.equal(route.request().method(),'GET');
        assert.equal(route.request().headers().authorization,'Bearer isolated-news-fan');
        return route.fulfill({json:fanReads.get(new URL(route.request().url()).pathname)});
      });
      const page=await context.newPage();
      await page.goto(origin+'/app?tab=home');
      const feed=page.getByTestId('fan-social-home');
      const cards=feed.getByTestId('fan-publication-link');
      await cards.nth(2).waitFor();
      assert.equal(await feed.locator('.feed-warning').count(),0,'Canonical empty community responses must not show a load failure');
      for(const [index,entry] of [newer,older,permanent].entries()){
        const link=cards.nth(index);
        assert.ok((await link.innerText()).includes(entry.title));
        const href=new URL(await link.getAttribute('href'),origin);
        assert.equal(href.searchParams.get('article'),entry.public_slug??entry.id);
        assert.equal(href.searchParams.get('organization_id'),entry.organization_id);
        await link.click();
        await page.getByTestId('mobile-public-article').getByText(entry.content,{exact:true}).waitFor();
        assert.equal(new URL(page.url()).searchParams.get('organization_id'),entry.organization_id);
        await page.goBack();
        await cards.nth(2).waitFor();
        assert.equal(new URL(page.url()).searchParams.get('tab'),'home');
      }
    } finally { await context.close(); }
  }
  console.log('News permalink acceptance: cold + sequential bounded reads, exact/alias HTTP, Chromium 390 + 1440 widths.');
} finally {
  await browser?.close();
  app?.kill();
  upstream.closeAllConnections();
  upstream.close();
}
