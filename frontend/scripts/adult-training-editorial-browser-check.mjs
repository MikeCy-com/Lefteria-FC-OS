// Run against a disposable loopback frontend; all backend replies are synthetic and local.
import assert from 'node:assert/strict';
import { chromium } from 'playwright';

const url=new URL(process.env.LEFTERIA_ADULT_EDITORIAL_BROWSER_URL??'http://127.0.0.1:4173');
assert.equal(url.hostname,'127.0.0.1','Not a disposable loopback frontend');
assert.equal(url.protocol,'http:');
const base=url.origin;
const editor='/api/admin/hub/training-adult-editorial';
const publisher='/api/admin/hub/training-adult-publication';
const fixture={
  user:{id:'11111111-1111-4111-8111-111111111111',username:'fixture',name:'Synthetic Admin',role:'super_admin',permissions:['*:*'],
    organizations:[{id:'lefteria_fc_academy',name:'Academy'},{id:'lefteria_fc',name:'First Team'}]},
  expires_at:'2090-01-01T00:00:00Z'
};
const scope='[data-testid="admin-training-adult-editorial"]';
const tab='a[href="#hub-adult"]';
const action=(panel,name)=>panel.getByRole('button',{name,exact:true});
const title='Δοκιμαστικός τίτλος';
const body='Δοκιμαστικό κείμενο σε συνθετικό περιβάλλον.';
const accessible_text='Ισότιμη περιγραφή για δοκιμή χωρίς εικόνα.';
const empty=()=>({status:'empty',revision:0,digest:null,title:null,body:null,accessible_text:null});
const unpublished=()=>({status:'unpublished',sequence:0,revision:null,digest:null});
const browser=await chromium.launch();
try {
  for(const width of [390,1440]){
    const context=await browser.newContext({viewport:{width,height:900},locale:'el-GR'});
    try {
      const page=await context.newPage();
      const errors=[];
      page.on('pageerror',error=>errors.push(String(error)));
      let session=structuredClone(fixture), lesson=empty(), publication=unpublished();
      let disabled=false, publishDisabled=false, conflict=false, hiddenRead=null;
      const calls=[];
      await page.route(base+'/api/**',async route=>{
        const target=new URL(route.request().url());
        if(target.origin!==base)throw new Error('Production request escaped fixture');
        const send=(data,status=200)=>route.fulfill({status,contentType:'application/json',
          headers:{'Cache-Control':'private, no-store'},body:JSON.stringify(data)});
        if(target.pathname==='/api/admin/auth/me')return send(session);
        if(target.pathname==='/api/admin/hub/editorial')return send({organization_id:target.searchParams.get('organization_id'),items:[]});
        if(target.pathname!==editor&&target.pathname!==publisher)return send({},503);
        assert.equal(route.request().method(),'POST');
        assert.equal(route.request().headers()['x-lefteria-admin'],'1');
        assert.equal(target.search,'');
        const request=route.request().postDataJSON();
        calls.push({path:target.pathname,request});
        if(target.pathname===editor){
          if(disabled)return send({},503);
          if(request.operation==='inspect'){
            assert.deepEqual(request,{operation:'inspect'});
            const snapshot={...lesson};
            if(hiddenRead){const gate=hiddenRead;hiddenRead=null;gate.start();await gate.wait;}
            return send(snapshot);
          }
          if(request.operation==='save_draft'){
            assert.deepEqual(request,{operation:'save_draft',expected_revision:lesson.revision,
              expected_approved:lesson.status==='approved',title:request.title,body,accessible_text});
            if(conflict)return send({},409);
            const revision=lesson.revision+1;
            return send(lesson={status:'draft',revision,digest:String(revision).repeat(64),title:request.title,body,accessible_text});
          }
          assert.equal(request.operation,'approve');
          assert.match(request.approval_reference,/^[0-9a-f-]{36}$/u);
          assert.deepEqual(request,{operation:'approve',expected_revision:lesson.revision,
            expected_digest:lesson.digest,approval_reference:request.approval_reference,attested:true});
          return send(lesson={...lesson,status:'approved'});
        }
        if(request.operation==='inspect'){assert.deepEqual(request,{operation:'inspect'});return send(publication);}
        if(request.operation==='publish'&&publishDisabled)return send({},503);
        const source=request.operation==='publish'?lesson:publication;
        assert.deepEqual(request,{operation:request.operation,expected_sequence:publication.sequence,revision:source.revision,digest:source.digest});
        return send(publication={status:request.operation==='publish'?'published':'withdrawn',
          sequence:publication.sequence+1,revision:source.revision,digest:source.digest});
      });
      page.on('dialog',dialog=>dialog.accept());
      await page.goto(base+'/admin/hub',{waitUntil:'domcontentloaded'});
      await page.locator(tab).waitFor();
      assert.equal(calls.length,0,'No sensitive fetch in another workspace tab');
      await page.locator(tab).click();
      const panel=page.locator(scope);
      await panel.getByText('Δεν υπάρχει πρόχειρο.').waitFor();
      async function fill(nextTitle){
        await panel.getByLabel('Τίτλος',{exact:true}).fill(nextTitle);
        await panel.getByRole('textbox',{name:'Κείμενο μαθήματος',exact:true}).fill(body);
        await panel.getByLabel('Ισότιμη γραπτή περιγραφή',{exact:true}).fill(accessible_text);
        await action(panel,'Αποθήκευση νέου προχείρου').click();
      }
      async function review(){
        assert.equal(await action(panel,'Έγκριση αυτής της έκδοσης').count(),0);
        await action(panel,'Επιθεώρηση αποθηκευμένης έκδοσης').click();
        const results=panel.getByTestId('adult-review-preview');
        await results.getByText(body,{exact:true}).waitFor();
        assert.equal(await action(panel,'Έγκριση αυτής της έκδοσης').isEnabled(),false);
        await results.getByRole('checkbox').check();
        const field=panel.getByLabel('Τίτλος',{exact:true});
        const saved=await field.inputValue();
        await field.fill(saved+' unsaved');
        await results.waitFor({state:'detached'});
        await field.fill(saved);
        await action(panel,'Επιθεώρηση αποθηκευμένης έκδοσης').click();
        assert.equal(await action(panel,'Έγκριση αυτής της έκδοσης').isEnabled(),false);
        await results.getByRole('checkbox').check();
        await action(panel,'Έγκριση αυτής της έκδοσης').click();
        await panel.getByText('Η συγκεκριμένη έκδοση εγκρίθηκε. Δεν δημοσιεύτηκε.').waitFor();
      }
      await fill(title);
      await review();
      assert.equal(calls.some(x=>x.request.operation==='publish'),false,'Approval did not publish');
      await action(panel,'Ιδιωτική δημοσίευση εγκεκριμένης έκδοσης').click();
      await panel.getByText('Έκδοση 1 · Δημοσιευμένη ιδιωτικά').waitFor();
      await fill(title+' 2');
      await review();
      await panel.getByText('Έκδοση 1 · Δημοσιευμένη ιδιωτικά').waitFor();
      assert.equal(await action(panel,'Ιδιωτική δημοσίευση εγκεκριμένης έκδοσης').count(),0);
      disabled=true;publishDisabled=true;
      await action(panel,'Ανανέωση εκδόσεων').click();
      await panel.getByText('Η επεξεργασία δεν είναι διαθέσιμη.',{exact:false}).waitFor();
      assert.equal(await panel.getByLabel('Τίτλος',{exact:true}).count(),0);
      await action(panel,'Απόσυρση δημοσιευμένης έκδοσης').click();
      await panel.getByText('Έκδοση 1 · Αποσύρθηκε').waitFor();
      disabled=false;
      await action(panel,'Ανανέωση εκδόσεων').click();
      await panel.getByText('Έκδοση 2 · Εγκεκριμένη').waitFor();
      await action(panel,'Ιδιωτική δημοσίευση εγκεκριμένης έκδοσης').click();
      await panel.getByText('Η ενέργεια δεν επιβεβαιώθηκε ή είναι ανενεργή.',{exact:false}).waitFor();
      assert.equal(publication.sequence,2);
      conflict=true;
      await fill(title+' σύγκρουση');
      await panel.getByText('Η έκδοση άλλαξε.',{exact:false}).waitFor();
      assert.equal(await panel.getByLabel('Τίτλος',{exact:true}).count(),0);
      assert.equal(await action(panel,'Απόσυρση δημοσιευμένης έκδοσης').count(),0);
      conflict=false;
      await action(panel,'Ανανέωση εκδόσεων').click();
      await panel.getByLabel('Τίτλος',{exact:true}).waitFor();
      assert.equal(await panel.getByLabel('Τίτλος',{exact:true}).inputValue(),title+' 2');
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'Horizontal overflow');

      let release,start;
      const launched=new Promise(resolve=>{start=resolve;});
      hiddenRead={start,wait:new Promise(resolve=>{release=resolve;})};
      await action(panel,'Ανανέωση εκδόσεων').click();
      await launched;
      await page.evaluate(()=>{
        Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
        document.dispatchEvent(new Event('visibilitychange'));
      });
      await panel.waitFor({state:'detached'});
      lesson={...lesson,revision:3,digest:'3'.repeat(64),title:title+' 3',status:'draft'};
      const hiddenCalls=calls.length;
      release();
      await page.evaluate(()=>{
        Reflect.deleteProperty(document,'visibilityState');
        document.dispatchEvent(new Event('visibilitychange'));
      });
      await panel.getByText('Επιλέξτε «Ανανέωση εκδόσεων» για ασφαλή φόρτωση.').waitFor();
      assert.equal(await panel.getByLabel('Τίτλος',{exact:true}).count(),0);
      assert.equal(calls.length,hiddenCalls,'Foreground must not inspect automatically');
      await action(panel,'Ανανέωση εκδόσεων').click();
      await panel.getByLabel('Τίτλος',{exact:true}).waitFor();
      assert.equal(await panel.getByLabel('Τίτλος',{exact:true}).inputValue(),title+' 3');

      // Simulated lifecycle events prove synchronous DOM cleanup and no
      // private IO on a persisted restore, without relying on browser caching.
      await panel.getByLabel('Τίτλος',{exact:true}).fill('Δοκιμή ιδιωτικού μη αποθηκευμένου κειμένου');
      const beforePageCache=calls.length;
      assert.equal(await page.evaluate(selector=>{
        window.dispatchEvent(new PageTransitionEvent('pagehide',{persisted:true}));
        return document.querySelector(selector)===null;
      },scope),true,'Private form immediately removed before pagehide returns');
      await page.evaluate(()=>{
        document.dispatchEvent(new Event('visibilitychange'));
        window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:false}));
      });
      assert.equal(await panel.count(),0,'Visibility alone cannot revive a pagehidden panel');
      await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true})));
      await panel.getByText('Επιλέξτε «Ανανέωση εκδόσεων» για ασφαλή φόρτωση.').waitFor();
      assert.equal(await panel.getByLabel('Τίτλος',{exact:true}).count(),0);
      assert.equal(calls.length,beforePageCache,'Persisted pageshow must not inspect or replay a write');
      await page.locator(tab).click();
      await panel.getByLabel('Τίτλος',{exact:true}).waitFor();
      assert.equal(await panel.getByLabel('Τίτλος',{exact:true}).inputValue(),title+' 3');
      assert.deepEqual(calls.slice(beforePageCache).map(call=>call.request.operation),['inspect','inspect']);
      let finishScoped,startScoped;
      const launchedScoped=new Promise(resolve=>{startScoped=resolve;});
      hiddenRead={start:startScoped,wait:new Promise(resolve=>{finishScoped=resolve;})};
      await action(panel,'Ανανέωση εκδόσεων').click();
      await launchedScoped;
      await page.getByTestId('admin-hub-organization-select').selectOption('lefteria_fc');
      await panel.waitFor({state:'detached'});
      assert.equal(await page.locator(tab).count(),0);
      finishScoped();
      await page.getByTestId('admin-hub-organization-select').selectOption('lefteria_fc_academy');
      await page.locator(tab).waitFor();
      await panel.getByLabel('Τίτλος',{exact:true}).waitFor();
      session={...session,user:{...session.user,role:'manager'}};
      await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
      await panel.waitFor({state:'detached'});
      assert.equal(await page.locator(tab).count(),0);

      for(const role of ['manager','editor','first-team']){
        session=structuredClone(fixture);
        if(role==='first-team')session.user.organizations=[fixture.user.organizations[1]];
        else session.user.role=role;
        const before=calls.length;
        await page.goto(base+'/admin/hub#hub-adult',{waitUntil:'domcontentloaded'});
        await page.reload({waitUntil:'domcontentloaded'});
        await page.getByTestId('admin-hub-workspace-navigation').waitFor();
        assert.equal(await page.locator(tab).count(),0);
        assert.equal(await panel.count(),0);
        assert.equal(calls.length,before);
      }
      assert.deepEqual(errors,[]);
      console.log(`PASS adult editorial workspace, privacy and exact mutation flow at ${width}px`);
    }finally{await context.close();}
  }
}finally{await browser.close();}
