/**
 * Coaching cockpit acceptance through the real /app route and auth controller.
 * API replies are explicit disposable fixtures, never live credentials or data.
 * Like player-school-3d-browser-check, the caller owns the isolated browser and
 * Vite server. This helper changes no product source or browser render options.
 */
import assert from 'node:assert/strict';
import {mkdir, writeFile} from 'node:fs/promises';
import path from 'node:path';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';
import {achievementDefinitions} from '../src/lib/mobile/matchday.ts';
import {educationalCatalog} from '../src/lib/mobile/training-achievements.ts';

const uuid=n=>'44444444-4444-4444-8444-'+String(n).padStart(12,'0');
const scenario={rule_version:1,width:2400,height:1600,tick_limit:40,move_speed:50,
  pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:6,
  actors:[{id:6,attacker:true,start:{x:400,y:800}},
    {id:7,attacker:true,start:{x:1500,y:350}},
    {id:10,attacker:true,start:{x:1500,y:1300}},
    {id:4,attacker:false,start:{x:950,y:800}},
    {id:5,attacker:false,start:{x:1800,y:800}}]};
const viewports=[
  {name:'desktop',width:1600,height:1000,touch:false},
  {name:'desktop-1440',width:1440,height:1000,touch:false},
  {name:'phone',width:390,height:844,touch:true},
  {name:'landscape',width:844,height:390,touch:true}
];

export async function verifyFootballIqCoaching(browser,base,artifacts){
  const origin=new URL(base).origin;
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(origin).hostname),
    'Coaching verification is restricted to an isolated loopback app');
  await mkdir(artifacts,{recursive:true});
  const report={kind:'actual-app-synthetic-coaching-api',route:'/app?tab=traininghub',
    checks:[],failures:[],contexts:[],screenshots:[]};
  // Observe the browser before any app navigation or fullscreen interaction.
  // This is a capability diagnostic, never a replacement for the real HUD test.
  const probeContext=await browser.newContext({viewport:{width:390,height:844},isMobile:true,hasTouch:true});
  try{
    const probe=await probeContext.newPage();
    report.initialTouchCapability=await probe.evaluate(()=>({coarse:matchMedia('(pointer: coarse)').matches,
      fine:matchMedia('(pointer: fine)').matches,maxTouchPoints:navigator.maxTouchPoints}));
    console.log('Coaching initial touch capability: '+JSON.stringify(report.initialTouchCapability));
  }finally{await probeContext.close();}

  async function createApp(viewport,{blockScene=false,intercepted=false,role='player'}={}){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},
      isMobile:viewport.touch,hasTouch:viewport.touch,deviceScaleFactor:1,
      locale:'el-GR',timezoneId:'Asia/Nicosia',colorScheme:'dark',reducedMotion:'reduce'});
    const definition=structuredClone(scenario);
    if(intercepted)definition.actors.find(a=>a.id===10).start={x:1500,y:800};
    const state={role,completed:false,starts:0,run:null,submissions:[],requests:[],
      errors:[],consoleErrors:[],httpFailures:[],unhandled:[],blockedImports:0,inputSnapshots:[]};
    const currentTime=Date.now();
    const token='synthetic-coaching-'+role;
    const identity={id:uuid(1),phone:'+35700000000',role,name:'Alex',platform:'Web/PWA',
      created_at:'2026-09-01T08:00:00Z',last_login:new Date(currentTime).toISOString(),
      available_roles:[role],current_role_available:true,avatar_url:null,team_id:null,
      academy_group_ids:[],linked_player_ids:[]};
    const currentUnit=()=>({status:'released',assignment_id:uuid(3),unit_version_id:uuid(4),unit_number:3,
      released_at:'2026-12-14T08:00:00Z',locale:'el',objective:'Βρες τον χώρο και δώσε τη σωστή πάσα.',estimated_minutes:8,
      lesson:{title:'Βλέπω, σκέφτομαι, πασάρω',body:'Κοίτα γύρω σου πριν δεχτείς την μπάλα.\n\nΆνοιξε το σώμα σου και βρες τον ελεύθερο συμπαίκτη.',revision_id:uuid(5)},
      lesson_completed_at:state.completed?new Date(currentTime).toISOString():null,assessment:null,
      clock:{practice_at:'2026-12-14T08:00:00Z',quiz_at:'2026-12-18T08:00:00Z',next_at:'2026-12-21T08:00:00Z',quiz_ready:false,next_ready:false}});
    await context.addInitScript(({token,role})=>{
      localStorage.setItem('mobile_token',token);
      localStorage.setItem('mobile_available_roles',JSON.stringify([role]));
    },{token,role});
    await context.route('**/*',async route=>{
      const request=route.request(),url=new URL(request.url()),endpoint=url.pathname;
      const send=(status,body)=>route.fulfill({status,contentType:'application/json',
        headers:{'Cache-Control':'private, no-store'},body:JSON.stringify(body)});
      if(url.origin!==origin)return route.abort();
      if(blockScene&&/\/football-iq-scene(?:\.ts|-[^/]+\.js)$/.test(endpoint)){
        state.blockedImports++;return route.abort('failed');
      }
      if(endpoint==='/api/public/site')return send(200,{organization_id:'lefteria_fc_academy',
        club:{organization_id:'lefteria_fc_academy',name:'ΛΕΥΤΕΡΙΑ FC ACADEMY',logo_url:'/mobile/club-logo.png'}});
      if(!endpoint.startsWith('/api/mobile/'))return route.continue();
      state.requests.push({method:request.method(),endpoint});
      if(request.headers().authorization!=='Bearer '+token)return send(401,{code:'invalid_bearer'});
      if(endpoint==='/api/mobile/auth/me'&&request.method()==='GET')return send(200,identity);
      if(endpoint==='/api/mobile/app/notifications/unread-summary')return send(200,{unread_count:0,
        announcements:{enabled:true,unread_count:0},group_messages:{enabled:true,unread_count:0},private_messages:{enabled:false,unread_count:0}});
      if(endpoint==='/api/mobile/polls')return send(200,[]);
      if(endpoint==='/api/mobile/family')return send(200,{children:[]});
      if(endpoint==='/api/mobile/profile/matchday-awards')return send(200,{offset:0,has_more:false,items:[],attendance_achievements:[],celebrations:[],
        collection:Object.entries(achievementDefinitions).map(([code,item])=>({organization_id:'lefteria_fc_academy',player_id:uuid(1),player_name:'Alex',
          code,target:item.target,progress:0,earned:false,match_evidence:null})),
        verified_statistics:[{organization_id:'lefteria_fc_academy',player_id:uuid(1),player_name:'Alex',
          statistics:{verified_matches:0,appearances:0,minutes_played:0,goals:0,assists:0,first_match_date:null,last_match_date:null}}]});
      if(endpoint==='/api/mobile/hub/training-enrollment')return send(200,{status:'enrolled',created:false,learner_id:uuid(2),
        started_at:'2026-09-01T08:00:00Z',policy_version:1,age_band:'U12',verified_position:'all',classification_changed:false,
        classrooms:[{topic:'passing',locale:'el',reviewed_lessons:6}]});
      if(endpoint==='/api/mobile/hub/training-achievements')return send(200,{status:'available',catalog_version:1,
        items:educationalCatalog.map(item=>({code:item.code,target:item.target,progress:0,earned:false}))});
      if(endpoint==='/api/mobile/hub/training-achievements/celebrations')return send(200,{status:'available',catalog_version:1,pending:[]});
      if(endpoint==='/api/mobile/hub/football-iq/passing/recommendation')return send(200,{status:'current_unit_first',policy_version:1});
      if(endpoint==='/api/mobile/hub/football-iq/passing/cohort-demand')return send(200,{status:'unavailable'});
      if(endpoint==='/api/mobile/hub/football-iq/passing/history')return send(200,{status:'available',window_days:30,sample_limit:100,samples:[]});
      if(endpoint==='/api/mobile/hub/training-delivery'&&request.method()==='POST'){
        const body=request.postDataJSON();
        if(body.operation==='read_auto_release')return send(200,{status:'auto_release_preferences',available:false,enabled:false});
        if(body.operation==='complete'){
          assert.deepEqual(body,{operation:'complete',assignment_id:uuid(3),unit_version_id:uuid(4)});state.completed=true;
        }
        if(['read','complete'].includes(body.operation))return send(200,currentUnit());
      }
      if(endpoint==='/api/mobile/hub/football-iq/passing'&&request.method()==='POST'){
        const body=request.postDataJSON();
        assert.equal(body.assignment_id,uuid(3));assert.equal(body.unit_version_id,uuid(4));
        if(body.operation==='start'){
          assert.equal(state.completed,true,'Practice follows explicit lesson completion');
          assert.deepEqual(Object.keys(body).sort(),['assignment_id','operation','request_id','unit_version_id']);
          state.starts++;
          state.run={status:'issued',run_id:uuid(40+state.starts),scenario_version_id:uuid(41),fingerprint:'a'.repeat(64),
            definition,title:'Βρες την ελεύθερη πάσα',objective:'Κοίτα γύρω σου. Βρες χώρο. Διάλεξε συμπαίκτη.',
            issued_at:new Date(Date.now()-1000).toISOString(),expires_at:new Date(Date.now()+600000).toISOString()};
          return send(200,state.run);
        }
        assert.deepEqual(body,{operation:'read',assignment_id:uuid(3),unit_version_id:uuid(4),run_id:state.run?.run_id});
        return send(200,state.run);
      }
      if(endpoint==='/api/mobile/hub/football-iq/passing/submit'&&request.method()==='POST'){
        const body=request.postDataJSON();
        assert.deepEqual(Object.keys(body).sort(),['assignment_id','commands','run_id','unit_version_id']);
        assert.equal(body.assignment_id,uuid(3));assert.equal(body.unit_version_id,uuid(4));assert.equal(body.run_id,state.run?.run_id);
        state.submissions.push(body);const replay=replayPassing(definition,body.commands);assert.equal(replay.finished,true);
        const evidence=replay.evidence;
        return send(200,{status:'completed',run_id:state.run.run_id,rule_version:1,ticks:body.commands.length,
          opportunities:evidence.length,received:evidence.filter(e=>e.outcome==='received').length,
          intercepted:evidence.filter(e=>e.outcome==='intercepted').length,
          decision_points:evidence.reduce((sum,e)=>sum+e.decision_points,0)+(state.submissions.length===1?1:0),
          execution_points:evidence.reduce((sum,e)=>sum+e.execution_points,0),completed_at:new Date().toISOString()});
      }
      state.unhandled.push({method:request.method(),endpoint});return send(503,{code:'isolated_fixture_unavailable'});
    });
    const page=await context.newPage();
    state.browserInput=await page.evaluate(()=>({coarse:matchMedia('(pointer: coarse)').matches,
      fine:matchMedia('(pointer: fine)').matches,anyCoarse:matchMedia('(any-pointer: coarse)').matches,
      maxTouchPoints:navigator.maxTouchPoints,width:innerWidth,height:innerHeight}));
    console.log('Coaching browser input '+viewport.name+': '+JSON.stringify(state.browserInput));
    page.setDefaultTimeout(15000);page.setDefaultNavigationTimeout(30000);
    page.on('pageerror',error=>state.errors.push(error.message));
    page.on('console',message=>{if(message.type()==='error')state.consoleErrors.push(message.text());});
    page.on('response',response=>{if(response.status()>=400)state.httpFailures.push({status:response.status(),endpoint:new URL(response.url()).pathname});});
    await page.goto(origin+'/app?tab=traininghub',{waitUntil:'networkidle'});
    await page.getByTestId('training-weekly-learning').waitFor({state:'visible',timeout:30000});
    await page.evaluate(()=>document.fonts.ready);
    await page.getByRole('button',{name:'Ολοκλήρωσα το μάθημα',exact:true}).click();
    await page.getByTestId('training-football-iq-start').click();
    await page.getByTestId('football-iq-pitch').waitFor();
    await page.waitForFunction(()=>['ready','fallback'].includes(document.querySelector('[data-testid="football-iq-scene"]')?.dataset.renderer));
    const app={page,context,state,definition,viewport};
    await inputSnapshot(app,'ready');
    return app;
  }

  async function inputSnapshot(app,label){
    const snapshot=await app.page.evaluate(()=>({
      coarse:matchMedia('(pointer: coarse)').matches,fine:matchMedia('(pointer: fine)').matches,
      anyCoarse:matchMedia('(any-pointer: coarse)').matches,maxTouchPoints:navigator.maxTouchPoints,
      inputMode:document.querySelector('[data-testid="football-iq-pitch"]')?.getAttribute('data-input-mode'),
      sticks:document.querySelectorAll('[data-testid="football-iq-stick"]').length,
      learningStage:document.querySelector('[data-testid="football-iq-learning-stage"]')?.getAttribute('data-stage'),
      currentSteps:Array.from(document.querySelectorAll('[data-testid="football-iq-learning-stage"] [aria-current="step"]'),node=>node.textContent?.trim()),
      width:innerWidth,height:innerHeight,fullscreen:!!document.fullscreenElement,
      tick:Number(document.querySelector('[data-testid="football-iq-pitch"]')?.getAttribute('data-tick'))
    }));
    app.state.inputSnapshots.push({label,expectedTouch:app.viewport.touch,...snapshot});
    console.log('Coaching input '+app.viewport.name+'/'+label+': '+JSON.stringify(snapshot));
    return snapshot;
  }
  async function screenshot(app,name,{preserveScroll=false}={}){
    const file=path.join(artifacts,'football-iq-coach-'+name+'.png');
    await inputSnapshot(app,'before-capture-'+name);
    const detail=app.viewport.touch&&/feedback|diagram|interception|fallback/.test(name);
    const anchor=app.page.getByTestId(detail?'football-iq-coach-panel':'football-iq-pitch');
    if(!preserveScroll)await anchor.evaluate(node=>window.scrollTo({top:window.scrollY+node.getBoundingClientRect().top-88,behavior:'instant'}));
    // Let the same verified DOM state paint after scroll and reactive updates.
    await app.page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
    // Capture the actual viewport. A tall element capture places fixed app
    // navigation across the middle of an image that no user can see at once.
    await app.page.screenshot({path:file,fullPage:false,animations:'allow'});
    await inputSnapshot(app,'after-capture-'+name);
    report.screenshots.push(file);
  }
  async function geometry(app){
    const result=await app.page.evaluate(()=>{
      const rect=selector=>{
        const b=document.querySelector(selector)?.getBoundingClientRect();
        return b?{x:b.x,y:b.y,width:b.width,height:b.height,right:b.right}:null;
      };
      return {viewport:innerWidth,documentWidth:document.documentElement.scrollWidth,
        pitch:rect('[data-testid="football-iq-pitch"]'),scene:rect('[data-testid="football-iq-scene"]'),
        panel:rect('[data-testid="football-iq-coach-panel"]')};
    });
    assert.ok(result.documentWidth<=result.viewport,'No horizontal overflow: '+JSON.stringify(result));
    assert.ok(result.scene?.width>=Math.min(280,result.viewport-50),'Scene retains usable width');
    assert.ok(result.panel?.right<=result.viewport+1,'Coach panel fits viewport');
    const sideBySide=result.panel.x>=result.scene.right-1;
    if(sideBySide)assert.ok(result.scene.width>=720,'A side coaching rail must retain a 720px scene');
    return {...result,sideBySide};
  }
  async function click(app,locator){
    // The real fixed app header can cover a scrolled target. Place it in the
    // middle of the viewport, then send native mouse/touch-compatible input.
    await locator.evaluate(node=>node.scrollIntoView({block:'center',behavior:'instant'}));
    await locator.click();
  }
  const tick=app=>app.page.getByTestId('football-iq-pitch').getAttribute('data-tick').then(Number);
  async function learningStage(app,expected){
    await inputSnapshot(app,'before-stage-'+expected);
    await app.page.waitForFunction(stage=>document.querySelector('[data-testid="football-iq-learning-stage"]')?.getAttribute('data-stage')===stage,expected);
    const steps=app.page.getByTestId('football-iq-learning-stage');
    assert.equal(await steps.getAttribute('data-stage'),expected,'Teaching stage matches the visible feedback state');
    const current=steps.locator('[aria-current="step"]');
    assert.equal(await current.count(),1,'Exactly one learning stage is current');
    const labels={observe:'Παρατήρησε',choose:'Επίλεξε',reflect:'Κατανόησε'};
    assert.ok((await current.textContent()).includes(labels[expected]),'The current stage label matches its meaning');
    await inputSnapshot(app,'verified-stage-'+expected);
  }
  async function hints(app){
    const panel=app.page.getByTestId('football-iq-coach-panel');
    assert.equal(await panel.getAttribute('data-hint-level'),'0');
    assert.equal(await app.page.getByTestId('football-iq-coach-feedback').count(),0,'No invented pass feedback at start');
    const before=await tick(app),starts=app.state.starts,submissions=app.state.submissions.length;
    for(let level=1;level<=3;level++){
      await click(app,app.page.getByTestId('football-iq-coach-hint'));
      assert.equal(await panel.getAttribute('data-hint-level'),String(level));
      assert.equal(await app.page.getByTestId('football-iq-coach-hint-level').getAttribute('data-level'),String(level));
      assert.equal(await tick(app),before,'Help never advances simulation ticks');
    }
    await click(app,app.page.getByRole('button',{name:'Κλείσιμο υπόδειξης',exact:true}));
    assert.equal(await panel.getAttribute('data-hint-level'),'0');
    assert.equal(await app.page.getByTestId('football-iq-coach-hint').evaluate(node=>node===document.activeElement),true,
      'Closing the removed hint restores keyboard focus to its trigger');
    assert.equal(app.state.starts,starts,'Help never issues an attempt');
    assert.equal(app.state.submissions.length,submissions,'Help never submits progress');
  }
  async function pass(app,id){
    const details=app.page.getByTestId('football-iq-assisted-controls');
    if(await details.getAttribute('open')===null)await click(app,details.locator('summary'));
    await click(app,app.page.getByRole('button',{name:'Πάσα στον παίκτη '+id,exact:true}));
    await app.page.getByTestId('football-iq-coach-feedback').waitFor({state:'visible'});
    await learningStage(app,'reflect');
    const text=await app.page.getByTestId('football-iq-coach-feedback').textContent();
    assert.match(text,new RegExp('#?'+id),'Feedback names the actual receiver');
    assert.equal(app.state.submissions.length,0,'Immediate coaching is not recorded-score confirmation');
    assert.equal(await app.page.getByTestId('football-iq-review-open').count(),0,'Receipt still gates stored analysis');
    return text;
  }
  async function pauseAndFullscreen(app){
    await inputSnapshot(app,'before-fullscreen');
    const button=app.page.getByTestId('football-iq-toggle-pause');
    const before=await tick(app);
    await click(app,button);
    assert.equal(await app.page.getByTestId('football-iq-pitch').getAttribute('data-paused'),'true');
    await new Promise(resolve=>setTimeout(resolve,220));
    assert.equal(await tick(app),before);
    await click(app,button);
    await click(app,app.page.getByTestId('football-iq-fullscreen'));
    assert.equal(await app.page.getByTestId('football-iq-pitch').getAttribute('aria-modal'),'true');
    await app.page.keyboard.press('Escape');
    await app.page.waitForFunction(()=>document.querySelector('[data-testid="football-iq-pitch"]')?.getAttribute('aria-modal')!=='true');
    assert.equal(await tick(app),before,'Pause/fullscreen do not invent commands');
    await inputSnapshot(app,'after-fullscreen');
  }
  async function continuePractice(app){
    const before=await tick(app),starts=app.state.starts,submissions=app.state.submissions.length;
    await click(app,app.page.getByRole('button',{name:'Συνέχισε την άσκηση',exact:false}));
    assert.equal(await app.page.getByTestId('football-iq-coach-feedback').count(),0,'Continue dismisses only the last-pass explanation');
    await learningStage(app,'choose');
    assert.equal(await tick(app),before,'Continue does not advance the simulation');
    assert.equal(app.state.starts,starts,'Continue does not issue another attempt');
    assert.equal(app.state.submissions.length,submissions,'Continue never submits progress');
    const visible=await app.page.getByTestId('football-iq-field').evaluate(node=>{
      const b=node.getBoundingClientRect();return {focused:document.activeElement===node,
        visibleHeight:Math.max(0,Math.min(innerHeight,b.bottom)-Math.max(0,b.top))};
    });
    assert.equal(visible.focused,true,'Continue focuses the real game');
    assert.ok(visible.visibleHeight>=150,'Continue scrolls the game back into view');
  }
  async function decisionDiagram(app,id){
    const diagram=app.page.getByTestId('football-iq-coach-diagram');
    const before=await tick(app),starts=app.state.starts,submissions=app.state.submissions.length;
    assert.equal(await diagram.getAttribute('open'),null,'Decision drawing is optional');
    await click(app,diagram.locator('summary'));
    const line=app.page.getByTestId('football-iq-coach-pass-line');
    // A horizontal SVG line has a zero-height geometry box despite its visible
    // stroke. Verify the drawing's visibility and the exact line coordinates.
    await diagram.locator('svg').waitFor({state:'visible'});
    const from=app.definition.actors.find(actor=>actor.id===app.definition.initial_carrier).start;
    const to=app.definition.actors.find(actor=>actor.id===id).start;
    for(const [attribute,value] of Object.entries({x1:from.x,y1:from.y,x2:to.x,y2:to.y}))
      assert.equal(Number(await line.getAttribute(attribute)),value,'Diagram preserves decision-time '+attribute);
    assert.match(await diagram.textContent(),/ΣΤΙΓΜΗ ΤΗΣ ΕΠΙΛΟΓΗΣ/,'Diagram distinguishes the earlier decision from current play');
    const outcome=await app.page.getByTestId('football-iq-coach-feedback').getAttribute('data-outcome');
    assert.ok(['received','intercepted'].includes(outcome),'Diagram belongs to a completed pass');
    await screenshot(app,app.viewport.name+'-'+outcome+'-diagram');
    await click(app,diagram.locator('summary'));
    assert.equal(await diagram.getAttribute('open'),null);
    assert.equal(await tick(app),before,'Opening and closing the diagram does not move the ball');
    assert.equal(app.state.starts,starts,'Diagram never starts an attempt');
    assert.equal(app.state.submissions.length,submissions,'Diagram never submits progress');
  }
  async function movement(app){
    const before=await tick(app),pitch=app.page.getByTestId('football-iq-pitch');
    const input=await inputSnapshot(app,'before-movement');
    assert.equal(input.coarse,app.viewport.touch,'The isolated browser reports the requested pointer capability: '+JSON.stringify(input));
    assert.equal(input.inputMode,app.viewport.touch?'touch':'keyboard-mouse','Game input mode follows the real pointer capability');
    if(app.viewport.touch){
      const stick=app.page.getByTestId('football-iq-stick');
      await stick.evaluate(node=>node.scrollIntoView({block:'center',behavior:'instant'}));
      const box=await stick.boundingBox();assert.ok(box);
      const session=await app.context.newCDPSession(app.page);
      const point={id:1,x:box.x+box.width*.5,y:box.y+box.height*.5,radiusX:2,radiusY:2,force:1};
      await session.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[point]});
      await session.send('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:[{...point,x:box.x+box.width*.8}]});
      assert.equal(await pitch.getAttribute('data-held'),'stick','Real captured touch controls the player');
      await session.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
      await session.detach();
    }else{
      await app.page.getByTestId('football-iq-field').focus();
      await app.page.keyboard.down('d');
      assert.equal(await pitch.getAttribute('data-held'),'keyboard','Keyboard controls the real pitch');
      await app.page.keyboard.up('d');
    }
    assert.ok(await tick(app)>before,'Genuine movement input advances the same canonical simulation');
    assert.equal(await pitch.getAttribute('data-held'),'none','Release clears held input');
    const stopped=await tick(app);
    await new Promise(resolve=>setTimeout(resolve,220));
    assert.equal(await tick(app),stopped,'Released input does not keep moving during coaching');
    if(app.viewport.touch){
      const reachable=await app.page.evaluate(()=>['football-iq-stick','football-iq-target-next','football-iq-pass'].map(id=>{
        const node=document.querySelector('[data-testid="'+id+'"]'),box=node?.getBoundingClientRect();
        const hit=box?document.elementFromPoint(box.x+box.width/2,box.y+box.height/2):null;
        return {id,reachable:!!node&&!!hit&&node.contains(hit)};
      }));
      assert.ok(reachable.every(control=>control.reachable),'Scrolled touch controls receive real input: '+JSON.stringify(reachable));
      await screenshot(app,app.viewport.name+'-controls',{preserveScroll:true});
    }
  }
  async function receiptGating(app){
    await app.page.getByRole('heading',{name:'Η άσκηση ολοκληρώθηκε',exact:true}).waitFor();
    await click(app,app.page.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος',exact:true}));
    await app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}).waitFor();
    assert.equal(await app.page.getByTestId('football-iq-review-open').count(),0,'Mismatched fixture receipt must be rejected');
    await click(app,app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}));
    await app.page.getByTestId('football-iq-review-open').waitFor();
    assert.equal(app.state.submissions.length,2);
    assert.deepEqual(app.state.submissions[0],app.state.submissions[1],'Submission retry preserves exact commands and attempt');
    await click(app,app.page.getByTestId('football-iq-review-open'));
    await app.page.getByTestId('football-iq-review').waitFor();
  }
  // Receipt-gated review remains the same verified attempt. Check real browser
  // controls, both render modes, frame seeking, speed and resource teardown.
  async function reviewControls(app,expectFallback=false){
    const review=app.page.getByTestId('football-iq-review');
    const before={starts:app.state.starts,submissions:structuredClone(app.state.submissions)};
    const verified=replayPassing(app.definition,before.submissions.at(-1).commands);
    const received=verified.evidence.filter(e=>e.outcome==='received').length;
    const intercepted=verified.evidence.filter(e=>e.outcome==='intercepted').length;
    const open=verified.evidence.filter(e=>e.lane_clear).length;
    const summary=review.getByTestId('football-iq-review-summary');
    assert.deepEqual(await summary.locator('dd').allTextContents(),
      [received+' / '+verified.evidence.length,String(intercepted),open+' / '+verified.evidence.length]);
    assert.equal(await review.getByRole('button',{name:'Τακτικό διάγραμμα',exact:true}).getAttribute('aria-pressed'),'true');
    const speed=review.getByTestId('football-iq-review-speed');
    await speed.selectOption({label:'0.25×'});
    assert.equal(await speed.inputValue(),'0.25');
    const timeline=review.getByRole('slider');
    assert.equal(await timeline.inputValue(),'0');
    await click(app,review.getByRole('button',{name:'Επόμενο καρέ',exact:true}));
    assert.equal(await timeline.inputValue(),'1');
    await click(app,review.getByTestId('football-iq-review-scene-open'));
    const scene=review.getByTestId('football-iq-scene');
    await scene.waitFor({state:'visible'});
    await app.page.waitForFunction(()=>['ready','fallback'].includes(
      document.querySelector('[data-testid="football-iq-review"] [data-testid="football-iq-scene"]')?.dataset.renderer));
    assert.equal(await scene.getAttribute('data-renderer'),expectFallback?'fallback':'ready');
    assert.equal(await timeline.inputValue(),'1','Changing renderer preserves the exact selected frame');
    if(!expectFallback){
      await click(app,scene.getByTestId('football-iq-camera-tactical'));
      assert.equal(await scene.getAttribute('data-camera'),'tactical');
      await click(app,scene.getByTestId('football-iq-camera-player'));
      assert.equal(await scene.getAttribute('data-camera'),'player');
    }else{
      assert.equal(await scene.getByTestId('football-iq-camera-player').isDisabled(),true);
    }
    await click(app,review.getByRole('button',{name:'Προηγούμενο καρέ',exact:true}));
    assert.equal(await timeline.inputValue(),'0');
    await click(app,review.getByRole('button',{name:'Τακτικό διάγραμμα',exact:true}));
    assert.equal(await scene.count(),0,'Leaving 3D removes the replay scene');
    assert.equal(await timeline.inputValue(),'0');
    assert.equal(await speed.inputValue(),'0.25','Switching views preserves the speed');
    await speed.selectOption({label:'1×'});
    assert.equal(await speed.inputValue(),'1');
    assert.equal(app.state.starts,before.starts);
    assert.deepEqual(app.state.submissions,before.submissions,'Replay controls never resubmit or mutate the run');
  }
  async function runCase(name,viewport,options,exercise){
    let app;
    try{
      console.log('Coaching cockpit starting: '+name);
      app=await createApp(viewport,options);
      await exercise(app);
      assert.deepEqual(app.state.unhandled,[],'Every private request has an explicit fixture');
      assert.deepEqual(app.state.errors,[],'No unhandled browser exceptions');
      assert.deepEqual(app.state.httpFailures,[],'No unexpected HTTP failure');
      const unexpected=app.state.consoleErrors.filter(error=>!(options.blockScene&&error==='Failed to load resource: net::ERR_FAILED'));
      assert.deepEqual(unexpected,[],'No unexpected browser console error');
      report.checks.push(name);console.log('Coaching cockpit passed: '+name);
    }catch(error){
      if(app)await screenshot(app,name+'-failure').catch(()=>{});
      report.failures.push({name,error:error.stack??String(error)});
      console.error('Coaching cockpit failed: '+name+' — '+error.message);
    }finally{
      if(app){report.contexts.push({name,...app.state});await app.context.close();}
      await writeFile(path.join(artifacts,'football-iq-coach-report.json'),JSON.stringify(report,null,2)+'\n');
    }
  }

  for(const viewport of viewports)await runCase(viewport.name,viewport,{},async app=>{
    assert.equal(await app.page.getByTestId('football-iq-scene').getAttribute('data-renderer'),'ready','Real 3D renderer loads');
    app.state.geometry=await geometry(app);
    await learningStage(app,'observe');
    await screenshot(app,viewport.name+'-initial');
    await hints(app);
    await pauseAndFullscreen(app);
    const feedback=await pass(app,10);
    assert.match(feedback,/έφτασε|ολοκληρώθηκε|Σωστή/,'Received pass gets constructive success feedback');
    app.state.feedback=feedback;
    await screenshot(app,viewport.name+'-feedback');
    await decisionDiagram(app,10);
    app.state.geometryAfter=await geometry(app);
    await continuePractice(app);
    await movement(app);
  });
  await runCase('interception-and-receipt',viewports[0],{intercepted:true},async app=>{
    const feedback=await pass(app,10);
    assert.match(feedback,/ανακόπηκε|κόπηκε/,'Interception is not reported as success');
    app.state.feedback=feedback;
    await screenshot(app,'interception');
    await decisionDiagram(app,10);
    await receiptGating(app);
    await reviewControls(app);
  });
  await runCase('fallback-review-phone',viewports[2],{blockScene:true,intercepted:true},async app=>{
    await pass(app,10);
    await receiptGating(app);
    await reviewControls(app,true);
  });
  await runCase('fallback-phone',viewports[2],{blockScene:true},async app=>{
    assert.equal(await app.page.getByTestId('football-iq-scene').getAttribute('data-renderer'),'fallback');
    assert.equal(app.state.blockedImports,1);
    await hints(app);
    await pass(app,10);
    await geometry(app);
    await screenshot(app,'fallback-phone');
  });
  assert.deepEqual(report.failures,[],'Coaching cockpit browser acceptance failed');
  return report;
}
