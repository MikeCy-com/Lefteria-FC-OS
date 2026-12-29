import assert from 'node:assert/strict';
import {chromium} from 'playwright';
import {createServer} from 'vite';
import {svelte,vitePreprocess} from '@sveltejs/vite-plugin-svelte';
import {fileURLToPath} from 'node:url';

const browserRestore=process.argv.includes('--lifecycle');
const lifecycle=browserRestore||process.argv.includes('--offline-lifecycle');
const path='/__training-journey-focus';
const id='virtual:training-journey-focus-fixture';
const target={assignment_id:'fixture-assignment',unit_version_id:'fixture-revision'};
const at='2030-01-01T10:00:00Z';
const unit={status:'released',...target,unit_number:1,released_at:at,locale:'el',objective:'Fixture',
  estimated_minutes:3,lesson:{title:'Fixture lesson',body:'Fixture material',revision_id:'fixture-lesson'},
  lesson_completed_at:at,assessment:null,clock:{practice_at:at,quiz_at:at,next_at:at,quiz_ready:true,next_ready:false}};
const englishUnit={...unit,locale:'en'};
const ready={status:'ready',...target,questions:[1,2,3].map(sequence=>({id:'question-'+sequence,
  sequence,prompt:'Fixture question '+sequence,choices:['First','Second','Third','Fourth']}))};
const grade={score:2,total:3,submitted_at:at};
const assessed={status:'assessed',...target,...grade};
const reviewed={...assessed,feedback:ready.questions.map(q=>({question_id:q.id,sequence:q.sequence,
  correct:q.sequence!==2,explanation:q.sequence===2?'Reviewed <b>plain text</b>':q.sequence===3?'':'Reviewed first answer'}))};
const server=await createServer({
  root:fileURLToPath(new URL('../',import.meta.url)),configFile:false,cacheDir:process.env.LEFTERIA_FIXTURE_VITE_CACHE,oxc:{tsconfig:false},
  server:{host:'127.0.0.1',port:0,hmr:false,ws:!lifecycle},
  plugins:[svelte({preprocess:vitePreprocess()}),{
    name:'synthetic-training-journey-focus-fixture',
    resolveId(source){if(source===id)return '\0'+id;},
    load(source){if(source==='\0'+id)return `
      import {mount} from 'svelte';
      import Journey from '/src/lib/mobile/components/MobileTrainingJourney.svelte';
      const calls=[],listeners=new Set(); let current=0; let initial=true;
      window.fixture={calls,replaceSession:()=>{current++;listeners.forEach(fn=>fn());},respond:(index,response)=>calls[index].resolve(response)};
      const controller={
        trainingDelivery(request){
          if(initial){initial=false;const hold=sessionStorage.getItem('journey-fixture-hold');if(hold)return Promise.resolve({status:hold});return Promise.resolve(window.fixtureLocale==='en'?${JSON.stringify(englishUnit)}:${JSON.stringify(unit)});}
          return new Promise(resolve=>calls.push({request,resolve}));
        },
        passingGameSession(){const snapshot=current;return {isCurrent:()=>current===snapshot};},
        subscribe(fn){listeners.add(fn);return ()=>listeners.delete(fn);}
      };
      mount(Journey,{target:document.querySelector('main'),props:{controller,onClassificationApplied:()=>{}}});
    `;},
    configureServer(vite){vite.middlewares.use((req,res,next)=>{
      // Hot reload connections are not part of this fixture and prevent freezing.
      if(lifecycle&&req.url==='/@vite/client'){
        res.setHeader('content-type','text/javascript');
        res.end(`
          export const createHotContext=()=>({data:{},accept(){},acceptExports(){},dispose(){},prune(){},on(){},off(){},send(){},invalidate(){}});
          const styles=new Map();
          export function updateStyle(id,css){
            const element=styles.get(id)??document.createElement('style');
            element.textContent=css;
            if(!styles.has(id)){styles.set(id,element);document.head.append(element);}
          }
          export function removeStyle(id){styles.get(id)?.remove();styles.delete(id);}
        `);
        return;
      }
      if(req.url==='/other'&&lifecycle){res.end('<!doctype html><title>Other page</title>');return;}
      if(req.url!==path)return next();
      res.setHeader('content-type','text/html');
      res.end(`<!doctype html><meta charset="utf-8"><html lang="el"><button id="outside">Outside journey</button>
        <main></main><script type="module">import '/@id/${id}'</script></html>`);
    });}
  }]
});

let browser;
try{
  await server.listen();
  browser=await chromium.launch(browserRestore?{channel:'chromium',ignoreDefaultArgs:['--disable-back-forward-cache']}:{});
  const origin=new URL(server.resolvedUrls.local[0]).origin;
  const away=new URL('/other',origin);
  away.hostname='localhost';
  const openButton=page=>page.getByRole('button',{name:'Άνοιγμα αξιολόγησης'});
  const quiz=page=>page.getByRole('heading',{name:'Αξιολόγηση',exact:true});
  const result=page=>page.getByRole('heading',{name:'Αποτέλεσμα: 2/3'});
  const explanationHeading=page=>page.getByRole('heading',{name:'Τι να κρατήσεις από την αξιολόγηση'});
  const outside=page=>page.getByRole('button',{name:'Outside journey'});
  const active=page=>page.evaluate(()=>document.activeElement?.textContent?.trim());
  const align=async(page,heading)=>page.waitForFunction(text=>document.activeElement?.textContent?.trim()===text,heading);
  const waitCall=async(page,index,request)=>{
    await page.waitForFunction(i=>window.fixture.calls.length>i,index);
    assert.deepEqual(await page.evaluate(i=>window.fixture.calls[i].request,index),request);
  };
  const respond=(page,index,response)=>page.evaluate(([i,r])=>window.fixture.respond(i,r),[index,response]);
  async function fixture(width,clock=false,locale='el'){
    const page=await browser.newPage({viewport:{width,height:844},reducedMotion:'reduce'});
    if(clock)await page.clock.install();
    await page.addInitScript(value=>{window.fixtureLocale=value;},locale);
    if(lifecycle)await page.addInitScript(journeyUrl=>{
      window.restores=[];
      window.journeyFixtureShown=false;
      window.addEventListener('pagehide',()=>{window.journeyFixtureShown=false;});
      window.addEventListener('pageshow',event=>{
        window.journeyFixtureShown=true;
        if(event.persisted&&location.href===journeyUrl)window.restores.push({text:document.querySelector('main').textContent,
          controls:[...document.querySelectorAll('main button, main input, main select')].filter(el=>el.textContent.trim()!=='Ανανέωση διαδρομής').length});
      });
    },origin+path);
    else await page.route('**/*',route=>new URL(route.request().url()).origin===origin?route.continue():route.abort());
    await page.goto(origin+path);
    await openButton(page).waitFor();
    return page;
  }
  async function start(page){
    await openButton(page).focus();
    await page.keyboard.press('Enter');
    await waitCall(page,0,{operation:'assessment',...target});
    assert.equal(await openButton(page).count(),0,'The pending action must not leave the old action visible');
  }
  if(lifecycle){
    const secret='Fixture lesson|Fixture material|Fixture question';
    // BFCache restores do not require a new load event. Wait in the current
    // document for its actual pageshow after commit, including cold /other.
    const shown=(page,url)=>page.waitForFunction(href=>location.href===href&&document.readyState==='complete'&&
      window.journeyFixtureShown===true,url,{timeout:10000});
    async function blank(page){
      const privateUi=page.getByTestId('training-weekly-learning');
      assert.doesNotMatch(await privateUi.innerText(),new RegExp(secret));
      // A retry/refresh control is public and allowed once denial is settled.
      assert.equal(await privateUi.locator('input, select, button:not(:text-is("Ανανέωση διαδρομής"))').count(),0);
    }
    for(const width of [390,1440]){
      if(browserRestore){
        const page=await fixture(width);
        await start(page);await respond(page,0,ready);await quiz(page).waitFor();
        await page.goto(away.href);
        await shown(page,away.href);
        await page.goBack({waitUntil:'commit'});
        await shown(page,origin+path);
        assert.equal(page.url(),origin+path);
        await page.waitForFunction(()=>window.restores?.length===1,undefined,{timeout:10000});
        const [restored]=await page.evaluate(()=>window.restores);
        assert.doesNotMatch(restored.text,new RegExp(secret),'BFCache must not restore private lesson or quiz text');
        assert.equal(restored.controls,0,'BFCache must not restore old actions');
        // Keep every authorization answer pending until after the blank-state assertion.
        await page.waitForFunction(()=>window.fixture.calls.length>1);
        await blank(page);
        const requests=await page.evaluate(()=>window.fixture.calls.slice(1).map(call=>call.request));
        assert.ok(requests.every(request=>request.operation==='read'),'Restore cannot replay a quiz or write');
        await page.evaluate(()=>window.fixture.calls.slice(1).forEach(call=>call.resolve(null)));
        await page.getByText('Η νέα εβδομαδιαία παράδοση δεν είναι ακόμη διαθέσιμη.').waitFor();
        await blank(page);
        // A forward navigation followed by a second restore must also reauthorize.
        // A committed URL alone is not a destination-document readiness signal.
        await page.goForward({waitUntil:'commit'});
        await shown(page,away.href);
        assert.equal(page.url(),away.href);
        await page.goBack({waitUntil:'commit'});
        await shown(page,origin+path);
        assert.equal(page.url(),origin+path);
        await page.waitForFunction(()=>window.restores?.length===2,undefined,{timeout:10000});
        const secondRestore=await page.evaluate(()=>window.restores[1]);
        assert.doesNotMatch(secondRestore.text,new RegExp(secret),'The second BFCache restore must not flash private text');
        assert.equal(secondRestore.controls,0,'The second BFCache restore must not flash old actions');
        await page.waitForFunction(n=>window.fixture.calls.length>n,requests.length+1);
        const subsequent=await page.evaluate(n=>window.fixture.calls.slice(n).map(call=>call.request),requests.length+1);
        assert.ok(subsequent.length>0&&subsequent.every(request=>request.operation==='read'),'The second restore must reauthorize without replaying a quiz or write');
        await blank(page);
        await page.evaluate(()=>window.fixture.calls.slice(1).forEach(call=>call.resolve(null)));
        await page.close();
      }

      const offline=await fixture(width);
      await start(offline);await respond(offline,0,ready);await quiz(offline).waitFor();
      await offline.context().setOffline(true);
      await offline.getByText('Είσαι εκτός σύνδεσης.',{exact:false}).waitFor();
      await blank(offline);
      assert.equal(await offline.evaluate(()=>window.fixture.calls.length),1,'No reads or writes while offline');
      await offline.context().setOffline(false);
      await waitCall(offline,1,{operation:'read'});
      await blank(offline);
      await respond(offline,1,unit);
      await openButton(offline).waitFor();
      assert.equal(await quiz(offline).count(),0,'Reconnect must not reopen an old quiz');
      await offline.close();
    }
    console.log('Training journey: '+(browserRestore?'actual Chromium BFCache Back/Forward, pending read and denial, and ':'')+'offline/reconnect passed at 390 and 1440px');
  }else{
  for(const width of [390,1440]){
    const page=await fixture(width,true);
    assert.equal(await page.getByRole('heading',{name:'Fixture lesson'}).evaluate(element=>
      element.closest('[lang]')?.getAttribute('lang')),'el','A Greek unit must not be relabeled as English');
    // Actual keyboard entry: only the outside button then the assessment
    // action are tabbable on this fixture before the refresh action.
    await page.keyboard.press('Tab');
    await page.keyboard.press('Tab');
    assert.equal(await active(page),'Άνοιγμα αξιολόγησης');
    await page.keyboard.press('Enter');
    await waitCall(page,0,{operation:'assessment',...target});
    await respond(page,0,ready);
    await quiz(page).waitFor();
    await align(page,'Αξιολόγηση');
    assert.equal(await quiz(page).getAttribute('tabindex'),'-1');
    await page.keyboard.press('Tab');
    assert.equal(await page.evaluate(()=>document.activeElement?.getAttribute('type')),'radio');
    const firstChoice=q=>page.getByRole('group',{name:q.sequence+'. '+q.prompt}).getByRole('radio',{name:'First'});
    await firstChoice(ready.questions[0]).check();
    await firstChoice(ready.questions[2]).check();
    const submit=page.getByRole('button',{name:'Υποβολή αξιολόγησης'});
    const unanswered=page.getByRole('button',{name:'Επόμενη αναπάντητη ερώτηση'});
    assert.equal(await unanswered.count(),1);
    assert.ok(await submit.isDisabled());
    await unanswered.focus();
    await page.keyboard.press('Enter');
    const remaining=firstChoice(ready.questions[1]);
    assert.ok(await remaining.evaluate(input=>input===document.activeElement));
    assert.ok(!await remaining.isChecked(),'Moving focus cannot choose an answer');
    await page.keyboard.press('Space');
    assert.equal(await unanswered.count(),0);
    assert.ok(await submit.isEnabled());
    await submit.focus();
    await page.keyboard.press('Enter');
    await waitCall(page,1,{operation:'submit',...target,
      answers:ready.questions.map(q=>({question_id:q.id,selected_index:0}))});
    assert.equal(await quiz(page).count(),0,'Private assessment must clear while submitting');
    await respond(page,1,reviewed);
    await waitCall(page,2,{operation:'read'});
    assert.equal(await explanationHeading(page).count(),0,'The receipt alone is not permission to show feedback');
    assert.equal(await result(page).count(),0,'An assessed receipt alone must not show or focus a grade');
    await respond(page,2,{...unit,assessment:grade});
    await result(page).waitFor();
    await align(page,'Αποτέλεσμα: 2/3');
    assert.equal(await result(page).getAttribute('tabindex'),'-1');
    await explanationHeading(page).waitFor();
    const explanation=page.getByText('Reviewed <b>plain text</b>',{exact:true});
    await explanation.waitFor();
    assert.equal(await explanation.locator('b').count(),0,'Reviewed text must not be interpreted as HTML');
    const negative=page.getByRole('listitem').filter({hasText:'Fixture question 2'});
    assert.equal(await negative.getByText('Λανθασμένη απάντηση').count(),1);
    assert.equal(await page.getByText('Σωστή απάντηση',{exact:true}).count(),2);
    await page.clock.fastForward(60000);
    await waitCall(page,3,{operation:'read'});
    assert.equal(await explanationHeading(page).count(),0,'Private feedback clears while reauthorizing');
    await respond(page,3,{...unit,assessment:grade});
    await explanation.waitFor();
    if(width===390){
      await page.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
      await waitCall(page,4,{operation:'read'});
      assert.equal(await explanationHeading(page).count(),0,'A deliberate new read clears this submission’s feedback');
      await respond(page,4,{...unit,assessment:grade});
      await result(page).waitFor();
      assert.equal(await explanationHeading(page).count(),0,'A historical read cannot recreate feedback');
    }else{
      await page.evaluate(()=>window.fixture.replaceSession());
      await explanationHeading(page).waitFor({state:'detached'});
    }
    await page.close();
  }
  const mismatches=[];
  for(const width of [390,1440]){
    const page=await fixture(width,false,'en');
    async function expectLanguage(locator,expected,subject,text){
      const actual=await locator.evaluate((element,text)=>{
        if(text===undefined)return element.closest('[lang]')?.getAttribute('lang');
        const walker=document.createTreeWalker(element,NodeFilter.SHOW_TEXT);
        while(walker.nextNode()){
          if(walker.currentNode.nodeValue.trim()===text)
            return walker.currentNode.parentElement.closest('[lang]')?.getAttribute('lang');
        }
        throw new Error('Authored text missing: '+text);
      },text);
      if(actual!==expected)mismatches.push({width,subject,expected,actual});
    }
    await expectLanguage(page.getByRole('heading',{name:'Fixture lesson'}),'en','lesson title');
    const objective=page.locator('p').filter({has:page.getByText('Στόχος:',{exact:true})});
    await expectLanguage(objective,'en','lesson objective','Fixture');
    await expectLanguage(page.getByText('Fixture material',{exact:true}),'en','lesson body');
    await expectLanguage(page.getByText('Στόχος:',{exact:true}),'el','objective label');
    await expectLanguage(openButton(page),'el','open assessment button');
    await start(page);
    await respond(page,0,ready);
    await align(page,'Αξιολόγηση');
    await expectLanguage(quiz(page),'el','assessment heading');
    for(const q of ready.questions){
      const group=page.getByRole('group',{name:q.sequence+'. '+q.prompt});
      await expectLanguage(group.locator('legend'),'en','question prompt');
      await expectLanguage(group.getByText('First',{exact:true}),'en','authored choice text','First');
      const radio=group.getByRole('radio',{name:'First'});
      await expectLanguage(radio,'en','choice input');
      await radio.check();
    }
    const submit=page.getByRole('button',{name:'Υποβολή αξιολόγησης'});
    await expectLanguage(submit,'el','submit button');
    await submit.click();
    await waitCall(page,1,{operation:'submit',...target,
      answers:ready.questions.map(q=>({question_id:q.id,selected_index:0}))});
    await respond(page,1,reviewed);
    await waitCall(page,2,{operation:'read'});
    await respond(page,2,{...englishUnit,assessment:grade});
    await explanationHeading(page).waitFor();
    await expectLanguage(result(page),'el','grade heading');
    await expectLanguage(explanationHeading(page),'el','feedback heading');
    const feedback=page.getByRole('listitem').filter({hasText:'Fixture question 2'});
    await expectLanguage(feedback.getByText('Fixture question 2',{exact:true}),'en','feedback prompt');
    await expectLanguage(feedback.getByText('Reviewed <b>plain text</b>',{exact:true}),'en','reviewed explanation');
    await expectLanguage(feedback.getByText('Λανθασμένη απάντηση',{exact:true}),'el','feedback status');
    await expectLanguage(page.getByRole('button',{name:'Ανανέωση διαδρομής'}),'el','refresh button');
    await page.close();
  }
  assert.deepEqual(mismatches,[],'Authored English and surrounding Greek must retain their exact languages at both widths');
  console.log('Training Hub language markup: authored English and Greek UI verified at 390 and 1440 px');
  for(const kind of ['moved','session-switch','denied','held','mismatch','background','grade-mismatch','stale-epoch']){
    const page=await fixture(390);
    if(kind==='background'){
      const refresh=page.getByRole('button',{name:'Ανανέωση διαδρομής'});
      await refresh.click();
      await waitCall(page,0,{operation:'read'});
      await outside(page).focus();
      await respond(page,0,{...unit,assessment:grade});
      await result(page).waitFor();
      assert.equal(await active(page),'Outside journey','Refresh does not take focus');
    }else{
      await start(page);
      if(kind==='moved')await outside(page).focus();
      if(kind==='session-switch')await page.evaluate(()=>window.fixture.replaceSession());
      if(kind==='denied'){
        await respond(page,0,null);
        await page.getByText('Η νέα εβδομαδιαία παράδοση δεν είναι ακόμη διαθέσιμη.').waitFor();
        assert.equal(await quiz(page).count(),0);
      }else if(kind==='held'){
        await respond(page,0,{status:'unit_review_required'});
        await page.getByText('Αυτό το υλικό δεν είναι πλέον διαθέσιμο.',{exact:false}).waitFor();
        assert.equal(await quiz(page).count(),0,'A hold cannot reveal or focus the assessment');
      }else if(kind==='stale-epoch'){
        await page.evaluate(()=>{
          let visibility='hidden';
          Object.defineProperty(document,'visibilityState',{configurable:true,get:()=>visibility});
          document.dispatchEvent(new Event('visibilitychange'));
          visibility='visible';
          document.dispatchEvent(new Event('visibilitychange'));
        });
        await waitCall(page,1,{operation:'read'});
        await respond(page,0,ready);
        await respond(page,1,unit);
        await openButton(page).waitFor();
        assert.equal(await quiz(page).count(),0,'The resume read invalidates an older assessment response');
      }else if(kind==='grade-mismatch'){
        await respond(page,0,ready);
        await align(page,'Αξιολόγηση');
        for(const q of ready.questions)
          await page.getByRole('group',{name:q.sequence+'. '+q.prompt}).getByRole('radio',{name:'First'}).check();
        const submit=page.getByRole('button',{name:'Υποβολή αξιολόγησης'});
        await submit.focus();
        await page.keyboard.press('Enter');
        await waitCall(page,1,{operation:'submit',...target,
          answers:ready.questions.map(q=>({question_id:q.id,selected_index:0}))});
        await respond(page,1,assessed);
        await waitCall(page,2,{operation:'read'});
        await respond(page,2,{...unit,assignment_id:'another-assignment',assessment:grade});
        await result(page).waitFor();
        assert.equal(await result(page).evaluate(node=>document.activeElement===node),false,'A different grade cannot receive focus');
      }else{
        await respond(page,0,kind==='mismatch'?{...ready,unit_version_id:'another-revision'}:ready);
        await page.locator('[data-testid="training-weekly-learning"][aria-busy="false"]').waitFor();
        assert.notEqual(await active(page),'Αξιολόγηση',kind+' cannot take focus');
        if(kind==='moved')assert.equal(await active(page),'Outside journey');
      }
    }
    await page.close();
  }
  for(const kind of ['aggregate','denied','hidden','session-switch','different-grade','wrong-revision','wrong-question-order']){
    const page=await fixture(390);
    await start(page);
    await respond(page,0,ready);
    await align(page,'Αξιολόγηση');
    for(const q of ready.questions)
      await page.getByRole('group',{name:q.sequence+'. '+q.prompt}).getByRole('radio',{name:'First'}).check();
    const submit=page.getByRole('button',{name:'Υποβολή αξιολόγησης'});
    await submit.focus();
    await page.keyboard.press('Enter');
    await waitCall(page,1,{operation:'submit',...target,
      answers:ready.questions.map(q=>({question_id:q.id,selected_index:0}))});
    const receipt=kind==='aggregate'?assessed:kind==='wrong-question-order'
      ?{...reviewed,feedback:[reviewed.feedback[1],reviewed.feedback[0],reviewed.feedback[2]]}:reviewed;
    await respond(page,1,receipt);
    await waitCall(page,2,{operation:'read'});
    if(kind==='hidden')await page.evaluate(()=>{
      Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
      document.dispatchEvent(new Event('visibilitychange'));
    });
    if(kind==='session-switch')await page.evaluate(()=>window.fixture.replaceSession());
    await respond(page,2,kind==='denied'?null:kind==='wrong-revision'
      ?{...unit,unit_version_id:'another-unit',assessment:grade}
      :{...unit,assessment:kind==='different-grade'?{...grade,submitted_at:'2030-01-02T10:00:00Z'}:grade});
    await page.locator('[data-testid="training-weekly-learning"][aria-busy="false"]').waitFor();
    assert.equal(await explanationHeading(page).count(),0,kind+' cannot show reviewed feedback');
    await page.close();
  }
  async function recheckVisibleAssessment(page){
    assert.equal(await page.evaluate(()=>document.visibilityState),'visible');
    await page.evaluate(()=>document.dispatchEvent(new Event('visibilitychange')));
    await waitCall(page,1,{operation:'read'});
  }
  async function beginAssessmentRecheck(page){
    await start(page);
    await respond(page,0,ready);
    await align(page,'Αξιολόγηση');
    const chosen=page.getByRole('group',{name:'1. Fixture question 1'}).getByRole('radio',{name:'First'});
    const group=page.getByRole('group',{name:'2. Fixture question 2'});
    const focused=group.getByRole('radio',{name:'Second'});
    await chosen.focus();
    await page.keyboard.press('Space');
    await focused.focus();
    assert.equal(await chosen.isChecked(),true);
    assert.equal(await focused.isChecked(),false,'Focus is not necessarily on a selected option');
    await page.clock.fastForward(60000);
    assert.equal(await page.evaluate(()=>window.fixture.calls.length),1,'No timer read during an active assessment');
    assert.equal(await chosen.isChecked(),true);
    assert.equal(await focused.evaluate(node=>document.activeElement===node),true);
    await recheckVisibleAssessment(page);
    assert.equal(await quiz(page).count(),0,'Private assessment must clear while refreshing the active quiz');
    return {chosen,group,focused};
  }
  for(const width of [390,1440]){
    const page=await fixture(width,true);
    const {chosen,group,focused}=await beginAssessmentRecheck(page);
    await respond(page,1,unit);
    await waitCall(page,2,{operation:'assessment',...target});
    assert.equal(await quiz(page).count(),0,'The lesson read alone cannot reveal previous questions');
    await respond(page,2,ready);
    await focused.waitFor();
    assert.equal(await chosen.isChecked(),true,'Exact reauthorization keeps the learner’s selection');
    assert.equal(await focused.isChecked(),false,'Restoring focus does not select an answer');
    assert.equal(await focused.evaluate(node=>document.activeElement===node),true,
      'The access recheck must return keyboard focus to the same assessment option at width '+width);
    await page.keyboard.press('ArrowRight');
    const next=group.getByRole('radio',{name:'Third'});
    assert.equal(await next.isChecked(),true,'Keyboard navigation continues in the same question');
    assert.equal(await page.evaluate(()=>window.fixture.calls.length),3,'The refresh must not submit an assessment');
    await page.close();
  }
  for(const kind of ['moved','moved-then-blurred','session-switch','inactive-window','hidden','denied','revision','unmatched-assessment','questions']){
    const page=await fixture(390,true);
    const {chosen,focused}=await beginAssessmentRecheck(page);
    if(kind==='revision'){
      await respond(page,1,{...unit,unit_version_id:'another-revision'});
      await openButton(page).waitFor();
      assert.equal(await quiz(page).count(),0);
      assert.equal(await page.evaluate(()=>window.fixture.calls.length),2,'A new revision must not reopen an old quiz');
    }else{
      await respond(page,1,unit);
      await waitCall(page,2,{operation:'assessment',...target});
      if(kind==='moved'||kind==='moved-then-blurred'){
        await outside(page).focus();
        if(kind==='moved-then-blurred')await outside(page).blur();
      }else if(kind==='session-switch')await page.evaluate(()=>window.fixture.replaceSession());
      else if(kind==='inactive-window')await page.evaluate(()=>{document.hasFocus=()=>false;});
      if(kind==='hidden'){
        await page.evaluate(()=>{
          Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
          document.dispatchEvent(new Event('visibilitychange'));
        });
        await respond(page,2,ready);
        await page.locator('[data-testid="training-weekly-learning"][aria-busy="false"]').waitFor();
        assert.equal(await quiz(page).count(),0,'A pending refresh must not restore private questions after hiding');
      }else if(['denied','session-switch','unmatched-assessment'].includes(kind)){
        await respond(page,2,kind==='denied'?null:kind==='unmatched-assessment'?{...ready,assignment_id:'another-assignment'}:ready);
        await page.getByText('Η νέα εβδομαδιαία παράδοση δεν είναι ακόμη διαθέσιμη.').waitFor();
        assert.equal(await quiz(page).count(),0,kind+' cannot show old questions or answers');
      }else{
        await respond(page,2,kind==='questions'?{...ready,questions:ready.questions.map(q=>
          q.sequence===2?{...q,choices:['First','Second','Third','New fourth option']}:q)}:ready);
        await focused.waitFor();
        assert.equal(await focused.evaluate(node=>document.activeElement===node),false,kind+' cannot restore focus');
        if(kind==='questions')assert.equal(await chosen.isChecked(),false,'Changed questions must not reuse old choices');
        if(kind==='moved')assert.equal(await active(page),'Outside journey');
      }
    }
    assert.notEqual(await page.evaluate(()=>document.activeElement?.getAttribute('type')),'radio',kind+' cannot focus an assessment option');
    await page.close();
  }
  // A second device may submit between the access recheck and
  // the assessment read. Reconcile only the exact canonical grade; the
  // refresh must neither submit nor restore answers or steal focus.
  for(const [width,kind] of [[390,'matched'],[1440,'matched'],[390,'receipt-pair'],
    [390,'canonical-pair'],[390,'canonical-version'],[390,'canonical-locale'],
    [390,'grade-mismatch'],[390,'missing-grade'],[390,'stale-ready'],
    [390,'missing-completion'],[390,'denied'],[390,'held'],[390,'session-switch'],
    [390,'hidden'],[390,'session-switch-without-radio']]){
    const page=await fixture(width,true);
    const settled={...unit,assessment:grade,clock:{...unit.clock,quiz_ready:false}};
    if(kind==='session-switch-without-radio'){
      await start(page);await respond(page,0,ready);await quiz(page).waitFor();
      await outside(page).focus();
      await page.clock.fastForward(60000);
      assert.equal(await page.evaluate(()=>window.fixture.calls.length),1);
      await recheckVisibleAssessment(page);
    }else{
      await beginAssessmentRecheck(page);
    }
    await respond(page,1,unit);
    await waitCall(page,2,{operation:'assessment',...target});
    await outside(page).focus();
    await respond(page,2,kind==='receipt-pair'?{...assessed,assignment_id:'another-assignment'}:assessed);
    if(kind==='receipt-pair'){
      await page.getByText('Η νέα εβδομαδιαία παράδοση δεν είναι ακόμη διαθέσιμη.').waitFor();
      assert.equal(await page.evaluate(()=>window.fixture.calls.length),3,'Wrong receipt must not trigger another read');
    }else{
      await waitCall(page,3,{operation:'read'});
      assert.equal(await result(page).count(),0,'Receipt alone cannot authorize a grade');
      assert.equal(await quiz(page).count(),0);
      if(kind==='hidden')await page.evaluate(()=>{
        Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
        document.dispatchEvent(new Event('visibilitychange'));
      });
      if(kind.startsWith('session-switch'))await page.evaluate(()=>window.fixture.replaceSession());
      const response=kind==='canonical-pair'?{...settled,assignment_id:'another-assignment'}:
        kind==='canonical-version'?{...settled,unit_version_id:'another-revision'}:
        kind==='canonical-locale'?{...settled,locale:'en'}:
        kind==='grade-mismatch'?{...settled,assessment:{...grade,score:1}}:
        kind==='missing-grade'?{...settled,assessment:null}:
        kind==='stale-ready'?{...settled,clock:{...settled.clock,quiz_ready:true}}:
        kind==='missing-completion'?{...settled,lesson_completed_at:null}:
        kind==='denied'?null:kind==='held'?{status:'unit_review_required'}:settled;
      await respond(page,3,response);
      if(kind==='matched'){
        await result(page).waitFor();
        assert.equal(await explanationHeading(page).count(),0,'A read does not create per-question review feedback');
        assert.equal(await active(page),'Outside journey','Remote submission cannot steal focus');
      }else if(kind==='hidden'){
        await page.locator('[data-testid="training-weekly-learning"][aria-busy="false"]').waitFor();
        assert.equal(await result(page).count(),0,'Hidden page must not restore a delayed grade');
      }else{
        await page.getByText('Η νέα εβδομαδιαία παράδοση δεν είναι ακόμη διαθέσιμη.').waitFor();
        assert.equal(await result(page).count(),0,kind+' cannot render a grade');
        assert.equal(await openButton(page).count(),0,kind+' cannot reopen the stale assessment');
      }
    }
    assert.equal(await quiz(page).count(),0);
    assert.deepEqual(await page.evaluate(()=>window.fixture.calls.map(c=>c.request.operation)),
      kind==='receipt-pair'?['assessment','read','assessment']:['assessment','read','assessment','read']);
    await page.close();
  }
  console.log('Training journey cross-device assessment reconciliation: 15 mounted scenarios passed');
  for(const width of [390,1440]){
    const page=await fixture(width,false,'en');
    await page.evaluate(()=>sessionStorage.setItem('journey-fixture-hold','unit_review_required'));
    await page.reload();
    const greek=page.getByRole('button',{name:'Ελληνικά',exact:true});
    const english=page.getByRole('button',{name:'English',exact:true});
    const recovery=page.getByRole('group',{name:'Συνέχεια στη γλώσσα του προηγούμενου μαθήματος'});
    await recovery.waitFor({timeout:4000});
    assert.equal(await recovery.getByRole('combobox').count(),0,'Recovery must not preselect Greek');
    assert.deepEqual(await page.evaluate(()=>window.fixture.calls.map(c=>c.request)),[],'Reload must not request release');
    assert.equal(await page.getByRole('heading',{name:'Fixture lesson'}).count(),0,'Withdrawn units are not rendered');
    await greek.click();
    await waitCall(page,0,{operation:'release',locale:'el'});
    await respond(page,0,{status:'unit_review_required'});
    await recovery.waitFor();
    assert.equal(await page.getByRole('heading',{name:'Fixture lesson'}).count(),0,'A hold must not display a fallback lesson');
    assert.equal(await page.evaluate(()=>window.fixture.calls.length),1,'No automatic language retry');
    await english.click();
    await waitCall(page,1,{operation:'release',locale:'en'});
    await respond(page,1,{...englishUnit,lesson:{...englishUnit.lesson,title:'Replacement lesson'}});
    await page.getByRole('heading',{name:'Replacement lesson'}).waitFor();
    assert.equal(await recovery.count(),0);
    await page.evaluate(()=>sessionStorage.setItem('journey-fixture-hold','not_released'));
    await page.reload();
    const firstLanguage=page.getByRole('combobox',{name:'Γλώσσα μαθήματος'});
    await firstLanguage.waitFor();
    assert.equal(await firstLanguage.inputValue(),'el','A new journey still starts with Greek selected');
    await page.getByRole('button',{name:'Έναρξη πρώτης ενότητας'}).click();
    await waitCall(page,0,{operation:'release',locale:'el'});
    await page.close();
  }
  console.log('Training journey language recovery: reload, wrong-language hold, explicit English replacement and Greek first use at 390 and 1440px passed');
  console.log('Training journey keyboard focus: 2 viewports, 8 deferred cases, 11 assessment rechecks, and 9 reviewed feedback cases passed');
  }
}finally{
  await browser?.close();
  await server.close();
}
