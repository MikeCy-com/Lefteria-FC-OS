import assert from 'node:assert/strict';
import {fileURLToPath} from 'node:url';
const clip=fileURLToPath(new URL('./fixtures/synthetic-reel-playback.webm',import.meta.url));
const user={id:'11111111-1111-4111-8111-111111111111',phone:'+35799123456',role:'fan',name:'Φίλαθλος',
  platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-01-01T00:00:00Z',
  available_roles:['fan'],current_role_available:true,avatar_url:null,team_id:null,linked_player_ids:[],academy_group_ids:[]};
const id='23cc88e7-1d69-4355-8230-a788f139a578', second='d04b00f6-e585-49ab-bebe-f54968b74f21', missing='d04b00f6-e585-49ab-bebe-f54968b74f22';
export async function verifyOfficialReels(browser,origin,viewports,results,failures){
  for(const viewport of viewports){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},reducedMotion:'reduce'});
    const reel={id,title:'Στιγμές αγώνα',caption:'Το γκολ του αγώνα',organization_id:'lefteria_fc',likes_count:0,liked:false,
      comments_count:1,published_at:'2026-12-08T11:00:00Z',provider:'youtube',media_url:'https://www.youtube.com/watch?v=abcdefghijk'};
    let rows=[{id:second,author_name:'Κερκίδα',body:'Πάμε ομάδα!',own:false,state:'approved',parent_id:null,created_at:reel.published_at}];
    let throttled=true,withdrawn=false,providerRequests=0;
    try{
      await context.addInitScript(()=>localStorage.setItem('mobile_token','reel-qa'));
      await context.route('**/api/mobile/**',async route=>{
        const req=route.request(),path=new URL(req.url()).pathname,method=req.method();
        if(req.headers().authorization!=='Bearer reel-qa')return route.fulfill({status:401,json:{}});
        if(path.endsWith('/auth/me'))return route.fulfill({json:user});
        if(path==='/api/mobile/fan-reels')return route.fulfill({json:{items:withdrawn?[]:[reel,
          {...reel,id:second,title:'Προπόνηση',provider:'direct',media_url:'https://media.lefteriafc.cy/media/test.webm'},
          {...reel,id:missing,title:'Παλιό στιγμιότυπο',provider:'direct',media_url:'https://media.lefteriafc.cy/media/missing.mp4'}],next_offset:null}});
        if(path.endsWith('/like')){reel.liked=req.postDataJSON().liked;reel.likes_count=Number(reel.liked);return route.fulfill({json:{liked:reel.liked,likes_count:reel.likes_count}});}
        if(path.endsWith('/comments')){
          const offset=Number(new URL(req.url()).searchParams.get('offset'));
          return route.fulfill({status:withdrawn?404:200,json:{items:rows.slice(offset,offset+1),next_offset:rows.length>offset+1?offset+1:null}});
        }
        if(path.includes('/comments/')&&method==='PUT'){
          if(throttled){throttled=false;return route.fulfill({status:429,json:{}});}
          const row={...req.postDataJSON(),id:path.split('/').at(-1),author_name:'Φίλαθλος',own:true,state:'pending',created_at:reel.published_at};
          rows.push(row);reel.comments_count=rows.length;return route.fulfill({json:row});
        }
        if(path.includes('/comments/')&&method==='DELETE'){rows=rows.filter(row=>row.id!==path.split('/').at(-1));reel.comments_count=rows.length;return route.fulfill({status:204,body:''});}
        return route.fulfill({status:503,json:{}});
      });
      await context.route('https://www.youtube.com/**',route=>{
        providerRequests++;
        return route.fulfill({contentType:'text/html',body:'<!doctype html><title>Isolated provider player</title>'});
      });
      await context.route('https://media.lefteriafc.cy/**',route=>route.request().url().endsWith('/test.webm')
        ?route.fulfill({path:clip,contentType:'video/webm'}):route.fulfill({status:404,body:''}));
      await context.route('**/app/fan-feed.json',route=>route.fulfill({json:{partial:false,items:[]}}));
      const page=await context.newPage();await page.goto(origin+'/app?tab=home');
      await page.getByTestId('fan-reel-preview').getByRole('link').click();
      const viewer=page.getByTestId('fan-reels'), first=viewer.getByRole('article',{name:reel.title});
      await first.getByRole('link',{name:'Προβολή στο YouTube'}).waitFor();
      assert.equal(await viewer.locator('iframe').count(),0);
      assert.equal(providerRequests,0,'The provider must receive no request before an explicit tap');
      await first.getByRole('button',{name:'Αναπαραγωγή εδώ · YouTube'}).click();
      await first.frameLocator('iframe').locator('title').waitFor({state:'attached'});
      assert.equal(await first.locator('iframe').getAttribute('src'),'https://www.youtube.com/embed/abcdefghijk?autoplay=1&playsinline=1&rel=0');
      assert.equal(providerRequests,1);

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
      const modal=page.getByRole('dialog');await modal.getByRole('button',{name:'Απάντηση',exact:true}).click();
      await modal.getByLabel('Το σχόλιό σου').fill('Ωραίο γκολ');
      await modal.getByRole('button',{name:'Αποστολή σχολίου'}).click();await modal.getByRole('alert').waitFor();
      await modal.getByRole('button',{name:'Αποστολή σχολίου'}).click();
      await modal.getByText('Υπό έλεγχο',{exact:true}).waitFor();
      assert.equal(rows.at(-1).parent_id,second);
      await modal.getByRole('button',{name:'Διαγραφή',exact:true}).click();await modal.getByRole('button',{name:'Επιβεβαίωση διαγραφής'}).click();
      await modal.getByText('Υπό έλεγχο',{exact:true}).waitFor({state:'detached'});
      await modal.getByRole('button',{name:'Κλείσιμο'}).click();withdrawn=true;
      await first.getByRole('button',{name:'Σχόλια'}).click();
      await viewer.getByText('Δεν έχουν δημοσιευτεί βίντεο.').waitFor();
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
      results.push({kind:'official-fan-reels',viewport:viewport.name});
    }catch(error){failures.push('Fan reels '+viewport.name+': '+error.message);}
    finally{await context.close();}
  }
}
