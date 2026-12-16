/**
 * Actual /app school/controller, isolated API fixtures and genuine browser input.
 * This helper is called by the existing authenticated audit; it is not a second
 * app or a replacement for backend/credential acceptance. No product hooks are
 * used: Three's public projection math only locates real canvas pointer targets.
 */
import assert from 'node:assert/strict';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import {PerspectiveCamera,Vector3} from 'three';
import {replayPassing} from '../src/lib/mobile/football-iq-engine.ts';
import {footballCameraPose,scenarioToWorld} from '../src/lib/mobile/football-iq-input.ts';
import {achievementDefinitions} from '../src/lib/mobile/matchday.ts';

const now=new Date('2026-12-16T08:30:00Z');
const uuid=n=>'33333333-3333-4333-8333-'+String(n).padStart(12,'0');
const definition={rule_version:1,width:2400,height:1600,tick_limit:10,move_speed:50,
  pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
  actors:[{id:1,attacker:true,start:{x:450,y:850}},{id:2,attacker:true,start:{x:1500,y:350}},
    {id:3,attacker:true,start:{x:1700,y:1250}},{id:4,attacker:true,start:{x:800,y:1350}},
    {id:5,attacker:false,start:{x:1000,y:650}},{id:6,attacker:false,start:{x:1800,y:750}}]};
const viewports=[{name:'phone',width:390,height:844,touch:true},{name:'desktop',width:1440,height:1000,touch:false}];

export async function verifyPlayerSchool3d(browser,base,artifacts){
  const origin=new URL(base).origin;
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(origin).hostname),'Only an isolated loopback app is allowed');
  await mkdir(artifacts,{recursive:true});
  const report={kind:'actual-app-synthetic-school-api',route:'/app?tab=traininghub',checks:[],screenshots:[],failures:[],contexts:[]};

  async function createApp(viewport,options={}){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},
      isMobile:viewport.touch,hasTouch:viewport.touch,deviceScaleFactor:1,locale:'el-GR',
      timezoneId:'Asia/Nicosia',colorScheme:'dark',reducedMotion:'reduce'});
    const state={name:options.name??viewport.name,phase:'bootstrap',completed:false,activeRole:'player',starts:0,reads:0,
      submissions:[],requests:[],errors:[],consoleErrors:[],httpFailures:[],expectedHttpFailures:[],unhandled:[],run:null,blockedImports:0};
    const roles=options.roles??['player'];
    const token=()=>`synthetic-school-${state.activeRole}`;
    const scenario=structuredClone(options.definition??definition);
    const identity=()=>({id:uuid(state.activeRole==='player'?1:101),phone:'+35700000000',role:state.activeRole,name:'Alex',
      platform:'Web/PWA',created_at:'2026-09-01T08:00:00Z',last_login:now.toISOString(),available_roles:roles,
      current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]});
    const currentUnit=()=>({status:'released',assignment_id:uuid(3),unit_version_id:uuid(4),unit_number:3,
      released_at:'2026-12-14T08:00:00Z',locale:'el',objective:'Βρες τον χώρο και δώσε τη σωστή πάσα.',estimated_minutes:8,
      lesson:{title:'Βλέπω, σκέφτομαι, πασάρω',body:'Κοίτα γύρω σου πριν δεχτείς την μπάλα.\n\nΆνοιξε το σώμα σου και βρες τον ελεύθερο συμπαίκτη.',revision_id:uuid(5)},
      lesson_completed_at:state.completed?now.toISOString():null,assessment:null,
      clock:{practice_at:'2026-12-14T08:00:00Z',quiz_at:'2026-12-18T08:00:00Z',next_at:'2026-12-21T08:00:00Z',quiz_ready:false,next_ready:false}});
    await context.addInitScript(({roles,fullscreenDenied})=>{
      localStorage.setItem('mobile_token','synthetic-school-player');
      localStorage.setItem('mobile_available_roles',JSON.stringify(roles));
      if(fullscreenDenied)Object.defineProperty(HTMLElement.prototype,'requestFullscreen',{configurable:true,
        value:()=>Promise.reject(new DOMException('Isolated unsupported fullscreen fixture','NotSupportedError'))});
    },{roles,fullscreenDenied:options.fullscreenDenied??false});
    await context.route('**/*',async route=>{
      const request=route.request(),url=new URL(request.url()),endpoint=url.pathname;
      const send=(status,body)=>route.fulfill({status,contentType:'application/json',headers:{'Cache-Control':'private, no-store'},body:JSON.stringify(body)});
      if(url.origin!==origin)return route.abort();
      if(options.blockImport&&/\/football-iq-scene(?:\.ts|-[^/]+\.js)$/.test(endpoint)){
        state.blockedImports++;return route.abort('failed');
      }
      if(endpoint==='/api/public/site')return send(200,{organization_id:'lefteria_fc_academy',
        club:{organization_id:'lefteria_fc_academy',name:'ΛΕΥΤΕΡΙΑ FC ACADEMY',logo_url:'/mobile/club-logo.png'}});
      if(!endpoint.startsWith('/api/mobile/'))return route.continue();
      state.requests.push({method:request.method(),endpoint});
      if(request.headers().authorization!=='Bearer '+token()){
        // A notification request already in flight can carry the old role's
        // revoked bearer. This denial must not clear the new role's identity.
        if(roles.some(role=>request.headers().authorization===`Bearer synthetic-school-${role}`))
          state.expectedHttpFailures.push({status:401,endpoint});
        return send(401,{code:'invalid_bearer'});
      }
      if(endpoint==='/api/mobile/auth/me'&&request.method()==='GET')return send(200,identity());
      if(endpoint==='/api/mobile/auth/switch-role'&&request.method()==='POST'){
        const {role}=request.postDataJSON();assert.ok(roles.includes(role));state.activeRole=role;
        return send(200,{token:token(),user:identity(),role,available_roles:roles});
      }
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
      if(endpoint==='/api/mobile/hub/training-achievements')return send(200,{status:'available',catalog_version:1,items:[
        {code:'first_lesson',target:1,progress:1,earned:true},{code:'first_assessment',target:1,progress:1,earned:true},
        {code:'learning_consistency',target:4,progress:2,earned:false},{code:'football_scholar',target:10,progress:2,earned:false},
        {code:'first_football_iq',target:1,progress:1,earned:true},{code:'football_iq_explorer',target:5,progress:1,earned:false},
        {code:'football_iq_scholar',target:10,progress:1,earned:false}]});
      if(endpoint==='/api/mobile/hub/training-achievements/celebrations')return send(200,{status:'available',catalog_version:1,pending:[]});
      if(endpoint==='/api/mobile/hub/football-iq/passing/recommendation')return send(200,{status:'current_unit_first',policy_version:1});
      if(endpoint==='/api/mobile/hub/football-iq/passing/cohort-demand')return send(200,{status:'unavailable'});
      if(endpoint==='/api/mobile/hub/football-iq/passing/history')return send(200,{status:'available',window_days:30,sample_limit:100,samples:[
        {scenario_version_id:uuid(41),rule_version:1,completed_runs:2,substantial_runs:0,opportunities:8,received:7,intercepted:1,
          decision_points:9,execution_points:14,evidence_status:'sufficient',decision_percent:56,execution_percent:88}]});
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
          assert.equal(state.completed,true,'Practice cannot precede explicit lesson completion');
          assert.deepEqual(Object.keys(body).sort(),['assignment_id','operation','request_id','unit_version_id']);
          assert.match(body.request_id,/^[0-9a-f-]{36}$/i);state.starts++;
          state.run={status:'issued',run_id:uuid(40+state.starts),scenario_version_id:uuid(41),fingerprint:'a'.repeat(64),
            definition:scenario,title:'Βρες την ελεύθερη πάσα',objective:'Δημιούργησε χώρο και διάλεξε τον ελεύθερο συμπαίκτη.',
            issued_at:new Date(+now-1000).toISOString(),expires_at:new Date(+now+(options.expiresIn??600000)).toISOString()};
          return send(200,state.run);
        }
        assert.deepEqual(body,{operation:'read',assignment_id:uuid(3),unit_version_id:uuid(4),run_id:state.run?.run_id});
        state.reads++;return send(200,state.run);
      }
      if(endpoint==='/api/mobile/hub/football-iq/passing/submit'&&request.method()==='POST'){
        const body=request.postDataJSON();
        assert.deepEqual(Object.keys(body).sort(),['assignment_id','commands','run_id','unit_version_id']);
        assert.equal(body.assignment_id,uuid(3));assert.equal(body.unit_version_id,uuid(4));assert.equal(body.run_id,state.run?.run_id);
        state.submissions.push(body);const replay=replayPassing(scenario,body.commands);assert.equal(replay.finished,true);
        const evidence=replay.evidence;
        return send(200,{status:'completed',run_id:state.run.run_id,rule_version:1,ticks:body.commands.length,
          opportunities:evidence.length,received:evidence.filter(e=>e.outcome==='received').length,
          intercepted:evidence.filter(e=>e.outcome==='intercepted').length,
          decision_points:evidence.reduce((sum,e)=>sum+e.decision_points,0)+(state.submissions.length===1?1:0),
          execution_points:evidence.reduce((sum,e)=>sum+e.execution_points,0),completed_at:new Date(+now+30000).toISOString()});
      }
      state.unhandled.push({method:request.method(),endpoint});return send(503,{code:'isolated_fixture_unavailable'});
    });
    const page=await context.newPage();
    page.setDefaultTimeout(15000);page.setDefaultNavigationTimeout(30000);
    await page.clock.install({time:now});await page.clock.pauseAt(new Date(+now+1));
    page.on('pageerror',error=>state.errors.push(error.message));
    page.on('console',message=>{if(message.type()==='error')state.consoleErrors.push(message.text());});
    page.on('response',response=>{if(response.status()>=400)state.httpFailures.push({status:response.status(),endpoint:new URL(response.url()).pathname});});
    await page.goto(origin+'/app?tab=traininghub',{waitUntil:'networkidle'});
    await page.getByTestId('training-weekly-learning').waitFor({state:'visible',timeout:30000});
    await page.evaluate(()=>document.fonts.ready);
    return {context,page,state,scenario,viewport};
  }

  const pitch=app=>app.page.getByTestId('football-iq-pitch');
  const scene=app=>app.page.getByTestId('football-iq-scene');
  function phase(app,label){app.state.phase=label;console.log('Player school '+app.state.name+': '+label);}
  const tick=async app=>Number(await pitch(app).getAttribute('data-tick'));
  async function expectTick(app,value,message){assert.equal(await tick(app),value,message);}
  async function advance(app,ms){await app.page.clock.runFor(ms);}
  async function capture(app,name,element){
    const file=path.join(artifacts,`player-school-${name}.png`);
    if(element)await element.screenshot({path:file,animations:'disabled'});
    else await app.page.screenshot({path:file,fullPage:false,animations:'disabled'});
    report.screenshots.push(file);return file;
  }
  async function geometry(app){
    const value=await app.page.evaluate(()=>({viewport:innerWidth,width:document.documentElement.scrollWidth}));
    assert.ok(value.width<=value.viewport,`Page overflow: ${JSON.stringify(value)}`);
    const actual=await app.page.locator('[data-testid^="bottom-tab-"]').evaluateAll(nodes=>nodes.map(node=>({id:node.dataset.testid,width:node.getBoundingClientRect().width,height:node.getBoundingClientRect().height})));
    assert.deepEqual(actual.map(item=>item.id),['home','traininghub','calendar','matches','profile'].map(tab=>'bottom-tab-'+tab));
    assert.ok(actual.every(item=>item.width>=44&&item.height>=44),'Primary destinations retain 44px targets');
    assert.equal(await app.page.getByTestId('bottom-tab-traininghub').getAttribute('aria-current'),'page');
    assert.equal(await app.page.getByTestId('mobile-create-post').count(),0,'School has no sixth player action');
  }
  async function openGame(app){
    if(!app.state.completed)await app.page.getByRole('button',{name:'Ολοκλήρωσα το μάθημα',exact:true}).click();
    await app.page.getByTestId('training-football-iq-start').click();
    await pitch(app).waitFor();
    await app.page.waitForFunction(()=>['ready','fallback'].includes(document.querySelector('[data-testid="football-iq-scene"]')?.getAttribute('data-renderer')));
    return await scene(app).getAttribute('data-renderer');
  }
  async function camera(app,mode){
    await app.page.getByTestId('football-iq-camera-'+mode).click();
    assert.equal(await scene(app).getAttribute('data-camera'),mode);
    assert.equal(await app.page.getByTestId('football-iq-camera-'+mode).getAttribute('aria-pressed'),'true');
    await advance(app,16);
  }
  async function immersiveKeyboard(app){
    phase(app,'unsupported fullscreen keyboard containment');
    const toggle=app.page.getByTestId('football-iq-fullscreen');
    await toggle.click();await advance(app,16);
    assert.equal(await toggle.getAttribute('aria-pressed'),'true');
    assert.equal(await app.page.evaluate(()=>document.fullscreenElement===null),true,'Fixture exercises CSS immersive fallback');
    const focusInside=()=>pitch(app).evaluate(node=>node.contains(document.activeElement));
    assert.equal(await focusInside(),true,'Immersive mode takes focus inside the visible game');
    for(const key of ['Shift+Tab','Tab'])for(let i=0;i<12;i++){
      await app.page.keyboard.press(key);
      const focused=await app.page.evaluate(()=>({tag:document.activeElement?.tagName,
        testid:document.activeElement?.getAttribute('data-testid'),label:document.activeElement?.getAttribute('aria-label'),
        text:document.activeElement?.textContent?.trim().slice(0,100)}));
      assert.equal(await focusInside(),true,`Immersive ${key} #${i+1} never reaches hidden shell links; focus=${JSON.stringify(focused)}`);
    }
    await app.page.keyboard.press('Escape');
    assert.equal(await toggle.getAttribute('aria-pressed'),'false','Escape exits CSS immersive mode');
    assert.equal(await toggle.evaluate(node=>document.activeElement===node),true,'Escape restores focus to the fullscreen toggle');
    await expectTick(app,0,'Fullscreen keyboard controls do not advance play');assert.equal(app.state.starts,1);
  }
  async function aim(app,point,{height=0,focus={x:450,y:850}}={}){
    const canvas=app.page.getByTestId('football-iq-canvas');
    await canvas.scrollIntoViewIfNeeded();
    const rect=await canvas.boundingBox();assert.ok(rect);
    const mode=await scene(app).getAttribute('data-camera');
    const pose=footballCameraPose(mode,app.scenario,focus,rect.width/rect.height);
    const view=new PerspectiveCamera(pose.fov,rect.width/rect.height,.08,800);
    view.position.set(pose.position.x,pose.position.y,pose.position.z);
    view.lookAt(pose.target.x,pose.target.y,pose.target.z);view.updateMatrixWorld();
    const world=scenarioToWorld(point,app.scenario),ndc=new Vector3(world.x,height,world.z).project(view);
    assert.ok(Math.abs(ndc.x)<.98&&Math.abs(ndc.y)<.98,'Input target is visible in the selected camera');
    const x=rect.x+(ndc.x+1)*rect.width/2,y=rect.y+(1-ndc.y)*rect.height/2;
    assert.ok(y>=0&&y<app.viewport.height,'Input target is inside the viewport');
    if(app.viewport.touch)await app.page.touchscreen.tap(x,y);else await app.page.mouse.click(x,y);
  }
  async function startMovement(app,target,options){
    const before=await tick(app);await aim(app,target,options);
    await expectTick(app,before+1,'One deliberate grass tap begins one cardinal command immediately');
    assert.equal(await pitch(app).getAttribute('data-moving'),'true');
  }
  async function pauseClearsDestination(app,target,focus){
    await startMovement(app,target,{focus});
    const stoppedAt=await tick(app);
    await app.page.getByTestId('football-iq-toggle-pause').click();
    assert.equal(await pitch(app).getAttribute('data-paused'),'true');
    assert.equal(await pitch(app).getAttribute('data-moving'),'false');
    await advance(app,1000);await expectTick(app,stoppedAt,'Pause cancels the destination and pending tick');
    await app.page.getByTestId('football-iq-toggle-pause').click();
    await advance(app,99);await expectTick(app,stoppedAt,'Resume does not catch up time');
    await advance(app,401);await expectTick(app,stoppedAt,'Resume never restarts the discarded destination');
  }
  async function canvasHandle(app){return app.page.getByTestId('football-iq-canvas').elementHandle();}
  async function disposed(handle){
    assert.ok(handle);assert.equal(await handle.evaluate(canvas=>canvas.isConnected),false,'Old canvas is detached');
    assert.equal(await handle.evaluate(canvas=>canvas.getContext('webgl2')?.isContextLost()),true,'Unmount releases its WebGL context');
  }
  async function runCase(name,viewport,options,exercise){
    let app;
    try{
      app=await createApp(viewport,{...options,name});await exercise(app);
      assert.deepEqual(app.state.unhandled,[],'Every requested private endpoint has an explicit isolated fixture');
      assert.deepEqual(app.state.errors,[],'No unhandled browser exceptions');
      assert.deepEqual(app.state.httpFailures,app.state.expectedHttpFailures,'No unexpected HTTP failure');
      const expectedConsole=app.state.consoleErrors.filter(error=>
        options.blockImport&&error==='Failed to load resource: net::ERR_FAILED'||
        app.state.expectedHttpFailures.length&&error==='Failed to load resource: the server responded with a status of 401 (Unauthorized)');
      assert.equal(app.state.consoleErrors.length,expectedConsole.length,'No unexpected browser console error');
      report.checks.push(name);console.log('Player school passed: '+name);
    }catch(error){
      if(app)await capture(app,name+'-failure').catch(()=>{});
      report.failures.push({name,phase:app?.state.phase,error:error.stack??String(error)});console.error('Player school failed: '+name+' ['+app?.state.phase+'] — '+error.message);
    }finally{
      if(app){report.contexts.push(app.state);await app.context.close();}
      await writeFile(path.join(artifacts,'player-school-3d-report.json'),JSON.stringify(report,null,2)+'\n');
    }
  }

  for(const viewport of viewports)await runCase(viewport.name+'-school-play-submit',viewport,{fullscreenDenied:true},async app=>{
    phase(app,'school navigation');
    await geometry(app);
    await app.page.getByRole('heading',{name:'Πάμε, Alex!',exact:true}).waitFor();
    await app.page.getByRole('heading',{name:'Βλέπω, σκέφτομαι, πασάρω',exact:true}).waitFor();
    assert.equal(app.state.starts,0,'Viewing school cannot issue an attempt');
    await capture(app,viewport.name+'-school');
    await app.page.getByTestId('training-achievements-open').click();
    await app.page.getByTestId('training-achievements-count').waitFor();
    assert.match(await app.page.getByTestId('training-achievements-count').textContent(),/3\s*\/\s*7/);
    await app.page.getByTestId('training-progress-open').click();
    await app.page.getByTestId('football-iq-progress-summary').waitFor();
    await app.page.getByTestId('training-learning-open').click();
    await app.page.getByTestId('training-weekly-learning').waitFor();
    await app.page.getByTestId('mobile-player-directory').click();
    await app.page.getByTestId('mobile-more-workspace').getByRole('button',{name:'Κατάστημα',exact:true}).click();
    await app.page.waitForURL(url=>url.searchParams.get('tab')==='shop');
    assert.equal(await app.page.getByTestId('mobile-public-screen').getAttribute('data-public-tab'),'shop');
    await app.page.getByTestId('bottom-tab-traininghub').click();
    await app.page.getByTestId('training-weekly-learning').waitFor();
    assert.equal(await openGame(app),'ready','The real run must render 3D');
    await immersiveKeyboard(app);
    phase(app,'camera and ground input');
    await expectTick(app,0);await advance(app,1500);await expectTick(app,0,'Viewing does not advance game time');
    for(const mode of ['player','tactical','follow']){await camera(app,mode);await expectTick(app,0);assert.equal(app.state.starts,1);}
    await capture(app,viewport.name+'-3d-follow',pitch(app));
    await camera(app,'player');await capture(app,viewport.name+'-3d-player',pitch(app));
    await camera(app,'tactical');
    phase(app,'teammate picking and verified submission');
    await startMovement(app,{x:600,y:850});
    await advance(app,99);await expectTick(app,1,'Pointer movement uses a full 100ms cadence');
    await advance(app,1);await expectTick(app,2);
    await advance(app,100);await expectTick(app,3);
    await advance(app,500);await expectTick(app,3,'Arrival stops without excess commands');
    assert.equal(await pitch(app).getAttribute('data-moving'),'false');
    await camera(app,'follow');await pauseClearsDestination(app,{x:1050,y:850},{x:600,y:850});
    await camera(app,'player');await pauseClearsDestination(app,{x:1100,y:850},{x:650,y:850});
    await camera(app,'tactical');
    await aim(app,{x:800,y:1350},{height:.95,focus:{x:700,y:850}});
    await expectTick(app,6,'Picking an actual teammate mesh issues a pass');
    await advance(app,500);await expectTick(app,7,'The existing ball-flight wait completes the selected pass');
    assert.equal(await pitch(app).getAttribute('data-moving'),'false','Passing never resumes an old destination');
    const assist=app.page.getByTestId('football-iq-assisted-controls');
    await assist.locator('summary').click();
    await app.page.getByRole('button',{name:'Περιγραφή γηπέδου',exact:true}).click();
    assert.match(await app.page.getByTestId('football-iq-field-description').textContent(),/Μπάλα:\s*Συμπαίκτης 4/);
    for(let expected=8;expected<=app.scenario.tick_limit;expected++){
      await app.page.getByRole('button',{name:'Αναμονή',exact:true}).click();await expectTick(app,expected);await advance(app,100);
    }
    assert.equal(app.state.submissions.length,0,'A finished run never submits itself');
    await app.page.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος',exact:true}).click();
    await app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}).waitFor();
    assert.equal(await app.page.getByTestId('football-iq-review-open').count(),0,'Mismatched receipt cannot unlock success/review');
    await app.page.getByRole('button',{name:'Νέα προσπάθεια υποβολής',exact:true}).click();
    await app.page.getByTestId('football-iq-review-open').waitFor();
    assert.equal(app.state.submissions.length,2);assert.deepEqual(app.state.submissions[0],app.state.submissions[1],'Retry reuses the exact command stream');
    assert.deepEqual(app.state.submissions[0].commands.slice(0,7),[
      ...Array.from({length:5},(_,i)=>({tick:i+1,action:'move',x:1,y:0,target:0})),
      {tick:6,action:'pass',x:0,y:0,target:4},{tick:7,action:'wait',x:0,y:0,target:0}
    ],'Touch/click controls submit the existing cardinal Rule V1 commands only');
    const oldCanvas=await canvasHandle(app);await app.page.getByTestId('football-iq-review-open').click();
    await app.page.getByTestId('football-iq-review').waitFor();await disposed(oldCanvas);
    assert.equal(app.state.starts,1,'Review/receipt retry never creates another attempt');
    await capture(app,viewport.name+'-verified-review');
  });

  const blocked=structuredClone(definition);blocked.actors.find(actor=>actor.id===3).start={x:750,y:850};
  await runCase('phone-blocked-movement',viewports[0],{definition:blocked},async app=>{
    assert.equal(await openGame(app),'ready');await camera(app,'tactical');
    await startMovement(app,{x:950,y:850});await advance(app,1500);
    await expectTick(app,5,'Blocked cardinal movement stops on its first unchanged position');
    assert.equal(await pitch(app).getAttribute('data-moving'),'false');
    await advance(app,1000);await expectTick(app,5);assert.equal(app.state.submissions.length,0);
  });

  await runCase('phone-context-loss',viewports[0],{},async app=>{
    assert.equal(await openGame(app),'ready');
    const handle=await canvasHandle(app);
    const lost=await handle.evaluate(canvas=>{const extension=canvas.getContext('webgl2')?.getExtension('WEBGL_lose_context');extension?.loseContext();return !!extension;});
    assert.equal(lost,true,'Browser exposes real WebGL context loss');
    await app.page.waitForFunction(()=>document.querySelector('[data-testid="football-iq-scene"]')?.getAttribute('data-renderer')==='fallback');
    await expectTick(app,0);assert.equal(app.state.starts,1);
    assert.equal(await scene(app).getAttribute('data-camera'),'tactical','Fallback announces the camera actually shown');
    assert.equal(await app.page.getByTestId('football-iq-assisted-controls').getAttribute('open'),'');
    const svg=app.page.getByTestId('football-iq-field').locator('svg');await svg.scrollIntoViewIfNeeded();
    const destination=await svg.evaluate(node=>{const point=new DOMPoint(600,850).matrixTransform(node.getScreenCTM());return {x:point.x,y:point.y};});
    await app.page.touchscreen.tap(destination.x,destination.y);await advance(app,500);
    await expectTick(app,3,'Fallback touch input continues the same run');assert.equal(app.state.starts,1);
    await capture(app,'phone-context-loss-fallback',pitch(app));
  });

  await runCase('phone-import-fallback',viewports[0],{blockImport:true},async app=>{
    assert.equal(await openGame(app),'fallback');assert.equal(app.state.blockedImports,1);assert.equal(app.state.starts,1);
    await app.page.getByRole('button',{name:'Δεξιά',exact:true}).click();await expectTick(app,1);
    await advance(app,500);await expectTick(app,1,'Import fallback has no automatic countdown');
  });

  for(const reason of ['expiry','navigation','role'])await runCase('phone-cancel-'+reason,viewports[0],
    {expiresIn:reason==='expiry'?5000:600000,roles:reason==='role'?['player','parent']:['player']},async app=>{
      assert.equal(await openGame(app),'ready');await camera(app,'tactical');
      await startMovement(app,{x:950,y:850});const oldCanvas=await canvasHandle(app);
      if(reason==='expiry'){
        await app.page.getByTestId('football-iq-toggle-pause').click();
        await advance(app,6000);await app.page.getByRole('heading',{name:'Η προσπάθεια έληξε',exact:true}).waitFor();
        assert.equal(await app.page.getByTestId('football-iq-toggle-pause').count(),0);
      }else if(reason==='navigation'){
        await app.page.getByTestId('bottom-tab-profile').click();
        await app.page.waitForURL(url=>url.searchParams.get('tab')==='profile');
      }else{
        await app.page.getByTestId('role-switcher').click();await app.page.getByTestId('switch-role-parent').click();
        await app.page.waitForFunction(()=>document.querySelector('[data-testid="mobile-app"]')?.getAttribute('data-mobile-role')==='parent');
      }
      await disposed(oldCanvas);const requests=app.state.requests.filter(request=>request.endpoint.includes('/football-iq/passing')).length;
      await advance(app,1000);assert.equal(app.state.requests.filter(request=>request.endpoint.includes('/football-iq/passing')).length,requests);
      assert.equal(app.state.starts,1);assert.equal(app.state.submissions.length,0,'Cancelled run cannot submit later');
      if(reason==='role')assert.equal(await app.page.getByTestId('mobile-app').getAttribute('data-mobile-role'),'parent','Old bearer denial cannot invalidate the new role');
    });

  if(report.failures.length)throw new Error(`Player school 3D acceptance failed: ${report.failures.map(failure=>failure.name).join(', ')}. See ${path.join(artifacts,'player-school-3d-report.json')}`);
  return report;
}
