import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'node:http';
import { setTimeout as delay } from 'node:timers/promises';
import { chromium } from 'playwright';
import {projectFanPublications} from '../src/lib/mobile/fan-club-publications.ts';
import {mountGuestReference,openFanComponentHome,useFanComponentFixture,emptySocialRead,fanMix} from './ui-fan-component-fixture.mjs';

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
    return reply(200,{items:[newer,older,permanent].filter(value=>!owner||value.organization_id===owner),total:20100});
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
let app,browser,reference,logs='';
try{
  reference=await mountGuestReference();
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
  // OS must not serve native fan publications, even on a repeated request.
  for(const response of [cold,await fetch(feedUrl)]) {
    assert.equal(response?.status,410,logs);
    assert.ok(response.headers.get('cache-control')?.split(',').some(value=>value.trim()==='no-store'));
    assert.equal(await response.text(),'');
  }
  assert.deepEqual(calls,[],'Retired endpoint must make zero upstream requests');
  const projected=projectFanPublications([club,academy].map(owner=>({
    owner,articles:records.filter(value=>value.organization_id===owner),
    sections:{organization_id:owner,gallery:[],sponsors:[],products:[],events:[]}
  })));
  assert.deepEqual(projected.items.map(({id,articleSlug})=>[id,articleSlug]),[
    [newer.id,undefined],[older.id,undefined],[permanent.id,permanent.public_slug]]);
  const publications=route=>route.fulfill({json:{...projected,mix:fanMix}});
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
      await page.goto(origin+'/app?tab=news');
      const links=page.getByTestId('mobile-public-article-link');
      await links.nth(2).waitFor();
      assert.equal(await links.count(),3);
      for(const [index,entry] of [newer,older,permanent].entries()){
        const link=links.nth(index);
        const href=new URL(await link.getAttribute('href'),origin);
        assert.equal(href.searchParams.get('article'),entry.public_slug??entry.id);
        assert.equal(href.searchParams.get('organization_id'),entry.organization_id);
        await link.click();
        await page.getByTestId('mobile-public-article').getByText(entry.content,{exact:true}).waitFor();
        await page.goBack();
        await links.nth(2).waitFor();
      }
      assert.equal(await page.getByTestId('fan-social-home').count(),0);
      assert.deepEqual(privateReads,[]);
      assert.ok(calls.filter(row=>row.path==='/api/public/news').every(row=>row.offset==='0'));
      assert.ok(calls.every(row=>!row.credentials));
    } finally { await guest.close(); }
    const isolated=await browser.newContext({viewport:{width,height:900},locale:'el-GR',serviceWorkers:'block'});
    try {
      const privateReads=[];
      await isolated.route('**/api/mobile/**',route=>{
        privateReads.push(new URL(route.request().url()).pathname);
        return route.fulfill({status:403,json:{}});
      });
      const page=await isolated.newPage();
      await page.route('**/app/fan-feed.json',publications);
      await page.goto(origin+reference.path);
      const feed = page.getByTestId('mobile-club-preview');
      const cards = feed.getByTestId('fan-publication-link');
      await cards.nth(2).waitFor();
      assert.equal(await feed.getByRole('search').count(), 0);
      if (width === 390) {
        const snap = await feed.getByRole('region', { name: 'Δημοσιεύσεις συλλόγου' })
          .evaluate(element => getComputedStyle(element).scrollSnapType);
        assert.equal(snap, 'y mandatory');
        await page.evaluate(()=>document.fonts.ready.then(()=>undefined));
        await page.waitForFunction(()=>document.querySelector('.feed-viewport.club-stage')
          ?.style.getPropertyValue('--slide-height').endsWith('px'));
        await page.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done()))));
        const frame = await feed.locator('.feed-viewport').boundingBox();
        const tabs = await page.getByTestId('bottom-nav').boundingBox();
        assert.ok(frame && tabs && frame.y + frame.height <= tabs.y + 1, 'Scrolling cards must end above the app tabs '+JSON.stringify({frame,tabs}));
      }
      await cards.filter({hasText:permanent.title}).click();
      await page.getByTestId('mobile-public-article').getByText(permanent.content, { exact: true }).waitFor();
      await page.goBack();
      await cards.first().waitFor();
      await page.goto(origin+reference.path+'?channel=story');
      const reels=feed.getByRole('link', { name: 'Βίντεο συλλόγου' });
      assert.equal(await reels.getAttribute('href'),'/app/login?return_tab=home&return_channel=reels');
      await reels.click();
      await page.getByTestId('mobile-login').waitFor();
      assert.equal(new URL(page.url()).searchParams.get('return_channel'), 'reels');
      await useFanComponentFixture(page,origin);
      await page.goto(origin + '/app?tab=home&channel=members&view=private&member_id=discard');
      await page.getByTestId('mobile-login').waitFor();
      assert.equal(new URL(page.url()).search, '?return_tab=home&return_channel=members');
      assert.deepEqual(privateReads, []);
    } finally { await isolated.close(); }
  }
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900},locale:'el-GR',serviceWorkers:'block'});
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
      for(const path of ['feed-videos','stories','day','topics']){
        const key='/api/mobile/fan-community/social/'+path;
        fanReads.set(key,emptySocialRead(key));
      }
      fanReads.set('/api/mobile/polls',[]);
      await context.route(url=>url.origin===origin && fanReads.has(url.pathname),route=>{
        assert.equal(route.request().method(),'GET');
        assert.equal(route.request().headers().authorization,'Bearer isolated-news-fan');
        return route.fulfill({json:fanReads.get(new URL(route.request().url()).pathname)});
      });
      const page=await context.newPage();
      await page.route('**/app/fan-feed.json',publications);
      const feed=await openFanComponentHome(page,origin);
      const cards=feed.getByTestId('fan-publication-link');
      await cards.nth(2).waitFor();
      assert.equal(await feed.locator('.feed-warning').count(),0,'Canonical empty community responses must not show a load failure');
      for(const entry of [newer,older,permanent]){
        // Recommendations can reorder cards. Use the actual encoded destination.
        const destinations=await cards.evaluateAll(nodes=>nodes.map(node=>new URL(node.href).searchParams.get('article')));
        assert.equal(destinations.length,3);
        assert.equal(destinations.filter(slug=>slug===(entry.public_slug??entry.id)).length,1);
        const link=cards.nth(destinations.indexOf(entry.public_slug??entry.id));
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
  assert.ok(calls.every(row=>!row.credentials),'Identity must not reach public sources');
  console.log('News permalink acceptance: retired OS feed, isolated cards, exact/alias HTTP, Chromium 390 + 1440 widths.');
} finally {
  await browser?.close();
  app?.kill();
  upstream.closeAllConnections();
  upstream.close();
  await reference?.close();
}
