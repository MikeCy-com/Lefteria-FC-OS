import assert from 'node:assert/strict';
import {chromium} from 'playwright';
import {createServer} from 'vite';
import {svelte, vitePreprocess} from '@sveltejs/vite-plugin-svelte';
import {fileURLToPath} from 'node:url';

const path='/__football-iq-keyboard';
const moduleId='virtual:football-iq-keyboard-fixture';
const moduleUrl='/@id/'+moduleId;
const definition={rule_version:1,width:2400,height:1600,tick_limit:10,move_speed:50,pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
  actors:[{id:1,attacker:true,start:{x:300,y:800}},{id:2,attacker:true,start:{x:1500,y:800}},
    {id:3,attacker:true,start:{x:300,y:1400}},{id:4,attacker:false,start:{x:900,y:800}}]};
const run={status:'issued',run_id:'12345678-1234-1234-1234-123456789012',
  scenario_version_id:'12345678-1234-1234-1234-123456789013',fingerprint:'a'.repeat(64),definition,
  title:'Passing',objective:'Choose a teammate',issued_at:'2026-12-03T08:00:00Z',expires_at:'2026-12-03T08:15:00Z'};
const server=await createServer({
  root:fileURLToPath(new URL('../',import.meta.url)),configFile:false,oxc:{tsconfig:false},
  cacheDir:fileURLToPath(new URL('../node_modules/.vite-football-iq-keyboard',import.meta.url)),
  server:{host:'127.0.0.1',port:0,hmr:false},
  plugins:[svelte({preprocess:vitePreprocess()}),{
    name:'synthetic-football-iq-fixture',
    resolveId(id){if(id===moduleId)return '\0'+id;},
    load(id){if(id==='\0'+moduleId)return `
      import {mount,unmount} from 'svelte';
      import Pitch from '/src/lib/mobile/components/MobileFootballIqPitch.svelte';
      window.submissions=[];
      const pitch=mount(Pitch,{target:document.querySelector('main'),props:{
        run:${JSON.stringify(run)},assignmentId:'fixture-assignment',unitVersionId:'fixture-revision',
        submit:async request=>{window.submissions.push(request);return new Promise(()=>{});},onClose:()=>void unmount(pitch)
      }});
    `;},
    configureServer(vite){vite.middlewares.use((request,response,next)=>{
      if(request.url!==path)return next();
      response.setHeader('content-type','text/html');
      response.end(`<!doctype html><meta charset="utf-8"><style>body{min-height:3200px}main{max-width:640px}</style>
        <main></main><script type="module">import '${moduleUrl}'</script>`);
    });}
  }]
});

let browser;
const pageErrors=[];
try{
  await server.listen();
  browser=await chromium.launch();
  const origin=new URL(server.resolvedUrls.local[0]).origin;
  async function openFixture(width=1280){
    const page=await browser.newPage({viewport:{width,height:width===390?844:900},reducedMotion:'reduce'});
    page.on('pageerror',error=>pageErrors.push(error.message));
    await page.route('**/*',route=>new URL(route.request().url()).origin===origin?route.continue():route.abort());
    await page.clock.install({time:new Date('2026-12-03T08:00:01Z')});
    await page.clock.pauseAt(new Date('2026-12-03T08:00:02Z'));
    await page.goto(origin+path);
    // Let the lazy renderer settle before traversing the real control order.
    // Supported and fallback graphics expose the same keyboard workflow.
    await page.locator('[data-testid="football-iq-scene"][data-renderer="ready"], [data-testid="football-iq-scene"][data-renderer="fallback"]').waitFor({timeout:30000});
    return page;
  }
  const completion=(page)=>page.getByRole('heading',{name:'Η άσκηση ολοκληρώθηκε',exact:true});
  const confirm=(page)=>page.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος',exact:true});
  const hasFocus=(control)=>control.evaluate(node=>document.activeElement===node);
  async function tabTo(page,control,reverse=false){
    await control.waitFor({state:'visible',timeout:5000});
    // Camera and immersive controls are genuine new Tab stops. Require native
    // keyboard reachability rather than a stale count or programmatic focus.
    for(let i=0;i<32&&!await hasFocus(control);i++)await page.keyboard.press(reverse?'Shift+Tab':'Tab');
    assert.equal(await hasFocus(control),true,'keyboard reached the requested control');
  }
  async function openAssisted(page){
    const details=page.getByTestId('football-iq-assisted-controls');
    const summary=details.locator('summary');
    await tabTo(page,summary);
    if(!await details.evaluate(node=>node.open))await page.keyboard.press('Enter');
    assert.equal(await details.evaluate(node=>node.open),true,'keyboard opens assisted controls');
    assert.equal(await hasFocus(summary),true,'opening assistance retains summary focus');
  }
  const page=await openFixture();
  const movement=page.getByRole('group',{name:'Κίνηση παίκτη'});
  const right=movement.getByRole('button',{name:'Δεξιά',exact:true});
  await openAssisted(page);
  await tabTo(page,right);
  const focused=()=>right.evaluate(node=>document.activeElement===node);
  const elapsed=async()=>Number((await page.locator('.game-meta strong').first().textContent()).split('/')[0]);
  assert.equal(await focused(),true,'keyboard reached movement button');
  const scrollY=()=>page.evaluate(()=>window.scrollY);
  const originalScroll=await scrollY();
  assert.ok(await page.evaluate(()=>document.documentElement.scrollHeight-innerHeight>scrollY+900),'fixture can scroll down');
  await page.keyboard.down('ArrowDown');
  assert.equal(await elapsed(),0.1,'first deliberate arrow generated exactly one command');
  assert.equal(await focused(),true,'movement focus survives cooldown');
  assert.equal(await right.getAttribute('aria-disabled'),'true','movement exposes cooldown semantics without native focus loss');

  // A held arrow remains a repeat even once the cooldown has expired.
  await page.keyboard.down('ArrowDown');
  await page.clock.runFor(100);
  await page.keyboard.down('ArrowDown');
  await page.keyboard.up('ArrowDown');
  await page.clock.runFor(250);
  assert.equal(await elapsed(),0.1,'repeated arrows during and after cooldown emit no command');
  assert.equal(await scrollY(),originalScroll,'blocked/repeated arrows do not scroll the page');

  await page.keyboard.press('ArrowDown');
  assert.equal(await elapsed(),0.2,'second deliberate arrow works without refocusing');
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await page.keyboard.press('Space');
  await page.clock.runFor(100);
  assert.equal(await elapsed(),0.2,'fresh arrow and native activation are blocked while cooling down');
  assert.equal(await scrollY(),originalScroll,'blocked deliberate arrow does not scroll the page');
  await page.keyboard.press('Shift+ArrowUp');
  assert.equal(await elapsed(),0.2,'modified arrow does not generate a move');
  // Route changes are not needed to hit the real terminal-state boundary.
  for(let tick=3;tick<=10;tick++){
    await page.keyboard.press('ArrowDown');
    assert.equal(await elapsed(),tick/10);
    await page.clock.runFor(100);
  }
  assert.equal(await movement.count(),0,'finished game has no movement controls');
  assert.equal(await hasFocus(completion(page)),true,'completion heading receives focus from removed movement');
  assert.equal(await completion(page).getAttribute('tabindex'),'-1','completion heading is not a permanent Tab stop');
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  assert.equal(await elapsed(),1,'terminal arrow cannot append a command');
  assert.deepEqual(await page.evaluate(()=>window.submissions),[],'keyboard movement and Enter on the heading never auto-submit');
  await page.keyboard.press('Tab');
  assert.equal(await hasFocus(confirm(page)),true,'Tab from completion heading reaches explicit confirmation');
  assert.deepEqual(await page.evaluate(()=>window.submissions),[],'tabbing onto confirmation never submits');
  await page.keyboard.press('Enter');
  assert.deepEqual(await page.evaluate(()=>window.submissions),[{
    assignment_id:'fixture-assignment',unit_version_id:'fixture-revision',run_id:run.run_id,
    commands:Array.from({length:10},(_,i)=>({tick:i+1,action:'move',x:0,y:1,target:0}))
  }],'terminal confirmation submits only the ten deliberate commands');
  // Launch a pass at tick nine so the existing 100ms automatic wait is
  // the terminal tick. Move focus while in flight to exercise both branches.
  for(const focusedControl of ['movement','pass','close','resume','resume-phone']){
    const resuming=focusedControl.startsWith('resume');
    const flight=await openFixture(focusedControl==='resume-phone'?390:1280);
    const flightMovement=flight.getByRole('group',{name:'Κίνηση παίκτη'});
    const flightRight=flightMovement.getByRole('button',{name:'Δεξιά',exact:true});
    const close=flight.getByRole('button',{name:'Κλείσιμο άσκησης',exact:true});
    await openAssisted(flight);
    await tabTo(flight,flightRight);
    assert.equal(await hasFocus(flightRight),true);
    for(let i=0;i<8;i++){
      await flight.keyboard.press('ArrowDown');
      await flight.clock.runFor(100);
    }
    await flight.getByRole('button',{name:'Πάσα στον παίκτη 2',exact:true}).click();
    assert.match(await flight.locator('.game-meta strong').first().textContent(),/^0\.9 /);
    await flight.getByText('Η πάσα ταξιδεύει',{exact:true}).waitFor();
    const preserveClose=focusedControl==='close';
    const toggle=flight.getByTestId('football-iq-toggle-pause');
    const chosen=resuming?toggle:preserveClose?close:focusedControl==='pass'?flight.getByRole('button',{name:'Πάσα στον παίκτη 2',exact:true}):flightRight;
    if(resuming){
      await toggle.click();
      assert.equal(await flight.getByRole('button',{name:'Συνέχεια άσκησης',exact:true}).count(),1);
      assert.equal(await flight.getByTestId('football-iq-pitch').getAttribute('data-paused'),'true');
      await flight.getByText('Πάρε τον χρόνο σου',{exact:true}).waitFor();
      await flight.getByRole('button',{name:'Περιγραφή γηπέδου'}).click();
      const description=flight.getByTestId('football-iq-field-description');
      const pausedPositions=await description.innerText();
      const field=flight.getByTestId('football-iq-field');
      const pausedPixels=await field.screenshot({animations:'disabled'});
      await flightRight.focus();
      await flight.keyboard.press('ArrowDown');
      await flight.keyboard.press('Enter');
      await flight.clock.runFor(1000);
      assert.match(await flight.locator('.game-meta strong').first().textContent(),/^0\.9 /,'paused flight adds no ticks');
      assert.equal(await description.innerText(),pausedPositions,'paused field positions do not advance');
      assert.deepEqual(await field.screenshot({animations:'disabled'}),pausedPixels,'paused graphics including the ball stay still');
      assert.equal(await confirm(flight).count(),0);
      assert.deepEqual(await flight.evaluate(()=>window.submissions),[]);
    }
    // Explicitly place focus during flight. The real automatic wait performs
    // the transition with no input, and must respect current focus ownership.
    await chosen.focus();
    assert.equal(await hasFocus(chosen),true);
    if(resuming){
      await flight.keyboard.press('Enter');
      await flight.clock.runFor(99);
      assert.match(await flight.locator('.game-meta strong').first().textContent(),/^0\.9 /,'resume waits a new full 100ms');
      await flight.clock.runFor(1);
    }else{
      await flight.clock.runFor(100);
    }
    await completion(flight).waitFor();
    assert.equal(await flightMovement.count(),0);
    assert.equal(await hasFocus(preserveClose?close:completion(flight)),true,
      preserveClose?'completion does not steal focus from Close':`terminal automatic wait transfers disappearing ${focusedControl} focus`);
    assert.deepEqual(await flight.evaluate(()=>window.submissions),[],'automatic terminal wait cannot auto-submit');
    if(resuming){
      await flight.clock.runFor(100);
      await confirm(flight).click();
      assert.deepEqual(await flight.evaluate(()=>window.submissions),[{
        assignment_id:'fixture-assignment',unit_version_id:'fixture-revision',run_id:run.run_id,
        commands:[
          ...Array.from({length:8},(_,i)=>({tick:i+1,action:'move',x:0,y:1,target:0})),
          {tick:9,action:'pass',x:0,y:0,target:2},
          {tick:10,action:'wait',x:0,y:0,target:0}
        ]
      }],'paused flight resumes with only one legal wait; explicit confirmation preserves the replay');
    }
    await flight.close();
  }
  const pausedMove=await openFixture(390);
  const moveRight=pausedMove.getByRole('button',{name:'Δεξιά',exact:true});
  const pauseMove=pausedMove.getByTestId('football-iq-toggle-pause');
  await openAssisted(pausedMove);
  await moveRight.click();
  await pauseMove.click();
  await pauseMove.click();
  assert.equal(await moveRight.getAttribute('aria-disabled'),'true','pause/resume cannot skip movement cooldown');
  await pausedMove.clock.runFor(100);
  assert.match(await pausedMove.locator('.game-meta strong').first().textContent(),/^0\.1 /,'resuming with possession does not append a wait');
  assert.equal(await moveRight.getAttribute('aria-disabled'),'false');
  await pauseMove.click();
  const expiringDescription=pausedMove.getByRole('button',{name:'Περιγραφή γηπέδου'});
  await expiringDescription.click();
  await pausedMove.getByTestId('football-iq-field-description').waitFor();
  await pausedMove.clock.fastForward(15*60*1000);
  await pausedMove.getByRole('status').filter({hasText:'Ο χρόνος της άσκησης έληξε.'}).waitFor();
  assert.equal(await pauseMove.count(),0,'expired game cannot resume');
  assert.equal(await expiringDescription.count(),0,'expired game removes its description button');
  assert.equal(await pausedMove.getByTestId('football-iq-field-description').count(),0,'expired game removes private field state');
  assert.equal(await moveRight.count(),0,'expired game clears controls');
  assert.equal(await confirm(pausedMove).count(),0);
  assert.deepEqual(await pausedMove.evaluate(()=>window.submissions),[]);
  await pausedMove.close();
  // An assisted pass can be buffered during movement cooldown. Its accessible
  // state must advertise that action and the buffer must admit only one tick.
  const queued=await openFixture();
  const queuedDown=queued.getByRole('button',{name:'Κάτω',exact:true});
  const queuedTarget=queued.getByRole('button',{name:'Πάσα στον παίκτη 3',exact:true});
  const queuedPitch=queued.getByTestId('football-iq-pitch');
  await openAssisted(queued);
  await tabTo(queued,queuedDown);
  for(let tick=1;tick<=9;tick++){
    await queued.keyboard.press('ArrowDown');
    if(tick<9)await queued.clock.runFor(100);
  }
  assert.equal(await queuedPitch.getAttribute('data-tick'),'9');
  assert.equal(await queuedDown.getAttribute('aria-disabled'),'true','movement remains blocked during cooldown');
  assert.equal(await queuedTarget.getAttribute('aria-disabled'),'false','legal assisted pass is announced enabled during cooldown');
  await tabTo(queued,queuedTarget);
  await queued.keyboard.press('Enter');
  await queued.keyboard.press('Space');
  assert.equal(await queuedPitch.getAttribute('data-tick'),'9','buffering passes cannot skip the active cooldown');
  await queued.clock.runFor(99);
  assert.equal(await queuedPitch.getAttribute('data-tick'),'9','queued pass waits the full 100 ms cadence');
  await queued.clock.runFor(1);
  await completion(queued).waitFor();
  assert.equal(await queuedPitch.getAttribute('data-tick'),'10','queued pass executes exactly one admitted tick');
  assert.equal(await hasFocus(completion(queued)),true,'queued terminal pass transfers removed recipient focus');
  assert.deepEqual(await queued.evaluate(()=>window.submissions),[],'buffered pass never auto-submits');
  await queued.clock.runFor(100);
  await queued.keyboard.press('Tab');
  assert.equal(await hasFocus(confirm(queued)),true);
  await queued.keyboard.press('Enter');
  assert.deepEqual(await queued.evaluate(()=>window.submissions),[{
    assignment_id:'fixture-assignment',unit_version_id:'fixture-revision',run_id:run.run_id,
    commands:[
      ...Array.from({length:9},(_,i)=>({tick:i+1,action:'move',x:0,y:1,target:0})),
      {tick:10,action:'pass',x:0,y:0,target:3}
    ]
  }],'repeated assisted activation buffers only one legal pass');
  await queued.close();

  // Pausing cancels the queued intent. Resuming must neither play that pass
  // later nor append a wait while the same player still holds possession.
  const cancelled=await openFixture(390);
  const cancelledDown=cancelled.getByRole('button',{name:'Κάτω',exact:true});
  const cancelledTarget=cancelled.getByRole('button',{name:'Πάσα στον παίκτη 3',exact:true});
  const cancelledPause=cancelled.getByTestId('football-iq-toggle-pause');
  const cancelledPitch=cancelled.getByTestId('football-iq-pitch');
  await openAssisted(cancelled);
  await tabTo(cancelled,cancelledDown);
  await cancelled.keyboard.press('ArrowDown');
  assert.equal(await cancelledTarget.getAttribute('aria-disabled'),'false');
  await tabTo(cancelled,cancelledTarget);
  await cancelled.keyboard.press('Enter');
  assert.equal(await cancelledPitch.getAttribute('data-tick'),'1');
  await tabTo(cancelled,cancelledPause);
  await cancelled.keyboard.press('Enter');
  assert.equal(await cancelledPitch.getAttribute('data-paused'),'true');
  assert.equal(await cancelledTarget.getAttribute('aria-disabled'),'true','paused assisted pass is announced unavailable');
  await cancelled.clock.runFor(1000);
  assert.equal(await cancelledPitch.getAttribute('data-tick'),'1','paused buffered pass cannot execute');
  await cancelled.keyboard.press('Enter');
  assert.equal(await cancelledPitch.getAttribute('data-paused'),'false');
  await cancelled.clock.runFor(99);
  assert.equal(await cancelledDown.getAttribute('aria-disabled'),'true','resuming preserves a complete new cooldown');
  await cancelled.clock.runFor(1);
  assert.equal(await cancelledDown.getAttribute('aria-disabled'),'false');
  await cancelled.clock.runFor(500);
  assert.equal(await cancelledPitch.getAttribute('data-tick'),'1','cancelled pass does not leak after resume');
  await tabTo(cancelled,cancelledDown);
  for(let tick=2;tick<=10;tick++){
    await cancelled.keyboard.press('ArrowDown');
    await cancelled.clock.runFor(100);
  }
  await completion(cancelled).waitFor();
  assert.deepEqual(await cancelled.evaluate(()=>window.submissions),[],'cancelled pass cannot submit the later run');
  await cancelled.keyboard.press('Tab');
  assert.equal(await hasFocus(confirm(cancelled)),true);
  await cancelled.keyboard.press('Enter');
  assert.deepEqual(await cancelled.evaluate(()=>window.submissions),[{
    assignment_id:'fixture-assignment',unit_version_id:'fixture-revision',run_id:run.run_id,
    commands:Array.from({length:10},(_,i)=>({tick:i+1,action:'move',x:0,y:1,target:0}))
  }],'confirmation excludes the cancelled pass and all synthetic waits');
  await cancelled.close();
  for(const width of [390,1280]){
    const passing=await openFixture(width);
    const target=(id)=>passing.getByRole('button',{name:'Πάσα στον παίκτη '+id,exact:true});
    const passingTime=async()=>Number((await passing.locator('.game-meta strong').first().textContent()).split('/')[0]);
    const ballInFlight=passing.getByText('Η πάσα ταξιδεύει',{exact:true});
    await openAssisted(passing);
    const disclosure=passing.getByRole('button',{name:'Περιγραφή γηπέδου'});
    const description=passing.getByTestId('football-iq-field-description');
    assert.equal(await disclosure.getAttribute('aria-expanded'),'false');
    assert.equal(await description.isVisible(),false,'field description is optional');
    assert.equal(await description.getByRole('listitem',{includeHidden:true}).count(),0,'closed description renders no positions');
    await tabTo(passing,disclosure);
    assert.equal(await hasFocus(disclosure),true,'keyboard can reach the field disclosure');
    await passing.keyboard.press('Enter');
    assert.equal(await hasFocus(disclosure),true,'opening the panel keeps keyboard focus');
    assert.equal(await disclosure.getAttribute('aria-expanded'),'true');
    assert.equal(await disclosure.getAttribute('aria-controls'),await description.getAttribute('id'));
    assert.equal(await description.locator('p').last().textContent().then(t=>t.trim()),'Μπάλα: Συμπαίκτης 1');
    assert.deepEqual(await description.getByRole('listitem').allTextContents(),[
      'Συμπαίκτης 1: αριστερά, στη μέση','Συμπαίκτης 2: στο κέντρο, στη μέση',
      'Συμπαίκτης 3: αριστερά, χαμηλά','Αντίπαλος 4: στο κέντρο, στη μέση'
    ],'readable athlete order and positions match the frame');
    assert.equal(await description.locator('[aria-live],[role="status"],[role="alert"]').count(),0,'pitch ticks do not trigger live announcements');
    await passing.keyboard.press('Space');
    assert.equal(await description.isVisible(),false,'keyboard can collapse the positions');
    assert.equal(await hasFocus(disclosure),true,'closing the panel keeps keyboard focus');
    await passing.keyboard.press('Enter');
    await tabTo(passing,target(3),true);
    assert.equal(await hasFocus(target(3)),true,'keyboard can navigate to a playable teammate');
    await passing.keyboard.press('Enter');
    assert.equal(await passingTime(),0.1,'first explicit keyboard pass advances one tick');
    await ballInFlight.waitFor();
    assert.match(await description.locator('p').last().textContent(),/Σε κίνηση, αριστερά/,'text follows the ball in flight');
    assert.equal(await hasFocus(target(3)),true,'recipient keeps focus during a nonterminal flight');
    assert.equal(await target(3).getAttribute('aria-disabled'),'true','passing is unavailable during flight');
    await passing.keyboard.press('Enter');
    await passing.keyboard.press('Space');
    assert.equal(await passingTime(),0.1,'in-flight activation adds no command');
    for(let i=0;i<5&&await ballInFlight.count();i++)await passing.clock.runFor(100);
    assert.equal(await ballInFlight.count(),0,'first pass lands before expiry or terminal state');
    assert.equal(await description.locator('p').last().textContent().then(t=>t.trim()),'Μπάλα: Συμπαίκτης 3','text follows possession after reception');
    await passing.clock.runFor(100);
    assert.equal(await hasFocus(target(3)),true,'same recipient retains focus after gaining possession');
    assert.equal(await target(3).getAttribute('aria-disabled'),'true','current holder cannot pass to themself');
    const beforeSecond=await passingTime();
    await passing.keyboard.press('Enter');
    await passing.keyboard.press('Space');
    assert.equal(await passingTime(),beforeSecond,'self-target keyboard activation is ignored');
    await passing.keyboard.press('Shift+Tab');
    assert.equal(await hasFocus(target(2)),true,'normal keyboard order reaches another teammate');
    await passing.keyboard.press('Space');
    assert.equal(await passingTime(),(Math.round(beforeSecond*10)+1)/10,'one deliberate second pass advances exactly one tick');
    await passing.clock.runFor(1000);
    if(!await completion(passing).count()){
      await target(2).focus();
      await passing.keyboard.press('Shift+Tab');
      await passing.keyboard.press('Shift+Tab');
      for(let ticks=0;ticks<10&&!await completion(passing).count();ticks++){
        await passing.keyboard.press('ArrowDown');
        await passing.clock.runFor(100);
      }
    }
    await completion(passing).waitFor({timeout:5000});
    assert.deepEqual(await passing.evaluate(()=>window.submissions),[],'passes never auto-submit');
    await confirm(passing).click();
    const [submission]=await passing.evaluate(()=>window.submissions);
    assert.deepEqual(submission.commands.filter(c=>c.action==='pass'),[
      {tick:1,action:'pass',x:0,y:0,target:3},
      {tick:Math.round(beforeSecond*10)+1,action:'pass',x:0,y:0,target:2}
    ],'confirmation contains only the two deliberate passes');
    await passing.close();
  }
  const hidden=await openFixture(390);
  await openAssisted(hidden);
  await hidden.getByRole('button',{name:'Περιγραφή γηπέδου'}).click();
  const hiddenDescription=hidden.getByTestId('football-iq-field-description');
  await hiddenDescription.waitFor();
  const hiddenDown=hidden.getByRole('button',{name:'Κάτω',exact:true});
  await hiddenDown.focus();
  for(let i=0;i<6;i++){
    await hidden.keyboard.press('ArrowDown');
    await hidden.clock.runFor(100);
  }
  assert.equal(await hiddenDescription.getByRole('listitem').first().textContent(),'Συμπαίκτης 1: αριστερά, χαμηλά','positions follow legal movement across zones');
  await hidden.evaluate(()=>{
    Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
    document.dispatchEvent(new Event('visibilitychange'));
  });
  await hiddenDescription.waitFor({state:'detached'});
  assert.equal(await hidden.getByRole('button',{name:'Περιγραφή γηπέδου'}).count(),0,'hidden document closes the private pitch');
  assert.deepEqual(await hidden.evaluate(()=>window.submissions),[]);
  await hidden.close();
  assert.deepEqual(pageErrors,[],'keyboard fixtures have no uncaught application errors');
  console.log('Football IQ Chromium keyboard audit passed');
}finally{
  await browser?.close();
  await server.close();
}
