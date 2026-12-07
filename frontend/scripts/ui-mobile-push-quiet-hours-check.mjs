/** Real loopback app/hydration/controller, synthetic private routes and push devices only. */
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';

const root='/api/mobile/hub/football-iq/passing/material/';
const urls={
  announcement:'https://fcm.googleapis.com/fcm/send/ci-isolated-announcement',
  education:'https://fcm.googleapis.com/fcm/send/ci-isolated-education'
};

export async function verifyMobilePushQuietHours(browser,origin,viewports,results,failures){
  for(const role of ['player','fan'])for(const viewport of viewports){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},
      locale:'el-GR',colorScheme:'dark',reducedMotion:'reduce',serviceWorkers:'block'});
    let releaseLate;
    try{
      const token='synthetic-quiet-hours-'+role;
      const fan=role==='fan';
      const track=fan?'fan':'academy';
      const hash=createHash('sha256').update(fan?urls.education:urls.announcement).digest('hex');
      const quietPath=root+(fan?'fan-push-quiet-hours':'push-quiet-hours');
      const consentPath=root+(fan?'fan-push-device':'push-preference');
      const consentWrites=[],quietWrites=[],errors=[],unexpected=[];
      let enabled=true,available=true,policy=null,reads=0,quietFail=false,holdRead=false,notifyHeld,lateSettled;
      const now='2026-12-05T08:00:00Z';
      const identity={id:'11111111-1111-4111-8111-111111111117',phone:'+35799123456',role,
        name:'Synthetic quiet '+role,platform:'Web/PWA',created_at:now,last_login:now,available_roles:[role],
        current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]};
      const enrollment={status:'enrolled',created:false,learner_id:'11111111-1111-4111-8111-111111111118',
        started_at:now,policy_version:1,age_band:fan?'U12':'U10',verified_position:'all',
        classification_changed:false,classrooms:[{topic:'passing',locale:'el',reviewed_lessons:2}]};
      await context.route('**/*',route=>{
        const url=new URL(route.request().url());
        if(url.origin===origin)return route.fallback();
        unexpected.push('non-loopback request '+url.origin);
        return route.abort();
      });
      await context.addInitScript(({token,role,urls})=>{
        localStorage.setItem('mobile_token',token);
        localStorage.setItem('mobile_available_roles',JSON.stringify([role]));
        let hidden=false;
        Object.defineProperty(document,'visibilityState',{get:()=>hidden?'hidden':'visible'});
        window.__quietSetHidden=value=>{hidden=value;document.dispatchEvent(new Event('visibilitychange'));};
        const counters=window.__quietPushAudit={scopes:[],registered:[],subscribe:0,prompt:0,unsubscribe:0,holdingSubscription:false};
        const targetScope=role==='fan'?'/mobile/education-push/':'/mobile/';
        let holdSubscription=false,releaseSubscription;
        window.__quietHoldSubscription=()=>{holdSubscription=true;};
        window.__quietReleaseSubscription=()=>{releaseSubscription?.();};
        const fake=(scope,endpoint)=>({
          scope:new URL(scope,location.origin).href,
          pushManager:{
            async getSubscription(){
              if(scope===targetScope&&holdSubscription){
                holdSubscription=false;
                await new Promise(resolve=>{releaseSubscription=resolve;counters.holdingSubscription=true;});
                counters.holdingSubscription=false;
              }
              return {endpoint,async unsubscribe(){counters.unsubscribe++;return true;}};
            },
            async subscribe(){counters.subscribe++;throw new Error('invisible subscribe');}
          }
        });
        Object.defineProperty(navigator.serviceWorker,'getRegistration',{value:async scope=>{
          counters.scopes.push(scope);
          if(scope==='/mobile/')return fake(scope,urls.announcement);
          if(scope==='/mobile/education-push/')return fake(scope,urls.education);
          return undefined;
        }});
        Object.defineProperty(navigator.serviceWorker,'register',{value:async url=>{
          counters.registered.push(url);
          if(url!=='/app-service-worker.js')throw new Error('invisible push registration');
          return {};
        }});
        Object.defineProperty(Notification,'requestPermission',{value:async()=>{
          counters.prompt++;throw new Error('invisible permission prompt');
        }});
      },{token,role,urls});
      await context.route('**/api/mobile/**',async route=>{
        const req=route.request(),url=new URL(req.url()),endpoint=url.pathname;
        const send=(status,json)=>route.fulfill({status,json,headers:{'Cache-Control':'private, no-store'}});
        if(req.headers().authorization!=='Bearer '+token)return send(401,{code:'invalid_bearer'});
        if(endpoint==='/api/mobile/auth/me'&&req.method()==='GET')return send(200,identity);
        if(endpoint==='/api/mobile/hub/training-enrollment'&&req.method()==='GET')return send(200,enrollment);
        if(endpoint==='/api/mobile/hub/training-achievements/celebrations'&&req.method()==='GET')
          return send(200,{status:'available',catalog_version:1,pending:[]});
        if(endpoint==='/api/mobile/hub/training-delivery'&&req.method()==='POST')
          return send(200,req.postDataJSON().operation==='read_auto_release'?
            {status:'auto_release_preferences',available:false,enabled:false}:{status:'not_released'});
        if(endpoint===root+'fan-push-config'){
          if(!fan||req.method()!=='GET')unexpected.push('wrong track or method fan push config');
          return send(200,{public_key:'a'.repeat(87)});
        }
        if(endpoint===root+'fan-push-device'||endpoint===root+'push-preference'){
          const body=req.postDataJSON();
          if(endpoint!==consentPath||req.method()!=='POST'||url.search||
            body.endpoint_hash!==hash||
            JSON.stringify(Object.keys(body).sort())!==JSON.stringify(fan?['enabled','endpoint','endpoint_hash']:['enabled','endpoint_hash'])||
            (fan&&body.endpoint!==null))unexpected.push('wrong consent track, scope, or payload');
          if(body.enabled!==null){consentWrites.push(body.enabled);enabled=body.enabled;}
          return send(200,{enabled});
        }
        if(endpoint===root+'fan-push-quiet-hours'||endpoint===root+'push-quiet-hours'){
          const body=req.postDataJSON();
          const fields=body.operation==='set'?
            ['hash','operation','quiet_end_minute','quiet_start_minute','timezone_name']:['hash','operation'];
          if(endpoint!==quietPath||req.method()!=='POST'||url.search||
            body.hash!==hash||JSON.stringify(Object.keys(body).sort())!==JSON.stringify(fields))
            unexpected.push('wrong quiet-hours track, scope, or payload');
          if(body.operation==='read'){
            reads++;
            if(holdRead){
              holdRead=false;
              await new Promise(resolve=>{releaseLate=resolve;notifyHeld();});
              try{return await send(200,{configured:true,timezone_name:'UTC',quiet_start_minute:60,quiet_end_minute:180});}
              finally{lateSettled();}
            }
          }else quietWrites.push(body);
          if(!available)return send(503,{code:'unavailable'});
          if(body.operation==='set'){
            if(quietFail){quietFail=false;return send(503,{code:'unavailable'});}
            policy={configured:true,timezone_name:body.timezone_name,
              quiet_start_minute:body.quiet_start_minute,quiet_end_minute:body.quiet_end_minute};
          }else if(body.operation==='clear')policy=null;
          else if(body.operation!=='read')unexpected.push('unknown quiet-hours operation');
          return send(200,policy??{configured:false});
        }
        return send(503,{code:'isolated_private_api_unavailable'});
      });
      const page=await context.newPage();
      page.setDefaultTimeout(15000);
      page.on('pageerror',error=>errors.push(error.message));
      const entry=await page.goto(origin+'/app?tab=traininghub',{waitUntil:'domcontentloaded'});
      assert.equal(entry?.status(),200);
      const quiet=page.getByTestId('training-push-quiet-hours');
      const zone=quiet.getByTestId('training-push-quiet-timezone');
      const start=quiet.getByTestId('training-push-quiet-start');
      const end=quiet.getByTestId('training-push-quiet-end');
      const save=quiet.getByTestId('training-push-quiet-save');
      const clear=quiet.getByTestId('training-push-quiet-clear');
      const consent=page.getByTestId(fan?'training-fan-push-preference':'training-material-push-preference');
      const optOut=consent.getByRole('button',{name:'Απενεργοποίηση εκπαιδευτικών ειδοποιήσεων',exact:true});
      await zone.waitFor({state:'visible'});
      assert.equal(await quiet.getAttribute('data-track'),track);
      assert.equal(await zone.inputValue(),'','Do not silently choose a time zone for this device');
      assert.equal(await save.isDisabled(),true);
      assert.deepEqual(quietWrites,[]);
      assert.deepEqual(consentWrites,[]);
      assert.equal(await clear.count(),0);
      await zone.selectOption('Europe/London');
      await start.fill('07:30');
      await end.fill('07:30');
      assert.equal(await save.isDisabled(),true,'Equal clock times must not be sent');
      assert.deepEqual(quietWrites,[]);
      await start.fill('22:15');
      await end.fill('06:45');
      quietFail=true;
      await save.click();
      await quiet.getByTestId('training-push-quiet-error').waitFor();
      assert.equal(await zone.inputValue(),'Europe/London');
      assert.equal(await start.inputValue(),'22:15');
      assert.equal(await optOut.isEnabled(),true,'Quiet-hours input failure must not block opt-out');
      await save.click();
      await quiet.getByText('Οι ώρες ησυχίας έχουν αποθηκευτεί για αυτή τη συσκευή.',{exact:true}).waitFor();
      const saved={hash,operation:'set',timezone_name:'Europe/London',quiet_start_minute:1335,quiet_end_minute:405};
      assert.deepEqual(quietWrites,[saved,saved]);
      async function assertPushBoundary(){
        const browserCalls=await page.evaluate(()=>window.__quietPushAudit);
        assert.ok(browserCalls.scopes.includes(fan?'/mobile/education-push/':'/mobile/'));
        assert.ok(browserCalls.registered.every(url=>url==='/app-service-worker.js'));
        assert.equal(browserCalls.prompt,0);
        assert.equal(browserCalls.subscribe,0);
      }
      await assertPushBoundary();
      const prior=reads;
      await page.reload({waitUntil:'domcontentloaded'});
      await clear.waitFor();
      assert.ok(reads>prior,'Reload must revalidate the saved device policy');
      assert.equal(await zone.inputValue(),'Europe/London');
      assert.equal(await start.inputValue(),'22:15');
      assert.equal(await end.inputValue(),'06:45');
      // Block the old writable native lookup before an HTTP request exists.
      // Refocus remounts the same device/editor; it must not revive the old
      // click based only on equal role, token and subscription hash.
      await start.fill('21:00');
      await page.evaluate(()=>window.__quietHoldSubscription());
      await save.click();
      await page.waitForFunction(()=>window.__quietPushAudit.holdingSubscription);
      assert.deepEqual(quietWrites,[saved,saved]);
      await page.evaluate(()=>window.__quietSetHidden(true));
      await quiet.waitFor({state:'hidden'});
      await page.evaluate(()=>window.__quietSetHidden(false));
      await zone.waitFor({state:'visible'});
      assert.equal(await zone.inputValue(),'Europe/London');
      assert.equal(await start.inputValue(),'22:15','Refocus must show the saved policy, not the old draft');
      const obsoleteWrite=page.waitForRequest(request=>
        new URL(request.url()).pathname===quietPath&&request.method()==='POST'&&
        ['set','clear'].includes(request.postDataJSON().operation),{timeout:1000})
        .then(()=>true,error=>{if(error.name==='TimeoutError')return false;throw error;});
      await page.evaluate(()=>window.__quietReleaseSubscription());
      assert.equal(await obsoleteWrite,false,'Stale native preflight must not issue an HTTP write after refocus');
      assert.deepEqual(quietWrites,[saved,saved]);
      await clear.click();
      await clear.waitFor({state:'hidden'});
      assert.deepEqual(quietWrites,[saved,saved,{hash,operation:'clear'}]);
      assert.equal(await zone.inputValue(),'');
      await assertPushBoundary();
      await page.evaluate(()=>window.__quietSetHidden(true));
      await quiet.waitFor({state:'hidden'});
      holdRead=true;
      const settled=new Promise(resolve=>{lateSettled=resolve;});
      let timer;
      const started=new Promise((resolve,reject)=>{
        notifyHeld=resolve;timer=setTimeout(()=>reject(new Error('Quiet-hours refocus did not revalidate the current device')),12000);
      });
      try{
        await page.evaluate(()=>window.__quietSetHidden(false));
        await started;
      }finally{clearTimeout(timer);}
      await page.evaluate(()=>window.__quietSetHidden(true));
      await quiet.waitFor({state:'hidden'});
      available=false;
      await page.evaluate(()=>window.__quietSetHidden(false));
      const availability=quiet.getByText('Οι ώρες ησυχίας δεν είναι διαθέσιμες αυτή τη στιγμή.',{exact:true});
      await availability.waitFor();
      releaseLate();
      await settled;
      assert.equal(await availability.isVisible(),true,'An obsolete response must not restore private quiet settings');
      assert.deepEqual(quietWrites,[saved,saved,{hash,operation:'clear'}]);
      assert.equal(await save.count(),0);
      await optOut.waitFor({state:'visible'});
      assert.equal(await optOut.isEnabled(),true);
      assert.deepEqual(consentWrites,[]);
      const consentSaved=page.waitForResponse(response=>
        new URL(response.url()).pathname===consentPath &&
        response.request().method()==='POST' &&
        response.request().postDataJSON()?.enabled===false &&
        response.ok());
      await Promise.all([consentSaved,optOut.click()]);
      await quiet.waitFor({state:'hidden'});
      assert.deepEqual(consentWrites,[false]);
      await assertPushBoundary();
      assert.deepEqual(unexpected,[]);
      assert.deepEqual(errors,[]);
      const [scroll,width]=await page.evaluate(()=>[document.documentElement.scrollWidth,document.documentElement.clientWidth]);
      assert.ok(scroll<=width+2,'Quiet-hours view overflows viewport');
      results.push({kind:'synthetic-training-quiet-hours',role,viewport:viewport.name,route:'/app?tab=traininghub',reads,quietWrites:quietWrites.length});
    }catch(error){failures.push('Quiet hours '+role+'/'+viewport.name+': '+(error.stack||error.message));}
    finally{releaseLate?.();await context.close();}
  }
}
