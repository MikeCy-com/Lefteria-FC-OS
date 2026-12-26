// Exercise the real compiled /admin/hub route only on a disposable loopback frontend.
import assert from 'node:assert/strict';
import { chromium } from 'playwright';

const url=new URL(process.env.LEFTERIA_ACADEMY_WEBADMIN_AGE_URL??'http://127.0.0.1:4175');
assert.equal(url.hostname,'127.0.0.1');assert.equal(url.protocol,'http:');assert.equal(url.username+url.password,'');
const base=url.origin, off=process.argv.includes('--off');
const panelSelector='[data-testid="academy-paired-cutoff-operator"]';
const adult='/api/admin/hub/training-adult-learner-release', paired='/api/admin/hub/training-academy-paired-cutoff';
const academic='lefteria_fc_academy', club='lefteria_fc';
const fixture={
  user:{id:'11111111-1111-4111-8111-111111111111',username:'fixture',name:'Synthetic Admin',role:'super_admin',
    permissions:['*:*'],organizations:[{id:academic,name:'Academy'},{id:club,name:'First Team'}]},
  expires_at:'2090-01-01T00:00:00Z'
};
const edition={sequence:5,revision:3,digest:'a'.repeat(64)};
const publication={state:'published',...edition};
const adultRef='10000000-0000-0000-0000-000000000001';
const preparationRef='10000000-0000-0000-0000-000000000002';
const cutoffRef='10000000-0000-0000-0000-000000000003';
const priorLabel='Ήδη καταγεγραμμένη αναφορά έγκρισης 18+';
const cutoffLabel='Νέα αναφορά απόφασης μετάβασης';
const activateName='Καταγραφή μετάβασης στα 18';
const inspectAdult='Έλεγχος πρόσβασης 18+';
const inspectPaired='Έλεγχος προετοιμασίας και μετάβασης';
const releaseState=(sequence=0,enabled=null,publish=publication)=>
  ({sequence,publication:publish,release:enabled===null?null:{enabled,...edition}});
const gate=(prepared,cutoff=false)=>({status:prepared?'prepared':'unprepared',lesson_start_enabled:prepared,
  continuation_finish_enabled:prepared,youth_cutoff_enabled:cutoff});
const deferred=()=>{let start,release;const started=new Promise(resolve=>{start=resolve;});
  const ready=new Promise(resolve=>{release=resolve;});return {start,release,started,ready};};
const browser=await chromium.launch();
try {
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900},locale:'el-GR'});
    const page=await context.newPage();
    try{
      const errors=[];page.on('pageerror',error=>errors.push(String(error)));
      const calls=[];let session=structuredClone(fixture), release=releaseState(), preparation=gate(false);
      let pairUnavailable=false, delayedPair=null, unsafeAdult=false, returnBadPair=false;
      let conflict=false, denyAdult=null, consumeDialog=true;
      page.on('dialog',dialog=>consumeDialog?dialog.accept():dialog.dismiss());
      await page.route(base+'/api/**',async route=>{
        const target=new URL(route.request().url());
        assert.equal(target.origin,base);
        const send=(data,status=200,cache='private, no-store')=>route.fulfill({status,contentType:'application/json',
          headers:{'Cache-Control':cache},body:JSON.stringify(data)});
        if(target.pathname==='/api/admin/auth/me')return send(session);
        if(target.pathname==='/api/admin/hub/editorial')return send({organization_id:target.searchParams.get('organization_id'),items:[]});
        if(target.pathname==='/api/admin/hub/training-adult-editorial')return send({status:'empty',revision:0,digest:null,title:null,body:null,accessible_text:null});
        if(target.pathname==='/api/admin/hub/training-adult-publication')return send({status:'unpublished',sequence:0,revision:null,digest:null});
        if(target.pathname!==adult&&target.pathname!==paired)return send({},503);
        assert.equal(route.request().method(),'POST');assert.equal(route.request().headers()['x-lefteria-admin'],'1');
        assert.equal(target.search,'');const body=route.request().postDataJSON();calls.push({path:target.pathname,body});
        if(target.pathname===adult){
          if(denyAdult)return send({},denyAdult);
          if(body.operation==='inspect'){
            assert.deepEqual(body,{operation:'inspect'});
            return send(release,200,unsafeAdult?'public, max-age=60':'private, no-store');
          }
          if(body.operation==='enable'){
            assert.deepEqual(body,{operation:'enable',expected_sequence:release.sequence,publication_sequence:edition.sequence,
              revision:edition.revision,digest:edition.digest,approval_reference:adultRef,attested:true});
            release=releaseState(release.sequence+1,true);return send(release);
          }
          assert.deepEqual(body,{operation:'disable',expected_sequence:release.sequence,publication_sequence:edition.sequence,
            revision:edition.revision,digest:edition.digest});
          release=releaseState(release.sequence+1,false,release.publication);return send(release);
        }
        if(body.operation==='inspect'){
          assert.deepEqual(body,{operation:'inspect'});
          const snapshot=structuredClone(preparation);
          if(delayedPair){const wait=delayedPair;delayedPair=null;wait.start();await wait.ready;}
          if(pairUnavailable)return send({},503);
          if(returnBadPair)return send({...snapshot,unexpected:'denied metadata'});
          return send(snapshot);
        }
        if(body.operation==='prepare'){
          assert.deepEqual(body,{operation:'prepare',approval_reference:preparationRef,attested:true});
          preparation=gate(true);return send(preparation);
        }
        assert.deepEqual(body,{operation:'activate',publication_sequence:edition.sequence,revision:edition.revision,digest:edition.digest,
          learner_release_sequence:release.sequence,learner_release_approval_reference:adultRef,cutoff_decision_reference:cutoffRef,attested:true});
        if(conflict)return send({},409);
        preparation=gate(true,true);return send({status:'enabled',recorded:true});
      });
      const response=await page.goto(base+'/admin/hub',{waitUntil:'domcontentloaded'});
      assert.match(response.headers()['cache-control'],/no-store/);
      const tab=page.locator('a[href="#hub-adult"]');
      await tab.waitFor();assert.equal(calls.length,0);
      await tab.click();
      const panel=page.locator(panelSelector);
      const button=name=>panel.getByRole('button',{name,exact:true});
      const field=label=>panel.getByRole('textbox',{name:label,exact:true});
      const adultState=panel.getByTestId('academy-adult-release-state');
      const pairState=panel.getByTestId('academy-paired-cutoff-state');
      if(off){
        await page.getByTestId('admin-training-adult-editorial').waitFor();
        assert.equal(await panel.count(),0);assert.equal(calls.length,0);
        console.log('PASS default-off route retains old editor, no new panel or API calls at',width);continue;
      }
      await panel.waitFor();assert.equal(calls.length,0,'mount unexpectedly read or wrote an operator endpoint');
      assert.equal(await adultState.count()+await pairState.count(),0);
      assert.equal(await panel.evaluate(node=>node.scrollWidth<=node.clientWidth+2),true,'operator panel exceeds layout width');

      await button(inspectAdult).click();await adultState.waitFor();
      const enable=button('Καταγραφή έγκρισης πρόσβασης 18+');
      const adultCheck=panel.getByRole('checkbox',{name:/χωριστή, τεκμηριωμένη/});
      await field('Αναφορά έγκρισης πρόσβασης 18+').fill('00000000-0000-0000-0000-000000000000');
      await adultCheck.check();assert.equal(await enable.isEnabled(),false);
      await field('Αναφορά έγκρισης πρόσβασης 18+').fill(adultRef);assert.equal(await enable.isEnabled(),false);
      await adultCheck.check();await enable.click();await panel.getByText('Καταγράφηκε η ξεχωριστή έγκριση πρόσβασης 18+.',{exact:false}).waitFor();

      await button(inspectPaired).click();await pairState.waitFor();
      const prepCheck=panel.getByRole('checkbox',{name:/ξεχωριστή έγκριση για τη ρητή/});
      await field('Αναφορά έγκρισης προετοιμασίας').fill(preparationRef);
      assert.equal(await button('Καταγραφή προετοιμασίας').isEnabled(),false);
      await prepCheck.check();await button('Καταγραφή προετοιμασίας').click();
      await panel.getByText('Η προετοιμασία καταγράφηκε. Η μετάβαση δεν ενεργοποιήθηκε.').waitFor();
      assert.equal(await field(priorLabel).inputValue(),'','previous adult approval was populated automatically');
      assert.equal(await field(cutoffLabel).inputValue(),'');
      const cutoffCheck=panel.getByRole('checkbox',{name:/χωριστή απόφαση μετάβασης/});
      await field(priorLabel).fill(adultRef);await field(cutoffLabel).fill(adultRef);await cutoffCheck.check();
      assert.equal(await button(activateName).isEnabled(),false,'one decision reference could authorize two actions');
      async function fillCutoff(){
        await field(priorLabel).fill(adultRef);await field(cutoffLabel).fill(cutoffRef);await cutoffCheck.check();
      }
      await fillCutoff();
      consumeDialog=false;await button(activateName).click();consumeDialog=true;
      assert.equal(calls.some(x=>x.body.operation==='activate'),false);
      conflict=true;await button(activateName).click();
      await panel.getByText('Η κατάσταση άλλαξε.',{exact:false}).waitFor();await pairState.waitFor({state:'detached'});
      assert.equal(await field(priorLabel).count(),0);
      assert.equal(await button('Αναστολή πρόσβασης 18+').isEnabled(),true,'paired conflict blocked independent stop');
      conflict=false;await button(inspectPaired).click();await pairState.waitFor();await fillCutoff();await button(activateName).click();
      await panel.getByText('Η μετάβαση καταγράφηκε στη βάση.',{exact:false}).waitFor();
      assert.equal(await field(priorLabel).count(),0);

      // Stop must remain independent while a paired read is in flight or unreachable.
      const blocked=deferred();delayedPair=blocked;pairUnavailable=true;
      await button(inspectPaired).click();await blocked.started;
      assert.equal(await button('Αναστολή πρόσβασης 18+').isEnabled(),true);
      release={...release,publication:{...publication,state:'withdrawn',sequence:edition.sequence+1}};
      await button('Αναστολή πρόσβασης 18+').click();
      await panel.getByText('Η έγκριση πρόσβασης 18+ αναστάλθηκε.',{exact:false}).waitFor();
      blocked.release();await panel.getByText('Η κατάσταση δεν επιβεβαιώθηκε.',{exact:false}).waitFor();
      assert.equal(await pairState.count(),0);
      assert.equal(preparation.youth_cutoff_enabled,true);
      assert.equal(await button(activateName).count(),0);

      // Hard reload of the workspace boundary must erase all pending input and previously verified state.
      pairUnavailable=false;release=releaseState(7,true);preparation=gate(true);
      await button(inspectAdult).click();await adultState.waitFor();
      await button(inspectPaired).click();await pairState.waitFor();await fillCutoff();
      // The library refresh applies only to its own tab. Reload the selected
      // operator workspace and verify that it cannot replay either inspection.
      const beforeReload=calls.length;
      assert.equal(new URL(page.url()).hash,'#hub-adult');
      await page.reload({waitUntil:'domcontentloaded'});
      await panel.waitFor();
      assert.equal(calls.length,beforeReload);
      await adultState.waitFor({state:'detached'});await pairState.waitFor({state:'detached'});
      assert.equal(await field(priorLabel).count(),0);
      assert.equal(await field(cutoffLabel).count(),0);

      // A late response cannot restore metadata when the browser hides and restores this document.
      const late=deferred();delayedPair=late;
      await button(inspectPaired).click();await late.started;
      await page.evaluate(()=>{
        Object.defineProperty(document,'visibilityState',{configurable:true,get:()=> 'hidden'});
        document.dispatchEvent(new Event('visibilitychange'));
      });
      await panel.waitFor({state:'detached'});late.release();
      const before=calls.length;
      await page.evaluate(()=>{
        Object.defineProperty(document,'visibilityState',{configurable:true,get:()=> 'visible'});
        document.dispatchEvent(new Event('visibilitychange'));
      });
      await panel.waitFor();assert.equal(calls.length,before);
      assert.equal(await adultState.count()+await pairState.count(),0);
      unsafeAdult=true;await button(inspectAdult).click();await panel.getByText('Η κατάσταση δεν επιβεβαιώθηκε.',{exact:false}).waitFor();
      assert.equal(await adultState.count(),0);unsafeAdult=false;
      returnBadPair=true;await button(inspectPaired).click();
      await panel.getByText('Η κατάσταση δεν επιβεβαιώθηκε.',{exact:false}).nth(1).waitFor();
      assert.equal(await pairState.count(),0);returnBadPair=false;

      // A controller update to a different authenticated session removes the old private data.
      await button(inspectAdult).click();await adultState.waitFor();
      session={...session,user:{...session.user,id:'22222222-2222-4222-8222-222222222222'}};
      const identityChange=await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
      assert.equal(identityChange,true);await adultState.waitFor({state:'detached'});
      assert.equal(await field(priorLabel).count(),0);
      await button(inspectPaired).click();await pairState.waitFor();
      session={...session,user:{...session.user,role:'manager'}};
      await page.evaluate(()=>window.dispatchEvent(new Event('focus')));await panel.waitFor({state:'detached'});
      session={...session,user:{...session.user,role:'super_admin',organizations:[{id:club,name:'First Team'}]}};
      await page.evaluate(()=>window.dispatchEvent(new Event('focus')));await page.getByTestId('admin-hub-organization').waitFor();
      assert.equal(await tab.count(),0);assert.equal(await panel.count(),0);

      // Local session deadline hides state without waiting for a click or new server denial.
      const time=new Date('2027-01-01T09:00:00Z');
      session={...structuredClone(fixture),expires_at:new Date(time.getTime()+4000).toISOString()};
      await page.clock.install({time});
      await page.goto(base+'/admin/hub?fixture=expiry#hub-adult',{waitUntil:'domcontentloaded'});await panel.waitFor();
      await button(inspectAdult).click();await adultState.waitFor();
      await page.clock.fastForward(5000);await panel.waitFor({state:'detached'});
      assert.deepEqual(errors,[]);
      console.log('PASS active private 18+ operator exact decisions, independent emergency stop and lifecycle isolation at',width);
    }finally{await context.close();}
  }
}finally{await browser.close();}
