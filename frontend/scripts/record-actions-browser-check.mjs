import assert from 'node:assert/strict';
import path from 'node:path';
import {mkdir,writeFile} from 'node:fs/promises';

/** Existing admin routes, synthetic API responses, and the runner's browser/server only. */
export async function verifyRecordActions(browser,base,artifacts) {
  const origin=new URL(base).origin;
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(base).hostname),'Record-action checks require an isolated origin');
  assert.ok(artifacts,'Record-action screenshots require the runner artifact directory');
  await mkdir(artifacts,{recursive:true});
  const checks=[],screenshots=[],failures=[];
  const club='lefteria_fc',academy='lefteria_fc_academy';
  const actor='11111111-1111-4111-8111-111111111201';
  const organizations=[{id:club,name:'Lefteria FC'},{id:academy,name:'Lefteria FC Academy'}];
  const makeUser=()=>({id:actor,username:'synthetic-record-reviewer',name:'Alex · Δοκιμή',
    role:'super_admin',permissions:['*:*'],organizations});
  const previewUrl='https://www.youtube.com/watch?v=synthetic-record-actions';
  const campaign=(id,organization_id,title)=>({id,organization_id,title,revision:4,
    objective:'Δοκιμαστικός σχεδιασμός καμπάνιας.',campaign_type:'recruitment',
    start_date:'2026-07-01',end_date:'2026-07-31',budget_cents:12000,
    target_audience:'Νέα μέλη',channels:['website'],notes:'Συνθετικό αρχείο ελέγχου.',archived:false,
    created_at:'2026-06-01T10:00:00Z',updated_at:'2026-06-02T10:00:00Z'});
  const drill={id:'11111111-1111-4111-8111-111111111210',organization_id:academy,
    title:'Πάσα και κίνηση · Έλεγχος ενεργειών',category:'technical',age_band:'u9-u11',
    duration_minutes:20,objective:'Συνεργασία και σωστή πρώτη επαφή.',
    instructions:'Πάσα και μετακίνηση στον ελεύθερο χώρο.',status:'approved',version:4};
  const announcementId='ann_11111111111141118111111111111211';
  const attachmentId='11111111-1111-4111-8111-111111111212';
  const groupId='synthetic-first-team';
  const draft={id:announcementId,organization_id:club,group_id:groupId,
    title:'Ενημέρωση ομάδας · Συνθετική δοκιμή',body:'Έλεγχος του συνημμένου και των ενεργειών.',
    status:'draft',version:3,audience:'both',
    media:[{id:attachmentId,kind:'attachment',file_name:'training-note.pdf',content_type:'application/pdf',size:1024}]};
  const reel={id:'11111111-1111-4111-8111-111111111213',title:'Βίντεο ομάδας · Συνθετική δοκιμή',
    caption:'Απομονωμένη προεπισκόπηση συνδέσμου.',media_url:previewUrl,revision:2,
    published_at:null,published_matches_draft:false};

  try {
    for(const viewport of [{name:'desktop',width:1440,height:1000},
      {name:'phone',width:390,height:844},{name:'small-phone',width:320,height:740}]) {
      const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},
        locale:'el-GR',reducedMotion:'reduce',hasTouch:viewport.width<1024,serviceWorkers:'block'});
      context.setDefaultTimeout(15000);
      const page=await context.newPage();page.setDefaultTimeout(15000);
      let user=makeUser(),saveGate=null,externalNavigations=0;
      const errors=[],unexpected=[],writes=[],reads=[];
      const campaigns={
        [club]:[campaign('11111111-1111-4111-8111-111111111220',club,'Καμπάνια πρώτης ομάδας'),
          campaign('11111111-1111-4111-8111-111111111221',club,'Δεύτερη καμπάνια πρώτης ομάδας')],
        [academy]:[campaign('11111111-1111-4111-8111-111111111222',academy,'Καμπάνια Ακαδημίας')]
      };
      context.on('page',opened=>opened.on('pageerror',error=>errors.push(error.message)));
      page.on('pageerror',error=>errors.push(error.message));
      const record=(name,details={})=>checks.push({name,viewport:viewport.name,width:viewport.width,status:'passed',...details});
      const capture=async name=>{
        const filename='record-actions-'+name+'-'+viewport.name+'-'+viewport.width+'.png';
        await page.evaluate(async()=>{await document.fonts.ready;await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)));});
        await page.screenshot({path:path.join(artifacts,filename),fullPage:false,animations:'disabled'});
        screenshots.push(filename);
      };
      const settled=()=>page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
      const fitPage=async label=>assert.equal(await page.evaluate(()=>
        document.documentElement.scrollWidth>document.documentElement.clientWidth+2),false,label+' overflows at '+viewport.width);
      const fitSurface=async(locator,label)=>{
        const box=await locator.evaluate(element=>{
          const r=element.getBoundingClientRect(),v=window.visualViewport;
          return {left:r.left,top:r.top,right:r.right,bottom:r.bottom,width:r.width,height:r.height,
            viewport:{left:v?.offsetLeft??0,top:v?.offsetTop??0,width:v?.width??innerWidth,height:v?.height??innerHeight}};
        });
        const v=box.viewport;
        assert.ok(box.width>0&&box.height>0,label+' must be rendered');
        assert.ok(box.left>=v.left-2&&box.top>=v.top-2&&box.right<=v.left+v.width+2&&box.bottom<=v.top+v.height+2,
          label+' escapes the visual viewport: '+JSON.stringify(box));
      };
      const refreshIdentity=async()=>{
        const response=page.waitForResponse(response=>new URL(response.url()).pathname==='/api/admin/auth/me');
        await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
        await (await response).finished();
        await page.waitForFunction(()=>{const trigger=document.querySelector('[data-testid="admin-tool-search-trigger"]');return trigger&&!trigger.hasAttribute('disabled');});
        await settled();
      };
      const tooltipFor=async control=>{
        const id=(await control.getAttribute('aria-describedby'))?.trim().split(/\s+/).at(-1);
        assert.ok(id&&/^[A-Za-z0-9_:.-]+$/.test(id),'Every icon must reference its DOM tooltip');
        return page.locator('[role="tooltip"][id="'+id+'"]');
      };
      const keyboardFocus=async control=>{
        await control.focus();
        await page.keyboard.press('Shift+Tab');
        await page.keyboard.press('Tab');
        assert.equal(await control.evaluate(element=>element===document.activeElement),true,'Tab must reach the icon');
      };
      const verifyTooltip=async(control,kind,surfaceName)=>{
        await control.scrollIntoViewIfNeeded();
        const tooltip=await tooltipFor(control);
        assert.equal(await control.getAttribute('data-row-action'),kind);
        assert.ok((await control.getAttribute('aria-label'))?.trim(),'Icon accessible name is missing');
        const dimensions=await control.evaluate(element=>{
          const button=element.getBoundingClientRect(),face=getComputedStyle(element,'::before');
          const glyph=element.querySelector('svg').getBoundingClientRect();
          return {
            target:[button.width,button.height],face:[face.width,face.height],glyph:[glyph.width,glyph.height],
            centered:Math.abs(button.left+button.right-glyph.left-glyph.right)<2&&
              Math.abs(button.top+button.bottom-glyph.top-glyph.bottom)<2
          };
        });
        assert.deepEqual(dimensions.target,[44,44],surfaceName+' must retain a 44px hit target');
        assert.deepEqual(dimensions.face,['32px','32px'],surfaceName+' must have a compact visible control');
        assert.deepEqual(dimensions.glyph,[18,18],surfaceName+' icon size');
        assert.ok(dimensions.centered,surfaceName+' icon must stay centered');
        const parentDialog=await control.evaluate(element=>element.closest('dialog')?.open??null);
        await control.evaluate(element=>element.blur());
        await page.mouse.move(1,1);
        await control.hover();await tooltip.waitFor({state:'visible'});
        await fitSurface(tooltip,kind+' hover tooltip');await capture('tooltip-'+kind+'-'+surfaceName+'-hover');
        await tooltip.hover();
        // Cross the real 120ms trigger-to-tooltip grace period.
        await page.waitForTimeout(180);
        assert.equal(await tooltip.isVisible(),true,'Hovering the tooltip itself must keep it visible');
        await page.keyboard.press('Escape');await tooltip.waitFor({state:'hidden'});
        assert.equal(await control.evaluate(element=>element.closest('dialog')?.open??null),parentDialog,'Tooltip Escape must not close a containing dialog');
        await page.mouse.move(1,1);
        await keyboardFocus(control);await tooltip.waitFor({state:'visible'});
        await fitSurface(tooltip,kind+' keyboard tooltip');await capture('tooltip-'+kind+'-'+surfaceName+'-keyboard');
        await page.keyboard.press('Escape');await tooltip.waitFor({state:'hidden'});
        assert.equal(await control.evaluate(element=>element===document.activeElement),true,'Tooltip Escape must preserve the control focus');
        assert.equal(await control.evaluate(element=>element.closest('dialog')?.open??null),parentDialog);
        record(kind+' icon: hover, tooltip hover, keyboard focus, Escape and containment',
          {dimensions,parentDialog:parentDialog===null?'not applicable on this actual record surface':'remained open'});
      };
      const cancelConfirmation=async(control,expected)=>{
        const before=writes.length;
        const confirmation=page.waitForEvent('dialog').then(async dialog=>{
          const observed={type:dialog.type(),message:dialog.message()};
          await dialog.dismiss();return observed;
        });
        const [,observed]=await Promise.all([control.click(),confirmation]);
        assert.equal(observed.type,'confirm');assert.match(observed.message,expected);
        await settled();assert.equal(writes.length,before,'Cancelling confirmation must not issue a write');
      };

      // Intercept every API and every off-origin request; no provider or private API can escape fixtures.
      await context.route('**/*',async route=>{
        const request=route.request(),url=new URL(request.url()),pathname=url.pathname.replace(/\/$/,'');
        const method=request.method(),send=(status,json)=>route.fulfill({status,json});
        try {
          if(url.origin!==origin) {
            if(url.href===previewUrl&&method==='GET'&&request.isNavigationRequest()) {
              externalNavigations++;
              return route.fulfill({status:200,contentType:'text/html',
                body:'<!doctype html><meta charset="utf-8"><link rel="icon" href="data:,"><title>Synthetic preview</title><p>Synthetic preview navigation. No provider request was made.</p>'});
            }
            unexpected.push(method+' '+url.origin+pathname);return route.abort('blockedbyclient');
          }
          if(!pathname.startsWith('/api/')) {
            if(method==='GET'||method==='HEAD')return route.continue();
            unexpected.push(method+' '+pathname);return route.abort('blockedbyclient');
          }
          if(method!=='GET') {
            writes.push({method,path:pathname});
            assert.equal(pathname,'/api/admin/marketing/campaign-plans','No publish, delete or other mutation is authorized by this fixture');
            assert.equal(method,'POST');assert.equal(url.searchParams.get('organization_id'),club);
            assert.ok(saveGate&&!saveGate.used,'Only the explicitly armed campaign save is allowed');
            const gate=saveGate;gate.used=true;
            assert.deepEqual(request.postDataJSON(),gate.body);
            assert.equal(request.headers()['x-lefteria-admin'],'1');
            await gate.wait;
            const previous=campaigns[club].find(row=>row.id===gate.body.id);
            const {expected_revision,...fields}=gate.body;
            const saved={...previous,...fields,organization_id:club,revision:expected_revision+1,updated_at:'2026-06-03T10:00:00Z'};
            campaigns[club]=campaigns[club].map(row=>row.id===saved.id?saved:row);
            return send(200,saved);
          }
          reads.push(pathname);
          if(pathname==='/api/admin/auth/me')return send(200,{user,expires_at:'2090-01-01T00:00:00Z'});
          if(pathname==='/api/admin/auth/setup')return send(200,{available:false});
          if(pathname==='/api/admin/auth/profile/photo')return send(404,{code:'synthetic_no_profile_photo'});
          const owner=url.searchParams.get('organization_id');
          if(pathname==='/api/admin/marketing/campaign-plans') {
            assert.ok(owner===club||owner===academy);assert.equal(url.searchParams.get('offset'),'0');assert.equal(url.searchParams.get('limit'),'25');
            return send(200,{organization_id:owner,offset:0,limit:25,total:campaigns[owner].length,items:campaigns[owner]});
          }
          if(pathname==='/api/admin/marketing/social-plans') {
            assert.ok(owner===club||owner===academy);
            assert.ok(Number.isFinite(Date.parse(url.searchParams.get('from')))&&Number.isFinite(Date.parse(url.searchParams.get('to'))));
            return send(200,{organization_id:owner,items:[],accounts:[],total:0});
          }
          if(pathname==='/api/admin/fan-reels') {
            assert.equal(owner,club);assert.equal(url.searchParams.get('offset'),'0');
            return send(200,{items:[reel],next_offset:null});
          }
          if(pathname==='/api/admin/football/audiences') {
            assert.equal(owner,club);
            return send(200,{organization_id:club,ready:true,groups:[{id:groupId,name:'Πρώτη ομάδα · Δοκιμή',kind:'team',active_players:12}]});
          }
          if(pathname==='/api/admin/communications/announcement-drafts') {
            assert.equal(owner,club);return send(200,{organization_id:club,drafts:[draft]});
          }
          if(pathname==='/api/admin/communications/app-announcements') {
            assert.equal(owner,club);return send(200,{organization_id:club,announcements:[]});
          }
          if(pathname==='/api/admin/academy/drills') {
            assert.equal(url.searchParams.get('status'),'approved');assert.equal(url.searchParams.get('offset'),'0');
            return send(200,{organization_id:academy,drills:[drill],next_offset:null});
          }
          unexpected.push(method+' '+pathname);return send(503,{code:'unexpected_record_action_request'});
        }catch(error) {
          unexpected.push(method+' '+pathname+': '+error.message);
          return send(503,{code:'invalid_record_action_fixture_request'});
        }
      });

      try {
        await page.goto(origin+'/admin/campaigns',{waitUntil:'domcontentloaded'});
        const campaignRows=page.getByTestId('admin-campaign-row');
        await campaignRows.nth(1).waitFor();await fitPage('Campaign records');
        const edit=campaignRows.first().locator('[data-row-action="edit"]');
        await verifyTooltip(edit,'edit','campaign');
        await edit.click();
        const editor=page.getByTestId('admin-campaign-editor');await editor.waitFor();
        const title=editor.getByLabel('Τίτλος',{exact:true}),editedTitle='Καμπάνια πρώτης ομάδας · Αλλαγή';
        await title.fill(editedTitle);
        const original=campaigns[club][0];
        let release;
        const wait=new Promise(resolve=>{release=resolve;});
        saveGate={wait,release,used:false,body:{id:original.id,expected_revision:original.revision,
          title:editedTitle,objective:original.objective,campaign_type:original.campaign_type,
          start_date:original.start_date,end_date:original.end_date,budget_cents:original.budget_cents,
          target_audience:original.target_audience,channels:original.channels,notes:original.notes,archived:original.archived}};
        await editor.getByRole('button',{name:'Αποθήκευση',exact:true}).click();
        const blocked=campaignRows.nth(1).locator('[data-row-action="edit"]');
        await page.waitForFunction(()=>document.querySelectorAll('[data-testid="admin-campaign-row"] [data-row-action="edit"][aria-disabled="true"]').length===2);
        await blocked.scrollIntoViewIfNeeded();await blocked.hover();
        await (await tooltipFor(blocked)).waitFor({state:'visible'});await capture('tooltip-edit-disabled-campaign');
        const box=await blocked.boundingBox();assert.ok(box);
        await page.mouse.click(box.x+box.width/2,box.y+box.height/2);
        await blocked.focus();await page.keyboard.press('Enter');await page.keyboard.press('Space');await settled();
        assert.equal(await title.inputValue(),editedTitle,'Disabled edit must not switch the active record');
        assert.equal(writes.length,1,'Disabled activation must not cause another mutation');
        const saveResponse=page.waitForResponse(response=>response.request().method()==='POST'&&new URL(response.url()).pathname==='/api/admin/marketing/campaign-plans');
        saveGate.release();await (await saveResponse).finished();await editor.waitFor({state:'hidden'});saveGate=null;
        await page.getByText('Το σχέδιο καμπάνιας αποθηκεύτηκε.',{exact:true}).waitFor();
        record('real busy state blocks pointer, Enter and Space on a disabled record icon');
        await campaignRows.first().locator('[data-row-action="edit"]').hover();
        const oldTooltipId=await (await tooltipFor(campaignRows.first().locator('[data-row-action="edit"]'))).getAttribute('id');
        await page.getByTestId('admin-campaign-workspace').locator('select').first().selectOption(academy);
        await campaignRows.filter({hasText:'Καμπάνια Ακαδημίας'}).waitFor();
        assert.equal(await campaignRows.filter({hasText:editedTitle}).count(),0);
        assert.equal(await page.locator('[id="'+oldTooltipId+'"]').count(),0,'Owner switch removes the old record tooltip');
        user={...user,organizations:[]};await refreshIdentity();
        await page.getByText('Δεν έχετε πρόσβαση σε καμπάνιες.',{exact:true}).waitFor();
        assert.equal(await campaignRows.count(),0);assert.equal(await page.locator('[data-row-action]').count(),0);
        record('organization switching and grant removal clear prior record controls and tooltips');

        user=makeUser();await page.goto(origin+'/admin/fan-reels',{waitUntil:'domcontentloaded'});
        const reelRow=page.locator('article').filter({has:page.getByRole('heading',{name:reel.title,exact:true})});
        const view=reelRow.locator('[data-row-action="view"]');await view.waitFor();await fitPage('Reel records');
        await verifyTooltip(view,'view','reel-native-link');
        assert.equal(await view.evaluate(element=>element.tagName),'A');
        assert.equal(await view.getAttribute('href'),previewUrl);assert.equal(await view.getAttribute('target'),'_blank');
        assert.ok((await view.getAttribute('rel')).split(/\s+/).includes('noopener'));
        const sentinel='record-actions-'+viewport.name;
        await page.evaluate(value=>{window.__recordActionsDocument=value;},sentinel);
        const popupPromise=context.waitForEvent('page');await view.click();const popup=await popupPromise;
        await popup.waitForURL(previewUrl);await popup.waitForLoadState('domcontentloaded');
        assert.equal(await popup.locator('body').innerText(),'Synthetic preview navigation. No provider request was made.');
        assert.equal(await page.evaluate(()=>window.__recordActionsDocument),sentinel,'Native external anchor must preserve the opener document');
        assert.equal(page.url(),origin+'/admin/fan-reels');assert.equal(externalNavigations,1);await popup.close();
        record('native anchor keeps href/target/rel and opens only the intercepted preview; opener document survives',
          {sameTabSpa:'not applicable: existing Reel preview explicitly targets _blank'});

        await page.goto(origin+'/admin/announcements?organization_id='+club,{waitUntil:'domcontentloaded'});
        await page.getByTestId('announcement-tabs').getByRole('button',{name:/^Πρόχειρα/}).click();
        const attachment=page.getByTestId('announcement-draft-list').locator('[data-row-action="delete"]');
        await attachment.waitFor();await fitPage('Announcement attachments');
        await verifyTooltip(attachment,'delete','announcement-attachment');
        await cancelConfirmation(attachment,/Αφαίρεση συνημμένου από το πρόχειρο/);
        assert.equal(await attachment.count(),1);assert.equal(await page.getByText('training-note.pdf',{exact:false}).count(),1);
        record('attachment removal keeps its original confirmation; cancel retains the attachment and sends no DELETE');

        await page.goto(origin+'/admin/drills',{waitUntil:'domcontentloaded'});
        const drillRow=page.getByTestId('drill-library-card');await drillRow.waitFor();await fitPage('Drill records');
        const info=page.getByTestId('central-academy-drills').locator('header.library-header [data-context-hint]');
        const hint=info.getByRole('button'),guidance=info.locator('[popover]');
        assert.equal(await hint.getAttribute('aria-controls'),await guidance.getAttribute('id'));
        assert.match(await hint.getAttribute('aria-label'),/ασκήσεις/);
        assert.equal(await page.getByTestId('admin-new-drill').isVisible(),true,'Create stays directly available');
        await hint.focus();await page.keyboard.press('Enter');
        await guidance.waitFor({state:'visible'});await fitSurface(guidance,'Library guidance');
        assert.match(await guidance.innerText(),/εγκεκριμένες ασκήσεις/);
        await capture('library-guidance');
        await page.keyboard.press('Escape');
        await guidance.waitFor({state:'hidden'});
        assert.ok(await hint.evaluate(element=>element===document.activeElement));
        if(viewport.width<1024)await hint.tap();else await hint.click();
        await guidance.waitFor({state:'visible'});
        await drillRow.getByRole('heading',{name:drill.title,exact:true}).click();
        await guidance.waitFor({state:'hidden'});
        record('Guidance opens by keyboard or touch, fits, dismisses on Escape or outside click and preserves Create');
        const more=drillRow.locator('[data-record-actions-trigger]'),surface=drillRow.locator('[data-record-actions-more]');
        await verifyTooltip(more,'more','drill');
        await more.focus();await page.keyboard.press('ArrowUp');
        await surface.waitFor({state:'visible'});
        assert.equal(await surface.locator('button:enabled').last().evaluate(node=>node===document.activeElement),true);
        await page.keyboard.press('Home');
        assert.equal(await surface.locator('button:enabled').first().evaluate(node=>node===document.activeElement),true);
        assert.equal(await surface.locator('[data-danger]').count(),1,'Archive must be visually distinct');
        await page.keyboard.press('Escape');await surface.waitFor({state:'hidden'});
        record('ArrowUp opens on the last option and Home returns to the first option');
        if(viewport.width<1024)await more.tap();else await more.click();
        await surface.waitFor({state:'visible'});await fitSurface(surface,'Open drill overflow');
        assert.equal(await more.getAttribute('aria-expanded'),'true');
        assert.equal(await surface.getAttribute('role'),'group');
        assert.equal(await surface.getByRole('button',{name:'Αρχειοθέτηση',exact:true}).evaluate(element=>element===document.activeElement),true);
        await capture('overflow-drill-open');
        await page.keyboard.press('Escape');await surface.waitFor({state:'hidden'});
        assert.equal(await more.evaluate(element=>element===document.activeElement),true,'Overflow Escape restores its trigger');
        await more.click();await surface.waitFor({state:'visible'});
        const drillUrl=page.url();
        await drillRow.getByRole('heading',{name:drill.title,exact:true}).click();await surface.waitFor({state:'hidden'});
        assert.equal(page.url(),drillUrl,'Outside click closes the overflow without navigating away from the drill records');
        await more.click();await surface.waitFor({state:'visible'});
        await page.getByTestId('admin-new-drill').focus();await surface.waitFor({state:'hidden'});
        await more.click();await surface.waitFor({state:'visible'});
        await cancelConfirmation(surface.getByRole('button',{name:'Αρχειοθέτηση',exact:true}),/Έλεγχος ενεργειών.*έκδοση 4/);
        await surface.waitFor({state:'hidden'});assert.equal(await drillRow.count(),1);
        // A single compact card can fit the whole desktop viewport. Exercise
        // scrolling in a shorter window without adding fake height to the page.
        const shorten=await page.evaluate(()=>document.documentElement.scrollHeight<=innerHeight+64);
        if(shorten)await page.setViewportSize({width:viewport.width,height:Math.min(600,viewport.height-160)});
        await more.click();await surface.waitFor({state:'visible'});
        const movement=await more.evaluate(element=>{
          const before=element.getBoundingClientRect().top;
          window.scrollBy({top:window.scrollY>0?-64:64,behavior:'instant'});
          return {before,after:element.getBoundingClientRect().top};
        });
        assert.ok(Math.abs(movement.after-movement.before)>1,'The page-scroll check must actually move the overflow trigger');
        await surface.waitFor({state:'hidden'});
        if(shorten)await page.setViewportSize({width:viewport.width,height:viewport.height});
        record('overflow supports touch/click, first-control focus, Escape, outside click/focus, real page movement and cancelled action without writes');

        let cdp;
        if(typeof context.newCDPSession==='function') {
          cdp=await context.newCDPSession(page);
          try {
            await cdp.send('Emulation.setPageScaleFactor',{pageScaleFactor:2});
            await page.waitForFunction(()=>window.visualViewport?.scale>=1.9);
            await more.focus();await page.keyboard.press('Enter');await surface.waitFor({state:'visible'});
            await fitSurface(surface,'200% zoom overflow');await capture('overflow-drill-zoom-200');
            await page.keyboard.press('Escape');await surface.waitFor({state:'hidden'});
            await more.evaluate(element=>element.blur());await more.focus();
            const tooltip=await tooltipFor(more);await tooltip.waitFor({state:'visible'});
            await fitSurface(tooltip,'200% zoom tooltip');await capture('tooltip-more-drill-zoom-200');
            await page.keyboard.press('Escape');await tooltip.waitFor({state:'hidden'});
            record('genuine CDP 200% page scaling keeps tooltip and overflow inside the visual viewport');
          }finally{await cdp.send('Emulation.setPageScaleFactor',{pageScaleFactor:1});await cdp.detach();}
        }else checks.push({name:'CDP page scaling unavailable',viewport:viewport.name,status:'not applicable'});
        // A disabled or removed focused option should recover focus without
        // interrupting still-enabled actions or exposing a dead-end menu.
        await more.click();await surface.waitFor({state:'visible'});
        const archive=surface.getByRole('button',{name:'Αρχειοθέτηση',exact:true});
        await surface.evaluate(element=>{
          const button=document.createElement('button');button.type='button';
          button.textContent='Synthetic secondary action';button.dataset.syntheticAction='true';
          element.appendChild(button);
        });
        const secondary=surface.locator('[data-synthetic-action]');
        await secondary.waitFor();
        await archive.focus();
        await secondary.evaluate(button=>{button.disabled=true;});
        assert.equal(await surface.getAttribute('data-open'),'true',
          'Disabling an unrelated overflow option must not close the open menu');
        assert.equal(await archive.evaluate(element=>document.activeElement===element),true,
          'The still-enabled action must retain keyboard focus');
        await secondary.evaluate(button=>{button.disabled=false;});
        await archive.evaluate(button=>{button.disabled=true;});
        await page.waitForFunction(()=>document.activeElement?.getAttribute('data-synthetic-action')==='true');
        assert.equal(await surface.getAttribute('data-open'),'true',
          'Disabling the focused option must preserve an available menu');
        await archive.evaluate(button=>{button.disabled=false;});
        await secondary.evaluate(button=>button.remove());
        await page.waitForFunction(()=>document.activeElement?.textContent?.trim()==='Αρχειοθέτηση');
        // Make the primary action unavailable before closing the final option:
        // focus must return to the row group, not native BODY or the disappearing More.
        const editAction=drillRow.locator('[data-row-action="edit"]');
        await editAction.evaluate(el=>el.setAttribute('aria-disabled','true'));
        await archive.evaluate(button=>{button.disabled=true;});
        await more.waitFor({state:'detached'});
        assert.equal(await drillRow.locator('[data-record-actions]').evaluate(element=>
          element===document.activeElement),true,
          'Disabled primary must return focus to the row group, not BODY or More');
        await editAction.evaluate(el=>el.removeAttribute('aria-disabled'));
        // The native popover is now hidden; use a DOM locator for test recovery.
        await surface.locator('button').first().evaluate(button=>{button.disabled=false;});
        await more.waitFor({state:'visible'});
        record('keyboard focus survives unrelated disable, focused removal, and final unavailable action');
        // All-disabled overflow actions must not leave a dead-end "more" icon.
        await surface.locator('button').evaluateAll(nodes=>nodes.forEach(node=>{node.disabled=true;}));
        await more.waitFor({state:'detached'});
        assert.equal(await surface.locator('button:disabled').count()>0,true);
        await surface.locator('button').evaluateAll(nodes=>nodes.forEach(node=>{node.disabled=false;}));
        await more.waitFor({state:'visible'});
        record('overflow trigger disappears when every option is disabled and returns when permission becomes actionable');
        // A focused, *closed* More trigger must also transfer keyboard focus
        // before conditional removal (not only when the popover is open).
        await more.focus();
        await page.waitForFunction(()=>document.activeElement?.hasAttribute('data-record-actions-trigger'));
        await surface.locator('button').first().evaluate(button=>{button.disabled=true;});
        await more.waitFor({state:'detached'});
        assert.equal(await editAction.evaluate(el=>document.activeElement===el),true,
          'Closed More must hand focus to an enabled primary when its last option disappears');
        await surface.locator('button').first().evaluate(button=>{button.disabled=false;});
        await more.waitFor({state:'visible'});
        // With no enabled primary, the focusable group is the safe fallback.
        await editAction.evaluate(el=>el.setAttribute('aria-disabled','true'));
        await more.focus();
        await surface.locator('button').first().evaluate(button=>{button.disabled=true;});
        await more.waitFor({state:'detached'});
        assert.equal(await drillRow.locator('[data-record-actions]').evaluate(el=>document.activeElement===el),true,
          'Closed More with disabled primary must focus row group rather than BODY');
        await editAction.evaluate(el=>el.removeAttribute('aria-disabled'));
        await surface.locator('button').first().evaluate(button=>{button.disabled=false;});
        await more.waitFor({state:'visible'});
        record('focused closed overflow restores keyboard focus for enabled and disabled primary');
        await more.click();await surface.waitFor({state:'visible'});
        user={...user,permissions:['training:read']};await refreshIdentity();
        await page.waitForFunction(()=>document.querySelector('[data-testid="drill-library-card"]')&&
          document.querySelectorAll('[data-testid="drill-library-card"] [data-row-action]').length===0);
        assert.equal(await page.locator('[data-record-actions-more][data-open="true"]').count(),0);
        record('same-actor permission revocation removes edit/overflow and closes the old action surface');
        assert.deepEqual(writes,[{method:'POST',path:'/api/admin/marketing/campaign-plans'}]);
        assert.deepEqual(unexpected,[],'Unexpected fixture reads/writes or external requests');
        assert.deepEqual(errors,[],'Uncaught page errors');
        record('all private reads are allowlisted; only one explicitly armed synthetic campaign save occurred',
          {readCount:reads.length,writeCount:writes.length,providerRequests:0});
      }catch(error) {
        await capture('failure').catch(()=>{});
        failures.push({viewport:viewport.name,message:error.message,url:page.url(),errors,unexpected,writes});
        throw new Error('Record actions '+viewport.name+': '+error.stack+'; '+JSON.stringify({errors,unexpected,url:page.url()}),{cause:error});
      }finally {
        saveGate?.release();
        await context.close();
      }
    }
    return {checks,screenshots};
  }finally {
    await writeFile(path.join(artifacts,'record-actions-report.json'),JSON.stringify({
      kind:'actual-admin-record-actions-with-isolated-api-fixtures',checks,screenshots,failures
    },null,2)+'\n');
  }
}
