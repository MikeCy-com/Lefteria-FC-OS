import assert from 'node:assert/strict';
import {chromium} from 'playwright';

const url=new URL(process.env.LEFTERIA_ACADEMY_YOUTH_START_URL??'http://127.0.0.1:4173');
assert.equal(url.hostname,'127.0.0.1');
assert.equal(url.protocol,'http:');
const disabled=process.argv.includes('--off');
const prefix='/api/mobile/hub/training-delivery';
const exact=prefix+'/lesson-reminders', preference=prefix+'/reminder-preference', disable=preference+'/disable';
const token='synthetic-youth-start';
const id='11111111-1111-4111-8111-111111111111';
const pair={assignment_id:'11111111-1111-4111-8111-111111111112',unit_version_id:'11111111-1111-4111-8111-111111111113'};
const newer={...pair,unit_version_id:'11111111-1111-4111-8111-111111111115'};
const timestamp='2025-01-08T10:00:00Z';
const unit={status:'released',...pair,unit_number:1,released_at:timestamp,locale:'el',objective:'Συνθετικός στόχος',
  estimated_minutes:3,lesson:{title:'Συνθετικό ιδιωτικό μάθημα',body:'Συνθετικό προστατευμένο σώμα υλικού.',
    revision_id:'11111111-1111-4111-8111-111111111114'},lesson_completed_at:null,assessment:null,
  clock:{practice_at:timestamp,quiz_at:timestamp,next_at:timestamp,quiz_ready:false,next_ready:false}};
const privateHeaders={'Cache-Control':'private, no-store','Content-Type':'application/json'};
const browser=await chromium.launch();
try{
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900},locale:'el-CY',serviceWorkers:'block'});
    try{
      const page=await context.newPage(), starts=[],fetches=[],errors=[];
      page.setDefaultTimeout(12_000);
      const state=()=>stateMode==='none'?{status:'no_current_unit'}:{status:'released',...metadataPair,started};
      let metadataPair=pair,delivery=unit,started=false,age='youth',startHTTP=204,hold=null,stateMode='exact',mutateAfterStart=true,replaceAfterState=false,
        remindersEnabled=true,metadataShape=null,reminderHold=null,staleExactProjection=false,actorRole='player';
      const profile=()=>({id,phone:'+35799990001',role:actorRole,name:'Synthetic Academy Player',
        platform:'Web/PWA',created_at:timestamp,last_login:timestamp,current_role_available:true,
        available_roles:['player','fan'],linked_player_ids:[],academy_group_ids:[]});
      page.on('pageerror',error=>errors.push(String(error)));
      await page.addInitScript(value=>localStorage.setItem('mobile_token',value),token);
      await page.route('**/*',async route=>{
        const req=route.request(),target=new URL(req.url()),path=target.pathname;
        if(target.origin!==url.origin)return route.abort();
        if(!path.startsWith('/api/'))return route.continue();
        const send=(data,status=200,headers=privateHeaders)=>route.fulfill({status,headers,
          ...(status===204?{}:{body:typeof data==='string'?data:JSON.stringify(data)})}).catch(()=>{});
        if(path==='/api/mobile/auth/me')return send(profile());
        if(path==='/api/mobile/auth/switch-role'){
          assert.deepEqual(req.postDataJSON(),{role:'fan'});
          actorRole='fan';
          return send({role:actorRole,token:token+'-fan',user:profile()});
        }
        if(path==='/api/mobile/hub/training-enrollment')
          return send({status:'enrolled',created:false,learner_id:id,started_at:timestamp,policy_version:1,
            age_band:'U16',verified_position:'defender',classification_changed:false});
        if(path.startsWith(prefix)){
          assert.equal(req.headers().authorization,'Bearer '+token);
          assert.equal(target.search,'');
          fetches.push({path,body:req.postDataJSON()});
        }
        if(path===prefix+'/age-pathway')return send({status:age});
        if(path===prefix+'/lesson-state'){
          assert.equal(req.method(),'GET');
          if(stateMode==='malformed')return send({...state(),dob:'not part of contract'});
          if(stateMode==='duplicate')return send(JSON.stringify(state()).replace('"started":false','"started":true,"started":false'));
          const snapshot=state();
          if(replaceAfterState){replaceAfterState=false;delivery={...unit,...newer};}
          return send(snapshot);
        }
        if(path===preference){
          assert.equal(req.method(),'GET');
          assert.equal(req.postData(),null);
          return send(metadataShape??{enabled:remindersEnabled});
        }
        if(path===disable){
          assert.equal(req.method(),'POST');
          assert.equal(req.postData(),null);
          remindersEnabled=false;
          return send({enabled:false});
        }
        if(path===exact){
          assert.equal(req.method(),'POST');
          assert.equal(req.headers()['x-lefteria-lesson-notice'],undefined);
          const input=req.postDataJSON();
          assert.deepEqual(input,{operation:input.operation,...metadataPair,
            ...(input.operation==='set_reminders'?{reminders_enabled:input.reminders_enabled}:{})});
          const granted=started&&delivery.status==='released'&&delivery.assignment_id===input.assignment_id&&delivery.unit_version_id===input.unit_version_id;
          if(!granted)return send({},409);
          if(reminderHold){const pending=reminderHold;reminderHold=null;pending.started();await pending.wait;}
          if(input.operation==='set_reminders'){
            assert.equal(typeof input.reminders_enabled,'boolean');
            remindersEnabled=input.reminders_enabled;
          }else assert.equal(input.operation,'read');
          return send({...delivery,...(staleExactProjection?newer:{}),quiz_reminders_enabled:remindersEnabled,
            quiz_reminder:remindersEnabled});
        }
        if(path===prefix+'/lesson-start'){
          assert.equal(req.method(),'POST');
          assert.deepEqual(req.postDataJSON(),metadataPair);
          starts.push(req.postDataJSON());
          if(hold){const pending=hold;hold=null;pending.started();await pending.wait;}
          if(startHTTP===204&&mutateAfterStart)started=true;
          return send({},startHTTP,startHTTP===204?{'Cache-Control':'private, no-store'}:privateHeaders);
        }
        if(path===prefix){
          const operation=req.postDataJSON().operation;
          if(!disabled&&['read','release','advance','complete','assessment'].includes(operation))
            assert.equal(req.headers()['x-lefteria-lesson-notice'],undefined,'Exact youth branch must not claim notices generically.');
          if(operation==='read'){
            return send(delivery);
          }
          if(operation==='release'){
            assert.deepEqual(req.postDataJSON(),{operation:'release',locale:'el'});
            stateMode='exact';delivery={...unit,...metadataPair};
            return send(delivery);
          }
          if(operation==='complete'){
            assert.deepEqual(req.postDataJSON(),{operation:'complete',...metadataPair});
            delivery={...delivery,lesson_completed_at:timestamp};
            return send(delivery);
          }
          if(operation==='read_auto_release')return send({status:'auto_release_preferences',available:false,enabled:false});
          if(operation==='assessment')return send({status:'ready',...pair,questions:[1,2,3].map((sequence)=>({
            id:id.slice(0,-1)+String(sequence+5),sequence,prompt:'Συνθετική ερώτηση '+sequence,choices:['Α','Β','Γ','Δ']
          }))});
        }
        return send({},503);
      });
      const open=()=>page.goto(url.origin+'/app?tab=traininghub',{waitUntil:'domcontentloaded'});
      const start=page.getByTestId('academy-youth-start-lesson');
      const body=page.getByText(unit.lesson.body,{exact:true});
      const completion=page.getByRole('button',{name:'Ολοκλήρωσα το μάθημα',exact:true});
      const refresh=page.getByRole('button',{name:'Ανανέωση διαδρομής',exact:true});
      const optOut=page.getByTestId('academy-reminder-opt-out');
      const exactToggle=page.getByTestId('training-reminder-preference');
      const failed=page.getByText(/Δεν επιβεβαιώθηκε η ενέργεια/);
      const unavailable=page.getByText(/Η νέα εβδομαδιαία παράδοση δεν είναι ακόμη διαθέσιμη/);
      const absent=async()=>{assert.equal(await body.count(),0);assert.equal(await completion.count(),0);};
      await open();
      if(disabled){
        await body.waitFor();
        assert.equal(await start.count(),0);
        assert.equal(fetches.some(x=>[prefix+'/lesson-state',prefix+'/lesson-start',exact,preference,disable].includes(x.path)),false);
      }else{
        await start.waitFor().catch(async error=>{console.error({fetches,errors,screen:await page.locator('body').innerText()});throw error;});
        await absent();
        assert.equal(starts.length,0);
        const quietOptOut=optOut.getByRole('button',{name:'Απενεργοποίηση υπενθυμίσεων αξιολόγησης'});
        await quietOptOut.click();
        await optOut.getByText('Οι υπενθυμίσεις αξιολόγησης είναι απενεργοποιημένες.',{exact:true}).waitFor();
        assert.equal(fetches.filter(row=>row.path===disable).length,1);
        assert.equal(fetches.some(row=>row.path===exact),false,'No exact claim during unstarted preflight or opt-out');
        metadataShape='{"enabled":true,"enabled":false}';
        await refresh.click();
        await start.waitFor();
        await optOut.getByText('Δεν επιβεβαιώθηκε η ρύθμιση υπενθυμίσεων.').waitFor();
        assert.equal(await quietOptOut.count(),0);
        metadataShape=null;
        assert.equal(starts.length,0);
        await absent();

        for(const mode of ['duplicate','malformed']){
          stateMode=mode;
          await refresh.click();
          await unavailable.waitFor();
          await absent();
          assert.equal(await start.count(),0);
        }
        stateMode='exact';
        delivery={...unit,quiz_reminders_enabled:true,quiz_reminder:true};
        await refresh.click();
        await unavailable.waitFor();
        await absent();
        assert.equal(await exactToggle.count(),0,'Quiet compatibility projection cannot inject reminder controls');
        delivery=unit;metadataPair=newer;
        await refresh.click();
        await unavailable.waitFor();
        assert.equal(await start.count(),0);
        await absent();
        metadataPair=pair;

        await refresh.click();
        await start.waitFor();
        startHTTP=403;
        await start.click();
        await failed.waitFor();
        await absent();
        assert.equal(starts.length,1);
        assert.equal(await start.count(),0,'Denied write requires deliberate refresh and retry');

        startHTTP=204;mutateAfterStart=false;
        await refresh.click();
        await start.click();
        await failed.waitFor();
        await absent();
        assert.equal(starts.length,2,'A naked 204 must not substitute for matching persisted start');

        await refresh.click();
        await start.waitFor();
        let resume;const began=new Promise(resolve=>{
          hold={started:resolve,wait:new Promise(done=>{resume=done;})};
        });
        mutateAfterStart=true;
        await start.click();
        await began;
        assert.equal(starts.length,3);
        assert.equal(await start.count(),0);
        await absent();
        await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true})));
        await absent();
        age='adult';resume();
        await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true})));
        await page.getByText('Η πρόσβαση χρειάζεται νέο έλεγχο.',{exact:true}).waitFor();
        await absent();
        assert.equal(starts.length,3,'No replays on hide/restore');
        await page.getByRole('button',{name:'Έλεγχος πρόσβασης',exact:true}).click();
        await page.getByRole('heading',{name:'Εκπαίδευση ενηλίκων'}).waitFor();
        await absent();

        started=false;age='youth';
        await open();
        await start.focus();
        await page.keyboard.press('Enter');
        await body.waitFor().catch(async error=>{console.error({fetches,starts,started,errors,screen:await page.locator('body').innerText()});throw error;});
        assert.equal(starts.length,4);
        await page.waitForFunction(title=>document.activeElement?.textContent===title,unit.lesson.title);
        assert.equal(await start.count(),0);
        assert.equal(await exactToggle.getAttribute('aria-pressed'),'false');
        await exactToggle.click();
        await exactToggle.and(page.locator('[aria-pressed="true"]')).waitFor();
        await page.getByTestId('training-quiz-reminder').waitFor();
        assert.equal(fetches.filter(row=>row.path===exact&&row.body.operation==='set_reminders').length,1);
        await refresh.click();
        await body.waitFor();
        assert.equal(starts.length,4);
        staleExactProjection=true;
        await refresh.click();
        await unavailable.waitFor();
        await absent();
        assert.equal(await exactToggle.count(),0);
        staleExactProjection=false;
        await refresh.click();
        await body.waitFor();

        await completion.click();
        await page.getByText('✓ Μάθημα ολοκληρωμένο',{exact:true}).waitFor();
        assert.equal(starts.length,4);

        replaceAfterState=true;
        const beforeReplacement=fetches.length;
        await refresh.click();
        await unavailable.waitFor();
        await absent();
        assert.equal(await start.count(),0,'An old started pair must not unlock an unstarted replacement');
        assert.equal(starts.length,4);
        assert.deepEqual(fetches.slice(beforeReplacement).filter(row=>row.body?.operation!=='read_auto_release').map(row=>row.path),[prefix+'/lesson-state',exact]);
        assert.equal(await exactToggle.count(),0);
        metadataPair=newer;started=false;
        await refresh.click();
        await start.waitFor();
        await absent();
        assert.equal(starts.length,4,'Replaced lesson must await its own deliberate start');

        metadataPair=pair;delivery=unit;started=true;
        await refresh.click();
        await body.waitFor();
        let replyReminders;
        const heldReminder=new Promise(resolve=>{
          reminderHold={started:resolve,wait:new Promise(done=>{replyReminders=done;})};
        });
        await refresh.click();
        await heldReminder;
        await page.evaluate(()=>window.dispatchEvent(new Event('offline')));
        await absent();
        replyReminders();
        await page.evaluate(()=>window.dispatchEvent(new Event('online')));
        await page.getByText('Η πρόσβαση χρειάζεται νέο έλεγχο.',{exact:true}).waitFor();
        assert.equal(await exactToggle.count(),0);

        started=false;
        delivery={...unit,lesson_completed_at:timestamp,clock:{...unit.clock,quiz_ready:true}};
        await open();
        await body.waitFor();
        assert.equal(await start.count(),0,'Historical completion must not need a synthetic start');
        await page.getByRole('button',{name:'Άνοιγμα αξιολόγησης'}).press('Enter');
        await page.waitForFunction(()=>document.activeElement?.textContent==='Αξιολόγηση');
        assert.equal(starts.length,4);

        stateMode='none';delivery={status:'not_released'};
        await open();
        await page.getByRole('button',{name:'Έναρξη πρώτης ενότητας',exact:true}).click();
        await start.waitFor();
        await absent();
        assert.equal(starts.length,4,'Releasing a course unit does not start its lesson');

        started=true;
        await refresh.click();
        await body.waitFor();
        let replyToggle;
        const heldToggle=new Promise(resolve=>{
          reminderHold={started:resolve,wait:new Promise(done=>{replyToggle=done;})};
        });
        await exactToggle.click();
        await heldToggle;
        const totalSet=fetches.filter(row=>row.path===exact&&row.body.operation==='set_reminders').length;
        await page.getByRole('button',{name:'Αλλαγή ρόλου',exact:true}).click();
        await page.getByTestId('switch-role-fan').click();
        await page.waitForFunction(()=>location.search.includes('tab=home'));
        replyToggle();
        await absent();
        assert.equal(await exactToggle.count(),0);
        assert.equal(await optOut.count(),0);
        assert.equal(fetches.filter(row=>row.path===exact&&row.body.operation==='set_reminders').length,totalSet,
          'Role change must not replay a held setting write');
      }
      assert.deepEqual(errors,[]);
      console.log(`PASS compiled Academy youth explicit-start ${disabled?'default-off controls':'scoped matrix'} at ${width}px`);
    }finally{await context.close();}
  }
}finally{await browser.close();}
