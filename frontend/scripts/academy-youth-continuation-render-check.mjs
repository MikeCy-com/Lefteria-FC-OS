// Isolated rendered fixture; no real authorities, learners or storage.
import assert from 'node:assert/strict';
import {mkdtemp,rm,writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {chromium} from 'playwright';
import {createServer} from 'vite';
import {svelte} from '@sveltejs/vite-plugin-svelte';

const basePath='/api/mobile/hub/training-delivery/lesson-continue';
const paths={check:basePath+'/state',read:basePath,finish:basePath+'/finish'};
const pair={assignment_id:'11111111-1111-4111-8111-111111111111',unit_version_id:'22222222-2222-4222-8222-222222222222'};
const other={...pair,unit_version_id:'33333333-3333-4333-8333-333333333333'};
const bodyText='Συνθετικό κείμενο μόνο για έλεγχο.\n<em>Απλό κείμενο, όχι HTML.</em>';
const valid={...pair,lesson:{locale:'el',title:'Δοκιμαστικό προηγούμενο μάθημα',body:bodyText,revision_id:'44444444-4444-4444-8444-444444444444'}};
const availability={status:'can_continue',...pair};
const tmp=await mkdtemp(join(process.cwd(),'youth-continuation-fixture-'));
let server,browser;
try {
  await writeFile(join(tmp,'index.html'),'<!doctype html><meta charset="utf-8"><div id="target"></div><script type="module" src="./fixture.js"></script>');
  await writeFile(join(tmp,'fixture.js'),`import {mount} from 'svelte';
import Continuation from '/src/lib/mobile/components/MobileAcademyYouthContinuation.svelte';
let active=true, injected;
const listeners=new Set();
window.guard=(value)=>{active=value; for(const cb of listeners)cb();};
window.partial=()=>{
  const flags=window.partialFlags={pulled:false,canceled:false};
  const stream=new ReadableStream({
    start(c){c.enqueue(new TextEncoder().encode('{"assignment_id":'));},
    pull(){flags.pulled=true;return new Promise(()=>{});},
    cancel(){flags.canceled=true;return new Promise(()=>{});}
  });
  injected=new Response(stream,{headers:{'Cache-Control':'private, no-store','Content-Type':'application/json'}});
};
window.invalidReceipt=()=>{
  injected=new Response('nonempty',{headers:{'Cache-Control':'private, no-store'}});
  Object.defineProperty(injected,'status',{value:204});
};
const access={isCurrent:()=>active,subscribe:cb=>{listeners.add(cb);return ()=>listeners.delete(cb);},
  request:(path,init)=>{
    if(injected){const reply=injected;injected=null;return Promise.resolve(reply);}
    return fetch(path,{...init,headers:{...init.headers,Authorization:'Bearer synthetic'}});
  }};
mount(Continuation,{target:document.getElementById('target'),props:{access}});
`);
  server=await createServer({configFile:false,plugins:[svelte()],server:{host:'127.0.0.1',port:0,strictPort:true}});
  await server.listen();
  const address=server.httpServer.address();
  assert.equal(address.address,'127.0.0.1');
  const base=`http://127.0.0.1:${address.port}`;
  browser=await chromium.launch();
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900}});
    try{
      await context.addCookies([{name:'fixture',value:'must-not-be-sent',url:base}]);
      const page=await context.newPage();
      const errors=[],calls=[];
      page.on('pageerror',error=>errors.push(String(error)));
      let offered=availability, offeredCode=200, readBody=valid, readCode=200, policy='private, no-store';
      let held=null, heldFinish=null, finish='drop', receipts=0;
      await page.route(base+'/api/**',async route=>{
        const req=route.request(), url=new URL(req.url()), headers=await req.allHeaders();
        assert.equal(url.search,'');
        assert.equal(headers.authorization,'Bearer synthetic');
        assert.equal(headers.cookie,undefined);
        const kind=Object.keys(paths).find(name=>paths[name]===url.pathname);
        assert.ok(kind,'Unexpected API path '+url.pathname);
        assert.equal(req.method(),kind==='check'?'GET':'POST');
        const args=kind==='check'?req.postData():req.postDataJSON();
        assert.deepEqual(args,kind==='check'?null:pair);
        assert.equal(headers['x-lefteria-lesson-continuation'],kind==='read'?'2':undefined);
        calls.push({kind,args});
        const respond=(status,payload,cache=policy)=>{
          return route.fulfill({status,headers:{'Cache-Control':cache},
            ...(payload===undefined?{}:{contentType:'application/json',body:typeof payload==='string'?payload:JSON.stringify(payload)})}).catch(()=>{});
        };
        if(kind==='check')return respond(offeredCode,offered);
        if(kind==='read'){
          const response=readBody,code=readCode,cache=policy;
          if(held){const pending=held;held=null;pending.start();await pending.wait;}
          return respond(code,response,cache);
        }
        if(heldFinish){const pending=heldFinish;heldFinish=null;pending.start();await pending.wait;return respond(204);}
        if(finish==='denied')return respond(403,{status:'not_allowed'});
        if(finish==='not-empty')return respond(200,{status:'confirmed'});
        receipts ||= 1;
        if(finish==='drop'){finish='ok';return route.abort('connectionclosed');}
        return respond(204);
      });
      await page.goto(base+'/'+tmp.split('/').pop()+'/index.html');
      const panel=page.getByTestId('academy-youth-continuation');
      const btn=(name)=>panel.getByRole('button',{name,exact:true});
      const check=btn('Έλεγχος διαθέσιμου μαθήματος'),open=btn('Συνέχεια μαθήματος');
      const end=btn('Ολοκλήρωση μαθήματος'),replay=btn('Δοκιμή ολοκλήρωσης ξανά');
      const article=panel.getByRole('article');
      const unavailable=panel.getByText('Δεν επιβεβαιώθηκε διαθέσιμο μάθημα αυτή τη στιγμή.',{exact:true});
      const deniedFinish=panel.getByText('Δεν επιβεβαιώθηκε η ολοκλήρωση. Έλεγξε ξανά αν το μάθημα είναι διαθέσιμο.',{exact:true});
      const done=panel.getByText('Η ολοκλήρωση του μαθήματος επιβεβαιώθηκε.',{exact:true});
      function nextHold(){
        let start, release;
        const launched=new Promise(resolve=>{start=resolve;});
        held={start,wait:new Promise(resolve=>{release=resolve;})};
        return {launched,release};
      }
      async function display(){await check.click();await open.click();await article.waitFor();}
      async function makeHidden(hidden){
        await page.evaluate(value=>{
          if(value)Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
          else Reflect.deleteProperty(document,'visibilityState');
          document.dispatchEvent(new Event('visibilitychange'));
        },hidden);
      }
      await check.waitFor();
      assert.equal(calls.length,0);

      offered={status:'no_continuation'};
      await check.click();
      await panel.getByText('Δεν υπάρχει μάθημα που μπορείς να συνεχίσεις.',{exact:true}).waitFor();
      assert.equal(await open.count(),0);
      offeredCode=403;
      await check.click();await unavailable.waitFor();
      assert.equal(await open.count(),0);
      offeredCode=200;
      for(const value of [
        {...availability,body:'forbidden metadata'}, {...availability,assignment_id:'00000000-0000-0000-0000-000000000000'},
        JSON.stringify(availability).replace('{"status":','{"status":"no_continuation","status":'),
      ]){
        offered=value;
        await check.click();await unavailable.waitFor();
        assert.equal(await open.count(),0);
      }
      offered=availability;
      readBody={...valid,...other};
      await check.click();await open.click();await unavailable.waitFor();
      assert.equal(await article.count(),0);
      for(const locale of [undefined,'en-GB','EN','']) {
        readBody={...valid,lesson:{...valid.lesson,locale}};
        await check.click();await open.click();await unavailable.waitFor();
        assert.equal(await article.count(),0,'Ill-formed or absent pinned locale must not mount the lesson');
      }
      readBody=valid;policy='public, no-store';
      await check.click();await unavailable.waitFor();
      assert.equal(await open.count(),0);
      policy='private, no-store';
      readCode=403;
      await check.click();await open.click();await unavailable.waitFor();
      assert.equal(await end.count(),0);
      readCode=200;

      const heldView=nextHold();
      await check.click();await open.click();await heldView.launched;
      await makeHidden(true);
      assert.equal(await article.count(),0);
      const hiddenCount=calls.length;
      await check.click();
      assert.equal(calls.length,hiddenCount,'Hidden document cannot start a request');
      heldView.release();
      await makeHidden(false);await check.waitFor();
      assert.equal(calls.length,hiddenCount);
      assert.equal(await article.count(),0);

      await check.click();
      await page.evaluate(()=>window.partial());
      await open.click();
      await page.waitForFunction(()=>window.partialFlags.pulled);
      await page.evaluate(()=>window.guard(false));
      await check.waitFor();
      await page.waitForFunction(()=>window.partialFlags.canceled);
      const deniedCount=calls.length;
      await check.click();assert.equal(calls.length,deniedCount);
      await page.evaluate(()=>window.guard(true));
      await display();
      assert.equal(await article.locator('h3').getAttribute('lang'),'el');
      assert.equal(await article.locator('.lesson-text').getAttribute('lang'),'el');
      assert.equal(await article.locator('em').count(),0);
      assert.equal(await article.getByText(/Απλό κείμενο, όχι HTML/).count(),1);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2));

      const removed=await page.evaluate(()=>{
        window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true}));
        return document.querySelector('[data-testid="academy-youth-continuation"] article')===null;
      });
      assert.equal(removed,true);
      const savedCount=calls.length;
      await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true})));
      assert.equal(calls.length,savedCount);
      assert.equal(await article.count(),0);
      await display();

      await page.evaluate(()=>{
        Object.defineProperty(navigator,'onLine',{configurable:true,value:false});
        window.dispatchEvent(new Event('offline'));
      });
      await panel.getByText(/Είσαι εκτός σύνδεσης/).waitFor();
      assert.equal(await article.count(),0);
      const offCount=calls.length;
      await page.evaluate(()=>{Reflect.deleteProperty(navigator,'onLine');window.dispatchEvent(new Event('online'));});
      await check.waitFor();
      assert.equal(calls.length,offCount);

      await display();
      let finishStart,finishRelease;
      const finishLaunched=new Promise(resolve=>{finishStart=resolve;});
      heldFinish={start:finishStart,wait:new Promise(resolve=>{finishRelease=resolve;})};
      await end.click();await finishLaunched;
      assert.equal(await article.count(),0,'Body disappears before finish returns');
      await makeHidden(true);
      const duringFinishCount=calls.length;
      finishRelease();await makeHidden(false);await check.waitFor();
      assert.equal(calls.length,duringFinishCount,'No automatic finish replay after hiding');
      assert.equal(await done.count(),0,'Late finish success cannot repopulate the restored view');
      assert.equal(await replay.count(),0);

      await display();
      finish='denied';
      await end.click();await deniedFinish.waitFor();
      assert.equal(await article.count(),0);
      assert.equal(await done.count(),0);
      assert.equal(await replay.count(),0);
      finish='not-empty';
      await display();
      await end.click();await deniedFinish.waitFor();
      assert.equal(await done.count(),0,'A nominal success body is not an exact 204 receipt');
      await display();
      await page.evaluate(()=>window.invalidReceipt());
      await end.click();await deniedFinish.waitFor();
      assert.equal(await done.count(),0,'A transport-supplied 204 body is not an empty receipt');

      finish='drop';
      await display();
      await end.click();await replay.waitFor();
      assert.equal(await article.count(),0);
      assert.equal(await done.count(),0);
      const firstFinish=calls.length;
      await replay.click();await done.waitFor();
      assert.equal(calls.length,firstFinish+1);
      assert.deepEqual(calls.slice(-2),[{kind:'finish',args:pair},{kind:'finish',args:pair}]);
      assert.equal(receipts,1,'A synthetic lost success retry returns the same server receipt');
      assert.equal(await article.count(),0);
      assert.equal(await replay.count(),0);
      assert.deepEqual(errors,[]);
      console.log(`PASS private prior-youth lesson only: exact state/open/finish and stale/hidden/no-replay at ${width}px`);
    }finally{await context.close();}
  }
}finally{
  await browser?.close();
  await server?.close();
  await rm(tmp,{recursive:true,force:true});
}
