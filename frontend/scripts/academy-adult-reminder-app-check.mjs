// Local full app with synthetic Mobile API replies. No staged/prod host or
// actual learner. Run with the private Academy age routing flag on or --off.
import assert from 'node:assert/strict';
import {chromium} from 'playwright';
import {expireWhilePending} from './academy-expiry-fixture.mjs';

const url=new URL(process.env.LEFTERIA_ACADEMY_REMINDER_APP_URL??'http://127.0.0.1:4173');
assert.equal(url.hostname,'127.0.0.1');
assert.equal(url.protocol,'http:');
const disabled=process.argv.includes('--off');
const prefix='/api/mobile/hub/training-delivery';
const age=prefix+'/age-pathway';
const check=prefix+'/reminder-preference',disable=check+'/disable';
const adult='/api/mobile/hub/training-adult-pathway';
const youth='/api/mobile/hub/training-enrollment';
const learner='/api/mobile/auth/me';
const roleSwitch='/api/mobile/auth/switch-role';
const privateCalls=[age,check,disable,adult];
const isYouth=x=>/^\/api\/mobile\/hub\/(?:training-enrollment|training-delivery$|player-classrooms|player-quizzes|learning\/|football-iq\/)/u.test(x);
const actor='11111111-1111-4111-8111-111111111111';
const fan='22222222-2222-4222-8222-222222222222';
const playerToken='synthetic-academy-continuation-player',fanToken='synthetic-academy-continuation-fan';
const browser=await chromium.launch();
try{
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900},locale:'el-CY',serviceWorkers:'block'});
    try{
      await context.addCookies([{name:'fixture',value:'not-forwarded',url:url.origin}]);
      const page=await context.newPage();
      page.setDefaultTimeout(14_000);
      const failures=[],calls=[];
      let role='player',pathway='adult',ageCode=200,enabled=true,reminderCode=200,hold=null,malformed=false;
      page.on('pageerror',error=>failures.push(String(error)));
      await page.addInitScript(value=>localStorage.setItem('mobile_token',value),playerToken);
      const identity=()=>({id:role==='player'?actor:fan,phone:'+35799990001',role,name:'Synthetic Player',
        platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z', last_login:'2026-01-01T00:00:00Z',
        current_role_available:true,available_roles:['player','fan'],linked_player_ids:[],academy_group_ids:[]});
      await page.route('**/*',async route=>{
        const req=route.request(),target=new URL(req.url());
        if(target.origin!==url.origin)return route.abort();
        if(!target.pathname.startsWith('/api/'))return route.continue();
        const headers={'Cache-Control':'private, no-store'};
        const send=(data,status=200)=>route.fulfill({status,headers,
          ...(data===undefined?{}:{contentType:'application/json',body:JSON.stringify(data)})}).catch(()=>{});
        const path=target.pathname;
        calls.push(path);
        if(path===learner)return send(identity());
        if(path===roleSwitch){
          assert.equal(req.method(),'POST');
          assert.deepEqual(req.postDataJSON(),{role:'fan'});
          role='fan';
          return send({role,token:fanToken,user:identity(),noop:false});
        }
        if(path===youth)return send({status:'not_started',created:false});
        if(!privateCalls.includes(path))return send({},503);
        assert.equal(req.headers().authorization,'Bearer '+playerToken);
        assert.equal(target.search,'');
        assert.equal(req.method(),path===disable?'POST':'GET');
        assert.equal(req.postData(),null);
        if(path===check||path===disable){
          assert.equal((await req.allHeaders()).cookie,undefined);
          assert.equal((await req.allHeaders())['content-type'],undefined);
        }
        if(role!=='player')return send({},403);
        if(path===age)return send({status:pathway},ageCode);
        // Withdrawn material never reopens youth. Opt-out remains independent.
        if(path===adult)return send({},403);
        if(reminderCode!==200)return send({},reminderCode);
        if(hold){const current=hold;hold=null;current.start(req);await current.wait;}
        if(path===disable)enabled=false;
        if(malformed)return route.fulfill({status:200,headers,contentType:'application/json',
          body:'{"enabled":true,"enabled":false}'}).catch(()=>{});
        return send({enabled});
      });
      const navigate=async(tab,query='')=>page.goto(url.origin+'/app?tab='+tab+query,{waitUntil:'domcontentloaded'});
      const panel=page.getByTestId('academy-reminder-opt-out');
      const adultPanel=page.getByTestId('academy-adult-pathway');
      const gate=page.getByTestId('academy-age-pathway');
      const inspectBtn=panel.getByRole('button',{name:'Έλεγχος ρύθμισης υπενθυμίσεων'});
      const disableBtn=panel.getByRole('button',{name:'Απενεργοποίηση υπενθυμίσεων αξιολόγησης'});
      const disabledText=panel.getByText('Οι υπενθυμίσεις αξιολόγησης είναι απενεργοποιημένες.',{exact:true});
      const fail=panel.getByText('Δεν επιβεβαιώθηκε η ρύθμιση υπενθυμίσεων.',{exact:true});
      const requests=()=>calls.filter(x=>x===check||x===disable);
      const reloadAge=()=>gate.getByRole('button',{name:'Έλεγχος πρόσβασης'}).click();
      if(disabled){
        await navigate('traininghub','&academyAgePathwayEnabled=true');
        await page.getByTestId('training-hub-workspace').getByRole('button',{name:'Έναρξη μάθησης'}).waitFor();
        assert.equal(await panel.count(),0);assert.equal(calls.some(x=>privateCalls.includes(x)),false);
        console.log('PASS dark default '+width);continue;
      }

      await navigate('traininghub');await panel.waitFor();
      assert.deepEqual(requests(),[]);
      await adultPanel.getByRole('button',{name:'Άνοιγμα εγκεκριμένου μαθήματος'}).click();
      await adultPanel.getByText('Δεν επιβεβαιώθηκε διαθέσιμο μάθημα αυτή τη στιγμή.',{exact:true}).waitFor();
      assert.deepEqual(requests(),[]);
      reminderCode=403;
      await inspectBtn.click();await fail.waitFor();assert.equal(await disableBtn.count(),0);
      reminderCode=200;malformed=true;
      await inspectBtn.click();await fail.waitFor();assert.equal(await disableBtn.count(),0);
      malformed=false;
      await inspectBtn.click();await disableBtn.waitFor();
      assert.deepEqual(requests(),[check,check,check]);
      await disableBtn.click();await disabledText.waitFor();
      assert.deepEqual(requests(),[check,check,check,disable]);
      assert.equal(calls.some(isYouth),false);

      const beforeRestore=requests().length;
      assert.equal(await page.evaluate(()=>{
        window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true}));
        return document.querySelector('[data-testid="academy-reminder-opt-out"]')===null;
      }),true);
      await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true})));
      await reloadAge();await inspectBtn.waitFor();
      assert.equal(requests().length,beforeRestore);
      await inspectBtn.click();await disabledText.waitFor();
      assert.equal(await disableBtn.count(),0);

      await context.setOffline(true);
      await page.evaluate(()=>window.dispatchEvent(new Event('offline')));
      await panel.waitFor({state:'detached'});
      const beforeOnline=requests().length;
      await context.setOffline(false);
      await page.evaluate(()=>window.dispatchEvent(new Event('online')));
      await reloadAge();await inspectBtn.waitFor();
      assert.equal(requests().length,beforeOnline);

      let start, release;
      const launched=new Promise(resolve=>{start=resolve;});
      hold={start,wait:new Promise(resolve=>{release=resolve;})};
      enabled=true;
      await inspectBtn.click();
      const pending=await launched;
      const beforeRelease=requests().length;
      await expireWhilePending(page,pending,release);
      await panel.waitFor({state:'detached'});
      assert.equal(requests().length,beforeRelease);
      assert.equal(await disableBtn.count(),0);
      assert.equal(requests().filter(x=>x===disable).length,1);
      role='player';pathway='youth';
      await navigate('traininghub');
      await page.getByTestId('training-hub-workspace').getByRole('button',{name:'Έναρξη μάθησης'}).waitFor();
      assert.equal(await panel.count(),0);
      ageCode=403;
      await navigate('traininghub');await gate.getByText('Δεν επιβεβαιώθηκε διαθέσιμη διαδρομή.').waitFor();
      assert.equal(await panel.count(),0);
      assert.equal(requests().filter(x=>x===disable).length,1);
      assert.deepEqual(failures,[]);
      console.log('PASS adult bodyless opt-out real app withdrawal/false/403/malformed/lifecycle/role '+width);
    }finally{await context.close();}
  }
}finally{await browser.close();}
