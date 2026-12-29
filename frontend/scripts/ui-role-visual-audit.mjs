// Renders five disconnected role UI components in a temporary loopback-only route.
// This deliberately does NOT authenticate, seed private data, or override any access guards.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { existsSync } from 'node:fs';
import { mkdir, readFile, writeFile, rm } from 'node:fs/promises';
import { createServer } from 'node:net';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';
import { chromium } from 'playwright';
import { clubPrimaryTabs, clubTab, desktopSecondaryTabs } from '../src/lib/mobile/navigation.ts';
import { mobileSectionGroups } from '../src/lib/mobile/section-directory.ts';

const frontend = fileURLToPath(new URL('../', import.meta.url));
const auditRoute = path.join(frontend, 'src', 'routes', 'visual-role-audit');
const fixture = path.join(frontend, 'scripts', 'fixtures', 'role-visual-preview.svelte');
const artifacts = process.env.LEFTERIA_UI_ARTIFACTS;
assert.ok(artifacts, 'Set LEFTERIA_UI_ARTIFACTS to an isolated CI artifact directory.');
assert.ok(!existsSync(auditRoute), 'Refusing to overwrite an existing application route.');
assert.ok(path.resolve(auditRoute).startsWith(path.resolve(frontend, 'src', 'routes') + path.sep));
const roles = ['parent', 'player', 'coach', 'fan', 'management'];
// The club shell presents the directory first and then sections in reading order.
// Check the complete authorized set independently of grouping, including duplicates.
function clubMenu(role) {
  const primary=clubPrimaryTabs(role);
  const secondary=desktopSecondaryTabs(role).filter(tab=>clubTab(tab) && !primary.includes(tab));
  const grouped=mobileSectionGroups(role,'desktop').flatMap(group=>group.tabs)
    .filter(tab=>clubTab(tab) && !primary.includes(tab));
  const ordered=['more',...grouped];
  assert.deepEqual([...ordered].sort(),[...secondary].sort(),role+' grouped destinations');
  const all=[...primary,...ordered];
  assert.equal(new Set(all).size,all.length,role+' duplicate destination');
  assert.ok(all.every(tab=>!['social','reels','gamehub','predict'].includes(tab)),role+' FootVers-only destination');
  return {primary,ordered,all};
}
const viewports = [
  {name:'small-phone',width:320,height:640},
  {name:'phone',width:390,height:844},
  {name:'tablet',width:768,height:1024},
  {name:'desktop',width:1280,height:800}
];
let server;
let browser;
const results = [];
const failures = [];
try {
  await mkdir(auditRoute);
  await writeFile(path.join(auditRoute, '+page.svelte'), await readFile(fixture, 'utf8'), {flag:'wx'});
  await mkdir(artifacts, {recursive:true});
  const listener = createServer();
  listener.listen(0, '127.0.0.1');
  await once(listener, 'listening');
  const port = listener.address().port;
  await new Promise((resolve,reject)=>listener.close(error=>error?reject(error):resolve()));
  const base='http://127.0.0.1:' + port;
  server=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
    cwd:frontend,stdio:['ignore','pipe','pipe'],windowsHide:true,
    env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:1',HOST:'127.0.0.1'}
  });
  let logs='';
  server.on('error', error => { logs += String(error); });
  for (const stream of [server.stdout,server.stderr])
    stream.on('data',chunk=>{logs=(logs+chunk.toString()).slice(-6000);});
  let ready=false;
  const startupDeadline=Date.now()+120_000;
  while(Date.now()<startupDeadline){
    assert.equal(server.exitCode,null,'Preview server stopped: '+logs);
    try {
      // The first SSR response can require a cold Svelte compilation.
      const response=await fetch(base+'/visual-role-audit?role=fan',{signal:AbortSignal.timeout(60_000)});
      if(response.ok){ready=true;break;}
    } catch { /* Waiting for local Vite startup. */ }
    await delay(250);
  }
  assert.ok(ready,'Preview route did not start: '+logs);
  browser=await chromium.launch({headless:true,
    ...(process.env.LEFTERIA_UI_BROWSER_EXECUTABLE
      ? {executablePath:process.env.LEFTERIA_UI_BROWSER_EXECUTABLE} : {})});
  for(const viewport of viewports){
    const context=await browser.newContext({
      viewport:{width:viewport.width,height:viewport.height},deviceScaleFactor:1,
      locale:'el-GR',colorScheme:'dark',reducedMotion:'reduce'
    });
    // This preview exercises component geometry without a running API. The authenticated
    // route audit separately verifies fan navigation through real pages and history.
    await context.route('**/app/fan-feed.json',route=>route.fulfill({json:{partial:false,items:[
      {kind:'story',owner:'lefteria_fc',id:'visual-story',title:'Ενημέρωση συλλόγου',summary:null,
        image:'/club/logo512.png',date:'2026-03-04',website:null}
    ]}}));
    for(const role of roles){
      const page=await context.newPage();
      const response=await page.goto(base+'/visual-role-audit?role='+role,{waitUntil:role==='fan'?'domcontentloaded':'networkidle',timeout:60000});
      await page.locator('[data-testid="mobile-app"]').waitFor({timeout:15000});
      await page.getByTestId(role==='parent'?'parent-dashboard-home':role+'-dashboard-home').waitFor();
      if(role==='fan')await page.getByTestId('fan-publication-link').first().waitFor();
      await page.evaluate(()=>document.fonts.ready);
      const snapshot=await page.evaluate(()=>({
        role:document.querySelector('[data-testid="mobile-app"]')?.getAttribute('data-mobile-role'),
        scrollWidth:document.documentElement.scrollWidth,
        clientWidth:document.documentElement.clientWidth,
        navigationCount:document.querySelectorAll('[data-testid^="bottom-tab-"]').length,
        mainCount:document.querySelectorAll('main').length,
        title:document.title
      }));
      const name='role-'+role+'-'+viewport.name+'.png';
      if (process.env.LEFTERIA_UI_SKIP_SCREENSHOTS !== '1')
        await page.screenshot({path:path.join(artifacts,name),animations:'disabled',timeout:30000});
      const status=response?.status()??0;
      results.push({role,viewport:viewport.name,status,...snapshot,screenshot:process.env.LEFTERIA_UI_SKIP_SCREENSHOTS==='1'?null:name,kind:'isolated-component-not-authentication'});
      if(status!==200)failures.push(role+'/'+viewport.name+': HTTP '+status);
      if(snapshot.role!==role)failures.push(role+'/'+viewport.name+': wrong role rendered');
      if(snapshot.mainCount!==1)failures.push(role+'/'+viewport.name+': expected one main landmark');
      if(snapshot.navigationCount<4)failures.push(role+'/'+viewport.name+': missing primary tab controls');
      if(snapshot.scrollWidth>snapshot.clientWidth+2)
        failures.push(role+'/'+viewport.name+': horizontal overflow '+snapshot.scrollWidth+' > '+snapshot.clientWidth);
      const prefix=role+'/'+viewport.name;
      const actualTabs=await page.locator('[data-testid^="bottom-tab-"]').evaluateAll(
        buttons=>buttons.map(button=>button.getAttribute('data-testid')?.replace('bottom-tab-',''))
      );
      const menu=clubMenu(role);
      if(JSON.stringify(actualTabs)!==JSON.stringify(menu.primary))
        failures.push(prefix+': primary tabs differ from permitted role navigation');
      const wide=viewport.width>=1024;
      const dimensions=await page.evaluate(()=>{
        const nav=document.querySelector('[data-testid="bottom-nav"]'),main=document.querySelector('.mobile-content');
        const n=nav.getBoundingClientRect(),m=main.getBoundingClientRect();
        return {navLeft:n.left,navRight:n.right,navTop:n.top,navBottom:n.bottom,
          mainLeft:m.left,mainRight:m.right,mainWidth:m.width,clientWidth:document.documentElement.clientWidth,
          viewportHeight:window.innerHeight,extraVisible:getComputedStyle(document.querySelector('[data-testid="desktop-extra-nav"]')).display!=='none'};
      });
      if(wide){
        if(Math.abs(dimensions.navLeft)>2||Math.abs(dimensions.navRight-dimensions.mainLeft)>2||
          Math.abs(dimensions.mainRight-dimensions.clientWidth)>2||!dimensions.extraVisible)
          failures.push(prefix+': desktop sidebar/content must fill available width '+JSON.stringify(dimensions));
      }else if(dimensions.extraVisible||Math.abs(dimensions.navBottom-dimensions.viewportHeight)>2)
        failures.push(prefix+': compact viewport must retain bottom navigation');
      const active=await page.locator('[data-testid^="bottom-tab-"][aria-current="page"]').count();
      if(active!==1)failures.push(prefix+': expected exactly one active navigation tab');
      const otherControls=page.locator('[data-testid="mobile-create-post"],[data-testid="role-switcher"],[data-testid^="switch-role-"],[data-testid^="profile-switch-role-"]');
      assert.equal(await otherControls.count(),0,prefix+' no account switching or FootVers composer in the club shell');

      // Keyboard entry should expose a usable skip link before the rest of the shell.
      await page.keyboard.press('Tab');
      const skipFocused=await page.evaluate(()=>document.activeElement?.classList.contains('skip-link'));
      if(!skipFocused)failures.push(prefix+': skip-to-content is not the first keyboard stop');
      await page.keyboard.press('Enter');
      const skipped=await page.evaluate(()=>document.activeElement?.tagName==='MAIN');
      if(!skipped)failures.push(prefix+': skip link failed to focus main content');

      const menuTrigger=page.getByTestId('mobile-menu-toggle');
      if(viewport.width < 1024){
        await menuTrigger.click();
        const drawer=page.locator('.app-drawer:modal');
        await drawer.waitFor({state:'visible'});
        const links=await drawer.locator('[data-testid^="drawer-tab-"]').evaluateAll(
          elements=>elements.map(el=>el.dataset.testid.slice('drawer-tab-'.length)));
        assert.deepEqual(links,menu.all,prefix+' menu destinations');
        const box=await drawer.boundingBox();
        assert.ok(box && box.x===0 && box.width<=viewport.width,prefix+' left drawer fits');
        if(viewport.name==='phone')await page.screenshot({path:path.join(artifacts,role+'-drawer.png')});
        const search=drawer.getByTestId('drawer-menu-search');
        await search.fill('αρχικη');
        assert.deepEqual(await drawer.locator('[data-testid^="drawer-tab-"]').evaluateAll(
          elements=>elements.map(el=>el.dataset.testid)),['drawer-tab-home'],prefix+' accent-free menu search');
        await page.keyboard.press('Escape');
        assert.equal(await search.inputValue(),'');
        assert.ok(await drawer.isVisible(),prefix+' first Escape clears search');
        await page.keyboard.press('Escape');
        await drawer.waitFor({state:'hidden'});
        assert.ok(await menuTrigger.evaluate(el=>el===document.activeElement),prefix+' returns focus on close');
      }else{
        const nav=page.getByTestId('bottom-nav');
        const desktop=await nav.locator('[data-testid^="desktop-tab-"]').evaluateAll(
          elements=>elements.map(el=>el.dataset.testid.slice('desktop-tab-'.length)));
        assert.deepEqual(desktop,menu.ordered,prefix+' desktop grouped destinations');
        const crest=await nav.locator('.rail-brand img').boundingBox();
        const first=await nav.locator('[data-testid^="bottom-tab-"]').first().boundingBox();
        assert.ok(crest && first && crest.y+crest.height<=first.y,prefix+' brand above side menu');
        const search=nav.getByTestId('rail-menu-search');
        await search.fill('αρχικη');
        assert.deepEqual(await nav.locator('[data-testid^="bottom-tab-"]').evaluateAll(
          elements=>elements.map(el=>el.dataset.testid)),['bottom-tab-home'],prefix+' desktop search');
        await page.keyboard.press('Escape');
        assert.equal(await search.inputValue(),'');
      }

      // Roles are chosen at sign-in. Exercise both current header actions with a keyboard.
      for(const action of ['profile','notifications']){
        const trigger=page.getByTestId('mobile-'+action);
        assert.ok(await trigger.isVisible(),prefix+' '+action+' visible');
        await trigger.focus();
        await page.keyboard.press('Enter');
        await page.locator('[data-preview-action="'+action+'"]').waitFor({state:'attached'});
        assert.ok(await trigger.evaluate(button=>button===document.activeElement),prefix+' '+action+' keyboard focus');
        assert.equal(await otherControls.count(),0,prefix+' no alternate identity or posting action');
        assert.equal(await page.getByTestId('mobile-app').getAttribute('data-mobile-role'),role);
      }
      await page.close();
    }
    await context.close();
  }
  await writeFile(path.join(artifacts,'role-results.json'),JSON.stringify({results,failures},null,2)+'\n');
  console.log(JSON.stringify({roleSnapshots:results.length,failures}));
  assert.equal(failures.length,0,'Role component preview regressions found; inspect screenshot artifacts.');
} finally {
  await browser?.close();
  if(server && server.exitCode===null) {
    const stopped=once(server,'exit');
    server.kill('SIGTERM');
    await Promise.race([stopped,delay(3000).then(()=>server.kill('SIGKILL'))]);
  }
  if(existsSync(auditRoute)) await rm(auditRoute,{recursive:true,force:true});
}
