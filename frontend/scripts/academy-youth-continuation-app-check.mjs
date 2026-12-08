// Local full app with synthetic Mobile API replies. No staged/prod host or
// actual learner. Run with the private Academy age routing flag on or --off.
import assert from 'node:assert/strict';
import {chromium} from 'playwright';

const url=new URL(process.env.LEFTERIA_ACADEMY_CONTINUATION_APP_URL??'http://127.0.0.1:4173');
assert.equal(url.hostname,'127.0.0.1');
assert.equal(url.protocol,'http:');
const disabled=process.argv.includes('--off');
const prefix='/api/mobile/hub/training-delivery';
const age=prefix+'/age-pathway';
const check=prefix+'/lesson-continue/state',open=prefix+'/lesson-continue',finish=open+'/finish';
const adult='/api/mobile/hub/training-adult-pathway';
const youth='/api/mobile/hub/training-enrollment';
const learner='/api/mobile/auth/me';
const roleSwitch='/api/mobile/auth/switch-role';
const privateCalls=[age,check,open,finish,adult];
const isYouth=x=>/^\/api\/mobile\/hub\/(?:training-enrollment|training-delivery$|player-classrooms|player-quizzes|learning\/|football-iq\/)/u.test(x);
const actor='11111111-1111-4111-8111-111111111111';
const fan='22222222-2222-4222-8222-222222222222';
const playerToken='synthetic-academy-continuation-player',fanToken='synthetic-academy-continuation-fan';
const pair={assignment_id:'33333333-3333-4333-8333-333333333333',unit_version_id:'44444444-4444-4444-8444-444444444444'};
const documentText='Ελεγχόμενο κείμενο μόνο για το ήδη ξεκινήμενο μάθημα.';
const title='Συνθετικό ιδιωτικό μάθημα Ακαδημίας';
const payload={...pair,lesson:{locale:'el',title,body:documentText,revision_id:'55555555-5555-4555-8555-555555555555'}};
const englishTitle='Previous Academy lesson';
const englishBody='Find a safe passing angle before you receive the ball.';
const english={...payload,lesson:{...payload.lesson,locale:'en',title:englishTitle,body:englishBody}};
const browser=await chromium.launch();
try{
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900},locale:'el-CY',serviceWorkers:'block'});
    try{
      await context.addCookies([{name:'fixture',value:'not-forwarded',url:url.origin}]);
      const page=await context.newPage();
      page.setDefaultTimeout(14_000);
      const failures=[],calls=[];
      let role='player',pathway='adult',ageCode=200,lessonAvailable=true,finished=false,hold=null,pickedLesson=payload;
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
        const reading=path!==open&&path!==finish;
        assert.equal(req.method(),reading?'GET':'POST');
        assert.deepEqual(reading?req.postData():req.postDataJSON(),reading?null:pair);
        if(path===check||path===open||path===finish){
          const sent=await req.allHeaders();
          assert.equal(sent.cookie,undefined);
          assert.equal(sent['x-lefteria-lesson-continuation'],path===open?'2':undefined);
        }
        if(role!=='player')return send({},403);
        if(path===age)return send({status:pathway},ageCode);
        // An unavailable or withdrawn adult lesson must not revive the youth path.
        if(path===adult)return send({},403);
        if(path===check)return send(!lessonAvailable||finished?{status:'no_continuation'}:{status:'can_continue',...pair});
        if(path===open){
          if(!lessonAvailable||finished)return send({},403);
          if(hold){const current=hold;hold=null;current.start();await current.wait;}
          return send(pickedLesson);
        }
        finished=true;return send(undefined,204);
      });

      const navigate=async(tab,query='')=>page.goto(url.origin+'/app?tab='+tab+query,{waitUntil:'domcontentloaded'});
      const panel=page.getByTestId('academy-youth-continuation');
      const adultPanel=page.getByTestId('academy-adult-pathway');
      const gate=page.getByTestId('academy-age-pathway');
      const stateBtn=panel.getByRole('button',{name:'Έλεγχος διαθέσιμου μαθήματος'});
      const openBtn=panel.getByRole('button',{name:'Συνέχεια μαθήματος',exact:true});
      const finishBtn=panel.getByRole('button',{name:'Ολοκλήρωση μαθήματος',exact:true});
      const article=panel.getByRole('article');
      const scoped=()=>calls.filter(x=>privateCalls.includes(x)||isYouth(x));
      const hadContinuation=()=>calls.some(x=>x===check||x===open||x===finish);
      const noLegacy=()=>assert.equal(calls.some(isYouth),false,'No old or quiz data may leak into adult path');
      const reloadAge=()=>gate.getByRole('button',{name:'Έλεγχος πρόσβασης'}).click();

      if(disabled){
        await navigate('traininghub','&academyAgePathwayEnabled=true');
        await page.getByTestId('training-hub-workspace').getByRole('button',{name:'Έναρξη μάθησης'}).waitFor();
        assert.equal(await panel.count(),0);assert.equal(calls.some(x=>privateCalls.includes(x)),false);
        console.log(`PASS actual app dark default at ${width}px`);
        continue;
      }

      await navigate('traininghub');await panel.waitFor();
      assert.equal(hadContinuation(),false);
      await adultPanel.getByRole('button',{name:'Άνοιγμα εγκεκριμένου μαθήματος'}).click();
      await adultPanel.getByText('Δεν επιβεβαιώθηκε διαθέσιμο μάθημα αυτή τη στιγμή.',{exact:true}).waitFor();
      assert.equal(await panel.count(),1);
      assert.equal(hadContinuation(),false);noLegacy();

      lessonAvailable=false;
      await stateBtn.click();await panel.getByText('Δεν υπάρχει μάθημα που μπορείς να συνεχίσεις.',{exact:true}).waitFor();
      assert.equal(await openBtn.count(),0);
      lessonAvailable=true;
      await stateBtn.click();
      assert.equal(calls.includes(open),false,'Metadata check must not fetch body');
      await openBtn.click();await article.getByText(documentText,{exact:true}).waitFor();
      assert.equal(await article.getByRole('heading',{name:title,exact:true}).getAttribute('lang'),'el');
      assert.equal(await article.getByText(documentText,{exact:true}).getAttribute('lang'),'el');
      assert.equal(calls.includes(finish),false);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2));

      const stopped=await page.evaluate(()=>{
        window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true}));
        return document.querySelector('[data-testid="academy-youth-continuation"] article')===null;
      });
      assert.equal(stopped,true);
      const beforeRestore=scoped().length;
      await page.evaluate(()=>{
        window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true}));
        window.dispatchEvent(new Event('focus'));
      });
      await gate.getByText('Η πρόσβαση χρειάζεται νέο έλεγχο.',{exact:true}).waitFor();
      assert.equal(scoped().length,beforeRestore);
      assert.equal(await panel.count(),0);
      await reloadAge();await panel.waitFor();
      assert.equal(await article.count(),0);
      assert.equal(scoped().length,beforeRestore+1,'Route reauthorization checks only the age path');

      pickedLesson={...payload,lesson:{...payload.lesson,locale:undefined}};
      await stateBtn.click();await openBtn.click();
      await panel.getByText('Δεν επιβεβαιώθηκε διαθέσιμο μάθημα αυτή τη στιγμή.',{exact:true}).waitFor();
      assert.equal(await article.count(),0,'An old server may not silently supply unlabelled authored text');
      pickedLesson=english;
      await stateBtn.click();await openBtn.click();
      await article.getByRole('heading',{name:englishTitle,exact:true}).waitFor();
      assert.equal(await article.getByRole('heading',{name:englishTitle,exact:true}).getAttribute('lang'),'en');
      assert.equal(await article.getByText(englishBody,{exact:true}).getAttribute('lang'),'en');
      assert.equal(await panel.getAttribute('lang'),'el');
      await finishBtn.click();
      await panel.getByText('Η ολοκλήρωση του μαθήματος επιβεβαιώθηκε.',{exact:true}).waitFor();
      assert.equal(await article.count(),0);
      assert.equal(scoped().filter(path=>path===finish).length,1);
      noLegacy();
      await navigate('traininghub');await panel.waitFor();
      await stateBtn.click();await panel.getByText('Δεν υπάρχει μάθημα που μπορείς να συνεχίσεις.',{exact:true}).waitFor();
      assert.equal(await openBtn.count(),0);
      assert.equal(scoped().filter(path=>path===finish).length,1);

      let start, release;
      const launched=new Promise(resolve=>{start=resolve;});
      hold={start,wait:new Promise(resolve=>{release=resolve;})};
      finished=false;
      await stateBtn.click();await openBtn.click();await launched;
      await page.getByTestId('role-switcher').filter({visible:true}).click();
      await page.getByTestId('switch-role-fan').click();
      await panel.waitFor({state:'detached'});
      const beforeRelease=scoped().length;
      release();
      assert.equal(scoped().length,beforeRelease);
      assert.equal(await article.count(),0);
      // A new Player entry can receive either youth or a denied pathway, but
      // neither result grants the narrowly separate post-18 continuation.
      role='player';pathway='youth';
      const youthStart=calls.length;
      await navigate('traininghub');
      await page.getByTestId('training-hub-workspace').waitFor();
      assert.equal(await panel.count(),0);
      assert.equal(calls.slice(youthStart).some(x=>x===check||x===open||x===finish),false);
      ageCode=403;
      const deniedStart=calls.length;
      await navigate('traininghub');await gate.getByText('Δεν επιβεβαιώθηκε διαθέσιμη διαδρομή.',{exact:true}).waitFor();
      assert.equal(await panel.count(),0);
      assert.equal(calls.slice(deniedStart).some(x=>x===check||x===open||x===finish||isYouth(x)),false);
      assert.deepEqual(failures,[]);
      console.log(`PASS actual app exact adult continuation, withdrawal, restore and role separation at ${width}px`);
    }finally{await context.close();}
  }
}finally{await browser.close();}
