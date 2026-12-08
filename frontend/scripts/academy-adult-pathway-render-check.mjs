// Synthetic, unmounted component proof: no live data or API destination.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdtemp, rm, writeFile } from 'node:fs/promises';
import { join } from 'node:path';
import { chromium } from 'playwright';
import { createServer } from 'vite';
import { svelte } from '@sveltejs/vite-plugin-svelte';

const path = '/api/mobile/hub/training-adult-pathway';
const title = 'Συνθετικό μάθημα αποφάσεων';
const body = 'Φανταστική φάση.\nΠίεση ή κάλυψη;';
const accessible_text = 'Ο αμυντικός καλύπτει τον χώρο πριν πλησιάσει.';
const digestFor = (...fields) => {
  const sha = createHash('sha256').update('academy-adult-editorial:lefteria_fc_academy:el:v1');
  for (const field of fields) {
    const bytes = Buffer.from(field);
    const length = Buffer.alloc(4);
    length.writeUInt32BE(bytes.length);
    sha.update(length).update(bytes);
  }
  return sha.digest('hex');
};
const lesson = {locale:'el',revision:1,digest:digestFor(title,body,accessible_text),title,body,accessible_text};
const changed = {...lesson,revision:2,title:title+' 2',digest:digestFor(title+' 2',body,accessible_text)};
const tmp = await mkdtemp(join(process.cwd(),'adult-pathway-fixture-'));
let server, browser;
try {
  await writeFile(join(tmp,'index.html'),'<!doctype html><meta charset="utf-8"><div id="target"></div><script type="module" src="./fixture.js"></script>');
  await writeFile(join(tmp,'fixture.js'),`import {mount} from 'svelte';
import Pathway from '/src/lib/mobile/components/MobileAcademyAdultPathway.svelte';
let active=true, injected=null;
const listeners=new Set();
window.guard=(value)=>{ active=value; for(const cb of listeners) cb(); };
window.pauseBody=(first)=>{
  const progress=window.streamProgress={pulling:false,canceled:false};
  const stream=new ReadableStream({
    start(source){source.enqueue(new TextEncoder().encode(first));},
    pull(){progress.pulling=true;return new Promise(()=>{});},
    cancel(){progress.canceled=true;return new Promise(()=>{});},
  });
  // Transport deliberately doesn't listen to RequestInit.signal or ever
  // finish a body pull/cancellation; application cleanup owns that boundary.
  injected=new Response(stream,{headers:{'Cache-Control':'private, no-store','Content-Type':'application/json'}});
};
const access={isCurrent:()=>active,subscribe:(cb)=>{listeners.add(cb);return ()=>listeners.delete(cb);},
  request:(path,init)=>{if(!injected)return fetch(path,init);const value=injected;injected=null;return Promise.resolve(value);}};
mount(Pathway,{target:document.getElementById('target'),props:{access}});
`);
  server = await createServer({configFile:false,plugins:[svelte()],server:{host:'127.0.0.1',port:0,strictPort:true}});
  await server.listen();
  const address = server.httpServer.address();
  assert.equal(address.address,'127.0.0.1');
  const base = `http://127.0.0.1:${address.port}`;
  browser = await chromium.launch();
  for (const width of [390,1440]) {
    const context = await browser.newContext({viewport:{width,height:900},locale:'el-CY'});
    try {
      const page = await context.newPage();
      const errors = [];
      page.on('pageerror',error=>errors.push(String(error)));
      const calls = [];
      let reply = lesson, status = 200, cache = 'private, no-store', type = 'application/json', signal = null;
      await page.route(base+path,async route=>{
        calls.push(route.request().method());
        assert.equal(route.request().method(),'GET');
        assert.equal(route.request().url(),base+path);
        assert.equal(route.request().postData(),null);
        const snapshot=reply, code=status, policy=cache, media=type;
        if(signal){const held=signal; signal=null; held.launch(); await held.wait;}
        await route.fulfill({status:code,headers:{'Cache-Control':policy},
          contentType:media,body:JSON.stringify(snapshot)}).catch(()=>{});
      });
      await page.goto(base+'/'+tmp.split('/').pop()+'/index.html');
      const panel = page.getByTestId('academy-adult-pathway');
      const open = panel.getByRole('button');
      const openLesson = async () => {await open.click();await panel.getByRole('article').waitFor();};
      const restore = async () => {
        await page.evaluate(()=>{Reflect.deleteProperty(document,'visibilityState');document.dispatchEvent(new Event('visibilitychange'));});
      };
      await panel.waitFor();
      assert.equal(calls.length,0);
      await openLesson();
      assert.equal(await panel.getByRole('heading',{name:title,exact:true}).count(),1);
      assert.equal(await panel.getByRole('article').getAttribute('lang'),'el');
      assert.equal(await panel.getByText(accessible_text,{exact:true}).count(),1);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth <= document.documentElement.clientWidth+2));

      // Delayed read: hiding clears immediately, and visible restore cannot
      // display the held response or start a new fetch.
      let launch, resume;
      const launched = new Promise(resolve=>{launch=resolve;});
      signal={launch,wait:new Promise(resolve=>{resume=resolve;})};
      await open.click();await launched;
      await page.evaluate(()=>{
        Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
        document.dispatchEvent(new Event('visibilitychange'));
      });
      assert.equal(await panel.getByRole('article').count(),0);
      const hiddenCount=calls.length;
      resume();reply=changed;await restore();
      assert.equal(await panel.getByRole('article').count(),0);
      assert.equal(calls.length,hiddenCount);
      await openLesson();
      assert.equal(await panel.getByRole('heading',{name:changed.title,exact:true}).count(),1);

      // Session loss in the same capability clears the exact DOM before
      // the invalidation callback returns, not just after the next tick.
      assert.equal(await page.evaluate(()=>{
        window.guard(false);
        return document.querySelector('[data-testid="academy-adult-pathway"] article')===null;
      }),true);
      await panel.getByRole('article').waitFor({state:'detached'});
      const noSessionCount=calls.length;
      await open.click();
      assert.equal(calls.length,noSessionCount);
      await page.evaluate(()=>window.guard(true));
      await openLesson();
      let launchSession, resumeSession;
      const launchedSession=new Promise(resolve=>{launchSession=resolve;});
      signal={launch:launchSession,wait:new Promise(resolve=>{resumeSession=resolve;})};
      await open.click();await launchedSession;
      await page.evaluate(()=>{window.guard(false);window.guard(true);});
      const afterSwitchCount=calls.length;
      resumeSession();
      await panel.getByRole('article').waitFor({state:'detached'});
      assert.equal(calls.length,afterSwitchCount);
      await openLesson();

      // Loss after exact headers and first bytes, using a transport that
      // ignores abort and never settles a pending stream read on its own.
      for (const boundary of ['role','hidden']) {
        await page.evaluate(first=>window.pauseBody(first),JSON.stringify(changed).slice(0,85));
        await open.click();
        await page.waitForFunction(()=>window.streamProgress.pulling);
        assert.equal(await panel.getByText('Ελέγχεται η πρόσβαση…').count(),1);
        await page.evaluate(kind=>{
          if(kind==='role')window.guard(false);
          else {
            Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
            document.dispatchEvent(new Event('visibilitychange'));
          }
        },boundary);
        await page.waitForFunction(()=>window.streamProgress.canceled);
        assert.equal(await panel.getByRole('article').count(),0);
        const heldCount=calls.length;
        if(boundary==='role')await page.evaluate(()=>window.guard(true)); else await restore();
        assert.equal(await panel.getByRole('article').count(),0);
        assert.equal(calls.length,heldCount);
        await openLesson();
      }

      // pagehide clears synchronously. A persisted restore is inert.
      const hide=await page.evaluate(()=>{
        window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true}));
        return document.querySelector('[data-testid="academy-adult-pathway"] article')===null;
      });
      assert.equal(hide,true);
      const pagehideCount=calls.length;
      await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true})));
      assert.equal(calls.length,pagehideCount);
      assert.equal(await panel.getByRole('article').count(),0);
      await openLesson();

      // Offline never shows private content. Reconnect waits for a new tap.
      await page.evaluate(()=>{
        Object.defineProperty(navigator,'onLine',{configurable:true,value:false});
        window.dispatchEvent(new Event('offline'));
      });
      await panel.getByText(/Είσαι εκτός σύνδεσης/).waitFor();
      assert.equal(await panel.getByRole('article').count(),0);
      const offlineCount=calls.length;
      await page.evaluate(()=>{Reflect.deleteProperty(navigator,'onLine');window.dispatchEvent(new Event('online'));});
      await open.waitFor();
      assert.equal(calls.length,offlineCount);
      assert.equal(await panel.getByRole('article').count(),0);

      for (const data of [{...lesson,dob:'fake'},{...lesson,body:'Άλλο κείμενο'}, {...lesson,locale:'en'}]) {
        reply=data;await open.click();
        await panel.getByText(/Δεν επιβεβαιώθηκε διαθέσιμο/).waitFor();
        assert.equal(await panel.getByRole('article').count(),0);
      }
      reply=lesson;
      async function expectDenied(){
        await open.click();
        await panel.getByText(/Δεν επιβεβαιώθηκε διαθέσιμο/).waitFor();
        assert.equal(await panel.getByRole('article').count(),0);
      }
      cache='no-store, public';await expectDenied();
      cache='private, no-store';type='application/jsonp';await expectDenied();
      type='application/json';status=403;await expectDenied();
      assert.deepEqual(errors,[]);
      console.log(`PASS private adult pathway exact render and stale/offline isolation at ${width}px`);
    } finally { await context.close(); }
  }
} finally {
  await browser?.close();
  await server?.close();
  await rm(tmp,{recursive:true,force:true});
}
