import { useFanComponentFixture, fanMix, emptySocialRead } from './ui-fan-component-fixture.mjs';
import assert from 'node:assert/strict';
import path from 'node:path';
import {clickRecordAction} from './record-actions-browser-helpers.mjs';
import {fileURLToPath} from 'node:url';
const clip=fileURLToPath(new URL('./fixtures/synthetic-reel-playback.webm',import.meta.url));
const user={id:'11111111-1111-4111-8111-111111111111',phone:'+35799123456',role:'fan',name:'Φίλαθλος',
  platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-01-01T00:00:00Z',
  available_roles:['fan'],current_role_available:true,avatar_url:null,team_id:null,linked_player_ids:[],academy_group_ids:[]};
const id='23cc88e7-1d69-4355-8230-a788f139a578', second='d04b00f6-e585-49ab-bebe-f54968b74f21', missing='d04b00f6-e585-49ab-bebe-f54968b74f22';

function newerReel(reel,number) {
  return {...reel,id:'12345678-1111-4111-8111-'+String(number).padStart(12,'0'),title:'Νεότερο βίντεο '+number};
}

function reelPreview(page,reel) {
  return page.getByTestId('fan-reel-open').and(page.getByRole('link',{name:'Άνοιγμα βίντεο · '+reel.title,exact:true}));
}

async function checkSelectedReel(page,origin,reel,viewer,scenario) {
  const home=origin+'/app?tab=home';
  const channel=home+'&channel=reels';
  const chosen=channel+'&reel='+reel.id;
  const clip=viewer.getByRole('article',{name:reel.title});
  const newest=viewer.getByRole('article',{name:'Νεότερο βίντεο 1',exact:true});
  async function expectActive(article) {
    await article.waitFor();
    await page.waitForFunction(title=>{
      const slides=document.querySelector('[data-testid="fan-reels"] [role="region"]');
      const row=slides?.querySelector('article[aria-label="'+title+'"]');
      return row && Math.abs(row.getBoundingClientRect().top-slides.getBoundingClientRect().top)<3 &&
        row.querySelector('button.play')?.disabled===false;
    },await article.getAttribute('aria-label'));
  }
  // The Fan still sees the original preview while other reels are published.
  for(const count of [1,21]) {
    scenario.newer=0;
    await page.goto(home);
    const preview=reelPreview(page,reel);
    await preview.waitFor();
    assert.equal(new URL(await preview.getAttribute('href'),origin).searchParams.get('reel'),reel.id);
    scenario.newer=count;
    scenario.offsets=[];
    await preview.click();
    await expectActive(clip);
    assert.equal(await clip.count(),1);
    assert.equal(await viewer.locator('iframe').count(),0);
    assert.ok(scenario.offsets.length<=2 && scenario.offsets.every(value=>value===0),'A tapped Reel must use bounded reads');
    if(count===1){
      await viewer.getByRole('button',{name:'Προηγούμενο'}).click();
      await expectActive(newest);
      await newest.getByRole('button',{name:'Σχόλια'}).focus();
      await page.keyboard.press('ArrowDown');
      await expectActive(clip);
    }
    await page.reload();
    await expectActive(clip);
    if(count===21){
      const like=clip.getByRole('button',{name:/Μου αρέσει/});
      const wasLiked=await like.getAttribute('aria-pressed')==='true';
      await like.click();
      await clip.getByRole('button',{name:/Μου αρέσει/,pressed:!wasLiked}).waitFor();
      // The chosen Reel also appears naturally on the next page. Scroll there
      // and verify that both the pinned copy and its like remain unique.
      await viewer.getByRole('article',{name:'Νεότερο βίντεο 20',exact:true}).scrollIntoViewIfNeeded();
      await viewer.getByRole('article',{name:'Νεότερο βίντεο 21',exact:true}).waitFor({state:'attached'});
      assert.ok(scenario.offsets.includes(20),'The duplicate must be checked after the second page arrives');
      assert.equal(await clip.count(),1);
      assert.equal(await like.getAttribute('aria-pressed'),String(!wasLiked));
    }
  }
  scenario.exactStatus=503;
  await page.goto(chosen);
  const retry=viewer.getByRole('button',{name:'Δοκίμασε ξανά'});
  await retry.waitFor();
  assert.equal(await viewer.getByRole('article').count(),0,'A failed exact read must not display another clip');
  scenario.exactStatus=200;
  await retry.click();
  await expectActive(clip);

  const delayedList=Promise.withResolvers();
  scenario.holdList=delayedList.promise;
  const listStarted=page.waitForRequest(req=>new URL(req.url()).pathname==='/api/mobile/fan-reels');
  try {
    await page.goto(chosen);
    await listStarted;
    await clip.waitFor({timeout:8000});
    await expectActive(clip);
    assert.equal(await viewer.getByRole('article').count(),1,'A slow feed must not delay the already confirmed Reel');
  } finally {
    scenario.holdList=null;
    delayedList.resolve();
  }
  await newest.waitFor({state:'attached'});

  scenario.listStatus=503;
  await page.goto(chosen);
  await retry.waitFor();
  await expectActive(clip);
  assert.equal(await viewer.getByRole('article').count(),1,'The authorized selection survives a temporary feed outage');
  scenario.listStatus=200;
  await retry.click();
  await expectActive(clip);
  await newest.waitFor({state:'attached'});

  scenario.listStatus=403;
  await page.goto(chosen);
  await retry.waitFor();
  assert.equal(await viewer.getByRole('article').count(),0,'Access denial must clear previously fetched media');
  scenario.listStatus=200;

  // Open B, go to Home, and choose A while its exact request is held. Returning
  // directly to B through browser history keeps the same SvelteKit document.
  const targetB=channel+'&reel='+newerReel(reel,1).id;
  await page.goto(targetB);
  await expectActive(newest);
  scenario.newer=0;
  await viewer.getByRole('link',{name:'Κερκίδα'}).click();
  const preview=reelPreview(page,reel);
  await preview.waitFor();
  const pending=Promise.withResolvers();
  scenario.holdExact=pending.promise;
  const exactPath='/api/mobile/fan-reels/'+reel.id;
  const started=page.waitForRequest(req=>new URL(req.url()).pathname===exactPath);
  try {
    await preview.click();
    await started;
    await viewer.getByText('Φόρτωση βίντεο…').waitFor();
    assert.equal(await viewer.getByRole('article').count(),0,'No substitute Reel appears during a delayed selection');
    scenario.newer=21;
    await page.evaluate(()=>{window.__reelNavigationMarker=true;window.history.go(-2);});
    await page.waitForURL(targetB);
    await expectActive(newest);
    const completed=page.waitForEvent('requestfinished',req=>new URL(req.url()).pathname===exactPath);
    pending.resolve();
    await completed;
    await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
    assert.equal(await page.evaluate(()=>window.__reelNavigationMarker),true,'History must reuse the same document');
    await expectActive(newest);
  } finally {
    scenario.holdExact=null;
    pending.resolve();
  }

  scenario.exactStatus=404;
  for(const url of [chosen,channel+'&reel=invalid']){
    await page.goto(url);
    const browse=viewer.getByRole('link',{name:'Δες όλα τα βίντεο'});
    await browse.waitFor();
    assert.equal(await viewer.getByRole('article').count(),0);
    await browse.click();
    await expectActive(newest);
    assert.equal(new URL(page.url()).searchParams.has('reel'),false);
  }
  scenario.exactStatus=200;
  scenario.listStatus=401;
  const expired=page.waitForResponse(response=>new URL(response.url()).pathname==='/api/mobile/fan-reels' && response.status()===401);
  await page.goto(chosen);
  await expired;
  await page.waitForFunction(()=>!localStorage.getItem('mobile_token') && !document.querySelector('[data-testid="fan-reels"] article'));
}

export async function verifyOfficialReels(browser,origin,viewports,results,failures){
  for(const viewport of viewports){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},reducedMotion:'reduce'});
    const reel={id,title:'Στιγμές αγώνα',caption:'Το γκολ του αγώνα',organization_id:'lefteria_fc',likes_count:0,liked:false,
      comments_count:1,published_at:'2026-12-08T11:00:00Z',provider:'youtube',media_url:'https://www.youtube.com/watch?v=abcdefghijk'};
    let rows=[{id:second,author_name:'Κερκίδα',body:'Πάμε ομάδα!',own:false,state:'approved',parent_id:null,created_at:reel.published_at}];
    let throttled=true,withdrawn=false,providerRequests=0,commentDeletes=0;
    const scenario={newer:0,exactStatus:200,listStatus:200,commentWriteStatus:200,holdExact:null,holdList:null,offsets:[]};
    try{
      await context.addInitScript(()=>localStorage.setItem('mobile_token','reel-qa'));
      await context.route('**/api/mobile/**',async route=>{
        const req=route.request(),path=new URL(req.url()).pathname,method=req.method();
        if(req.headers().authorization!=='Bearer reel-qa')return route.fulfill({status:401,json:{}});
        if(path.endsWith('/auth/me'))return route.fulfill({json:user});
        if(path==='/api/mobile/fan-community/social/feed-videos'&&method==='GET'){
          assert.equal(new URL(req.url()).searchParams.get('view'),'for-you');
          return route.fulfill({json:{items:withdrawn?[]:[reel],next_offset:null}});
        }
        const extra=method==='GET'&&emptySocialRead(path);
        if(extra)return route.fulfill({json:extra});
        if(path==='/api/mobile/fan-reels/'+id && method==='GET'){
          if(scenario.holdExact)await scenario.holdExact;
          return route.fulfill({status:withdrawn?404:scenario.exactStatus,json:!withdrawn && scenario.exactStatus===200?reel:{}});
        }
        if(path==='/api/mobile/fan-reels/'+newerReel(reel,1).id && method==='GET')
          return route.fulfill({json:newerReel(reel,1)});
        if(path==='/api/mobile/fan-reels'){
          const offset=Number(new URL(req.url()).searchParams.get('offset'));
          scenario.offsets.push(offset);
          if(scenario.holdList)await scenario.holdList;
          if(scenario.listStatus!==200)return route.fulfill({status:scenario.listStatus,json:{}});
          const newer=Array.from({length:scenario.newer},(_,index)=>newerReel(reel,index+1));
          const all=withdrawn?[]:[...newer,reel,
          {...reel,id:second,title:'Προπόνηση',provider:'direct',media_url:'https://media.lefteriafc.cy/media/test.webm'},
          {...reel,id:missing,title:'Παλιό στιγμιότυπο',provider:'direct',media_url:'https://media.lefteriafc.cy/media/missing.mp4'}];
          return route.fulfill({json:{items:all.slice(offset,offset+20),next_offset:offset+20<all.length?offset+20:null}});
        }
        if(path==='/api/mobile/fan-reels/'+id+'/like'){reel.liked=req.postDataJSON().liked;reel.likes_count=Number(reel.liked);return route.fulfill({json:{liked:reel.liked,likes_count:reel.likes_count}});}
        if(path.endsWith('/comments')){
          const offset=Number(new URL(req.url()).searchParams.get('offset'));
          return route.fulfill({status:withdrawn?404:200,json:{items:rows.slice(offset,offset+1),next_offset:rows.length>offset+1?offset+1:null}});
        }
        if(path.includes('/comments/')&&method==='PUT'){
          if(throttled){throttled=false;return route.fulfill({status:429,json:{}});}
          if(scenario.commentWriteStatus!==200)return route.fulfill({status:scenario.commentWriteStatus,json:{}});
          const row={...req.postDataJSON(),id:path.split('/').at(-1),author_name:'Φίλαθλος',own:true,state:'pending',created_at:reel.published_at};
          rows.push(row);reel.comments_count=rows.length;return route.fulfill({json:row});
        }
        if(path.includes('/comments/')&&method==='DELETE'){commentDeletes++;rows=rows.filter(row=>row.id!==path.split('/').at(-1));reel.comments_count=rows.length;return route.fulfill({status:204,body:''});}
        return route.fulfill({status:503,json:{}});
      });
      await context.route('https://www.youtube.com/**',route=>{
        providerRequests++;
        return route.fulfill({contentType:'text/html',body:'<!doctype html><title>Isolated provider player</title>'});
      });
      await context.route('https://media.lefteriafc.cy/**',route=>route.request().url().endsWith('/test.webm')
        ?route.fulfill({path:clip,contentType:'video/webm'}):route.fulfill({status:404,body:''}));
      await context.route('**/app/fan-feed.json',route=>route.fulfill({json:{partial:false,mix:fanMix,items:[]}}));
      const page=await context.newPage();
      await useFanComponentFixture(page,origin);
      await page.goto(origin+'/app?tab=home');
      await reelPreview(page,reel).click();
      const viewer=page.getByTestId('fan-reels'), first=viewer.getByRole('article',{name:reel.title});
      const providerPlay=first.getByRole('button',{name:'Αναπαραγωγή εδώ · YouTube'});
      await providerPlay.waitFor();
      assert.equal(await first.getByRole('link',{name:/Προβολή στο YouTube/,includeHidden:true}).count(),0,'No external provider fallback link');
      const viewerUrl=page.url(),viewerPages=context.pages().length;
      let providerPopups=0;
      page.on('popup',()=>providerPopups++);
      assert.equal(await viewer.locator('iframe').count(),0);
      assert.equal(providerRequests,0,'The provider must receive no request before an explicit tap');
      await providerPlay.click();
      await first.frameLocator('iframe').locator('title').waitFor({state:'attached'});
      assert.equal(await first.locator('iframe').getAttribute('src'),'https://www.youtube.com/embed/abcdefghijk?autoplay=1&playsinline=1&rel=0');
      assert.equal(providerRequests,1);
      assert.equal(page.url(),viewerUrl,'Playback keeps the exact in-app Reel route');
      assert.equal(new URL(page.url()).origin,origin);
      assert.equal(context.pages().length,viewerPages);
      assert.equal(providerPopups,0,'Provider playback must not launch a new page');

      await first.getByRole('button',{name:'Μου αρέσει'}).click();
      await first.getByRole('button',{name:'Μου αρέσει · 1',pressed:true}).waitFor();
      await viewer.getByRole('button',{name:'Επόμενο'}).click();
      await page.waitForFunction(()=>document.querySelector('.slides')?.scrollTop>12);
      await viewer.locator('iframe').waitFor({state:'detached'});
      const video=viewer.getByRole('article',{name:'Προπόνηση'}).locator('video');
      await page.waitForFunction(()=>{const v=document.querySelector('video[src$="test.webm"]');return v?.readyState>=2&&v.videoWidth===32;});
      assert.equal(await video.evaluate(v=>v.paused),true,'Reduced motion keeps native playback user initiated');
      await video.evaluate(v=>v.play());
      await page.waitForFunction(()=>document.querySelector('video[src$="test.webm"]')?.currentTime>0.15);
      await viewer.getByRole('button',{name:'Επόμενο'}).click();
      await page.waitForFunction(()=>document.querySelector('video[src$="missing.mp4"]')?.error!==null &&
        document.querySelector('video[src$="test.webm"]')?.paused);
      await viewer.getByRole('button',{name:'Προηγούμενο'}).click();
      await page.waitForFunction(()=>{const el=document.querySelector('.slides');return el&&Math.abs(el.scrollTop-el.clientHeight)<2;});
      await page.emulateMedia({reducedMotion:'no-preference'});
      await page.waitForFunction(()=>document.querySelector('video[src$="test.webm"]')?.paused===false);
      await page.emulateMedia({reducedMotion:'reduce'});
      await page.waitForFunction(()=>document.querySelector('video[src$="test.webm"]')?.paused===true);
      await viewer.getByRole('button',{name:'Προηγούμενο'}).focus();await page.keyboard.press('ArrowUp');
      await page.waitForFunction(()=>document.querySelector('.slides')?.scrollTop===0);
      assert.equal(await viewer.locator('iframe').count(),0,'Returning must not reload a provider');
      assert.equal(providerRequests,1);
      await first.getByRole('button',{name:'Σχόλια'}).click();
      const modal=page.getByRole('dialog');await clickRecordAction(modal.getByRole('button',{name:'Απάντηση',exact:true,includeHidden:true}));
      await modal.getByLabel('Το σχόλιό σου').fill('Ωραίο γκολ');
      await modal.getByRole('button',{name:'Αποστολή σχολίου'}).click();await modal.getByRole('alert').waitFor();
      await modal.getByRole('button',{name:'Αποστολή σχολίου'}).click();
      await modal.getByText('Υπό έλεγχο',{exact:true}).waitFor();
      assert.equal(rows.at(-1).parent_id,second);
      const deleteAction=modal.locator('[data-row-action="delete"]');
      const moreAction=modal.locator('[data-row-action="more"]');
      assert.equal(await deleteAction.count(),1,'The pending own comment exposes one Delete control');
      assert.equal(await moreAction.count(),1,'The approved parent comment exposes one More control');
      const tooltipFor=async control=>{
        const id=(await control.getAttribute('aria-describedby'))?.trim().split(/\s+/).at(-1);
        assert.ok(id&&/^[A-Za-z0-9_:.-]+$/.test(id),'Every icon must reference its DOM tooltip');
        return modal.locator('[role="tooltip"][id="'+id+'"]');
      };
      const deleteTooltip=await tooltipFor(deleteAction);
      const moreTooltip=await tooltipFor(moreAction);
      // Dual tooltips are valid while More is hovered and Delete is focused.
      // The leftover More label must hide after the pointer leaves More.
      await moreAction.hover();
      await moreTooltip.waitFor({state:'visible'});
      assert.equal(await moreTooltip.innerText(),'Περισσότερες ενέργειες');
      await deleteAction.focus();
      await deleteTooltip.waitFor({state:'visible'});
      assert.equal(await deleteTooltip.innerText(),'Διαγραφή');
      await page.mouse.move(0,0);
      await moreTooltip.waitFor({state:'hidden'});
      assert.equal(await moreTooltip.getAttribute('data-visible'),'false','A leftover More tooltip must hide after the pointer leaves More');
      await deleteAction.focus();
      await deleteTooltip.waitFor({state:'visible'});
      assert.equal(await deleteTooltip.innerText(),'Διαγραφή');
      assert.equal(await moreTooltip.getAttribute('data-visible'),'false','More must stay hidden when it is neither hovered nor focused');
      await deleteTooltip.hover();
      assert.equal(await deleteTooltip.isVisible(),true,'A tooltip remains readable while hovered');
      if(process.env.LEFTERIA_UI_ARTIFACTS)await page.screenshot({path:path.join(process.env.LEFTERIA_UI_ARTIFACTS,`record-action-delete-dialog-${viewport.name}.png`),animations:'disabled'});
      await page.keyboard.press('Escape');
      await deleteTooltip.waitFor({state:'hidden'});
      assert.equal(await modal.isVisible(),true,'Tooltip Escape must not dismiss its enclosing dialog');
      await deleteAction.click();
      await modal.getByRole('button',{name:'Άκυρο',exact:true}).click();
      assert.equal(commentDeletes,0,'Cancelling the existing delete confirmation makes no request');
      await deleteAction.click();await modal.getByRole('button',{name:'Επιβεβαίωση διαγραφής'}).click();
      await modal.getByText('Υπό έλεγχο',{exact:true}).waitFor({state:'detached'});
      await clickRecordAction(modal.getByRole('button',{name:'Απάντηση',exact:true,includeHidden:true}));
      const draft=modal.getByLabel('Το σχόλιό σου');
      await draft.fill('Η επόμενη φάση');
      // The parent comment has just been moderated. The Reel and its comment
      // list are still readable, including when this Fan cannot post.
      rows=[];
      for(const status of [404,403]){
        scenario.commentWriteStatus=status;
        const deniedWrite=page.waitForResponse(res=>res.request().method()==='PUT' && res.status()===status);
        await modal.getByRole('button',{name:'Αποστολή σχολίου'}).click();
        await deniedWrite;
        await modal.getByRole('alert').waitFor({timeout:8000});
        assert.equal(await draft.inputValue(),'Η επόμενη φάση');
        assert.equal(await viewer.locator('article').first().getAttribute('aria-label'),reel.title,
          'A single comment error must leave its Reel in place');
      }
      scenario.commentWriteStatus=200;
      await modal.getByRole('button',{name:'Κλείσιμο'}).click();withdrawn=true;
      await first.getByRole('button',{name:'Σχόλια'}).click();
      await viewer.getByText('Το βίντεο δεν είναι πλέον διαθέσιμο.').or(viewer.getByText('Δεν έχουν δημοσιευτεί βίντεο.')).waitFor();
      withdrawn=false;
      await checkSelectedReel(page,origin,reel,viewer,scenario);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
      results.push({kind:'official-fan-reels',viewport:viewport.name});
    }catch(error){failures.push('Fan reels '+viewport.name+': '+error.message);}
    finally{await context.close();}
  }
}
