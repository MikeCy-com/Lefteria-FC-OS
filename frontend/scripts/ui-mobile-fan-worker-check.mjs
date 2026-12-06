/** Real loopback worker registration and /app UI; no native push traffic.
 * Permission, PushManager operations, and authenticated APIs are fixtures. */
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';

const home='/app?tab=traininghub';
const genericScope='/mobile/';
const educationScope='/mobile/education-push/';
const scriptName='push-service-worker.js';
const passing='/api/mobile/hub/football-iq/passing/material/';
const fakeEndpoint='https://fcm.googleapis.com/fcm/send/isolated-fan-worker-proof';
const fixtureKey=Buffer.concat([Buffer.from([4]),Buffer.alloc(64)]).toString('base64url');

export async function verifyMobileFanWorker(browser,origin,viewports,results,failures){
  const address=new URL(origin);
  assert.equal(address.hostname,'127.0.0.1');
  assert.equal(address.protocol,'http:');
  for(const entitled of [true,false]){
    const context=await browser.newContext({
      viewport:{width:viewports[0].width,height:viewports[0].height},locale:'el-GR',colorScheme:'dark',
      // A dead local proxy forbids non-loopback browser and worker traffic
      // even when a service worker request is not visible to route handlers.
      proxy:{server:'http://127.0.0.1:1',bypass:'127.0.0.1'},
      serviceWorkers:'allow'
    });
    try{
      const token='synthetic-fan-worker-'+(entitled?'entitled':'denied');
      const now='2026-12-05T08:00:00Z';
      const identity={id:'11111111-1111-4111-8111-111111111117',phone:'+35799123456',role:'fan',
        name:'Synthetic Fan worker',platform:'Web/PWA',created_at:now,last_login:now,available_roles:['fan'],
        current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]};
      const enrollment={status:'enrolled',created:false,learner_id:'11111111-1111-4111-8111-111111111118',
        started_at:now,policy_version:1,age_band:'U12',verified_position:'all',
        classification_changed:false,classrooms:[{topic:'passing',locale:'el',reviewed_lessons:2}]};
      const requests=[],foreign=[],errors=[],writes=[];
      let subscribed=false;
      context.on('request',req=>{
        if(new URL(req.url()).origin!==origin)foreign.push(req.url());
      });
      await context.route('**/*',async route=>{
        const url=new URL(route.request().url());
        if(url.origin!==origin)return route.abort();
        await route.fallback();
      });
      await context.route('**/api/mobile/**',async route=>{
        const req=route.request(),url=new URL(req.url());
        if(url.origin!==origin)return route.fallback();
        const endpoint=url.pathname,method=req.method();
        requests.push({endpoint,method});
        const send=(status,json)=>route.fulfill({status,json,headers:{'Cache-Control':'private, no-store'}});
        if(req.headers().authorization!=='Bearer '+token)return send(401,{code:'invalid_bearer'});
        if(endpoint==='/api/mobile/auth/me'&&method==='GET')return send(200,identity);
        if(endpoint==='/api/mobile/hub/training-enrollment'&&method==='GET')
          return entitled?send(200,enrollment):send(403,{code:'role_unavailable'});
        if(endpoint==='/api/mobile/hub/training-achievements/celebrations'&&method==='GET')
          return send(200,{status:'available',catalog_version:1,pending:[]});
        if(endpoint==='/api/mobile/hub/training-delivery'&&method==='POST')
          return send(200,req.postDataJSON().operation==='read_auto_release'?
            {status:'auto_release_preferences',available:false,enabled:false}:{status:'not_released'});
        if(endpoint===passing+'fan-push-config'&&method==='GET')
          return entitled?send(200,{public_key:fixtureKey}):send(403,{code:'role_unavailable'});
        if(endpoint===passing+'fan-push-device'&&method==='POST'){
          const body=req.postDataJSON();
          if(!entitled)return send(403,{code:'role_unavailable'});
          const expectedHash=createHash('sha256').update(fakeEndpoint).digest('hex');
          assert.equal(url.search,'');
          assert.equal(body.endpoint_hash,expectedHash);
          if(body.enabled===true){
            assert.deepEqual(body,{endpoint_hash:expectedHash,enabled:true,endpoint:fakeEndpoint});
            subscribed=true;writes.push(body.enabled);
          }else assert.deepEqual(body,{endpoint_hash:expectedHash,enabled:null,endpoint:null});
          return send(200,{enabled:subscribed});
        }
        if(endpoint===passing+'fan-push-quiet-hours'&&method==='POST'){
          assert.deepEqual(req.postDataJSON(),{hash:createHash('sha256').update(fakeEndpoint).digest('hex'),operation:'read'});
          return send(200,{configured:false});
        }
        return send(503,{code:'isolated_private_api_unavailable'});
      });
      await context.addInitScript(({token,educationScope,fakeEndpoint})=>{
        localStorage.setItem('mobile_token',token);
        localStorage.setItem('mobile_available_roles','["fan"]');
        const audit=window.__fanWorkerProof={permission:0,subscribe:[],getSubscription:[]};
        const managers=new WeakMap();
        const descriptor=Object.getOwnPropertyDescriptor(ServiceWorkerRegistration.prototype,'pushManager');
        Object.defineProperty(ServiceWorkerRegistration.prototype,'pushManager',{...descriptor,get(){
          const manager=descriptor.get.call(this);
          managers.set(manager,new URL(this.scope).pathname);
          return manager;
        }});
        let subscription=null;
        Object.defineProperty(Notification,'requestPermission',{value:async()=>{
          audit.permission++;return 'granted';
        }});
        Object.defineProperty(PushManager.prototype,'getSubscription',{value:async function(){
          const scope=managers.get(this);
          audit.getSubscription.push(scope??'unknown');
          if(scope!==educationScope)throw new Error('Non-educational subscription lookup');
          return subscription;
        }});
        Object.defineProperty(PushManager.prototype,'subscribe',{value:async function(options){
          const scope=managers.get(this);
          audit.subscribe.push(scope??'unknown');
          if(scope!==educationScope||options.userVisibleOnly!==true)throw new Error('Wrong mocked subscription scope');
          subscription={endpoint:fakeEndpoint,async unsubscribe(){subscription=null;return true;}};
          return subscription;
        }});
      },{token,educationScope,fakeEndpoint});

      const page=await context.newPage();
      page.setDefaultTimeout(15000);
      page.on('pageerror',error=>errors.push(error.message));
      assert.equal((await page.goto(origin+home,{waitUntil:'domcontentloaded'}))?.status(),200);
      const hub=page.getByTestId('training-hub-workspace');
      const consent=page.getByTestId('training-fan-push-preference');
      if(entitled){
        const optIn=consent.getByRole('button',{name:'Ενεργοποίηση εκπαιδευτικών ειδοποιήσεων',exact:true});
        await optIn.waitFor({state:'visible'});
        await page.evaluate(async ({genericScope,scriptName})=>{
          // Deliberately register the real, distinct generic script. Do not
          // ask for permission/subscribe in this registration.
          await navigator.serviceWorker.register(genericScope+scriptName,{scope:genericScope,updateViaCache:'none'});
        },{genericScope,scriptName});
        await page.waitForFunction(async scope=>(await navigator.serviceWorker.getRegistration(scope))?.active?.state==='activated',genericScope);
        assert.equal(await page.evaluate(async scope=>(await navigator.serviceWorker.getRegistration(scope))?.scope,educationScope),
          origin+genericScope,'Before opt-in the browser falls back to the generic worker, not a dedicated device');
        assert.equal(await page.evaluate(()=>window.__fanWorkerProof.permission),0);
        await optIn.click();
        await consent.getByText('Καταχωρίστηκε η συγκατάθεσή σου.',{exact:true}).waitFor();
        await consent.getByTestId('training-push-quiet-hours').waitFor();
        const workers=await page.evaluate(async scopes=>{
          const registrations=await navigator.serviceWorker.getRegistrations();
          return registrations.filter(reg=>scopes.includes(new URL(reg.scope).pathname)).map(reg=>({
            scope:new URL(reg.scope).pathname,
            script:reg.active?new URL(reg.active.scriptURL).pathname:null,
            state:reg.active?.state??null
          })).sort((a,b)=>a.scope.localeCompare(b.scope));
        },[genericScope,educationScope]);
        assert.deepEqual(workers,[
          {scope:genericScope,script:genericScope+scriptName,state:'activated'},
          {scope:educationScope,script:educationScope+scriptName,state:'activated'}
        ]);
        const browserCalls=await page.evaluate(()=>window.__fanWorkerProof);
        assert.equal(browserCalls.permission,1);
        assert.deepEqual(browserCalls.subscribe,[educationScope]);
        assert.ok(browserCalls.getSubscription.every(scope=>scope===educationScope));
        assert.deepEqual(writes,[true]);
        results.push({kind:'fan-education-worker-real-chromium-registration-synthetic-subscription',route:home,workers});
      }else{
        await hub.getByText('Η προσωπική διαδρομή δεν είναι διαθέσιμη για τον τρέχοντα λογαριασμό.',{exact:true}).waitFor();
        assert.equal(await consent.count(),0);
        assert.equal(await page.getByTestId('training-weekly-learning').count(),0);
        assert.equal(requests.filter(req=>req.endpoint.startsWith(passing+'fan-push-')).length,0);
        const browserCalls=await page.evaluate(()=>window.__fanWorkerProof);
        assert.deepEqual(browserCalls,{permission:0,subscribe:[],getSubscription:[]});
        assert.equal(await page.evaluate(async scope=>(await navigator.serviceWorker.getRegistrations())
          .some(reg=>new URL(reg.scope).pathname===scope),educationScope),false);
        results.push({kind:'fan-education-worker-denied-real-training-hub-route',route:home});
      }
      assert.equal(requests.some(req=>req.endpoint===passing+'push-preference'),false);
      assert.deepEqual(errors,[]);
      assert.deepEqual(foreign,[]);
    }catch(error){failures.push('Fan worker '+(entitled?'entitled':'denied')+': '+(error.stack||error.message));}
    finally{await context.close();}
  }
}
