import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createServer } from 'node:http';
import { fileURLToPath } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';

const frontend = fileURLToPath(new URL('../', import.meta.url));
const club = 'lefteria_fc', academy = 'lefteria_fc_academy';
const cover = '/fixture-partner-cover.svg';
const partner = (owner,id,slug,tagline,display_order) => ({
  id,organization_id:owner,public_slug:slug,name:id==='shared'?'Shared Partner':'Same Partner',
  tagline,display_order,partner_type:'technical',hero_image_url:cover,headshot_url:null,
  executive_name:null,executive_role:null,bio:null,bio_bullets:[],staff_members:[],benefits:[],
  website_url:null,socials:[],cta_title:null,cta_text:null,
  cta_button1_label:null,cta_button1_url:null,cta_button2_label:null,cta_button2_url:null
});
const partners = {
  [club]:[partner(club,'club-only','club-partner','Club-only edition',1),partner(club,'shared','shared-partner','Club shared edition',3)],
  [academy]:[partner(academy,'academy-only','academy-partner','Academy-only edition',2),partner(academy,'shared','shared-partner','Academy shared edition',3)]
};

async function listen(server) {
  server.listen(0,'127.0.0.1');
  await once(server,'listening');
  return server.address().port;
}

export async function verifyPublicPartnerDirectory(browser,{compiled=false}={}) {
  const credentialFaults = [];
  const fixture = createServer((request,response) => {
    const url = new URL(request.url,'http://fixture.invalid');
    if (request.headers.authorization || request.headers.cookie) credentialFaults.push(url.pathname);
    const owner = url.searchParams.get('organization_id');
    response.setHeader('content-type','application/json');
    if (request.method==='GET' && url.pathname==='/api/public/site' && Object.hasOwn(partners,owner)) {
      return response.end(JSON.stringify({organization_id:owner,club:null,academy_groups:[],fixtures:[],news:[]}));
    }
    if (request.method==='GET' && url.pathname==='/api/public/sections' && Object.hasOwn(partners,owner)) {
      return response.end(JSON.stringify({organization_id:owner,partners:partners[owner]}));
    }
    if (request.method==='GET' && url.pathname==='/api/public/website/pages') return response.end('[]');
    response.statusCode=404;
    response.end('{}');
  });
  let server;
  try {
    const apiPort=await listen(fixture);
    const probe=createServer();
    const port=await listen(probe);
    await new Promise(resolve=>probe.close(resolve));
    const origin='http://127.0.0.1:'+port;
    server=spawn(process.execPath,compiled
      ? ['build/index.js']
      : ['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
      cwd:frontend,stdio:['ignore','pipe','pipe'],
      env:{...process.env, INTERNAL_API_ORIGIN:'http://127.0.0.1:'+apiPort, HOST:'127.0.0.1', PORT:String(port), ORIGIN:origin}
    });
    let logs='';
    for (const stream of [server.stdout,server.stderr]) stream.on('data',chunk=>{logs=(logs+chunk).slice(-6000);});
    let started=false;
    const deadline=Date.now()+90000;
    while (Date.now()<deadline) {
      if (server.exitCode!==null) break;
      try { started=(await fetch(origin+'/partners',{signal:AbortSignal.timeout(15000)})).status===200; } catch {}
      if (started) break;
      await delay(200);
    }
    assert.ok(started,'isolated partner app did not start: '+logs);
    const results=[];
    for (const width of [390,1440]) {
      const context=await browser.newContext({viewport:{width,height:900},reducedMotion:'reduce'});
      try {
        await context.route('**/*',route=>{
          const url=new URL(route.request().url());
          if (url.origin!==origin) return route.abort();
          if (url.pathname===cover) return route.fulfill({contentType:'image/svg+xml',body:'<svg xmlns="http://www.w3.org/2000/svg" width="1600" height="500"><rect width="1600" height="500" fill="#222"/></svg>'});
          return route.continue();
        });
        await context.addCookies([{name:'partner_fixture',value:'synthetic',url:origin}]);
        const page=await context.newPage();
        const problems=[];
        page.on('pageerror',error=>problems.push(error.message));
        const layout=async selector=>{
          const image=page.locator(selector).first();
          await image.scrollIntoViewIfNeeded();
          await image.evaluate(img=>img.decode());
          assert.equal(await image.getAttribute('src'),cover);
          return image.evaluate(img=>{
            const frame=img.parentElement.getBoundingClientRect();
            const r=img.getBoundingClientRect();
            const container=img.closest('a, .directory-masthead').getBoundingClientRect();
            return {overflow:document.documentElement.scrollWidth-innerWidth,frameWidth:frame.width,
              frameHeight:frame.height,contained:frame.left>=container.left-1&&frame.right<=container.right+1&&
              r.left>=frame.left-1&&r.right<=frame.right+1,fit:getComputedStyle(img).objectFit};
          });
        };
        const directory=page.getByTestId('public-partners-catalog');
        const detail=page.getByTestId('public-partners-detail');
        assert.equal((await page.goto(origin+'/partners')).status(),200);
        const cards=directory.locator('.partner-card');
        assert.equal(await cards.count(),3);
        assert.deepEqual(await cards.locator('.partner-scope').allTextContents(),['ΠΡΩΤΗ ΟΜΑΔΑ','ΑΚΑΔΗΜΙΑ','ΣΥΛΛΟΓΟΣ & ΑΚΑΔΗΜΙΑ']);
        assert.deepEqual(await cards.locator('h3').allTextContents(),['Same Partner','Same Partner','Shared Partner']);
        const listPhoto=await layout('.partner-photo img');
        assert.ok(listPhoto.contained&&listPhoto.overflow<=1&&listPhoto.frameHeight>90);
        const columns=await directory.locator('.partners-grid').evaluate(node=>getComputedStyle(node).gridTemplateColumns.split(' ').length);
        assert.equal(columns,width===390?1:3);

        await cards.filter({hasText:'Club-only edition'}).click();
        await detail.getByText('Club-only edition',{exact:true}).waitFor();
        const clubRoute=new URL(page.url());
        assert.equal(clubRoute.pathname,'/partners/club-partner');
        assert.equal(clubRoute.searchParams.get('scope'),'first_team');
        assert.equal(clubRoute.searchParams.get('list_scope'),'all');
        const detailPhoto=await layout('.partner-cover img');
        assert.ok(detailPhoto.contained&&detailPhoto.overflow<=1&&detailPhoto.frameHeight>=190);
        await detail.locator('.directory-back').click();
        await page.waitForURL(origin+'/partners');
        await cards.filter({hasText:'Shared Partner'}).click();
        await detail.getByText('Academy shared edition',{exact:true}).waitFor();
        assert.equal(new URL(page.url()).searchParams.get('scope'),'academy');
        assert.equal(await detail.getByText('Club shared edition',{exact:true}).count(),0);
        await detail.locator('.directory-back').click();
        await page.waitForURL(origin+'/partners');

        await directory.getByRole('navigation',{name:'Ενότητα συνεργατών'}).getByRole('link',{name:'Ακαδημία',exact:true}).click();
        await page.waitForURL(origin+'/partners?scope=academy');
        assert.deepEqual(await cards.locator('.partner-scope').allTextContents(),['ΑΚΑΔΗΜΙΑ','ΑΚΑΔΗΜΙΑ']);
        await cards.filter({hasText:'Academy-only edition'}).click();
        await detail.getByText('Academy-only edition',{exact:true}).waitFor();
        assert.equal(new URL(page.url()).searchParams.get('list_scope'),'academy');
        await detail.locator('.directory-back').click();
        await page.waitForURL(origin+'/partners?scope=academy');
        await directory.getByRole('link',{name:'Επικοινωνία'}).click();
        await page.waitForURL(origin+'/contact?topic=partnership&team=academy');
        assert.equal(await page.getByTestId('contact-subject').inputValue(),'Συνεργασία/Χορηγία');
        assert.equal((await page.goto(origin+'/partners/club-partner?scope=academy&list_scope=academy')).status(),404);
        assert.equal(await page.getByText('Club-only edition',{exact:true}).count(),0);
        assert.deepEqual(problems,[]);
        results.push({width,columns,listPhoto,detailPhoto});
      } finally { await context.close(); }
    }
    assert.deepEqual(credentialFaults,[],'browser credentials must not reach public upstream');
    return results;
  } finally {
    if (server?.pid && server.exitCode===null && server.signalCode===null) {
      const exited=once(server,'exit');
      server.kill('SIGTERM');
      await Promise.race([exited,delay(3000,undefined,{ref:false}).then(()=>server.kill('SIGKILL'))]);
    }
    if (fixture.listening) await new Promise((resolve,reject)=>fixture.close(error=>error?reject(error):resolve()));
  }
}
