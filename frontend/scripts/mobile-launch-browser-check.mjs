import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';

const club='lefteria_fc',academy='lefteria_fc_academy';
const fixture=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  const owner=url.searchParams.get('organization_id')??club;
  const json=(body,status=200)=>{
    res.statusCode=status;res.setHeader('content-type','application/json');res.end(JSON.stringify(body));
  };
  if(url.pathname==='/api/public/site')return json({organization_id:owner,
    club:{organization_id:owner,name:owner===club?'Fixture FC':'Fixture Academy',
      address:owner===club?'Fixture club venue':'Fixture academy venue',city:'Limassol',country:'Cyprus',
      phone:'22000000',email:owner===club?'club@example.test':'academy@example.test'},
    academy_groups:[],teams:[],fixtures:[],news:[]});
  if(url.pathname==='/api/public/academy/navigation')return json({organization_id:academy,academy_groups:[]});
  return json({code:'not_found'},404);
});
fixture.listen(0,'127.0.0.1');await once(fixture,'listening');
const available=createServer();available.listen(0,'127.0.0.1');await once(available,'listening');
const port=available.address().port;await new Promise(resolve=>available.close(resolve));
const origin='http://127.0.0.1:'+port;
let runtime,browser;
async function startRuntime(){
  runtime=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
    cwd:fileURLToPath(new URL('../',import.meta.url)),
    env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:'+fixture.address().port},stdio:['ignore','pipe','pipe']
  });
  let output='';for(const stream of [runtime.stdout,runtime.stderr])stream.on('data',x=>output=(output+x).slice(-6000));
  const deadline=Date.now()+90000;let ready=false;
  while(Date.now()<deadline&&!ready){
    try{ready=(await fetch(origin+'/app/login',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
}
try {
  await startRuntime();
  browser=await chromium.launch();
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900},serviceWorkers:'block'});
    await context.addInitScript(()=>{
      window.fixtureOffline=true;
      Object.defineProperty(navigator,'onLine',{configurable:true,get:()=>!window.fixtureOffline});
      localStorage.setItem('mobile_token','isolated-launch-fixture');
    });
    let unblock,unblockRetry,authReads=0;
    const pendingRetry=new Promise(resolve=>unblockRetry=resolve);
    const pendingAuth=new Promise(resolve=>unblock=resolve);
    await context.route('**/*',async route=>{
      const url=new URL(route.request().url());
      if(url.origin!==origin)return route.abort();
      if(url.pathname==='/api/mobile/auth/me'){
        authReads++;
        await (authReads===1?pendingAuth:pendingRetry);
        return route.fulfill({status:503,json:{code:'fixture_unavailable'}});
      }
      return route.continue();
    });
    try {
      const page=await context.newPage();
      await page.goto(origin+'/app/login',{waitUntil:'domcontentloaded'});
      const splash=page.getByTestId('mobile-app-launch');
      await splash.getByRole('heading',{name:'Είσαι εκτός σύνδεσης'}).waitFor();
      assert.equal(authReads,0);
      assert.equal(await page.getByTestId('mobile-login-os-install').count(),0);
      await page.evaluate(()=>{window.fixtureOffline=false;window.dispatchEvent(new Event('online'));});
      const crest=splash.getByRole('img',{name:'Λευτεριά FC'});
      await crest.waitFor();
      assert.equal(await crest.evaluate(async image=>{await image.decode();return image.naturalWidth>0;}),true);
      assert.equal(await splash.getByRole('heading').count(),0);
      assert.equal(await page.getByTestId('mobile-login-os-install').count(),0);
      unblock();
      await splash.waitFor({state:'hidden'});
      await page.getByRole('button',{name:'Νέα σύνδεση'}).waitFor();
      assert.equal(authReads,1);
      await page.evaluate(()=>{window.fixtureOffline=true;window.dispatchEvent(new Event('offline'));});
      await page.getByText('Είσαι εκτός σύνδεσης.', {exact:false}).waitFor();
      await page.evaluate(()=>{window.fixtureOffline=false;window.dispatchEvent(new Event('online'));});
      await page.getByText('Είσαι εκτός σύνδεσης.', {exact:false}).waitFor({state:'hidden'});
      await page.getByRole('button',{name:'Δοκιμή ξανά'}).click();
      await crest.waitFor();
      assert.equal(await splash.innerText(),'');
      unblockRetry();
      await page.getByRole('button',{name:'Νέα σύνδεση'}).click();
      await page.getByTestId('mobile-login').getByRole('link',{name:'Λευτεριά FC · Αρχική εφαρμογής'}).filter({visible:true}).first().click();
      await page.getByTestId('mobile-guest-app').waitFor();
      assert.equal(new URL(page.url()).pathname,'/app');
      if(width===1440){
        await page.getByRole('link',{name:'Πληροφορίες συλλόγου'}).click();
        await page.getByTestId('mobile-public-screen').waitFor();
        assert.equal(new URL(page.url()).searchParams.get('tab'),'about');
      }
    } finally {unblock();unblockRetry();await context.close();}
  }

  const context=await browser.newContext({viewport:{width:390,height:844},serviceWorkers:'allow'});
  try {
    await context.route('**/*',route=>new URL(route.request().url()).origin===origin?route.continue():route.abort());
    const page=await context.newPage();
    await page.goto(origin+'/app/login',{waitUntil:'domcontentloaded'});
    const install=page.getByTestId('mobile-login-os-install');
    await install.waitFor();
    await install.getByRole('button',{name:'Εγκατάσταση'}).click();
    const guidance=page.getByRole('dialog');
    await guidance.getByRole('heading',{name:'Η επίσημη εφαρμογή Λευτεριά FC'}).waitFor();
    assert.doesNotMatch(await guidance.innerText(),/\bFC OS\b/i);
    await guidance.getByRole('button',{name:'Κλείσιμο οδηγιών εγκατάστασης'}).click();
    await page.evaluate(()=>navigator.serviceWorker.ready.then(()=>true));
    await page.reload({waitUntil:'domcontentloaded'});
    await page.waitForFunction(()=>!!navigator.serviceWorker.controller);
    // Chromium's offline emulation need not cut the service worker's own
    // network. Stop the disposable origin so the worker fetch actually fails.
    const stopped=once(runtime,'exit');
    runtime.kill();
    await stopped;
    runtime=null;
    const target=origin+'/app/login?return_tab=potm#saved';
    const offline=await page.goto(target,{waitUntil:'domcontentloaded'});
    assert.equal(offline?.status(),503);
    assert.equal(offline?.headers()['cache-control'],'no-store');
    await page.getByRole('heading',{name:'Είσαι εκτός σύνδεσης'}).waitFor();
    const retry=page.getByRole('link',{name:'Δοκίμασε ξανά'});
    assert.equal(await retry.getAttribute('href'),'');
    // A premature online signal should return to the fallback once, without polling.
    let navigations=0;
    page.on('framenavigated',frame=>{if(frame===page.mainFrame())navigations++;});
    await Promise.all([page.waitForNavigation(),page.evaluate(()=>dispatchEvent(new Event('online')))]);
    await retry.waitFor();
    await delay(250);
    assert.equal(navigations,1);
    await Promise.all([page.waitForNavigation(),retry.click()]);
    assert.equal(page.url(),target);
    await startRuntime();
    await context.setOffline(true);
    await context.setOffline(false);
    await page.getByTestId('mobile-login-os-install').waitFor();
    assert.equal(page.url(),target);
    const manifest=await page.evaluate(async()=>await (await fetch(document.querySelector('link[rel="manifest"]').href)).json());
    assert.equal(manifest.short_name,'Lefteria FC');
    assert.equal(manifest.start_url,'/app');
  } finally {await context.close();}

  console.log('Mobile launch, in-app navigation, installed worker offline fallback and automatic deep-link recovery passed.');
} finally {
  await browser?.close();
  runtime?.kill();
  await new Promise(resolve=>fixture.close(resolve));
}
