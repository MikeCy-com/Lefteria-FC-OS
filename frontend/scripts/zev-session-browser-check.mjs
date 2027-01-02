import assert from 'node:assert/strict';

// Signals are newest first. An earlier request can still be visible
// when a review ends and the confirmed request starts.
async function waitForLocal(page,title,after=0){
  // The immersive stage represents this same lifecycle through Catreen; it
  // deliberately has no activity observer or technical signal controls.
  if(await page.locator('body.catreen-immersive').count()){
    const scene={'Η απάντηση εκφωνείται':'speaking','Αναμονή δικού σου ελέγχου':'review','Το αίτημά σου επεξεργάζεται':'task'}[title];
    assert.ok(scene,'Unknown local lifecycle assertion');
    await page.locator('[data-testid="catreen-host"][data-scene="'+scene+'"]').waitFor();
    return null;
  }
  const selector='[data-testid="zev-voice-panel"] [data-testid="zev-activity-signal"][data-source="local"]';
  const observation=await page.waitForFunction(({selector,title,after})=>{
    const latest=document.querySelector(selector);
    const id=Number(latest?.dataset.observation?.match(/^local:(\d+)$/)?.[1]);
    return id>after&&latest.querySelector('strong')?.textContent===title?id:false;
  },{selector,title,after:after??0});
  const id=await observation.jsonValue();
  await page.locator(selector+'[data-observation="local:'+id+'"]').waitFor({state:'visible'});
  return id;
}

// Runs in the existing isolated Playwright/Vite audit. Only synthetic sessions,
// HTTP responses and build envelopes are used; no real API or signer is called.
export async function verifyZevSessionLifecycle(browser, base, onlyScenario=null) {
  const results=[];
  const cycleId='11111111-2222-4333-8444-555555555555',digest='a'.repeat(64);
  const cycle={id:cycleId,inspection_id:'33333333-2222-4333-8444-555555555555',pull_number:1078,
    head_sha:'a'.repeat(40),check_id:'2',location_index:0,location:{path:'backend/src/Foo.cs',start_line:12,end_line:13,level:'failure'},
    priority:0,state:'awaiting_build',revision:2,attempts:1,created_at:'2026-12-31T12:00:00Z',updated_at:'2026-12-31T12:00:00Z',lease_until:null,bundle_sha256:digest};
  const envelope=JSON.stringify({payload:JSON.stringify({cycle_id:cycleId,revision:2,bundle_sha256:digest}),signature:'A'.repeat(86)+'=='});
  const capabilities=['private_voice','web_research','public_cycle','engineering','source_inspection','diagnostics',
    'local_repair','engineering_cycles','pmc_research','scheduled_research','schema_monitor','hosted_models'].map(id=>({
      id,requested:id!=='hosted_models',configured:id==='public_cycle'?null:!['scheduled_research','hosted_models'].includes(id),
      runtime_state:id==='scheduled_research'?'blocked':'unknown',verification:'unverified',
      reason_code:id==='hosted_models'?'hosted_not_selected':id==='scheduled_research'?'configuration_missing':
        id==='public_cycle'?'worker_configuration_unverified':'runtime_unverified',
      evidence_scope:'configuration_only',evidence_revision:null,observed_at:null,expires_at:null}));
  const receipt=command=>({id:command.request_id,plan_id:null,action:command.action,month:command.month,agent:null,expected_revision:null,
    created_at:'2027-01-01T10:00:00Z',fees:command.action==='academy_fee_report'?{currency:'EUR',
      training:{issued_count:1,cancelled_count:0,cancelled_cents:0,issued_cents:6000,paid_cents:6000,open_cents:0,review_cents:0},
      general:{issued_count:0,issued_cents:0,collected_cents:0,outstanding_cents:0,overdue_count:0}}:null,
    safety:command.action==='footvers_safety_report'?{total:0,urgent:0,unassigned:0}:null,draft:null});

  for(const viewport of [{name:'desktop',width:1440,height:1000},{name:'phone',width:390,height:844}]) {
    for(const scenario of ['batch-renewal','batch-identical-poll','import-renewal','import-unmount','import-hide-show','import-disabled',
      'import-overlap','import-valid','import-wrong-binding','local-repair','long-input','live-activity','late-401','late-403','role-revoked']) {
      if(onlyScenario!==null&&scenario!==onlyScenario)continue;
      const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',
        ...(scenario==='local-repair'?{reducedMotion:'reduce'}:{})});
      try {
        const page=await context.newPage();page.setDefaultTimeout(15000);
        // This session suite has no reviewed Unity artifact. Keep its known
        // missing-build response inside the disposable fixture, including
        // requests issued while the last authenticated owner is closing.
        await page.route(base+'/catreen/manifest.json',route=>route.fulfill({status:404,body:'Model not installed'}));
        if(scenario==='import-valid'||scenario==='live-activity')await page.clock.install();
        const errors=[],consoleErrors=[],unexpectedWrites=[],writes=[],buildWrites=[];let expectedResourceErrors=0,version=0,role='super_admin',importsEnabled=true,authReads=0,healthReads=0;
        const voiceCalls=[],webCalls=[],lessons=[],repairs=[],rosters=[],news=[],privateTexts=[];
        const resourceFailures=[];
        const queued={...cycle,state:'queued',revision:0,attempts:0,bundle_sha256:null};
        let creationReads=0,phase='waiting',webMode='enabled';
        let activityReads=0,activityRevision=1,activityMode='fresh',activityChanged=new Date().toISOString(),activitySource=activityChanged;
        const statusReads={};
        page.on('pageerror',error=>errors.push(error.message));
        if(scenario==='local-repair')page.on('response',response=>{
          if(response.status()>=400)resourceFailures.push({path:new URL(response.url()).pathname,status:response.status()});
        });
        page.on('console',message=>{
          if(message.type()!=='error')return;
          if(message.text().startsWith('Failed to load resource:'))expectedResourceErrors++;
          else consoleErrors.push(message.text());
        });
        await page.addInitScript(({scenario})=>{
          // Headless Chromium exposes a speech feature without its OS service.
          // Exercise the product's unsupported-voice path; this suite tests sessions.
          Object.defineProperty(window,'SpeechRecognition',{configurable:true,value:undefined});
          Object.defineProperty(window,'webkitSpeechRecognition',{configurable:true,value:undefined});
          if(scenario==='live-activity'){
            window.__brainPaints=0;
            const clear=CanvasRenderingContext2D.prototype.clearRect;
            CanvasRenderingContext2D.prototype.clearRect=function(...args){
              if(this.canvas.closest('[data-testid="zev-brain"]'))window.__brainPaints++;
              return clear.apply(this,args);
            };
          }
          if(scenario.startsWith('batch-')){
            window.__micGrant='granted';
            Object.defineProperty(navigator,'permissions',{configurable:true,value:{query:async()=>({state:window.__micGrant})}});
            window.__testMic=0;window.__played=0;
            window.__testStops=0;
            const track={stop(){window.__testStops++;}};
            Object.defineProperty(navigator,'mediaDevices',{configurable:true,value:{getUserMedia:async()=>{
              window.__testMic++;return {getAudioTracks:()=>[track],getTracks:()=>[track]};
            }}});
            window.AudioContext=class {
              sampleRate=16000;
              async resume(){} async close(){}
              createMediaStreamSource(){return {connect(){},disconnect(){}};}
              createScriptProcessor(){return {disconnect(){},connect(){
                if(scenario==='batch-renewal'||window.__testMic>3)return;
                queueMicrotask(()=>{
                  for(let i=0;i<10;i++){
                    const samples=new Float32Array(2048);
                    if(i<2)for(let j=0;j<samples.length;j++)samples[j]=0.12*Math.sin((2048*i+j)*(window.__testMic===3?1.8:0.19));
                    this.onaudioprocess?.({inputBuffer:{getChannelData:()=>samples}});
                  }
                });
              }};}
              async decodeAudioData(){return {duration:1};}
              createBufferSource(){return {connect(){},disconnect(){},stop(){},start(){
                window.__played++;
                if(window.__played===1)window.__releaseGreeting=()=>this.onended?.();
                else queueMicrotask(()=>this.onended?.());
              }};}
            };
          }
          window.__zevResponses=[];window.__zevFiles=[];
          window.__zevScenes=[];
          new MutationObserver(records=>{
            for(const change of records){
              const scene=change.target.getAttribute('data-scene');
              if(scene)window.__zevScenes.push(scene);
            }
          }).observe(document,{subtree:true,attributes:true,attributeFilter:['data-scene']});
          const fetchOriginal=window.fetch;
          let held=false;
          window.fetch=async(...args)=>{
            const request=args[0],pathname=new URL(typeof request==='string'?request:request.url,location.origin).pathname;
            const response=await fetchOriginal(...args);
            if(window.__holdInspection&&pathname==='/api/admin/zev/self-check'){
              window.__holdInspection=false;
              await new Promise(resolve=>window.__finishInspection=resolve);
            }
            const shouldHold=!held&&(scenario.startsWith('batch-')&&pathname==='/api/admin/zev/actions'&&request.method==='POST'||
              scenario==='import-valid'&&window.__holdCreation&&pathname==='/api/admin/zev/brain/creations'||
              scenario==='live-activity'&&window.__holdActivity&&pathname==='/api/admin/zev/activity'||
              scenario.startsWith('late-')&&pathname==='/api/admin/health');
            if(!shouldHold)return response;
            held=true;
            // Delay an already received response: cancellation cannot guarantee
            // that a queued response continuation will never run.
            const bytes=await response.arrayBuffer();
            await new Promise(resolve=>window.__zevResponses.push(resolve));
            return new Response(bytes,{status:response.status,headers:response.headers});
          };
          const readText=File.prototype.text;
          File.prototype.text=async function(){
            await new Promise(resolve=>window.__zevFiles.push(resolve));
            return readText.call(this);
          };
          let hidden=false;
          Object.defineProperty(document,'hidden',{configurable:true,get:()=>hidden});
          window.__zevVisibility=value=>{hidden=value;document.dispatchEvent(new Event('visibilitychange'));};
        },{scenario});
        await page.route(base+'/api/**',async route=>{
          const request=route.request(),pathname=new URL(request.url()).pathname;
          const send=(status,json)=>route.fulfill({status,json});
          if(request.method()==='GET')statusReads[pathname]=(statusReads[pathname]??0)+1;
          if(pathname==='/api/admin/zev/activity'){
            assert.equal(request.method(),'GET');activityReads++;
            if(scenario!=='live-activity')return send(200,{observed_at:new Date().toISOString(),freshness:'off',
              source_id:null,source_observed_at:null,revision:null,changed_at:null,cycle:null,admission:null,code:null});
            if(activityMode==='denied')return send(403,{code:'zev_denied'});
            if(activityMode!=='stale')activitySource=new Date().toISOString();
            const readAt=activityMode==='stale'?new Date(Date.parse(activitySource)+20000).toISOString():activitySource;
            const done=activityRevision>1;
            return send(200,{observed_at:readAt,freshness:activityMode==='stale'?'stale':'fresh',
              source_id:'a'.repeat(32),source_observed_at:activitySource,revision:activityRevision,changed_at:activityChanged,
              cycle:{enabled:true,operation_id:'b'.repeat(32),stage:'code',phase:done?'waiting':'testing',pause_reason:null,next_run:null},
              admission:{start_allowed:true,reason:'ready'},
              code:{source_sha256:digest,checked_at:done?activityChanged:null,check_state:done?'passed':'running',
                checked_targets:done?['reader_excerpt','retrieval_controls']:[],proposal_id:done?cycleId:null,
                proposal_source_sha256:done?digest:null,approval:done?'external_review_required':'none'},
              ...(activityMode==='malformed'?{private_reasoning:'MUST_NOT_RENDER'}:{})});
          }
          if(pathname==='/api/admin/football/players/search'&&scenario==='batch-renewal'){
            const body=request.postDataJSON();
            assert.equal(body.search,'Carlos');
            assert.equal(request.method(),'POST');
            rosters.push(body.organization_id);
            const players=body.organization_id==='lefteria_fc_academy'?
              [{id:'synthetic-match',name:'Carlos Example',team_id:null,academy_group_ids:[]}]:[];
            return send(200,{organization_id:body.organization_id,ready:true,offset:0,limit:3,total:players.length,players});
          }
          if(pathname==='/api/admin/website/news-drafts'&&scenario==='import-valid'){
            const organization_id=new URL(request.url()).searchParams.get('organization_id');
            assert.equal(organization_id,'lefteria_fc_academy');
            if(request.method()==='GET')return send(200,{organization_id,drafts:news});
            assert.equal(request.method(),'POST');
            assert.equal(request.headers()['x-lefteria-admin'],'1');
            const {article}=request.postDataJSON();
            assert.equal(article.content,'Practice scanning on both sides.');
            const draft={article,id:'draft_'+'a'.repeat(32),organization_id,status:'draft',version:1,updated_at:'2027-01-01T10:00:00Z'};
            news.push(draft);
            return send(200,draft);
          }
          if(scenario==='long-input'&&pathname==='/api/admin/zev/private-voice/answer'){
            assert.equal(request.headers()['x-lefteria-admin'],'1');
            privateTexts.push(request.postDataJSON().text);
            return send(200,{text:'Η ιδιωτική ανάλυση ολοκληρώθηκε χωρίς εκτέλεση εντολών.'});
          }
          if(scenario==='batch-identical-poll'&&pathname.startsWith('/api/admin/zev/private-voice/')){
            const body=request.postDataJSON();
            assert.equal(request.headers()['x-lefteria-admin'],'1');
            voiceCalls.push(pathname.split('/').pop());
            if(pathname.endsWith('/answer')&&body.text==='Why is it raining?')
              return route.fulfill({status:429,headers:{'Retry-After':'18'},json:{code:'zev_voice_busy',detail:'Busy'}});
            if(pathname.endsWith('/transcribe')&&body.audio)return send(200,{text:
              voiceCalls.filter(c=>c==='transcribe').length===1?'Πώς λειτουργεί το ουράνιο τόξο;':'Και τα χρώματα;'});
            if(pathname.endsWith('/answer')&&body.text.endsWith('\nNow: Και τα χρώματα;'))
              return send(200,{text:'Το φως διαχωρίζεται σε χρώματα.'});
            if(pathname.endsWith('/speak')&&body.text==='Το φως διαχωρίζεται σε χρώματα.')
              return send(200,{audio:btoa('RIFF0000WAVE')});
            if(pathname.endsWith('/speak')&&body.language==='el-GR'&&body.text==='Γεια σου Δοκιμαστική. Είμαι η Catreen. Πώς μπορώ να σε βοηθήσω;')
              return send(200,{audio:btoa('RIFF0000WAVE')});
            if(pathname.endsWith('/answer')&&body.text==='Πώς λειτουργεί το ουράνιο τόξο;')return send(200,{text:'Το φως διαθλάται στις σταγόνες.'});
            if(pathname.endsWith('/speak')&&body.text==='Το φως διαθλάται στις σταγόνες.')return send(200,{audio:btoa('RIFF0000WAVE')});
          }
          if(pathname==='/api/admin/zev/self-check')return send(200,{
            revision:'a'.repeat(40),file_count:3,line_count:402,
            checks:[{code:'voice_role_before_worker',file:'ZevPrivateVoiceEndpoints.cs',line:15,passed:true}],
            proposals:[],
            engineering_enabled:false,source_enabled:false,diagnostics_enabled:false,repair_enabled:false,research_enabled:true,private_voice_enabled:true,
            web_search_enabled:webMode==='legacy'?undefined:webMode!=='disabled',
            ...(scenario==='local-repair'?{deployment_profile:'full-local',capabilities}:{})});
          if(pathname==='/api/admin/zev/brain/creations'){
            assert.equal(request.method(),'GET');
            creationReads++;
            if(webMode==='unreachable')return send(503,{code:'zev_creations_unavailable',detail:'Unavailable'});
            return send(200,{status:phase==='waiting'?'ready':phase==='backoff'?'partial':'running',
              failed:phase==='backoff'?['game']:[],next_run:phase==='researching'?null:'2027-01-01T10:15:00Z',
              activity:{stage:'game',phase,profile:'focused',deployments:2,rollbacks:1,archived:57,reused:4,rounds:9,
                lab:{modules:44,pages:98,operations:557,tables:500,relationships:871,findings:16,focus:'academy',
                  attempts:12,verified:11,average_ms:2200,slow:1,issue:'slow',issue_stage:'drill',examples:10,
                  evaluations:1,baseline:4,candidate:8,trials:8,activations:1,withdrawals:0,active:true},
                writing:{corrected:4,withdrawn:1,active:['quiz']}},items:[
              {id:cycleId,kind:'code',title:'Review passage selection',created_at:'2027-01-01T10:00:00Z',
                body:'Check retrieval.',patch:'--- a/ops/zev/local-agent/agent/brain.py\n+fixture',source_sha256:digest,sources:[]},
              ...(scenario==='import-valid'?[{id:'33333333-2222-4333-8444-555555555555',kind:'improvement',
                title:'Article · PlayerX · Player development',created_at:'2027-01-01T10:00:00Z',
                body:'A wider view\nDraft · Practice scanning on both sides.\nReview before use · Check the coaching example.',
                sources:['https://example.org/scanning'],patch:null,source_sha256:null}]:[]),
              {id:'44444444-2222-4333-8444-555555555555',kind:'lesson',title:'Scan before receiving',created_at:'2027-01-01T10:01:00Z',
                body:'Find a free teammate.',sources:['https://example.org/scanning'],patch:null,source_sha256:null}]});
          }
          if(scenario==='batch-identical-poll'&&pathname==='/api/admin/zev/brain/web'){
            const body=request.postDataJSON();webCalls.push(body);
            assert.equal(request.headers()['x-lefteria-admin'],'1');
            if(body.format==='quiz'){
              const answer='Quiz on passing\n1. Where should you look?\nAnswer key\n1. At the receiver.';
              return send(200,{request_id:body.request_id,searched_at:'2027-01-01T10:00:00Z',text:answer+' [1]',
                citations:[{url:'https://example.org/passing',start:answer.length+1,end:answer.length+4}]});
            }
            return send(200,{request_id:body.request_id,searched_at:'2027-01-01T10:00:00Z',text:'Trains 🚆 [1]',
              citations:[{url:'https://example.org/report',start:10,end:13}]});
          }
          if(['batch-identical-poll','import-valid'].includes(scenario)&&pathname==='/api/admin/zev/brain/knowledge'){
            const {expected_revision,...body}=request.postDataJSON();lessons.push(body);
            assert.equal(expected_revision,0);assert.equal(body.state,'draft');
            return send(200,{...body,revision:1,created_at:'2027-01-01T10:00:00Z',updated_at:'2027-01-01T10:00:00Z'});
          }
          if(pathname==='/api/admin/zev/brain'){
            const knowledge=scenario==='batch-identical-poll'&&webCalls.some(w=>w.format==='quiz')?
              [{id:cycleId,revision:1,scope:'football',kind:'note',title:'Passing',body:'Private club cue for the receiver.',
                source_url:null,state:'reviewed',expires_on:null,created_at:'2027-01-01T10:00:00Z',updated_at:'2027-01-01T10:00:00Z'}]:[];
            return send(200,{knowledge_total:knowledge.length,knowledge,plan_total:0,plans:[],economy_available:false,advanced_available:false});
          }
          if(pathname==='/api/admin/auth/me'){
            authReads++;
            return send(200,{user:{id:'99999999-2222-4333-8444-555555555555',username:'synthetic-zev-owner',name:'Δοκιμαστική Διαχείριση',
              role,permissions:role==='super_admin'?['*:*']:['news:read'],organizations:[{id:'lefteria_fc',name:'Λευτεριά FC'},
                {id:'lefteria_fc_academy',name:'Λευτεριά FC Academy'}]},expires_at:version?'2090-01-02T00:00:00Z':'2090-01-01T00:00:00Z'});
          }
          if(pathname==='/api/admin/health'){
            healthReads++;
            return send(scenario.startsWith('late-')&&healthReads===1?Number(scenario.slice(5)):200,{status:'ready'});
          }
          if(pathname==='/api/admin/zev/actions'){
            if(request.method()==='GET')return send(200,{total:0,receipts:[]});
            const body=request.postDataJSON();writes.push(body);return send(200,receipt(body));
          }
          if(scenario==='local-repair'){
            if(pathname==='/api/admin/zev/engineering')return send(200,{enabled:true,total:0,inspections:[],source_enabled:true,
              diagnostics_enabled:true,ai_review_enabled:false,repair_enabled:true,repair_provider:'local'});
            const completed={...queued,state:'inconclusive',revision:2,attempts:1};
            if(pathname==='/api/admin/zev/engineering/cycles')return send(200,{enabled:true,repair_provider:'local',cycles:[repairs.length?completed:queued]});
            if(pathname==='/api/admin/zev/engineering/cycles/dispatch'&&request.method()==='POST'){
              repairs.push({provider:request.headers()['x-zev-repair-provider'],body:request.postDataJSON()});
              return send(200,{claimed:true,cycle:completed,draft:null,bundle_json:null});
            }
          }
          if(pathname==='/api/admin/zev/engineering')return send(200,{enabled:true,total:0,inspections:[],source_enabled:false,diagnostics_enabled:false,ai_review_enabled:false,repair_enabled:false});
          if(pathname==='/api/admin/zev/engineering/cycles')return send(200,{enabled:true,cycles:[cycle]});
          if(pathname==='/api/admin/zev/engineering/cycles/builds'){
            if(request.method()==='GET')return send(200,{enabled:importsEnabled,builds:[],dispatch_enabled:false,dispatches:[]});
            buildWrites.push(request.postDataJSON());
            return send(200,{cycle_id:cycleId,revision:2,bundle_sha256:digest,state:'profile_passed',exit_code:0,profile:'backend',
              image_id:'sha256:'+digest,candidate_blob_sha:'b'.repeat(40),patch_sha256:digest,receipt_sha256:digest,
              signer_sha256:digest,attestation_sha256:digest,finished_at:'2027-01-01T10:00:00Z',recorded_at:'2027-01-01T10:00:00Z'});
          }
          if(pathname==='/api/admin/zev/engineering/cycles/publications')return send(200,{enabled:false,publications:[],dispatch_enabled:false,
            dispatches:[],followup_enabled:false,followup_build_enabled:false});
          if(request.method()!=='GET')unexpectedWrites.push(request.method()+' '+pathname);
          return send(503,{code:'isolated_fixture_unavailable'});
        });
        if(scenario==='live-activity'){
          await page.goto(base+'/admin/zev/settings#zev-live-activity');
          const activity=page.getByTestId('zev-activity');await activity.waitFor();
          await activity.getByTestId('zev-activity-status').filter({hasText:'Πρόσφατη παρατήρηση worker'}).waitFor();
          assert.equal(await activity.evaluate(node=>!!node.closest('.conversation,[role="log"]')),false);
          const chips=activity.getByTestId('zev-activity-signal');
          assert.equal(await chips.count(),2);
          await page.evaluate(()=>document.fonts.ready);await page.clock.runFor(250);
          const idlePaints=await page.evaluate(()=>window.__brainPaints);
          await page.clock.runFor(1000);
          assert.equal(await page.evaluate(()=>window.__brainPaints),idlePaints,'Idle decorative brain kept drawing');
          const initial=await activity.getByTestId('zev-activity-history').innerText();
          const first=chips.first(),id=await first.getAttribute('data-observation');
          await first.focus();await first.press('Enter');
          await activity.getByTestId('zev-activity-detail').waitFor();
          await page.clock.fastForward(11000);
          assert.ok(await activity.locator('[data-testid="zev-activity-signal"][data-observation="'+id+'"]').count(),'Focused signal faded away');
          await activity.getByTestId('zev-activity-refresh').click();
          await activity.getByTestId('zev-activity-refresh').filter({hasText:'Ανανέωση'}).waitFor();
          assert.equal(await activity.getByTestId('zev-activity-history').innerText(),initial,'Identical snapshot created duplicate observations');
          activityRevision=2;activityChanged=new Date().toISOString();
          await activity.getByTestId('zev-activity-refresh').click();
          const proposal=chips.filter({hasText:'Πρόταση κώδικα για εξωτερικό έλεγχο'});await proposal.waitFor();
          assert.ok(await chips.count()<=4);
          await proposal.click();
          const detail=activity.getByTestId('zev-activity-detail');
          await detail.getByText(cycleId,{exact:true}).waitFor();
          assert.equal(await detail.getByRole('link',{name:'Άνοιγμα στοιχείων για έλεγχο'}).getAttribute('href'),'/admin/zev#zev-creations-title');
          await page.emulateMedia({reducedMotion:'reduce'});
          assert.ok(await chips.evaluateAll(nodes=>nodes.every(node=>getComputedStyle(node).animationName==='none')));
          assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
          if(process.env.LEFTERIA_UI_ARTIFACTS){
            await page.evaluate(()=>window.scrollTo(0,0));
            await page.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/zev-live-activity-'+viewport.name+'.png',fullPage:true,animations:'disabled'});
          }
          await page.emulateMedia({reducedMotion:'no-preference'});
          activityMode='stale';await activity.getByTestId('zev-activity-refresh').click();
          await activity.getByTestId('zev-activity-status').filter({hasText:'δεν επιβεβαιώνεται τώρα'}).waitFor();
          assert.ok(await chips.evaluateAll(nodes=>nodes.every(node=>getComputedStyle(node).animationName==='none')));
          const beforeBad=await activity.getByTestId('zev-activity-history').innerText();
          activityMode='malformed';await activity.getByTestId('zev-activity-refresh').click();
          await activity.getByTestId('zev-activity-status').filter({hasText:'Δεν επιβεβαιώθηκε νέα ενημέρωση'}).waitFor();
          assert.equal(await activity.getByTestId('zev-activity-history').innerText(),beforeBad);
          assert.equal(await page.getByText('MUST_NOT_RENDER').count(),0);
          activityMode='fresh';await activity.getByTestId('zev-activity-refresh').click();
          await activity.getByTestId('zev-activity-status').filter({hasText:'Πρόσφατη παρατήρηση worker'}).waitFor();
          await detail.getByRole('button',{name:'Κλείσιμο λεπτομερειών δραστηριότητας'}).click();
          await activity.getByTestId('zev-activity-history').click();
          const historyRows=activity.getByTestId('zev-activity-recent').locator('li button');
          const oldest=historyRows.last(),historyId=await oldest.getAttribute('data-observation');
          await oldest.focus();
          for(let index=0;index<24;index++){
            activityRevision++;activityChanged=new Date().toISOString();
            const reply=page.waitForResponse(response=>new URL(response.url()).pathname==='/api/admin/zev/activity');
            await page.clock.fastForward(31000);await reply;
            await activity.getByTestId('zev-activity-refresh').filter({hasText:'Ανανέωση'}).waitFor();
          }
          assert.equal(await historyRows.count(),20);
          assert.equal(await page.evaluate(()=>document.activeElement?.getAttribute('data-observation')),historyId,'Focused history row was evicted');
          assert.ok(await activity.getByTestId('zev-activity-recent').locator('[data-observation="'+historyId+'"]').count());
          // A delayed response must not restore observations after a visibility reset.
          activityMode='fresh';await page.evaluate(()=>{window.__holdActivity=true;});
          await activity.getByTestId('zev-activity-refresh').click();
          await page.waitForFunction(()=>window.__zevResponses.length===1);
          await page.evaluate(()=>window.__zevVisibility(true));
          const hiddenReads=activityReads;
          await page.evaluate(()=>window.__zevResponses.splice(0).forEach(resolve=>resolve()));
          await page.clock.fastForward(65000);
          assert.equal(activityReads,hiddenReads,'Hidden activity observer polled');
          assert.equal(await chips.count(),0);
          assert.equal(await activity.getByTestId('zev-activity-history').innerText(),'Πρόσφατα (0/20)');
          await page.evaluate(()=>window.__zevVisibility(false));
          await activity.getByTestId('zev-activity-status').filter({hasText:'Πρόσφατη παρατήρηση worker'}).waitFor();
          // Review navigation is outside the transcript and never posts an approval.
          await activity.getByTestId('zev-activity-reviews').getByRole('link',{name:'Προτάσεις για έλεγχο',exact:true}).click();
          await page.getByTestId('zev-creations').getByText('Review passage selection').waitFor();
          const canonical=['/api/admin/zev/brain/creations','/api/admin/zev/release-status','/api/admin/zev/release-requests',
            '/api/admin/zev/cycle-history','/api/admin/zev/monitor','/api/admin/zev/native-evidence'];
          await page.waitForFunction(()=>![...document.querySelectorAll('[aria-busy="true"]')].some(node=>node.closest('[data-testid="zev-control-center"]')));
          const before=canonical.map(path=>statusReads[path]??0),beforeUnmount=activityReads;
          await page.clock.fastForward(65000);
          assert.deepEqual(canonical.map(path=>statusReads[path]??0),before,'Canonical status boards refetched automatically');
          assert.equal(activityReads,beforeUnmount,'Unmounted activity observer polled');
          await page.goto(base+'/admin/zev/settings#zev-live-activity');await activity.getByTestId('zev-activity-status').filter({hasText:'Πρόσφατη παρατήρηση worker'}).waitFor();
          role='coach';activityMode='denied';await activity.getByTestId('zev-activity-refresh').click();
          await activity.waitFor({state:'detached'});
          const deniedReads=activityReads;await page.clock.fastForward(65000);assert.equal(activityReads,deniedReads);
          assert.deepEqual(writes,[]);assert.deepEqual(unexpectedWrites,[]);assert.deepEqual(errors,[]);assert.deepEqual(consoleErrors,[]);
          results.push({viewport:viewport.name,scenario,activityReads,realObservedTransitions:true,duplicateSuppressed:true,focusPinned:true,
            reducedMotion:true,idleCanvasStopped:true,boundedHistoryFocus:true,staleAndMalformedSafe:true,
            visibilityAndRevocationCancel:true,canonicalReadsOnDemand:true,approvalWrites:0,status:'passed'});
          continue;
        }
        if(scenario==='long-input'){
          await page.goto(base+'/admin');
          await page.getByTestId('admin-zev-home').waitFor();
          await page.bringToFront();
          const input=page.getByTestId('assistant-input');
          await input.waitFor();
          const text='Search the internet and create a match.\n'+('const privateId = "synthetic-only";\n'.repeat(30));
          await input.fill(text);
          await page.getByTestId('zev-input-help').filter({hasText:/ιδιωτική ανάλυση/}).waitFor();
          assert.equal(await input.inputValue(),text);
          await input.press('Enter');
          await page.getByTestId('assistant-log').getByText('Η ιδιωτική ανάλυση ολοκληρώθηκε χωρίς εκτέλεση εντολών.',{exact:true}).waitFor();
          assert.deepEqual(privateTexts,[text]);assert.deepEqual(writes,[]);assert.deepEqual(webCalls,[]);
          assert.equal(await page.getByTestId('zev-reviewed-command').count(),0);
          assert.equal(await page.getByTestId('zev-conversation-batch').count(),0);
          await input.fill('x'.repeat(2001));
          await page.getByTestId('zev-input-help').filter({hasText:/ξεπερνά τους 2.000/}).waitFor();
          assert.equal((await input.inputValue()).length,2001,'Oversized paste was silently truncated');
          await input.press('Enter');
          await page.getByTestId('assistant-log').getByText(/Δεν στάλθηκε τίποτα/).waitFor();
          assert.deepEqual(privateTexts,[text]);assert.deepEqual(unexpectedWrites,[]);
          assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
          assert.deepEqual(errors,[]);assert.deepEqual(consoleErrors,[]);
          if(process.env.LEFTERIA_UI_ARTIFACTS)
            await page.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/zev-long-input-'+viewport.name+'.png',animations:'disabled'});
          results.push({viewport:viewport.name,scenario,completePrivatePrompt:true,noPublicOrToolCalls:true,oversizeRejected:true,status:'passed'});
          continue;
        }
        if(scenario.startsWith('batch-')){
          await page.goto(base+'/admin');
          await page.getByTestId('admin-zev-home').waitFor();
          const brain=page.getByTestId('catreen-host');
          await page.locator('[data-testid="catreen-host"][data-phase="idle"]').waitFor();
          const voice=page.getByTestId('zev-voice-panel');
          await page.getByTestId('assistant-input').waitFor();
          assert.equal(await page.getByTestId('admin-dashboard-heading').count(),0);
          assert.equal(await page.locator('#overview-calendar').count(),0);
          assert.equal(await page.getByTestId('admin-zev-entry').getAttribute('href'),'/admin/zev');
          assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
          assert.ok((await brain.boundingBox()).height>=60,'Catreen remains reachable beside the page');
          assert.equal(await voice.getByTestId('zev-voice-dialog').isVisible(),false);
          const navigate=async id=>{
            const link=page.getByTestId(id);
            if(!await link.isVisible())await page.locator('.admin-navigation-toggle').click();
            await link.click();
          };
          assert.equal(await page.getByTestId('admin-assistant').locator('.examples').count(),0);
          if(scenario==='batch-identical-poll'){
            assert.equal(await page.evaluate(()=>window.__testMic),0);
            const auto=voice.getByTestId('zev-auto-voice');
            await voice.getByTestId('zev-voice-start').click();
            await voice.getByTestId('zev-voice-dialog').waitFor();
            assert.equal(await page.evaluate(()=>window.__testMic),0);
            await voice.getByTestId('zev-enroll').click();
            await page.waitForFunction(()=>window.__played===1);
            assert.equal(await brain.getAttribute('data-scene'),'speaking');
            await waitForLocal(page,'Η απάντηση εκφωνείται');
            await voice.getByTestId('zev-voice-settings').click();
            assert.equal(await auto.isChecked(),true);
            const follow=voice.getByTestId('zev-follow-ups');
            assert.equal(await follow.isChecked(),false);
            await follow.check();
            await page.evaluate(()=>window.__releaseGreeting());
            await page.getByText('Το φως διαθλάται στις σταγόνες.',{exact:true}).waitFor();
            await page.getByText('Το φως διαχωρίζεται σε χρώματα.',{exact:true}).waitFor();
            await page.waitForFunction(()=>window.__played===3&&window.__testMic===4);
            await voice.getByTestId('zev-follow-up-active').waitFor();
            assert.deepEqual(voiceCalls,['speak','transcribe','answer','speak','transcribe','answer','speak']);
            const enrolled=()=>page.evaluate(()=>!!localStorage.getItem('zev.wake.v1.99999999-2222-4333-8444-555555555555'));
            assert.equal(await enrolled(),true);
            await page.evaluate(()=>window.__zevVisibility(true));
            await page.locator('[data-testid="zev-voice-panel"][data-phase="idle"]').waitFor();
            await page.evaluate(()=>{window.__micGrant='prompt';window.__zevVisibility(false);});
            await voice.getByText(/Δεν επιβεβαιώθηκε η άδεια μικροφώνου/).waitFor();
            assert.equal(await page.evaluate(()=>window.__testMic),4);
            await page.evaluate(()=>{window.__zevVisibility(true);window.__micGrant='granted';});
            await page.evaluate(()=>window.__zevVisibility(false));
            await page.waitForFunction(()=>window.__testMic===5);
            await voice.getByTestId('zev-voice-settings').click();
            assert.equal(await follow.isChecked(),false);
            await voice.getByTestId('zev-voice-close').click();
            assert.equal(await enrolled(),true);
            await voice.getByRole('button',{name:'Διακοπή φωνής'}).click();
            assert.equal(await page.evaluate(()=>window.__testStops),5);
            await page.evaluate(()=>{window.__zevVisibility(true);window.__zevVisibility(false);});
            assert.equal(await page.evaluate(()=>window.__testMic),5);
            assert.equal(await enrolled(),false);
            await page.getByRole('button',{name:'Ετοιμασία σημείωσης'}).click();
            await page.getByLabel('Μάθημα για έλεγχο').fill('Μόνο το νέο μάθημα.');
            assert.equal(lessons.length,0);
            await page.getByRole('button',{name:'Αποθήκευση κοινού προσχεδίου'}).click();
            await page.getByText(/Αποθηκεύτηκε προσχέδιο/).waitFor();
            assert.equal(lessons.length,1);assert.equal(lessons[0].body,'Μόνο το νέο μάθημα.');
            assert.equal(lessons[0].kind,'note');
            await page.getByTestId('assistant-clear').click();
          }
          await voice.getByTestId('zev-voice-settings').click();
          await voice.locator('summary').click();
          await voice.getByRole('button',{name:'Έλεγχος φωνής',exact:true}).click();
          await voice.getByText(/Δεν υπάρχει τοπική αναγνώριση/).waitFor();
          await voice.getByTestId('zev-voice-close').click();
          if(scenario==='batch-renewal'){
            const skipToMain=async target=>{
              const skip=page.locator('.admin-skip');
              assert.equal(await skip.getAttribute('href'),target);
              await skip.focus();
              await page.keyboard.press('Enter');
              await page.waitForFunction(()=>location.hash==='#admin-main'&&document.activeElement?.id==='admin-main');
            };
            await skipToMain('#admin-main');
            await voice.waitFor();
            await voice.getByTestId('zev-voice-start').click();
            await voice.getByTestId('zev-enroll').click();
            await page.waitForFunction(()=>window.__testMic===1);
            await navigate('admin-overview-entry');
            await page.getByTestId('admin-dashboard-heading').waitFor();
            assert.equal(await voice.count(),1);
            assert.equal(await page.evaluate(()=>window.__testStops),0,'Internal navigation interrupted the opted-in session');
            await skipToMain('/admin?view=overview#admin-main');
            await page.getByTestId('admin-dashboard-heading').waitFor();
            assert.equal(await voice.count(),1);
            assert.equal(new URL(page.url()).search,'?view=overview');
            const toggle=page.getByTestId('catreen-toggle'),mini=page.getByTestId('zev-mini-panel');
            await mini.getByTestId('zev-mini-close').click();
            assert.equal(await page.evaluate(()=>window.__testStops),1,'Explicit close must stop the microphone');
            await toggle.click();
            await mini.getByTestId('assistant-input').fill('Can you find me Carlos?');
            await mini.getByTestId('assistant-send').click();
            await mini.getByText('I found one matching active player.').waitFor();
            const match=mini.getByRole('link',{name:/Carlos Example/});
            assert.match(await match.getAttribute('href'),/player_id=synthetic-match/);
            assert.deepEqual(rosters.sort(),['lefteria_fc','lefteria_fc_academy']);
            assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
            if(process.env.LEFTERIA_UI_ARTIFACTS)
              await page.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/mini-'+viewport.name+'.png'});
            await mini.getByTestId('assistant-input').fill('Do you have access to my vpn and can you controll it?');
            await mini.getByTestId('assistant-send').click();
            await mini.getByText(/I cannot control the VPN/).waitFor();
            await page.evaluate(()=>window.__holdInspection=true);
            await mini.getByTestId('assistant-input').fill('Have you inspect you code, and fix it and evolve it to be better?');
            await mini.getByTestId('assistant-send').click();
            await page.waitForFunction(()=>!!window.__finishInspection);
            await page.keyboard.press('Escape');
            await mini.waitFor({state:'hidden'});
            await navigate('admin-zev-entry');
            await page.getByTestId('catreen-text-fallback').click();
            await voice.waitFor();
            await page.evaluate(()=>window.__finishInspection());
            await page.getByText(/I checked 3 backend files/).waitFor();
            assert.equal(webCalls.length,0);
            await page.getByTestId('assistant-clear').click();
            assert.equal(await page.getByTestId('admin-dashboard-heading').count(),0);
          }
          assert.equal(await page.getByTestId('admin-assistant').count(),1);
          assert.equal(await page.getByTestId('zev-control-center').count(),0);
        }else{
          await page.goto(base+'/admin/zev#zev-cycle-panel');
          await page.getByTestId('zev-control-center').waitFor().catch(async error=>{throw new Error(scenario+': '+error.message+'; browser='+JSON.stringify(errors)+'; authReads='+authReads+'; body='+(await page.locator('body').innerText()).slice(0,2000));});
          await page.locator('#zev-cycle-panel input[type="file"]').waitFor();
          assert.equal(await page.getByTestId('zev-voice-panel').count(),0);
        }
        const refreshSession=async()=>{
          const before=authReads;
          const reply=page.waitForResponse(response=>new URL(response.url()).pathname==='/api/admin/auth/me');
          await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
          await reply;
          assert.ok(authReads>before);
          await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
        };
        if(scenario.startsWith('batch-')){
          if(scenario==='batch-identical-poll'){
            const ask=async question=>{
              await page.getByTestId('assistant-input').fill(question);
              await page.getByTestId('assistant-send').click();
            };
            const log=page.getByTestId('assistant-log');
            await ask('Why is it raining?');
            await log.getByText('Voice is busy. Try again in 18 s.').waitFor();
            assert.deepEqual(voiceCalls,['speak','transcribe','answer','speak','transcribe','answer','speak','answer']);
            await page.getByTestId('assistant-clear').click();
            const status=page.getByTestId('zev-internet'),search=page.getByTestId('zev-web-search');
            const reads=creationReads;
            webMode='legacy';
            await status.click();
            await log.getByText(/Η έκδοση δεν αναφέρει/).waitFor();
            webMode='disabled';
            await search.click();
            await log.getByText(/Η αναζήτηση ιστού είναι κλειστή/).waitFor();
            assert.equal(creationReads,reads);
            webMode='unreachable';
            await ask('Connect to the internet and improve yourself');
            await log.getByText(/could not reach and verify/).waitFor();
            webMode='enabled';
            await status.click();
            await log.getByText(/Τελευταίο διαθέσιμο αποτέλεσμα με πηγές · 2027-01-01/).waitFor();
            await search.click();
            const publicReview=page.getByTestId('zev-reviewed-command');
            assert.equal(await publicReview.getByLabel('Δημόσια ερώτηση').inputValue(),'');
            await publicReview.getByRole('button',{name:'Ακύρωση'}).click();
            assert.equal(webCalls.length,0);
            assert.equal(await page.evaluate(()=>window.__zevScenes.includes('web')),false,'Private connection checks are not web searches');
            await page.getByTestId('assistant-clear').click();
            await ask('Tell me what you can do here!');
            await page.getByTestId('assistant-log').getByText(/I’m Catreen/).waitFor();
            await ask('Can you check your own backend code?');
            await page.getByTestId('assistant-log').getByText(/I checked 3 ZEV backend/).waitFor();
            await ask('Improve it');
            const review=page.getByTestId('zev-reviewed-command');
            await review.getByRole('button',{name:'Save plan'}).waitFor();
            await review.getByRole('button',{name:'Cancel'}).click();
            await ask('Remember that practice begins at six.');
            await review.getByRole('button',{name:'Confirm and share note'}).waitFor();
            await review.getByRole('button',{name:'Cancel'}).click();
            await ask('New task: review kit tomorrow because we travel');
            await review.getByRole('button',{name:'Record shared task'}).waitFor();
            await review.getByRole('button',{name:'Cancel'}).click();
            await ask('Search the web for a private placeholder');
            await review.getByRole('button',{name:'Cancel'}).click();
            assert.equal(await page.getByText(/private placeholder/).count(),0);
            await ask('Search online for old draft');
            await review.getByLabel('Public question').fill('Trains Cyprus');
            assert.equal(webCalls.length,0);
            await review.getByRole('button',{name:'Search the web'}).click();
            const source=page.getByTestId('assistant-log').getByRole('link',{name:'example.org'});
            await source.waitFor();
            const scenes=await page.evaluate(()=>window.__zevScenes);
            for(const state of ['listening','speaking','thinking','review','task','web'])
              assert.ok(scenes.includes(state),'Missing observed Catreen state '+state);
            assert.equal(await source.getAttribute('href'),'https://example.org/report');
            assert.deepEqual(webCalls,[{question:'Trains Cyprus',language:'en-US',confirm_public:true,request_id:webCalls[0].request_id}]);
            assert.equal(lessons.length,1);
            await page.getByRole('button',{name:'Prepare knowledge draft'}).click();
            const fits=await review.evaluate(node=>node.scrollWidth<=node.clientWidth+1);
            assert.equal(fits,true,'Draft overflows the review area');
            if(process.env.LEFTERIA_UI_ARTIFACTS)
              await review.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/zev-'+viewport.name+'.png'});
            await review.getByRole('button',{name:'Save shared draft'}).click();
            await page.getByText(/Draft saved/).waitFor();
            assert.equal(lessons.length,2);assert.equal(lessons[1].source_url,'https://example.org/report');
            assert.equal(lessons[1].kind,'research');assert.equal(lessons[1].expires_on,'2027-01-31');
            await ask('Create a quiz about passing');
            assert.equal(await review.getByRole('combobox').inputValue(),'quiz');
            assert.equal(await review.getByLabel('Public question').inputValue(),'passing');
            assert.equal(webCalls.length,1);
            await review.getByRole('button',{name:'Search the web'}).click();
            await page.getByText(/Answer key/).waitFor();
            assert.equal(webCalls[1].format,'quiz');assert.equal(lessons.length,2);
            await page.getByText('Private club cue for the receiver.',{exact:true}).waitFor();
            assert.ok(!JSON.stringify(webCalls).includes('Private club cue'));
            await ask('What have you created?');
            await page.getByTestId('assistant-log').getByText(/Waiting for the next step · Game.*archived results 57/).waitFor();
            assert.equal(await page.getByRole('link',{name:'Review creations'}).getAttribute('href'),'/admin/zev#zev-creations-title');
            await ask('Ψάξε στο διαδίκτυο για μεταφορές');
            await review.getByLabel('Δημόσια ερώτηση').waitFor();
            assert.equal(await review.getByRole('combobox').inputValue(),'');
            await page.evaluate(()=>{window.__zevVisibility(true);window.__zevVisibility(false);});
            assert.equal(await review.count(),0);assert.equal(await source.count(),0);assert.equal(webCalls.length,2);
            assert.equal(await page.getByText('Private club cue for the receiver.',{exact:true}).count(),0);
            await page.getByTestId('assistant-clear').click();
          }
          await page.getByTestId('assistant-input').fill('Financial report 2026-12 and FootVers safety report');
          await page.getByTestId('assistant-send').click();
          const reviewId=await waitForLocal(page,'Αναμονή δικού σου ελέγχου');
          await page.evaluate(()=>{
            window.__zevBatchIds=[];const random=crypto.randomUUID.bind(crypto);
            crypto.randomUUID=()=>{const id=random();window.__zevBatchIds.push(id);return id;};
          });
          await page.getByRole('button',{name:'Εκτέλεση δύο αναφορών',exact:true}).click();
          await page.waitForFunction(()=>window.__zevResponses.length===1);
          await waitForLocal(page,'Το αίτημά σου επεξεργάζεται',reviewId);
          assert.equal(writes.length,1);
          const ids=await page.evaluate(()=>window.__zevBatchIds);assert.equal(ids.length,2);
          const firstId=writes[0].request_id,originalHealthReads=healthReads;assert.equal(firstId,ids[0]);
          if(scenario==='batch-renewal')version++;
          await refreshSession();
          await page.evaluate(()=>window.__zevResponses.splice(0).forEach(resolve=>resolve()));
          if(scenario==='batch-identical-poll'){
            await page.getByTestId('assistant-log').getByText(/Ολοκληρώθηκαν 2 από 2/).waitFor();
            assert.equal(writes.length,2);assert.equal(writes[0].request_id,firstId);
            assert.equal(writes[1].request_id,ids[1]);assert.notEqual(writes[1].request_id,firstId);assert.equal(healthReads,originalHealthReads,'Identical poll remounted ZEV');
          }else{
            await page.evaluate(()=>new Promise(resolve=>setTimeout(resolve,150)));
            assert.equal(writes.length,1,'Renewed session dispatched the second old batch action');
            assert.equal(await page.getByTestId('zev-conversation-batch').count(),0);
            assert.equal(await page.getByTestId('assistant-log').count(),0,'Old receipt entered the new conversation');
            // Renewal creates a fresh immersive owner with its text fallback
            // closed. Reopen explicitly before checking the cleared context.
            await page.getByTestId('zev-mini-panel').waitFor({state:'hidden'});
            assert.equal(await page.getByTestId('catreen-text-fallback').getAttribute('aria-expanded'),'false');
            await page.getByTestId('catreen-text-fallback').click();
            await page.getByTestId('assistant-input').waitFor();
            await page.getByTestId('assistant-input').fill('and previous month');await page.getByTestId('assistant-send').click();
            assert.equal(writes.length,1,'Old finance context survived renewal');
          }
        }else if(scenario==='local-repair'){
          const panel=page.locator('#zev-cycle-panel');
          const job=panel.locator('.job').filter({hasText:'τοπικό μοντέλο του VPS'});
          await job.waitFor();
          const submit=job.getByRole('button',{name:'Εκτέλεση επόμενης εργασίας'});
          assert.ok(await submit.isDisabled());
          assert.equal(repairs.length,0);
          await job.getByRole('checkbox').check();
          assert.ok(await job.evaluate(node=>node.scrollWidth<=node.clientWidth+1),'Repair consent overflow');
          if(process.env.LEFTERIA_UI_ARTIFACTS)
            await job.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/repair-'+viewport.name+'.png',animations:'disabled',timeout:30000});
          await submit.click();
          await panel.getByText('Η προσπάθεια καταγράφηκε.',{exact:true}).waitFor();
          assert.equal(repairs.length,1);
          assert.equal(repairs[0].provider,'local');
          assert.equal(repairs[0].body.consent,true);
          assert.equal(repairs[0].body.id,cycleId);
          assert.equal(repairs[0].body.auto_build,false);
          const creations=page.getByTestId('zev-creations');
          if(!await creations.isVisible())await page.locator('#zev-creations-title').click();
          await creations.getByText('Η αυτόματη έρευνα και βελτίωση εκτελούνται όταν δεν υπάρχει δραστηριότητα χρηστών και υπάρχουν διαθέσιμοι πόροι. Παύουν όταν το σύστημα είναι απασχολημένο και συνεχίζουν αργότερα.',{exact:true}).waitFor();
          await creations.getByText(/Επόμενος έλεγχος διαθεσιμότητας/).waitFor();
          assert.doesNotMatch(await page.getByTestId('zev-control-center').innerText(),/Ollama/i);
          assert.ok(await creations.evaluate(node=>node.scrollWidth<=node.clientWidth+1),'Idle explanation overflow');
          assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
          if(process.env.LEFTERIA_UI_ARTIFACTS)
            await creations.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/idle-creations-'+viewport.name+'.png',animations:'disabled',timeout:30000});
          await page.goto(base+'/admin');
          await page.getByTestId('admin-zev-home').waitFor();
          await page.getByTestId('assistant-input').fill('Τι μπορείς να κάνεις;');
          await page.getByTestId('assistant-send').click();
          const log=page.getByTestId('assistant-log');
          await log.getByText(/Η ιδιωτική συνομιλία έχει ρυθμιστεί/).waitFor();
          const evidence=log.locator('details.evidence');
          // Focus the newly navigated page; keep normal actionability checks.
          await page.bringToFront();
          try{await evidence.locator('summary').click({timeout:30000});}
          catch(error){
            if(process.env.LEFTERIA_UI_ARTIFACTS)
              await page.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/capability-click-failure-'+viewport.name+'.png',animations:'disabled',timeout:30000});
            const geometry=await evidence.locator('summary').evaluate(node=>{
              const rows=[];
              for(let n=node;n&&rows.length<6;n=n.parentElement){
                const r=n.getBoundingClientRect(),s=getComputedStyle(n);
                rows.push({tag:n.tagName,class:n.className,x:r.x,y:r.y,width:r.width,height:r.height,
                  display:s.display,visibility:s.visibility,overflow:s.overflow,scrollTop:n.scrollTop,scrollHeight:n.scrollHeight});
              }
              return rows;
            });
            throw new Error(error.message+'; capability geometry='+JSON.stringify(geometry));
          }
          await evidence.getByText(/Πλήρες τοπικό προφίλ · 9 από 11/).waitFor();
          const status=await evidence.innerText();
          assert.match(status,/Προγραμματισμένη έρευνα μεταδεδομένων · Δεν ενεργοποιείται: Λείπουν απαιτούμενες ρυθμίσεις/);
          assert.match(status,/Μοντέλα εξωτερικού παρόχου · Δεν έχει επιλεγεί/);
          assert.match(status,/Η λειτουργία δεν έχει επαληθευτεί/);
          assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
          assert.ok(await evidence.evaluate(node=>node.scrollWidth<=node.clientWidth+1),'Capability details overflow');
          assert.equal(voiceCalls.length,0);assert.equal(webCalls.length,0);
          assert.equal(repairs.length,1,'Reading capability status dispatched another repair');
          if(process.env.LEFTERIA_UI_ARTIFACTS)
            await page.getByTestId('admin-assistant').screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/capabilities-'+viewport.name+'.png',animations:'disabled',timeout:30000});
          await log.hover({timeout:30000});
          await page.mouse.wheel(0,3000);
          await page.waitForFunction(()=>{
            const node=document.querySelector('[data-testid="assistant-log"]');
            return node&&node.scrollTop+node.clientHeight>=node.scrollHeight-2;
          });
          const reachable=await evidence.locator('p').evaluate(node=>{
            const log=node.closest('[data-testid="assistant-log"]'),clip=log.getBoundingClientRect();
            return ['Προγραμματισμένη έρευνα μεταδεδομένων','Δεν ενεργοποιείται: Λείπουν απαιτούμενες ρυθμίσεις.',
              'Μοντέλα εξωτερικού παρόχου · Δεν έχει επιλεγεί.'].map(text=>{
              const walker=document.createTreeWalker(node,NodeFilter.SHOW_TEXT);
              for(let leaf=walker.nextNode();leaf;leaf=walker.nextNode()){
                const start=leaf.textContent.indexOf(text);if(start<0)continue;
                const range=document.createRange();range.setStart(leaf,start);range.setEnd(leaf,start+text.length);
                const box=range.getBoundingClientRect();
                return {text,visible:box.top>=Math.max(clip.top,0)-1&&box.bottom<=Math.min(clip.bottom,innerHeight)+1};
              }
              return {text,visible:false};
            });
          });
          assert.ok(reachable.every(row=>row.visible),'Capability rows are not reachable: '+JSON.stringify(reachable));
          if(process.env.LEFTERIA_UI_ARTIFACTS)
            await log.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/capabilities-bottom-'+viewport.name+'.png',animations:'disabled',timeout:30000});
        }else if(scenario.startsWith('import-')){
          if(scenario==='import-valid'){
            await page.evaluate(()=>{location.hash='zev-creations-title';});
            const panel=page.getByTestId('zev-creations');
            await panel.getByText('Scan before receiving').waitFor();
            await panel.getByText(/Επαληθευμένες διορθώσεις 4.*Κουίζ.*Αποσύρθηκαν 1/).waitFor();
            await panel.getByRole('heading',{name:'Αναμονή για το επόμενο βήμα · Παιχνίδι'}).waitFor();
            assert.deepEqual(await panel.locator('dl dd').allTextContents(),['9','57','4','2','1']);
            assert.equal(lessons.length,0);
            const lab=panel.getByTestId('zev-lab');
            await lab.locator('summary').click();
            assert.match(await lab.innerText(),/academy[\s\S]*11\/12[\s\S]*4\/8[\s\S]*8\/8/);
            const article=panel.getByTestId('zev-article');
            await article.locator('summary').click();
            assert.equal(news.length,0);
            const copy=article.getByRole('button',{name:'Αποθήκευση ιδιωτικού άρθρου'});
            assert.ok(await copy.isDisabled());
            await article.getByRole('combobox').selectOption('lefteria_fc_academy');
            await copy.click();
            await article.getByText('Το άρθρο αποθηκεύτηκε ως ιδιωτικό πρόχειρο.').waitFor();
            assert.equal(news.length,1);
            await article.locator('summary').click();
            await panel.locator('article').first().locator('summary').click();
            assert.equal(await panel.locator('a[download]').getAttribute('download'),'zev-'+cycleId+'.patch');
            assert.ok(await panel.evaluate(node=>node.scrollWidth<=node.clientWidth+1),'Creations overflow');
            if(process.env.LEFTERIA_UI_ARTIFACTS)
              await panel.screenshot({path:process.env.LEFTERIA_UI_ARTIFACTS+'/creations-'+viewport.name+'.png'});
            await panel.locator('article').filter({hasText:'Scan before receiving'}).getByRole('button',{name:'Αποθήκευση κοινού προσχεδίου'}).click();
            await panel.getByText('Έλεγχος στη βιβλιοθήκη').waitFor();
            assert.equal(lessons.length,1);assert.equal(lessons[0].source_url,'https://example.org/scanning');
            // Canonical boards do not poll. A manual read preserves rows and the confirmed result.
            phase='backoff';
            const beforeManual=creationReads;
            await page.clock.fastForward(31000);
            assert.equal(creationReads,beforeManual,'Creation board refetched without a user request');
            await page.evaluate(()=>{window.__holdCreation=true;});
            await panel.getByRole('button',{name:'Ανανέωση',exact:true}).click();
            await page.waitForFunction(()=>window.__zevResponses.length===1);
            assert.equal(await panel.locator('article').count(),3);
            assert.equal(await panel.getByText('Έλεγχος στη βιβλιοθήκη').count(),1);
            await page.evaluate(()=>window.__zevResponses.splice(0).forEach(resolve=>resolve()));
            await panel.getByRole('heading',{name:'Αναμονή πριν από νέα προσπάθεια · Παιχνίδι'}).waitFor();
            assert.equal(await panel.locator('article details[open]').count(),1);
            assert.equal(await lab.getAttribute('open'),'');
            phase='researching';
            await panel.getByRole('button',{name:'Ανανέωση',exact:true}).click();
            await panel.getByRole('heading',{name:'Αναζήτηση δημόσιων πηγών · Παιχνίδι'}).waitFor();
            assert.equal(await panel.getByText(/Αποθηκεύτηκε προσχέδιο/).count(),1);
            const beforeHide=creationReads;
            await page.evaluate(()=>window.__zevVisibility(true));
            assert.equal(await panel.locator('article').count(),0);
            await page.clock.fastForward(31000);
            assert.equal(creationReads,beforeHide,'Hidden panel polled the creation feed');
            await page.evaluate(()=>window.__zevVisibility(false));
            await panel.getByText('Scan before receiving').waitFor();
            assert.equal(await panel.getByText('Έλεγχος στη βιβλιοθήκη').count(),1);
            await page.locator('#zev-creations-title').click();
            await panel.waitFor({state:'detached'});
            const beforeClose=creationReads;
            await page.clock.fastForward(31000);
            assert.equal(creationReads,beforeClose,'Unmounted creation panel kept polling');
            assert.equal(lessons.length,1);
          }
          const content=scenario==='import-wrong-binding'?envelope.replace(cycleId,'44444444-2222-4333-8444-555555555555'):envelope;
          await page.locator('#zev-cycle-panel input[type="file"]').setInputFiles({name:'synthetic-build.json',mimeType:'application/json',buffer:Buffer.from(content)});
          await page.waitForFunction(()=>window.__zevFiles.length===1);
          if(scenario==='import-renewal'){version++;await refreshSession();}
          if(scenario==='import-unmount'){
            await page.locator('a[href="/admin"]').first().click();await page.waitForURL(base+'/admin');
          }
          if(scenario==='import-hide-show'){
            await page.evaluate(()=>{window.__zevVisibility(true);window.__zevVisibility(false);});
            await page.locator('#zev-cycle-panel input[type="file"]').waitFor();
          }
          if(scenario==='import-disabled'){
            importsEnabled=false;
            const stop=page.getByRole('button',{name:'Διακοπή αναμονής',exact:true});
            if(await stop.count())await stop.click();else await page.getByRole('button',{name:'Ανανέωση ουράς',exact:true}).click();
            await page.getByText('Η εισαγωγή αναφορών είναι απενεργοποιημένη στον host',{exact:true}).waitFor();
          }
          if(scenario==='import-overlap'){
            // A second queued change event must not start another asynchronous read.
            await page.locator('#zev-cycle-panel input[type="file"]').evaluate(input=>{
              const transfer=new DataTransfer();transfer.items.add(new File(['{}'],'second.json',{type:'application/json'}));
              input.files=transfer.files;input.dispatchEvent(new Event('change',{bubbles:true}));
            });
            assert.equal(await page.evaluate(()=>window.__zevFiles.length),1,'Overlapping import started another file read');
          }
          await page.evaluate(()=>window.__zevFiles.splice(0).reverse().forEach(resolve=>resolve()));
          if(scenario==='import-valid'||scenario==='import-overlap'){
            await page.getByText('Η υπογεγραμμένη αναφορά έγινε δεκτή. Δεν αποτελεί έγκριση release.',{exact:true}).waitFor();
            assert.equal(buildWrites.length,1);
          }else{
            await page.evaluate(()=>new Promise(resolve=>setTimeout(resolve,150)));
            assert.equal(buildWrites.length,0,'Obsolete or mismatched file import issued a POST');
          }
        }else if(scenario.startsWith('late-')){
          await page.waitForFunction(()=>window.__zevResponses.length===1);
          version++;await refreshSession();const readsAfterRenewal=authReads;
          await page.evaluate(()=>window.__zevResponses.splice(0).forEach(resolve=>resolve()));
          await page.evaluate(()=>new Promise(resolve=>setTimeout(resolve,150)));
          assert.equal(authReads,readsAfterRenewal,'Old denial rechecked the newer session');
          assert.equal(new URL(page.url()).pathname,'/admin/zev/settings','Old denial invalidated the newer session');
          assert.equal(await page.getByTestId('zev-control-center').count(),1);
        }else{
          role='editor';await refreshSession();
          await page.getByRole('heading',{name:'Δεν έχεις πρόσβαση στο ZÆVROX',exact:true}).waitFor();
          assert.equal(await page.getByTestId('zev-control-center').count(),0);
          await page.goto(base+'/admin');
          await page.getByTestId('admin-assistant').waitFor();
          assert.equal(await page.getByTestId('zev-voice-panel').count(),0);
          assert.equal(await page.getByTestId('admin-zev-entry').count(),0);
          assert.equal(await page.getByTestId('catreen-host').count(),0);
        }
        assert.deepEqual(errors,[],'Unexpected browser exception');
        assert.deepEqual(consoleErrors,[],'Unexpected console error');
        assert.deepEqual(unexpectedWrites,[],'Unexpected fixture write');
        results.push({viewport:viewport.name,scenario,actions:writes.length,buildImports:buildWrites.length,expectedResourceErrors,
          ...(scenario==='local-repair'?{resourceFailures,idlePolicyExplained:true,noOllamaLabel:true,
            capabilitiesConfiguredOnly:true,capabilityReadHasNoModelCall:true,capabilityRowsReachable:true}:{}),status:'passed'});
      }finally{await context.close();}
    }
  }
  assert.equal(results.length,onlyScenario===null?30:2,'Incomplete ZEV lifecycle coverage');
  return results;
}
