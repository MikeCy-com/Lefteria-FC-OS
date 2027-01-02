import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';

/** Real admin entry points with disposable HTTP/audio/Unity providers. The
 * synthetic loader verifies lifecycle only, never visual quality of a model. */
export async function verifyCatreenPresence(browser,base){
  const results=[];
  const loader=`window.createUnityInstance=async function(){window.__catreenCreates=(window.__catreenCreates||0)+1;
    return {SendMessage(object,method,value){(window.__catreenMessages??=[]).push({object,method,value});},
    async Quit(){window.__catreenQuits=(window.__catreenQuits||0)+1;}};};`;
  const id='a'.repeat(64),prefix='/catreen/Build/'+id+'/Catreen.';
  const manifest={version:1,buildId:id,loaderUrl:prefix+'loader.js',dataUrl:prefix+'data',frameworkUrl:prefix+'framework.js',
    codeUrl:prefix+'wasm',loaderIntegrity:'sha384-'+createHash('sha384').update(loader).digest('base64'),totalBytes:loader.length};
  for(const viewport of [{name:'desktop',width:1440,height:1000},{name:'phone',width:390,height:844}]){
    for(const mode of ['unavailable','runtime','runtime-initially-hidden']){
      const hasRuntime=mode!=='unavailable';
      const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',
        reducedMotion:viewport.name==='phone'?'reduce':'no-preference'});
      try{
        const page=await context.newPage();page.setDefaultTimeout(20000);
        const errors=[],writes=[];let role='super_admin',manifestReads=0;
        page.on('pageerror',error=>errors.push(error.message));
        await page.addInitScript(initiallyHidden=>{
          let hidden=initiallyHidden;
          Object.defineProperty(document,'hidden',{configurable:true,get:()=>hidden});
          window.__catreenHide=value=>{hidden=value;document.dispatchEvent(new Event('visibilitychange'));};
          Object.defineProperty(window,'SpeechRecognition',{configurable:true,value:undefined});
          Object.defineProperty(window,'webkitSpeechRecognition',{configurable:true,value:undefined});
          window.__catreenMic=0;
          Object.defineProperty(navigator,'mediaDevices',{configurable:true,value:{getUserMedia:async()=>{
            window.__catreenMic++;throw Error('No microphone has been enabled in this scenario');
          }}});
        },mode==='runtime-initially-hidden');
        await page.route(base+'/catreen/**',async route=>{
          const path=new URL(route.request().url()).pathname;
          if(path==='/catreen/manifest.json'){
            manifestReads++;
            return hasRuntime?route.fulfill({json:manifest}):route.fulfill({status:404,body:'Model not installed'});
          }
          if(path===manifest.loaderUrl)return route.fulfill({contentType:'text/javascript',body:loader});
          throw Error('Unexpected avatar asset '+path);
        });
        await page.route(base+'/api/**',async route=>{
          const request=route.request(),path=new URL(request.url()).pathname;
          if(request.method()!=='GET')writes.push(request.method()+' '+path);
          if(path==='/api/admin/auth/me')return route.fulfill({json:{user:{
            id:'99999999-2222-4333-8444-555555555555',name:'Μαλίν Δοκιμή',username:'fixture',role,
            permissions:role==='super_admin'?['*:*']:['news:read'],organizations:[{id:'lefteria_fc',name:'Club'},
              {id:'lefteria_fc_academy',name:'Academy'}]},expires_at:'2090-01-01T00:00:00Z'}});
          if(path==='/api/admin/health')return route.fulfill({json:{status:'ready'}});
          if(path==='/api/admin/zev/brain')return route.fulfill({json:{knowledge_total:0,knowledge:[],plan_total:0,plans:[],economy_available:false,advanced_available:false}});
          return route.fulfill({status:503,json:{code:'isolated_fixture_unavailable'}});
        });
        await page.goto(base+'/admin');
        const host=page.getByTestId('catreen-host');await host.waitFor();
        await page.getByTestId('assistant-input').waitFor();
        if(mode==='runtime-initially-hidden'){
          await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
          assert.equal(manifestReads,0,'The hidden page started loading the avatar');
          await page.evaluate(()=>window.__catreenHide(false));
        }
        if(hasRuntime)await page.waitForFunction(()=>window.__catreenCreates===1);
        else await page.getByTestId('catreen-model-status').getByText(/Το μοντέλο δεν είναι ακόμη διαθέσιμο/).waitFor();
        assert.equal(await page.getByTestId('admin-assistant').count(),1);
        assert.equal(await page.getByTestId('catreen-canvas').count(),1);
        assert.equal(await page.locator('.admin-actions').getByTestId('catreen-toggle').count(),0);
        assert.equal(await page.getByTestId('zev-brain').count(),0);
        await page.evaluate(()=>{window.__originalCatreen=document.querySelector('[data-testid="catreen-canvas"]');});
        await page.getByTestId('assistant-input').fill('Κατρίν, γεια σου');await page.getByTestId('assistant-send').click();
        await page.getByTestId('assistant-log').getByText('Γεια σου Μαλίν. Είμαι η Catreen. Τι θέλεις να κάνουμε;', {exact:true}).waitFor();
        const overview=page.getByTestId('admin-overview-entry');
        if(!await overview.isVisible())await page.locator('.admin-navigation-toggle').click();
        if(viewport.name==='phone')assert.equal(await page.locator('.admin-drawer').getByTestId('catreen-host').count(),1);
        await overview.click();await page.getByTestId('admin-dashboard-heading').waitFor();
        assert.equal(await page.evaluate(()=>window.__originalCatreen===document.querySelector('[data-testid="catreen-canvas"]')),true);
        assert.equal(manifestReads,1,'Internal navigation reloaded the avatar manifest');
        await page.getByTestId('catreen-toggle').click();
        const panel=page.getByTestId('zev-mini-panel');await panel.waitFor();
        await panel.getByTestId('assistant-log').getByText(/Γεια σου Μαλίν/).waitFor();
        assert.equal(await page.evaluate(()=>window.__catreenMic),0,'Opening the avatar must not grant a microphone');
        assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
        if(hasRuntime){
          const states=await page.evaluate(()=>window.__catreenMessages);
          assert.equal(states.filter(row=>row.method==='Enter').length,1);
          assert.ok(states.filter(row=>row.method==='ApplyState').every(row=>!row.value.includes('Μαλίν')));
          assert.equal(JSON.parse(states.filter(row=>row.method==='ApplyState').at(-1).value).reducedMotion,viewport.name==='phone');
          await page.evaluate(()=>window.__catreenHide(true));
          await page.waitForFunction(()=>JSON.parse(window.__catreenMessages.filter(row=>row.method==='ApplyState').at(-1).value).visible===false);
          await panel.waitFor({state:'hidden'});
          await page.evaluate(()=>window.__catreenHide(false));
        }
        if(process.env.LEFTERIA_UI_ARTIFACTS)await page.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/catreen-'+mode+'-'+viewport.name+'.png',animations:'disabled'});
        role='manager';await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
        await host.waitFor({state:'detached'});
        if(hasRuntime)await page.waitForFunction(()=>window.__catreenQuits===1);
        assert.deepEqual(errors,[]);assert.deepEqual(writes,[]);
        results.push({viewport:viewport.name,mode,manifestReads,singleton:true,profileGreeting:true,roleDisposed:true,
          visibilityRecovery:mode==='runtime-initially-hidden',renderer:hasRuntime?'synthetic lifecycle provider':'missing model fallback',status:'passed'});
      }finally{await context.close();}
    }
  }
  results.push(...await verifyCatreenImmersive(browser,base));
  results.push(...await verifyCatreenNativeNavigation(browser,base));
  return results;
}

export async function verifyCatreenTeam(browser,base){
  const results=[];
  for(const viewport of [{name:'desktop',width:1440,height:1000},{name:'phone',width:390,height:844}]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR'});
    let releaseFailure;
    try{
      const page=await context.newPage();page.setDefaultTimeout(20000);
      const errors=[],writes=[];let config={revision:0,departments:[],members:[]},meetings=[],failNext=false,reads=0;
      page.on('pageerror',error=>errors.push(error.message));
      await page.route(base+'/catreen/**',route=>route.fulfill({status:404,body:'Model not installed'}));
      await page.route(base+'/api/**',async route=>{
        const request=route.request(),path=new URL(request.url()).pathname;
        if(path==='/api/admin/auth/me')return route.fulfill({json:{user:{
          id:'99999999-2222-4333-8444-555555555555',name:'Μαλίν Δοκιμή',username:'fixture',role:'super_admin',
          permissions:['*:*'],organizations:[{id:'lefteria_fc',name:'Club'},{id:'lefteria_fc_academy',name:'Academy'}]},expires_at:'2090-01-01T00:00:00Z'}});
        if(path==='/api/admin/zev/team'){
          if(request.method()==='GET'){reads++;return route.fulfill({json:{provider_enabled:true,team:config,meetings}});}
          assert.equal(request.method(),'PUT');assert.equal(request.headers()['x-lefteria-admin'],'1');
          const body=request.postDataJSON();writes.push({method:'PUT',body});assert.equal(body.expected_revision,config.revision);
          config={revision:config.revision+1,departments:body.departments,members:body.members};return route.fulfill({json:config});
        }
        if(path==='/api/admin/zev/team/meetings'){
          assert.equal(request.method(),'POST');assert.equal(request.headers()['x-lefteria-admin'],'1');
          const body=request.postDataJSON();writes.push({method:'POST',body});
          assert.equal(body.expected_revision,config.revision);assert.equal(body.language,'el-GR');assert.equal(body.topic,'python_async');
          const participants=['manager','researcher','developer','reviewer'].map(role=>config.members.find(row=>row.role===role));
          const result={outcome:'draft',draft:'Proposal · Use a bounded asynchronous queue.\nReview the actual workload before implementation.',
            evidence:'A complete official source quotation.',stages:participants.map(row=>({role:row.role,state:'completed',summary:'A recorded '+row.role+' stage.'})),
            sources:[{url:'https://docs.python.org/3.12/library/asyncio-task.html',title:'Python documentation',version:'3.12',retrieved_at:'2027-01-02T09:00:00+00:00'}],next_step:'review_proposal'};
          const meeting={id:body.request_id,department_id:body.department_id,department_name:config.departments[0].name,team_revision:config.revision,
            topic:body.topic,language:body.language,status:failNext?'unconfirmed':'draft',requested_at:'2027-01-02T10:00:00+00:00',
            finished_at:failNext?null:'2027-01-02T10:00:30+00:00',participants,result:failNext?null:result};
          meetings=[meeting,...meetings];
          if(failNext){failNext=false;await new Promise(resolve=>{releaseFailure=resolve;});return route.abort('failed');}
          return route.fulfill({json:meeting});
        }
        if(request.method()!=='GET')throw Error('Unexpected team fixture write '+path);
        if(path==='/api/admin/health')return route.fulfill({json:{status:'ready'}});
        if(path==='/api/admin/zev/brain')return route.fulfill({json:{knowledge_total:0,knowledge:[],plan_total:0,plans:[],economy_available:false,advanced_available:false}});
        return route.fulfill({status:503,json:{code:'isolated_fixture_unavailable'}});
      });
      await page.goto(base+'/admin/zev#catreen-team');
      const panel=page.getByTestId('catreen-team');await panel.waitFor();
      await panel.getByTestId('catreen-department-name').fill('Τεχνολογία');
      await panel.getByRole('button',{name:'Προσθήκη τμήματος',exact:true}).click();
      await panel.getByTestId('catreen-fill-team').click();
      assert.equal(await panel.getByTestId('catreen-team-member').count(),4);
      assert.ok(await panel.getByTestId('catreen-meeting-start').isDisabled());
      await panel.getByTestId('catreen-team-save').click();
      await panel.getByTestId('catreen-team-status').getByText('Η ομάδα αποθηκεύτηκε.',{exact:true}).waitFor();
      assert.equal(config.members.length,4);assert.deepEqual(new Set(config.members.map(row=>row.appearance)),new Set(['female','male']));
      await panel.getByTestId('catreen-meeting-start').click();
      const receipts=panel.getByTestId('catreen-meeting-receipt');await receipts.first().waitFor();
      await receipts.first().locator('summary').click();
      await receipts.first().getByRole('link',{name:'Python documentation'}).waitFor();
      assert.equal(await receipts.first().locator('ol>li').count(),4);
      assert.match(await receipts.first().innerText(),/Προσχέδιο προς έλεγχο/);
      assert.equal(writes.filter(row=>row.method==='POST').length,1);
      if(process.env.LEFTERIA_UI_ARTIFACTS)await panel.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/catreen-team-'+viewport.name+'.png',animations:'disabled'});
      await page.reload();await panel.waitFor();await receipts.first().waitFor();
      assert.equal(writes.filter(row=>row.method==='POST').length,1,'Reading a meeting after reload dispatched it again');
      failNext=true;
      const dispatched=page.waitForRequest(request=>new URL(request.url()).pathname==='/api/admin/zev/team/meetings'&&request.method()==='POST');
      await panel.getByTestId('catreen-meeting-start').click();
      const pendingId=(await dispatched).postDataJSON().request_id,readsBeforeCollapse=reads;
      await page.locator('#catreen-team > summary').click();await panel.waitFor({state:'hidden'});
      assert.equal(await panel.count(),1,'Collapsing the team group destroyed an in-flight meeting owner');
      assert.match(await panel.textContent(),new RegExp(pendingId));
      assert.equal(writes.filter(row=>row.method==='POST').length,2);
      releaseFailure();releaseFailure=undefined;
      await page.waitForFunction(()=>document.querySelector('[data-testid="catreen-team-status"]')?.textContent.includes('Η κατάσταση της συνάντησης δεν επιβεβαιώθηκε'));
      await page.locator('#catreen-team > summary').click();await panel.waitFor();
      assert.equal(reads,readsBeforeCollapse,'Reopening the team group remounted its request owner');
      assert.match(await panel.textContent(),new RegExp(pendingId),'The uncertain request ID was lost on collapse');
      await panel.getByTestId('catreen-team-status').getByText(/Η κατάσταση της συνάντησης δεν επιβεβαιώθηκε/).waitFor();
      assert.ok(await panel.getByTestId('catreen-meeting-start').isDisabled());
      assert.equal(writes.filter(row=>row.method==='POST').length,2);
      await panel.getByTestId('catreen-team-refresh').click();
      await receipts.first().getByText('Το αποτέλεσμα δεν επιβεβαιώθηκε',{exact:true}).waitFor();
      assert.equal(writes.filter(row=>row.method==='POST').length,2,'Refresh retried an ambiguous dispatch');
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
      assert.deepEqual(errors,[]);
      results.push({viewport:viewport.name,rosterMembers:config.members.length,departments:config.departments.length,meetings:2,
        boardReads:reads,noAutomaticReplay:true,pendingRequestSurvivesCollapse:true,sourceReceiptVisible:true,status:'passed'});
    }finally{releaseFailure?.();await context.close();}
  }
  return results;
}

/** The actual immersive route with synthetic local speech and an optional
 * lifecycle renderer. This verifies controls/consent, not a Unity character. */
export async function verifyCatreenImmersive(browser,base){
  const results=[];
  const loader=`window.createUnityInstance=async function(){window.__catreenCreates=(window.__catreenCreates||0)+1;
    return {SendMessage(object,method,value){(window.__catreenMessages??=[]).push({object,method,value});},
    async Quit(){window.__catreenQuits=(window.__catreenQuits||0)+1;}};};`;
  const id='b'.repeat(64),prefix='/catreen/Build/'+id+'/Catreen.';
  const manifest={version:1,buildId:id,loaderUrl:prefix+'loader.js',dataUrl:prefix+'data',frameworkUrl:prefix+'framework.js',
    codeUrl:prefix+'wasm',loaderIntegrity:'sha384-'+createHash('sha384').update(loader).digest('base64'),totalBytes:loader.length};
  for(const viewport of [{name:'desktop',width:1440,height:1000},{name:'phone',width:390,height:844}]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR'});
    try{
      const page=await context.newPage();page.setDefaultTimeout(20000);
      const errors=[],writes=[];let role='super_admin',healthReads=0,activityReads=0,manifestReads=0,installed=false;
      page.on('pageerror',error=>errors.push(error.message));
      await page.addInitScript(()=>{
        let hidden=false;
        Object.defineProperty(document,'hidden',{configurable:true,get:()=>hidden});
        window.__catreenHide=value=>{hidden=value;document.dispatchEvent(new Event('visibilitychange'));};
        window.__captures=0;window.__speechCount=0;window.__speechStops=0;
        class Recognition{
          processLocally=false;
          static async available(){return 'available';}static async install(){return true;}
          start(){window.__recognition=this;window.__captures++;}
          abort(){queueMicrotask(()=>this.onend?.());}
        }
        class Utterance{constructor(text){this.text=text;}}
        Object.defineProperty(window,'SpeechRecognition',{configurable:true,value:Recognition});
        Object.defineProperty(window,'SpeechSynthesisUtterance',{configurable:true,value:Utterance});
        Object.defineProperty(window,'speechSynthesis',{configurable:true,value:{
          getVoices:()=>[{lang:'el-GR',localService:true},{lang:'en-US',localService:true}],
          addEventListener(){},removeEventListener(){},
          speak(utterance){window.__utterance=utterance;window.__speechCount++;},
          cancel(){window.__speechStops++;}
        }});
        window.__catreenSay=text=>window.__recognition?.onresult?.({resultIndex:0,results:[{isFinal:true,0:{transcript:text}}]});
        window.__catreenStartSpeech=()=>window.__utterance?.onstart?.();
        window.__catreenEndSpeech=()=>window.__utterance?.onend?.();
      });
      await page.route(base+'/catreen/**',async route=>{
        const path=new URL(route.request().url()).pathname;
        if(path==='/catreen/manifest.json'){
          manifestReads++;
          return installed?route.fulfill({json:manifest}):route.fulfill({status:404,body:'Model not installed'});
        }
        if(path===manifest.loaderUrl)return route.fulfill({contentType:'text/javascript',body:loader});
        throw Error('Unexpected immersive asset '+path);
      });
      await page.route(base+'/api/**',async route=>{
        const request=route.request(),path=new URL(request.url()).pathname;
        if(request.method()!=='GET')writes.push(request.method()+' '+path);
        if(path==='/api/admin/auth/me')return route.fulfill({json:{user:{
          id:'99999999-2222-4333-8444-555555555555',name:'Μαλίν Δοκιμή',username:'fixture',role,
          permissions:role==='super_admin'?['*:*']:['news:read'],organizations:[{id:'lefteria_fc',name:'Club'},
            {id:'lefteria_fc_academy',name:'Academy'}]},expires_at:'2090-01-01T00:00:00Z'}});
        if(path==='/api/admin/health'){healthReads++;return route.fulfill({json:{status:'ready'}});}
        if(path==='/api/admin/zev/activity'){activityReads++;return route.fulfill({status:503,json:{code:'isolated_fixture_unavailable'}});}
        if(path==='/api/admin/zev/brain')return route.fulfill({json:{knowledge_total:0,knowledge:[],plan_total:0,plans:[],economy_available:false,advanced_available:false}});
        return route.fulfill({status:503,json:{code:'isolated_fixture_unavailable'}});
      });
      await page.goto(base+'/admin/zev');
      const trigger=page.getByTestId('catreen-text-fallback'),panel=page.getByTestId('zev-mini-panel');
      await trigger.waitFor();await page.waitForFunction(()=>document.body.classList.contains('catreen-immersive'));
      await page.waitForFunction(()=>document.querySelector('[data-testid="catreen-model-status"]')?.textContent.includes('Το μοντέλο δεν είναι ακόμη διαθέσιμο'));
      assert.equal(await panel.isVisible(),false);assert.equal(healthReads,0);assert.equal(activityReads,0);
      assert.equal(await page.getByTestId('zev-activity').count(),0);
      assert.equal(await page.getByTestId('zev-control-center').count(),0);
      assert.equal(await page.getByTestId('zev-voice-panel').count(),1);
      assert.equal(await page.evaluate(()=>window.__captures),0,'Opening the stage must not start a microphone');
      const visibleButtons=await page.locator('button').evaluateAll(nodes=>nodes.filter(node=>node.getClientRects().length&&getComputedStyle(node).visibility!=='hidden').map(node=>node.dataset.testid));
      assert.deepEqual(visibleButtons,['catreen-text-fallback']);
      await trigger.click();await panel.waitFor();
      assert.equal(await page.getByTestId('assistant-input').evaluate(node=>node===document.activeElement),true);
      await page.getByTestId('catreen-fallback-status').getByText(/Το μοντέλο δεν είναι ακόμη διαθέσιμο/).waitFor();
      installed=true;await page.getByTestId('catreen-renderer-retry').click();
      await page.waitForFunction(()=>window.__catreenCreates===1);
      assert.equal(manifestReads,2);
      await page.getByTestId('zev-voice-settings').click();
      const dialog=page.getByTestId('zev-voice-dialog');await dialog.waitFor();
      await dialog.getByText('Γλώσσα και φωνή συσκευής',{exact:true}).click();
      await dialog.getByRole('button',{name:'Έλεγχος φωνής',exact:true}).click();
      await dialog.getByRole('button',{name:'Συνεχής συνομιλία στη συσκευή',exact:true}).click();
      await page.waitForFunction(()=>window.__captures===1);
      await page.evaluate(()=>window.__catreenSay('Catreen'));
      await page.waitForFunction(()=>window.__speechCount===1);
      assert.equal(await page.evaluate(()=>JSON.parse(window.__catreenMessages.filter(row=>row.method==='ApplyState').at(-1).value).speaking),false);
      await page.evaluate(()=>window.__catreenStartSpeech());
      await page.waitForFunction(()=>JSON.parse(window.__catreenMessages.filter(row=>row.method==='ApplyState').at(-1).value).speaking===true);
      assert.equal(await page.evaluate(()=>JSON.parse(window.__catreenMessages.filter(row=>row.method==='ApplyState').at(-1).value).jaw),0,'Device speech has no measured PCM jaw signal');
      await trigger.click();await panel.waitFor({state:'hidden'});
      assert.equal(await page.getByTestId('zev-voice-panel').count(),1,'Closing text destroyed the active voice owner');
      assert.equal(await trigger.evaluate(node=>node===document.activeElement),true);
      await page.evaluate(()=>window.__catreenEndSpeech());
      await page.waitForFunction(()=>window.__captures===2);
      await page.evaluate(()=>window.__catreenSay('Catreen, hello'));
      await page.waitForFunction(()=>window.__speechCount===2);
      await page.waitForFunction(()=>document.querySelector('[data-testid="assistant-log"]')?.textContent.includes('Hello Μαλίν. I’m Catreen.'));
      await page.evaluate(()=>window.__catreenStartSpeech());
      await page.waitForFunction(()=>JSON.parse(window.__catreenMessages.filter(row=>row.method==='ApplyState').at(-1).value).speaking===true);
      await page.evaluate(()=>window.__catreenHide(true));
      await page.waitForFunction(()=>document.querySelector('[data-testid="zev-voice-panel"]')?.getAttribute('data-phase')==='idle');
      await page.waitForFunction(()=>JSON.parse(window.__catreenMessages.filter(row=>row.method==='ApplyState').at(-1).value).visible===false);
      const captures=await page.evaluate(()=>window.__captures);
      await page.evaluate(()=>{window.__catreenHide(false);window.__catreenStartSpeech();window.__catreenEndSpeech();});
      await page.waitForFunction(()=>JSON.parse(window.__catreenMessages.filter(row=>row.method==='ApplyState').at(-1).value).visible===true);
      assert.equal(await page.evaluate(()=>window.__captures),captures,'Visibility returned without remembered opt-in and restarted recording');
      await trigger.click();await panel.waitFor();await page.getByTestId('zev-voice-start').waitFor();
      await page.keyboard.press('Escape');await panel.waitFor({state:'hidden'});
      assert.equal(await trigger.evaluate(node=>node===document.activeElement),true);
      if(process.env.LEFTERIA_UI_ARTIFACTS)await page.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/catreen-immersive-'+viewport.name+'.png',animations:'disabled'});
      await trigger.click();await page.getByTestId('catreen-settings-link').click();
      await page.getByTestId('zev-control-center').waitFor();
      assert.equal(new URL(page.url()).pathname,'/admin/zev/settings');
      assert.equal(await page.evaluate(()=>document.body.classList.contains('catreen-immersive')),false);
      assert.equal(await page.evaluate(()=>window.__catreenCreates),1);
      assert.equal(await page.getByTestId('catreen-canvas').count(),1);
      assert.equal(activityReads,0,'Opening settings must not start its closed activity disclosure');
      await page.locator('#zev-live-activity > summary').click();
      await page.getByTestId('zev-activity').waitFor();
      await page.getByTestId('zev-activity-status').filter({hasText:'Δεν επιβεβαιώθηκε νέα ενημέρωση'}).waitFor();
      assert.equal(await page.getByTestId('zev-activity').count(),1,'Settings and compact voice duplicated the activity observer');
      assert.equal(activityReads,1);
      await page.locator('#zev-live-activity > summary').click();
      await page.getByTestId('zev-activity').waitFor({state:'detached'});
      // Enter from an active compact conversation: navigation must not unmount
      // voice between closing the old panel and promoting the immersive stage.
      await page.getByTestId('zev-voice-settings').click();await dialog.waitFor();
      if(!await dialog.locator('details').evaluate(node=>node.open))
        await dialog.getByText('Γλώσσα και φωνή συσκευής',{exact:true}).click();
      await dialog.getByRole('button',{name:'Συνεχής συνομιλία στη συσκευή',exact:true}).click();
      await page.waitForFunction(count=>window.__captures===count+1,captures);
      const entry=page.getByTestId('admin-zev-entry');
      if(!await entry.isVisible())await page.locator('.admin-navigation-toggle').click();
      await entry.click();await trigger.waitFor();await panel.waitFor({state:'hidden'});
      assert.equal(await page.getByTestId('zev-voice-panel').getAttribute('data-phase'),'listening');
      assert.equal(await page.getByTestId('zev-voice-stop').count(),1,'Entering immersive from a compact conversation stopped voice');
      role='manager';await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
      await page.getByTestId('catreen-host').waitFor({state:'detached'});
      await page.waitForFunction(()=>window.__catreenQuits===1);
      assert.equal(await page.evaluate(()=>document.body.classList.contains('catreen-immersive')),false);
      assert.deepEqual(errors,[]);assert.deepEqual(writes,[]);
      results.push({viewport:viewport.name,mode:'immersive',singleVisibleTrigger:true,missingModelRecovery:true,
        noStageHealthProbes:true,noStageActivityPolls:true,settingsActivityOnDemand:true,hiddenTextVoice:true,observedLocalSpeech:true,focusRestored:true,settingsReachable:true,
        singleton:true,roleDisposed:true,renderer:'synthetic lifecycle provider',status:'passed'});
    }finally{await context.close();}
  }
  return results;
}

/** Use the native preview's exact HTTPS origin while serving every byte from
 * the disposable local app. The bridge records lifecycle calls only. */
export async function verifyCatreenNativeNavigation(browser,base){
  const origin='https://srv1649602.hstgr.cloud:8443',results=[];
  for(const viewport of [{name:'desktop',width:1440,height:1000},{name:'phone',width:390,height:844}]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR'});
    try{
      // Vite's development socket is unnecessary for a fixed test run. Keep
      // the pinned host entirely synthetic, including WebSocket connections.
      await context.routeWebSocket('**',()=>{});
      await context.route(origin+'/**',async route=>{
        const request=route.request(),url=new URL(request.url());
        const response=await route.fetch({url:base+url.pathname+url.search,
          headers:{...request.headers(),host:new URL(base).host}});
        return route.fulfill({response});
      });
      const page=await context.newPage();page.setDefaultTimeout(20000);
      const errors=[],writes=[];
      page.on('pageerror',error=>errors.push(error.message));
      await page.addInitScript(()=>{
        window.__nativeCalls=[];window.__nativeCaptures=0;window.__nativeStops=0;
        window.__nativeReply=reply=>window.LefteriaZev.onmessage?.({data:JSON.stringify(reply)});
        window.LefteriaZev={onmessage:null,postMessage(raw){
          const request=JSON.parse(raw);
          window.__nativeCalls.push({...request,path:location.pathname});
          if(request.action==='available')queueMicrotask(()=>window.__nativeReply({id:request.id,type:'available',listen:true,speak:true}));
          if(request.action==='listen'){
            window.__nativeCaptures++;window.__nativeCaptureId=request.id;
            queueMicrotask(()=>window.__nativeReply({id:request.id,type:'listening'}));
          }
          if(request.action==='cancel')queueMicrotask(()=>window.__nativeReply({id:request.id,type:'done'}));
          if(request.action==='stop')window.__nativeStops++;
        }};
        // A native surface must never silently select the browser mic.
        Object.defineProperty(navigator,'mediaDevices',{configurable:true,value:{getUserMedia:async()=>{
          throw Error('Unexpected browser capture in the native route fixture');
        }}});
      });
      await page.route(origin+'/catreen/**',route=>route.fulfill({status:404,body:'Model not installed'}));
      await page.route(origin+'/api/**',async route=>{
        const request=route.request(),path=new URL(request.url()).pathname;
        if(request.method()!=='GET')writes.push(request.method()+' '+path);
        if(path==='/api/admin/auth/me')return route.fulfill({json:{user:{
          id:'99999999-2222-4333-8444-555555555555',name:'Μαλίν Δοκιμή',username:'fixture',role:'super_admin',
          permissions:['*:*'],organizations:[{id:'lefteria_fc',name:'Club'},{id:'lefteria_fc_academy',name:'Academy'}]},
          expires_at:'2090-01-01T00:00:00Z'}});
        if(path==='/api/admin/health')return route.fulfill({json:{status:'ready'}});
        if(path==='/api/admin/zev/brain')return route.fulfill({json:{knowledge_total:0,knowledge:[],plan_total:0,plans:[],economy_available:false,advanced_available:false}});
        return route.fulfill({status:503,json:{code:'isolated_fixture_unavailable'}});
      });
      await page.goto(origin+'/admin/zev/settings');
      await page.getByTestId('zev-control-center').waitFor();
      assert.equal(await page.evaluate(()=>location.origin),origin);
      assert.equal(await page.evaluate(()=>isSecureContext),true);
      const toggle=page.getByTestId('catreen-toggle');
      if(!await toggle.isVisible())await page.locator('.admin-navigation-toggle').click();
      await toggle.click();
      const voice=page.getByTestId('zev-voice-panel'),panel=page.getByTestId('zev-mini-panel'),trigger=page.getByTestId('catreen-text-fallback');
      const enter=voice.getByRole('link',{name:'Άνοιξε την Catreen για φωνητική συνομιλία',exact:true});
      await enter.waitFor();
      assert.deepEqual(await page.evaluate(()=>window.__nativeCalls),[],'Denied settings started a native probe');
      await page.evaluate(()=>{window.__nativeOwner=document.querySelector('[data-testid="zev-voice-panel"]');});
      await enter.click();await trigger.waitFor();await panel.waitFor({state:'hidden'});
      assert.equal(await page.evaluate(()=>window.__nativeOwner===document.querySelector('[data-testid="zev-voice-panel"]')),true);
      await trigger.click();await voice.getByTestId('zev-voice-start').waitFor();
      await page.waitForFunction(()=>window.__nativeCalls.filter(call=>call.action==='available').length===2);
      assert.equal(await page.evaluate(()=>window.__nativeCaptures),0,'Entering the native stage started a microphone without opt-in');
      const dialog=page.getByTestId('zev-voice-dialog');
      async function startDevice(){
        await voice.getByTestId('zev-voice-settings').click();await dialog.waitFor();
        if(!await dialog.locator('details').evaluate(node=>node.open))
          await dialog.getByText('Γλώσσα και φωνή συσκευής',{exact:true}).click();
        await dialog.getByRole('button',{name:'Συνεχής συνομιλία στη συσκευή',exact:true}).click();
      }
      await startDevice();
      await page.waitForFunction(()=>window.__nativeCaptures===1);
      const active=await page.evaluate(()=>({stops:window.__nativeStops,probes:window.__nativeCalls.filter(call=>call.action==='available').length}));
      await trigger.click();await panel.waitFor({state:'hidden'});
      assert.equal(await voice.getAttribute('data-phase'),'listening');
      await trigger.click();await page.getByRole('link',{name:'Επιστροφή στη διαχείριση',exact:true}).click();
      await page.getByTestId('admin-dashboard-heading').waitFor();
      assert.equal(await voice.getAttribute('data-phase'),'listening');
      const entry=page.getByTestId('admin-zev-entry');
      if(!await entry.isVisible())await page.locator('.admin-navigation-toggle').click();
      await entry.click();await trigger.waitFor();await panel.waitFor({state:'hidden'});
      assert.equal(await voice.getAttribute('data-phase'),'listening');
      assert.equal(await page.evaluate(()=>window.__nativeOwner===document.querySelector('[data-testid="zev-voice-panel"]')),true);
      assert.equal(await page.evaluate(()=>window.__nativeStops),active.stops,'Allowed native navigation stopped the session');
      assert.equal(await page.evaluate(()=>window.__nativeCaptures),1,'Allowed native navigation restarted capture');
      assert.equal(await page.evaluate(()=>window.__nativeCalls.filter(call=>call.action==='available').length),active.probes,'Allowed native navigation reprobed the device');
      await page.evaluate(()=>{window.__oldNativeReceive=window.LefteriaZev.onmessage;});
      await trigger.click();await page.getByTestId('catreen-settings-link').click();
      await page.getByTestId('zev-control-center').waitFor();await enter.waitFor();
      assert.equal(await voice.getAttribute('data-phase'),'idle');
      assert.equal(await page.evaluate(()=>window.__nativeOwner===document.querySelector('[data-testid="zev-voice-panel"]')),true);
      assert.ok(await page.evaluate(stops=>window.__nativeStops>stops,active.stops),'Leaving the native allowlist did not stop voice');
      assert.equal(await page.evaluate(()=>window.LefteriaZev.onmessage),null);
      await page.evaluate(()=>window.__oldNativeReceive({data:JSON.stringify({id:window.__nativeCaptureId,type:'result',text:'Catreen'})}));
      assert.equal(await page.evaluate(()=>window.__nativeCaptures),1);
      assert.equal(await page.evaluate(()=>window.__nativeCalls.filter(call=>call.action==='speak').length),0,'A stale native result restarted speech');
      await enter.click();await trigger.waitFor();await panel.waitFor({state:'hidden'});
      await trigger.click();await voice.getByTestId('zev-voice-start').waitFor();
      await page.waitForFunction(()=>window.__nativeCalls.filter(call=>call.action==='available').length===4);
      assert.equal(await page.evaluate(()=>window.__nativeCaptures),1,'Returning without remembered opt-in restarted capture');
      await startDevice();await page.waitForFunction(()=>window.__nativeCaptures===2);
      await voice.getByTestId('zev-voice-stop').click();
      assert.equal(await voice.getAttribute('data-phase'),'idle');
      assert.deepEqual(errors,[]);assert.deepEqual(writes,[]);
      results.push({viewport:viewport.name,mode:'native-navigation',deniedToAllowedReconnect:true,
        allowedSessionPreserved:true,deniedRouteStops:true,staleCallbackIgnored:true,explicitRestart:true,status:'passed'});
    }finally{await context.close();}
  }
  return results;
}
