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
try{
  await server.listen();
  browser=await chromium.launch();
  const origin=new URL(server.resolvedUrls.local[0]).origin;
  async function openFixture(width=1280){
    const page=await browser.newPage({viewport:{width,height:width===390?844:900},reducedMotion:'reduce'});
    await page.route('**/*',route=>new URL(route.request().url()).origin===origin?route.continue():route.abort());
    await page.clock.install({time:new Date('2026-12-03T08:00:01Z')});
    await page.clock.pauseAt(new Date('2026-12-03T08:00:02Z'));
    await page.goto(origin+path);
    return page;
  }
  const completion=(page)=>page.getByRole('heading',{name:'Η άσκηση ολοκληρώθηκε',exact:true});
  const confirm=(page)=>page.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος',exact:true});
  const hasFocus=(control)=>control.evaluate(node=>document.activeElement===node);
  const page=await openFixture();
  const movement=page.getByRole('group',{name:'Κίνηση παίκτη'});
  const right=movement.getByRole('button',{name:'Δεξιά',exact:true});
  await right.waitFor({timeout:5000});
  // Start with keyboard navigation, not a programmatic focus repair.
  for(let i=0;i<5;i++)await page.keyboard.press('Tab');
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
    await flightRight.waitFor({timeout:5000});
    for(let i=0;i<5;i++)await flight.keyboard.press('Tab');
    assert.equal(await hasFocus(flightRight),true);
    for(let i=0;i<8;i++){
      await flight.keyboard.press('ArrowDown');
      await flight.clock.runFor(100);
    }
    await flight.getByRole('button',{name:'Πάσα στον παίκτη 2',exact:true}).click();
    assert.match(await flight.locator('.game-meta strong').first().textContent(),/^0\.9 /);
    await flight.getByText('Η μπάλα ταξιδεύει…',{exact:true}).waitFor();
    const preserveClose=focusedControl==='close';
    const toggle=flight.getByTestId('football-iq-toggle-pause');
    const chosen=resuming?toggle:preserveClose?close:focusedControl==='pass'?flight.getByRole('button',{name:'Πάσα στον παίκτη 2',exact:true}):flightRight;
    if(resuming){
      await toggle.click();
      assert.equal(await toggle.textContent().then(t=>t.trim()),'Συνέχεια άσκησης');
      await flight.getByRole('status').filter({hasText:'Η άσκηση είναι σε παύση.'}).waitFor();
      const ball=flight.locator('svg .ball');
      const pausedPosition=await ball.getAttribute('style');
      await flightRight.focus();
      await flight.keyboard.press('ArrowDown');
      await flight.keyboard.press('Enter');
      await flight.clock.runFor(1000);
      assert.match(await flight.locator('.game-meta strong').first().textContent(),/^0\.9 /,'paused flight adds no ticks');
      assert.equal(await ball.getAttribute('style'),pausedPosition,'the ball does not advance while paused');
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
  for(const width of [390,1280]){
    const passing=await openFixture(width);
    const target=(id)=>passing.getByRole('button',{name:'Πάσα στον παίκτη '+id,exact:true});
    const passingTime=async()=>Number((await passing.locator('.game-meta strong').first().textContent()).split('/')[0]);
    const ballInFlight=passing.getByText('Η μπάλα ταξιδεύει…',{exact:true});
    await target(3).waitFor({timeout:5000});
    const disclosure=passing.getByRole('button',{name:'Περιγραφή γηπέδου'});
    const description=passing.getByTestId('football-iq-field-description');
    assert.equal(await disclosure.getAttribute('aria-expanded'),'false');
    assert.equal(await description.isVisible(),false,'field description is optional');
    assert.equal(await description.getByRole('listitem',{includeHidden:true}).count(),0,'closed description renders no positions');
    for(let i=0;i<12&&!await hasFocus(disclosure);i++)await passing.keyboard.press('Tab');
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
    await passing.keyboard.press('Shift+Tab');
    await passing.keyboard.press('Shift+Tab');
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
  console.log('Football IQ Chromium keyboard audit passed');
}finally{
  await browser?.close();
  await server.close();
}
