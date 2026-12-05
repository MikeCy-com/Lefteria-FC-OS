// Isolated, data-free visual smoke for the public and login experiences.
// This uses only an ephemeral loopback Vite server and never targets Hostinger.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtemp, mkdir, writeFile, rm } from 'node:fs/promises';
import { createServer } from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';
import { chromium } from 'playwright';
import { verifyPlayer360Navigation } from './player360-browser-check.mjs';

const frontend = fileURLToPath(new URL('../', import.meta.url));
const artifacts = process.env.LEFTERIA_UI_ARTIFACTS || await mkdtemp(path.join(os.tmpdir(), 'lefteria-ui-'));
const routes = [
  { name:'home', path:'/', expectedStatus:200 },
  { name:'first-team', path:'/team', expectedStatus:200 },
  { name:'team-schedule', path:'/team?tab=schedule', expectedStatus:200 },
  { name:'team-roster-unavailable', path:'/team?tab=roster', expectedStatus:503 },
  { name:'news', path:'/news', expectedStatus:200 },
  { name:'news-academy', path:'/news?scope=academy', expectedStatus:200 },
  { name:'shop', path:'/shop', expectedStatus:200 },
  { name:'sponsors-unavailable', path:'/sponsors', expectedStatus:503 },
  { name:'partners-unavailable', path:'/partners', expectedStatus:503 },
  { name:'events-unavailable', path:'/events', expectedStatus:503 },
  { name:'potm-unavailable', path:'/vote', expectedStatus:200 },
  { name:'seasons-unavailable', path:'/seasons', expectedStatus:503 },
  { name:'academy', path:'/academy', expectedStatus:200 },
  { name:'academy-groups-unavailable', path:'/academy/groups', expectedStatus:503 },
  { name:'academy-philosophy', path:'/academy/philosophy', expectedStatus:200 },
  { name:'about', path:'/about', expectedStatus:200 },
  { name:'contact', path:'/contact', expectedStatus:200 },
  { name:'academy-registration', path:'/academy/registration', expectedStatus:200 },
  { name:'privacy', path:'/privacy', expectedStatus:200 },
  { name:'web-app-access', path:'/login', expectedStatus:200 },
  { name:'app-login', path:'/app/login', expectedStatus:200 },
  { name:'admin-login', path:'/admin/login', expectedStatus:200 }
];
const viewports = [
  { name:'phone', width:390, height:844 },
  { name:'tablet', width:768, height:1024 },
  { name:'desktop', width:1440, height:900 },
  // Actual reference compositions supplied by the club (desktop 1672×941).
  { name:'reference', width:1672, height:941 },
  { name:'4k', width:3840, height:2160 }
];

/* No production content or API mutation: simulate a validated published
 * WYSIWYG theme in a throwaway Chromium context and inspect computed CSS. */
async function verifyPublishedThemeControls(browser, base) {
  const context = await browser.newContext({viewport:{width:1440,height:900},reducedMotion:'reduce'});
  try {
    const page=await context.newPage();
    await page.goto(base+'/',{waitUntil:'domcontentloaded'});
    const computed=await page.evaluate(()=>{
      const site=document.querySelector('[data-testid="public-site"]');
      const tile=document.querySelector('[data-testid="public-destinations"] .public-destination');
      const tiles=document.querySelector('[data-testid="public-destinations"]');
      const button=document.querySelector('.public-hero-actions .public-button');
      const motto=document.querySelector('[data-testid="home-brand-interval"]');
      const header=document.querySelector('.public-header');
      const heading=document.querySelector('.public-hero-copy h1');
      const headingTwo=document.querySelector('[data-testid="public-destinations"] h2');
      const paragraph=document.querySelector('[data-testid="public-hero-description"]');
      const navigation=document.querySelector('.public-rail nav a');
      const navButton=document.querySelector('.public-rail nav button');
      const footerHeading=document.querySelector('.public-footer-grid h2');
      const footerLink=document.querySelector('.public-footer-account a');
      const footerAppButton=document.querySelector('.public-footer-app .public-app-open');
      const footerAppHeading=document.querySelector('.public-footer-app h4');
      const footerAppKicker=document.querySelector('.public-app-kicker');
      if(!site||!tile||!tiles||!button||!motto||!header||!heading||!headingTwo||!paragraph||!navigation||!navButton||!footerHeading||!footerLink||!footerAppButton||!footerAppHeading||!footerAppKicker)
        throw Error('missing real public UI nodes');
      site.setAttribute('data-global-design','true');
      for(const [key,value] of Object.entries({
        '--lf-color-bg':'#f5f5f0','--lf-color-text':'#151515',
        '--lf-color-accent':'#145db3','--lf-color-surface':'#ffffff',
        '--lf-color-border':'#666666','--lf-color-muted':'#4d4d4d',
        '--lf-color-link':'#145db3','--lf-layout-card-radius':'24px',
        '--lf-layout-button-radius':'16px','--lf-layout-card-gap':'40px',
        '--lf-layout-motto-height':'160px','--lf-layout-page-max-width':'1120px',
        '--lf-layout-page-side-padding':'32px','--lf-layout-page-margin-top':'48px',
        '--lf-layout-page-margin-bottom':'64px','--lf-h1-family':'Georgia,serif',
        '--lf-h1-desktop':'44px','--lf-h1-mobile':'30px',
        '--lf-h1-weight':'700','--lf-h1-line':'1.2',
        '--lf-h2-family':'Georgia,serif','--lf-h2-desktop':'33px','--lf-h2-mobile':'27px',
        '--lf-h2-weight':'600','--lf-h2-line':'1.35',
        '--lf-p-family':'Georgia,serif','--lf-p-desktop':'17px','--lf-p-mobile':'15px',
        '--lf-p-weight':'400','--lf-p-line':'1.6',
        '--lf-nav-family':'Georgia,serif','--lf-nav-desktop':'16px',
        '--lf-nav-mobile':'14px','--lf-nav-weight':'500','--lf-nav-line':'1.35',
        '--lf-h4-family':'Georgia,serif','--lf-h4-desktop':'19px','--lf-h4-mobile':'17px',
        '--lf-h4-weight':'700','--lf-h4-line':'1.2',
        '--lf-caption-family':'Georgia,serif','--lf-caption-desktop':'11px','--lf-caption-mobile':'10px',
        '--lf-caption-weight':'600','--lf-caption-line':'1.4',
        '--lf-button-family':'Georgia,serif','--lf-button-desktop':'16px',
        '--lf-button-mobile':'14px','--lf-button-weight':'700','--lf-button-line':'1.2'
      }))site.style.setProperty(key,value);
      const sampleCard=document.createElement('div');sampleCard.className='card';site.appendChild(sampleCard);
      const sampleLegacyButton=document.createElement('button');sampleLegacyButton.className='btn-primary';site.appendChild(sampleLegacyButton);
      const sampleInput=document.createElement('input');sampleInput.type='text';site.appendChild(sampleInput);
      const style=x=>getComputedStyle(x);
      return {
        legacyCardRadius:style(sampleCard).borderTopLeftRadius,
        legacyButtonRadius:style(sampleLegacyButton).borderTopLeftRadius,
        nativeInputRadius:style(sampleInput).borderTopLeftRadius,
        h2Size:style(headingTwo).fontSize,h2Family:style(headingTwo).fontFamily,
        paragraphSize:style(paragraph).fontSize,paragraphFamily:style(paragraph).fontFamily,
        navigationSize:style(navigation).fontSize,navigationFamily:style(navigation).fontFamily,
        navButtonSize:style(navButton).fontSize,navButtonFamily:style(navButton).fontFamily,
        footerHeadingSize:style(footerHeading).fontSize,footerLinkSize:style(footerLink).fontSize,
        footerAppHeadingSize:style(footerAppHeading).fontSize,footerAppButtonSize:style(footerAppButton).fontSize,
        footerAppKickerSize:style(footerAppKicker).fontSize,
        buttonSize:style(button).fontSize,buttonFamily:style(button).fontFamily,
        tileRadius:style(tile).borderTopLeftRadius,
        tilesGap:style(tiles).columnGap,
        buttonRadius:style(button).borderTopLeftRadius,
        mottoHeight:style(motto).minHeight,
        headingSize:style(heading).fontSize,
        headingFamily:style(heading).fontFamily,
        headerBackground:style(header).backgroundColor,
        accent:style(site).getPropertyValue('--public-gold').trim(),
        bodyBackground:style(site).backgroundColor,
        nativePageTop:style(document.querySelector('.public-main')).paddingTop,
        nativePageBottom:style(document.querySelector('.public-main')).paddingBottom,
        globalWidth:style(site).getPropertyValue('--public-content-width').trim(),
        globalSide:style(site).getPropertyValue('--public-page-gutter').trim()
      };
    });
    assert.equal(computed.tileRadius,'24px','Published card radius must override redesign');
    assert.equal(computed.legacyCardRadius,'24px','Original generic cards must inherit global card radius');
    assert.equal(computed.legacyButtonRadius,'16px','Original generic buttons must inherit global button radius');
    assert.equal(computed.nativeInputRadius,'16px','Native inputs must inherit global control radius');
    assert.equal(computed.h2Size,'33px','Published H2 role must override original destination heading');
    assert.match(computed.h2Family,/Georgia/,'Published H2 font family must override original');
    assert.equal(computed.paragraphSize,'17px','Published paragraph size must override original');
    assert.match(computed.paragraphFamily,/Georgia/,'Published paragraph family must override original');
    assert.equal(computed.navigationSize,'16px','Published navigation size must override original');
    assert.match(computed.navigationFamily,/Georgia/,'Published navigation font must override original');
    assert.equal(computed.navButtonSize,'16px','Published navigation role must also control menu buttons');
    assert.match(computed.navButtonFamily,/Georgia/);
    assert.equal(computed.footerHeadingSize,'19px','Footer navigation uses the compact published heading role');
    assert.equal(computed.footerAppHeadingSize,'19px','Footer app title uses the same compact heading role');
    assert.equal(computed.footerAppButtonSize,'16px','Footer app action uses the published button role');
    assert.equal(computed.footerAppKickerSize,'11px','Footer app kicker uses the published caption role');
    assert.equal(computed.footerLinkSize,'16px','Account links use the same published navigation role');
    assert.equal(computed.buttonSize,'16px','Published button size must override original');
    assert.match(computed.buttonFamily,/Georgia/,'Published button font must override original');
    assert.equal(computed.tilesGap,'40px','Published card spacing must override redesign');
    assert.equal(computed.buttonRadius,'16px','Published button radius must override redesign');
    assert.equal(computed.mottoHeight,'160px','Published motto height must override redesign');
    assert.equal(computed.nativePageTop,'48px','Native public page must follow global top margin');
    assert.equal(computed.nativePageBottom,'64px','Native public page must follow global bottom margin');
    assert.equal(computed.globalWidth,'1120px','Native content width must inherit published global setting');
    assert.equal(computed.globalSide,'32px','Native side padding must inherit published global setting');
    assert.equal(computed.headingSize,'44px','Published H1 size must override redesign');
    assert.match(computed.headingFamily,/Georgia/,'Published H1 family must override redesign');
    assert.equal(computed.bodyBackground,'rgb(245, 245, 240)');
    assert.ok(computed.accent.includes('#145db3')||computed.accent.includes('20, 93, 179'),
      'Brand accent must resolve from published WYSIWYG setting');
    return computed;
  } finally { await context.close(); }
}

/* Verify native templates, not only the homepage: a published tenant palette
 * must win over old page-local styles for the same nondefault light theme. */
async function verifyNativeThemePages(browser, base) {
  const context=await browser.newContext({viewport:{width:1440,height:900},reducedMotion:'reduce'});
  const checked=[];
  try {
    const page=await context.newPage();
    for(const {route,selector,property,expected,centered} of [
      {route:'/academy',selector:'.academy-key-figures',property:'backgroundColor',expected:'rgb(255, 255, 255)'},
      {route:'/academy/registration',selector:'.registration-card',property:'backgroundColor',expected:'rgb(255, 255, 255)'},
      {route:'/contact',selector:'.contact-lead',property:'color',expected:'rgb(77, 77, 77)'},
      {route:'/team?tab=schedule',selector:'.matches-reference-tabs a[aria-current="page"]',property:'backgroundColor',expected:'rgb(20, 93, 179)'},
      {route:'/about',selector:'.source-about .max-w-7xl',property:'maxWidth',expected:'1120px'},
      {route:'/shop',selector:'.shop-container',property:'width',expected:'1120px'},
      {route:'/team',selector:'.public-page-heading.team-heading',property:'paddingLeft',centered:true}
    ]) {
      await page.goto(base+route,{waitUntil:'domcontentloaded'});
      const actual=await page.evaluate(({selector,property,centered})=>{
        const site=document.querySelector('[data-testid="public-site"]');
        const element=document.querySelector(selector);
        if(!site||!element)throw Error('Missing native page element: '+selector);
        site.setAttribute('data-global-design','true');
        for(const [key,value] of Object.entries({
          '--lf-color-bg':'#f5f5f0','--lf-color-text':'#151515',
          '--lf-color-accent':'#145db3','--lf-color-surface':'#ffffff',
          '--lf-color-border':'#666666','--lf-color-muted':'#4d4d4d',
          '--lf-color-link':'#145db3',
          '--lf-layout-page-max-width':'1120px',
          '--lf-layout-page-side-padding':'32px',
          '--lf-layout-gutter':'28px'
        }))site.style.setProperty(key,value);
        const actual=getComputedStyle(element)[property];
        if(!centered)return actual;
        const vars=getComputedStyle(site);
        const maxWidth=parseFloat(vars.getPropertyValue('--lf-layout-page-max-width'));
        const minSide=parseFloat(vars.getPropertyValue('--lf-layout-page-side-padding'));
        return {actual, expectedInset:Math.max(minSide,(element.getBoundingClientRect().width-maxWidth)/2)};
      },{selector,property,centered});
      if(expected!==undefined)assert.equal(actual,expected,route+' '+selector+' ignores published '+property);
      if(centered)assert.ok(Math.abs(parseFloat(actual.actual)-actual.expectedInset)<1.5,
        route+' '+selector+' does not center the published page max width: '+JSON.stringify(actual));
      checked.push({route,selector,actual});
    }
    return checked;
  }finally{await context.close();}
}

async function verifyAppInstall(browser, base, artifacts) {
  const checks = [];
  const context = await browser.newContext({ viewport:{width:390,height:844}, reducedMotion:'reduce', locale:'el-GR' });
  try {
    const page = await context.newPage();
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.goto(base + '/', { waitUntil:'domcontentloaded' });
    // Registration is performed by the root onMount: wait for hydration, not a timer.
    await page.waitForFunction(async () => !!await navigator.serviceWorker.getRegistration('/'));
    await page.getByTestId('consent-decline').click();
    await page.getByTestId('cookie-consent').waitFor({state:'hidden'});
    const install = page.getByTestId('official-app-install');
    await install.waitFor();
    await page.evaluate(() => {
      document.body.style.setProperty('overflow', 'auto', 'important');
      document.body.style.setProperty('padding-right', '7px');
    });
    const original = await page.evaluate(() => ({
      overflow:document.body.style.getPropertyValue('overflow'),
      priority:document.body.style.getPropertyPriority('overflow'),
      padding:document.body.style.getPropertyValue('padding-right')
    }));
    await install.click();
    const dialog = page.getByRole('dialog', { name:'Η επίσημη εφαρμογή Λευτεριά FC' });
    await dialog.waitFor({state:'visible'});
    assert.equal(await dialog.getByRole('link', { name:'Συνέχεια στην εφαρμογή →' }).getAttribute('href'), '/app');
    assert.equal(await page.evaluate(() => document.body.style.overflow), 'hidden');
    await page.screenshot({path:path.join(artifacts,'app-install-help-phone.png'),fullPage:true});
    await page.keyboard.press('Escape');
    await dialog.waitFor({state:'hidden'});
    await page.waitForFunction(() => document.body.style.overflow === 'auto');
    assert.deepEqual(await page.evaluate(() => ({
      overflow:document.body.style.getPropertyValue('overflow'),
      priority:document.body.style.getPropertyPriority('overflow'),
      padding:document.body.style.getPropertyValue('padding-right')
    })), original);
    assert.equal(await install.evaluate(element => document.activeElement === element), true);
    checks.push('unsupported browser guidance, app link, Escape, focus and scroll restoration');

    await install.click();
    await dialog.getByRole('button', { name:'Κλείσιμο οδηγιών εγκατάστασης' }).click();
    await dialog.waitFor({state:'hidden'});
    await page.waitForFunction(() => document.body.style.overflow === 'auto');
    assert.equal(await install.evaluate(element => document.activeElement === element), true);
    checks.push('explicit close restores focus and scroll');

    const prevented = await page.evaluate(() => {
      window.installPromptCalls = 0;
      const event = new Event('beforeinstallprompt', {cancelable:true});
      event.prompt = () => { window.installPromptCalls++; return Promise.resolve(); };
      event.userChoice = Promise.resolve({outcome:'dismissed'});
      window.dispatchEvent(event);
      return event.defaultPrevented;
    });
    assert.equal(prevented, true);
    await install.click();
    await page.waitForFunction(() => !document.querySelector('[data-testid="official-app-install"]').disabled);
    assert.equal(await page.evaluate(() => window.installPromptCalls), 1);
    assert.equal(await dialog.isVisible(), false);
    await install.click();
    await dialog.waitFor({state:'visible'});
    assert.equal(await page.evaluate(() => window.installPromptCalls), 1);
    await page.keyboard.press('Escape');
    checks.push('single-use native prompt from button gesture with dismissed fallback');

    await page.evaluate(() => window.dispatchEvent(new Event('appinstalled')));
    const opened = page.getByTestId('official-app-open');
    await opened.waitFor();
    assert.equal(await opened.getAttribute('href'), '/app');
    assert.equal(await install.count(), 0);
    checks.push('installed state opens the existing app');

    const manifestResponse = await context.request.get(base + '/manifest.webmanifest');
    assert.equal(manifestResponse.status(), 200);
    assert.match(manifestResponse.headers()['content-type'] ?? '', /application\/(?:manifest\+json|json)/);
    const manifest = await manifestResponse.json();
    assert.equal(manifest.start_url, '/app'); assert.equal(manifest.scope, '/');
    assert.equal(manifest.id,'/lefteria-fc-os');
    assert.ok(manifest.icons.some(icon => icon.sizes==='192x192' && icon.src==='/os/icon-192.png'));
    assert.ok(manifest.icons.some(icon => icon.sizes==='512x512' && icon.src==='/os/icon-512.png'));
    const worker = await context.request.get(base + '/app-service-worker.js');
    assert.equal(worker.status(), 200);
    assert.match(worker.headers()['content-type'] ?? '', /(?:text|application)\/javascript/);
    const icon = manifest.icons.find(item => item.sizes === 'any');
    assert.ok(icon);
    const iconResponse = await context.request.get(base + icon.src);
    assert.equal(iconResponse.status(), 200);
    assert.match(iconResponse.headers()['content-type'] ?? '', /image\/svg\+xml/);
    assert.equal(await page.evaluate(async src => {
      const image = new Image(); image.src = src; await image.decode();
      return image.naturalWidth >= 512 && image.naturalHeight >= 512;
    }, icon.src), true);
    checks.push('manifest, worker MIME types and decoded installation icon');
    assert.deepEqual(errors, [], 'Install page browser errors');
  } finally { await context.close(); }

  const apple = await browser.newContext({
    viewport:{width:390,height:844},
    userAgent:'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Version/18.0 Mobile/15E148 Safari/604.1',
    isMobile:true, hasTouch:true, reducedMotion:'reduce'
  });
  try {
    const page = await apple.newPage();
    await page.goto(base + '/', { waitUntil:'domcontentloaded' });
    await page.waitForFunction(async () => !!await navigator.serviceWorker.getRegistration('/'));
    await page.getByTestId('consent-decline').click();
    await page.getByTestId('cookie-consent').waitFor({state:'hidden'});
    await page.getByTestId('official-app-install').click();
    const dialog = page.getByRole('dialog', {name:'Η επίσημη εφαρμογή Λευτεριά FC'});
    await dialog.waitFor({state:'visible'});
    assert.match(await dialog.innerText(), /Safari/);
    assert.match(await dialog.innerText(), /Προσθήκη στην οθόνη Αφετηρίας/);
    await page.screenshot({path:path.join(artifacts,'app-install-ios-guidance.png'),fullPage:true});
    assert.equal(await page.getByTestId('official-android-apk').count(), 0);
    checks.push('iPhone browser guidance without offering an Android APK');
  } finally { await apple.close(); }

  const android = await browser.newContext({
    viewport:{width:390,height:844}, isMobile:true, hasTouch:true,
    userAgent:'Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36'
  });
  try {
    let officialRequests = 0;
    // Never contact production during this check, even if the UI regresses.
    await android.route('https://lefteriafc.cy/**', route => { officialRequests++; return route.abort(); });
    const page = await android.newPage();
    await page.goto(base + '/', {waitUntil:'domcontentloaded'});
    await page.waitForFunction(async () => !!await navigator.serviceWorker.getRegistration('/'));
    await page.getByTestId('consent-decline').click();
    await page.getByTestId('cookie-consent').waitFor({state:'hidden'});
    await page.evaluate(() => {
      window.installPromptCalls = 0;
      const event = new Event('beforeinstallprompt', {cancelable:true});
      event.prompt = () => { window.installPromptCalls++; return Promise.resolve(); };
      event.userChoice = Promise.resolve({outcome:'dismissed'});
      window.dispatchEvent(event);
    });
    await page.getByTestId('official-app-install').click();
    await page.waitForFunction(() => !document.querySelector('[data-testid="official-app-install"]').disabled);
    assert.equal(await page.evaluate(() => window.installPromptCalls), 1);
    assert.equal(await page.getByTestId('official-android-apk').count(), 0);
    assert.equal(officialRequests, 0);
    await page.screenshot({path:path.join(artifacts,'app-install-android-os.png'),fullPage:true});
    checks.push('Android prompts native installation of current OS app without legacy APK or production requests');
  } finally { await android.close(); }

  return checks;
}


function colorLuminance(cssColor) {
  const numbers = cssColor.match(/[0-9.]+/g)?.slice(0,3).map(Number) ?? [];
  if (numbers.length !== 3) throw new Error('Cannot measure CSS color ' + cssColor);
  const channels = numbers.map(value => {
    const channel = value / 255;
    return channel <= .04045 ? channel / 12.92 : ((channel + .055) / 1.055) ** 2.4;
  });
  return channels[0] * .2126 + channels[1] * .7152 + channels[2] * .0722;
}

function textContrast(foreground, background) {
  const a = colorLuminance(foreground), b = colorLuminance(background);
  return (Math.max(a,b) + .05) / (Math.min(a,b) + .05);
}

// The real admin layout + auth controller run in a browser against an isolated
// Vite server. A synthetic authorized /auth/me response exercises the actual
// authenticated rendering path, without credentials or production API access.
// This does not substitute for a real staging auth/session penetration test.
async function verifyAuthenticatedAdminNavigation(browser, base, artifacts) {
  const measurements = [];
  const session = {
    user:{
      id:'11111111-1111-4111-8111-111111111111',username:'visual-admin',name:'Visual Audit',
      role:'super_admin',permissions:['*:*'],
      organizations:[
        {id:'lefteria_fc',name:'Lefteria FC'},
        {id:'lefteria_fc_academy',name:'Lefteria FC Academy'}
      ]
    },
    expires_at:'2090-01-01T00:00:00Z'
  };
  for (const viewport of [
    {name:'phone',width:390,height:844},
    {name:'tablet',width:768,height:1024},
    {name:'desktop',width:1440,height:900},
    {name:'4k',width:3840,height:2160}
  ]) {
    const context = await browser.newContext({
      viewport:{width:viewport.width,height:viewport.height},
      locale:'el-GR',colorScheme:'dark',reducedMotion:'reduce'
    });
    try {
      const page = await context.newPage();
      let savedDrill=null;
      const editorialErrors=[];const editorialReads={news:0,drafts:0,hub:0};
      page.on('pageerror',error=>editorialErrors.push(error.message));
      await page.route('**/api/admin/**',route => {
        const pathname = new URL(route.request().url()).pathname;
        if (pathname === '/api/admin/auth/me') {
          return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify(session)});
        }
        if (pathname.replace(/\/$/,'') === '/api/admin/academy/drills') {
          if(route.request().method()==='POST'){
            const body=route.request().postDataJSON();
            const coaching_content=JSON.parse(body.coaching_content_json);
            savedDrill={id:'11111111-1111-4111-8111-111111111112',organization_id:'lefteria_fc_academy',title:body.title,
              category:body.category,age_band:body.age_band,duration_minutes:body.duration_minutes,objective:body.objective,
              instructions:body.instructions,version:1,status:'draft',coaching_content};
            return route.fulfill({status:201,contentType:'application/json',body:JSON.stringify(savedDrill)});
          }
          const query=new URL(route.request().url()).searchParams;
          return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify({
            organization_id:'lefteria_fc_academy',drills:savedDrill&&query.get('status')==='draft'?[savedDrill]:[],next_offset:null})});
        }
        if(pathname==='/api/admin/website/news'||pathname==='/api/admin/website/news-drafts'||pathname==='/api/admin/hub/editorial'){
          const q=new URL(route.request().url()).searchParams,owner=q.get('organization_id');
          const body=pathname.endsWith('/news')?(editorialReads.news++,{items:[],total:0,offset:Number(q.get('offset')),limit:Number(q.get('limit'))}):
            pathname.endsWith('/news-drafts')?(editorialReads.drafts++,{organization_id:owner,drafts:[]}):
            (editorialReads.hub++,{organization_id:owner,items:[]});
          return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify(body)});
        }
        if(pathname==='/api/admin/football/audiences'){
          const owner=new URL(route.request().url()).searchParams.get('organization_id');
          return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify({
            organization_id:owner,ready:true,unassigned_players:0,groups:[{
              id:'11111111-1111-4111-8111-111111111119',name:'Synthetic Group',
              kind:owner==='lefteria_fc_academy'?'academy_group':'team',active_players:0
            }]
          })});
        }
        if (pathname === '/api/admin/pos/catalog') {
          const owner=new URL(route.request().url()).searchParams.get('organization_id');
          return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify({
            organization_id:owner,categories:[],products:[]
          })});
        }
        return route.fulfill({status:503,contentType:'application/json',body:'{"code":"isolated_backend_unavailable"}'});
      });
      const response = await page.goto(base+'/admin',{waitUntil:'domcontentloaded',timeout:30000});
      assert.equal(response?.status(),200);
      const sidebar = page.getByTestId('admin-structured-navigation');
      await sidebar.waitFor({state:'visible',timeout:20000});
      // The new sidebar is deliberately compact: only work-area headers show
      // until a user opens a permission-scoped, single-level disclosure.
      const websiteCategory = page.getByTestId('admin-website-category');
      await websiteCategory.waitFor({state:'visible'});
      assert.equal(await page.getByTestId('admin-news-link').isVisible(),false,
        'Collapsed website category must hide its child links');
      await websiteCategory.click();
      await page.getByTestId('admin-news-link').waitFor({state:'visible'});
      assert.equal(await page.getByTestId('admin-hub-link').isVisible(),false,
        'Unselected sections should remain collapsed by default');
      await page.evaluate(() => document.fonts.ready);
      const values = await sidebar.evaluate(nav => {
        const tool = nav.querySelector('[data-testid="admin-news-link"]');
        const section = nav.querySelector('[data-testid="admin-website-navigation"] .admin-nav-section');
        const category = nav.querySelector('[data-testid="admin-website-category"]');
        if (!tool || !section || !category) throw new Error('Missing authorized navigation elements');
        const linkCss = getComputedStyle(tool), navCss = getComputedStyle(nav);
        const navRect = nav.getBoundingClientRect();
        return {
          fontSize:parseFloat(linkCss.fontSize),
          sectionSize:parseFloat(getComputedStyle(section).fontSize),
          categorySize:parseFloat(getComputedStyle(category).fontSize),
          linkHeight:tool.getBoundingClientRect().height,
          categoryHeight:category.getBoundingClientRect().height,
          linkColor:linkCss.color,navColor:navCss.backgroundColor,
          sidebarWidth:navRect.width,
          sidebarScrollWidth:nav.scrollWidth, sidebarClientWidth:nav.clientWidth,
          pageWidth:document.documentElement.scrollWidth,viewportWidth:document.documentElement.clientWidth,
          linkCount:nav.querySelectorAll('a').length,
          openCount:nav.querySelectorAll('details[open]').length
        };
      });
      // Every authenticated admin route uses the same full-width content rail.
      // The usable pane must not stop at an arbitrary 1200–1800px cap or have
      // unequal left/right padding. Validate on phone, tablet, desktop and 4K.
      const contentMetrics = await page.locator('#admin-main').evaluate(main => {
        const parent=main.parentElement;
        const rect=main.getBoundingClientRect();
        const parentRect=parent.getBoundingClientRect();
        const css=getComputedStyle(main);
        return {
          width:rect.width, availableWidth:parentRect.right - rect.left,
          padLeft:parseFloat(css.paddingLeft),padRight:parseFloat(css.paddingRight),
          rightGap:parentRect.right - rect.right,
          boxSizing:css.boxSizing
        };
      });
      assert.ok(Math.abs(contentMetrics.rightGap)<=2,
        viewport.name+' admin content does not fill its available width');
      assert.ok(Math.abs(contentMetrics.padLeft-contentMetrics.padRight)<=1,
        viewport.name+' admin left and right gutters differ');
      assert.equal(contentMetrics.boxSizing,'border-box');
      assert.ok(contentMetrics.width>0);
      assert.ok(values.fontSize >= 14,
        viewport.name+' nav child link font is too small');
      assert.ok(values.sectionSize >= 14,
        viewport.name+' nav section link font is too small');
      assert.ok(values.categorySize >= (viewport.width <= 720 ? 16 : 17),
        viewport.name+' nav category heading is too small');
      assert.ok(values.categorySize > values.fontSize,
        viewport.name+' category heading must be larger than its links');
      assert.ok(values.linkHeight >= 44 && values.categoryHeight >= 44,
        viewport.name+' navigation targets must reach 44px');
      assert.equal(values.openCount,1,viewport.name+' only the selected work area should be open');
      assert.ok(values.linkCount >= 12,'All granted admin modules should remain reachable');
      assert.ok(textContrast(values.linkColor,values.navColor) >= 4.5,
        viewport.name+' navigation contrast below WCAG AA');
      assert.ok(values.pageWidth <= values.viewportWidth + 2,
        viewport.name+' authenticated admin overflows document');
      if (viewport.width <= 720)
        assert.ok(values.sidebarScrollWidth <= values.sidebarClientWidth + 2,
          'Mobile admin menu should not depend on an overflowing horizontal link rail');
      else assert.ok(values.sidebarWidth >= (viewport.width <= 920 ? 250 : 260),
        'Sidebar rail became too narrow');
      if (viewport.width > 720) {
        const expectedWidth = viewport.width >= 2560 ? 280 : viewport.width <= 920 ? 250 : 260;
        assert.ok(Math.abs(values.sidebarWidth - expectedWidth) <= 2,
          viewport.name+' admin sidebar width no longer matches shared compact rail');
      }
      const news = page.getByTestId('admin-news-link');
      // :focus-visible intentionally follows keyboard modality. A synthetic
      // focus() call immediately after clicking the disclosure is pointer
      // modality in Chromium, not an accessible keyboard interaction.
      await news.focus();
      await page.keyboard.press('Tab');
      await page.keyboard.press('Shift+Tab');
      const focus = await news.evaluate(link => {
        const css = getComputedStyle(link);
        return {focused:document.activeElement === link, outlineWidth:parseFloat(css.outlineWidth),outlineStyle:css.outlineStyle};
      });
      assert.ok(focus.focused && focus.outlineWidth >= 3 && focus.outlineStyle !== 'none',
        viewport.name + ' nav keyboard focus is not visible');
      await page.keyboard.press('Tab');
      assert.equal(await page.evaluate(() => document.activeElement?.tagName), 'A',
        'Keyboard Tab should move to the next accessible navigation link');
      const screenshot = 'admin-auth-sidebar-' + viewport.name + '.png';
      await page.screenshot({path:path.join(artifacts,screenshot),fullPage:true,animations:'disabled',timeout:30000});
      measurements.push({viewport:viewport.name,screenshot,...values,contrast:Math.round(textContrast(values.linkColor,values.navColor)*100)/100});
      for (const [route,testid] of [
        ['users','admin-users-directory'],['staff','admin-staff-workspace'],
        ['drills','central-academy-drills'],['territories?organization_id=lefteria_fc_academy','admin-football-territories']
      ]) {
        const response=await page.goto(base+'/admin/'+route,{waitUntil:'domcontentloaded',timeout:30000});
        assert.equal(response?.status(),200);
        const workspace=page.getByTestId(testid);
        await workspace.waitFor({state:'visible',timeout:20000});
        await page.evaluate(()=>document.fonts.ready);
        const metrics=await workspace.evaluate(el=>{
          const main=el.closest('#admin-main'),m=main.getBoundingClientRect(),r=el.getBoundingClientRect();
          const css=getComputedStyle(main),h=getComputedStyle(el.querySelector('h1')),body=getComputedStyle(el);
          return {left:r.left-m.left-parseFloat(css.paddingLeft),right:m.right-r.right-parseFloat(css.paddingRight),
            width:r.width,headingFont:h.fontFamily,headingSize:h.fontSize,bodyFont:body.fontFamily,
            headingColor:h.color,documentWidth:document.documentElement.scrollWidth,viewportWidth:document.documentElement.clientWidth};
        });
        assert.ok(Math.abs(metrics.left)<=2&&Math.abs(metrics.right)<=2,viewport.name+' '+route+' mismatched inner workspace gutters: '+JSON.stringify(metrics));
        assert.ok(metrics.headingFont.includes('Fira Sans Extra Condensed'),route+' heading typography');
        assert.ok(metrics.bodyFont.includes('Manrope'),route+' body typography');
        assert.ok(metrics.documentWidth<=metrics.viewportWidth+2,viewport.name+' '+route+' document overflow');
        const image='admin-'+testid+'-'+viewport.name+'.png';
        await page.screenshot({path:path.join(artifacts,image),fullPage:true,animations:'disabled',timeout:30000});
        measurements.push({viewport:viewport.name,route,screenshot:image,...metrics});
      }
      if(viewport.name==='phone'||viewport.name==='desktop'){
        await page.goto(base+'/admin/drills',{waitUntil:'domcontentloaded'});
        await page.getByText('Δεν βρέθηκαν ασκήσεις.',{exact:true}).waitFor({state:'visible',timeout:20000});
        await page.getByTestId('admin-new-drill').click();
        await page.getByLabel('Τίτλος',{exact:true}).fill('Synthetic passing diagram');
        await page.getByLabel('Στόχος',{exact:true}).fill('Pass and move');
        await page.getByLabel('Οδηγίες',{exact:true}).fill('Pass to the second player.');
        await page.getByRole('button',{name:'Διάγραμμα & κίνηση',exact:true}).click();
        const editor=page.getByTestId('drill-animation-editor');
        await editor.getByRole('button',{name:'+ Δημιουργία διαγράμματος',exact:true}).click();
        await editor.getByTestId('animation-object-kind').selectOption('ball');
        await editor.getByRole('button',{name:'+ Προσθήκη',exact:true}).click();
        await editor.getByRole('button',{name:'+ Βήμα',exact:true}).click();
        await editor.getByLabel('X',{exact:true}).fill('80');
        await editor.getByLabel('Y',{exact:true}).fill('70');
        await editor.getByRole('button',{name:'▶ Αναπαραγωγή',exact:true}).click();
        await editor.getByRole('button',{name:'Παύση',exact:true}).click();
        await editor.getByRole('button',{name:'▶ Συνέχεια',exact:true}).waitFor({state:'visible'});
        await editor.getByRole('button',{name:'↺ Αρχή',exact:true}).click();
        await editor.getByRole('button',{name:'3D · Πλάγια',exact:true}).click();
        await editor.getByTestId('drill-perspective-pitch').waitFor({state:'visible'});
        await editor.getByRole('button',{name:'3D · Διαγώνια',exact:true}).click();
        await page.screenshot({path:path.join(artifacts,'admin-drill-perspective-'+viewport.name+'.png'),fullPage:true,animations:'disabled',timeout:30000});
        await editor.getByRole('button',{name:'2D · Κάτοψη',exact:true}).click();
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'Drill editor horizontal overflow');
        await page.screenshot({path:path.join(artifacts,'admin-drill-animation-'+viewport.name+'.png'),fullPage:true,animations:'disabled',timeout:30000});
        await page.getByRole('button',{name:'Αποθήκευση πρόχειρου',exact:true}).click();
        await page.getByText('Η νέα έκδοση αποθηκεύτηκε: Πρόχειρο.',{exact:true}).waitFor({state:'visible',timeout:20000});
        assert.deepEqual(savedDrill.coaching_content.animation.objects,['player','ball']);
        assert.deepEqual(savedDrill.coaching_content.animation.frames[1].positions[1],{x:80,y:70});
        await page.getByText('Synthetic passing diagram',{exact:true}).waitFor({state:'visible'});
        measurements.push({viewport:viewport.name,route:'drill-animation-editor',status:'passed'});
      }
      if(viewport.name==='phone'||viewport.name==='desktop'){
        editorialErrors.length=0;
        await page.goto(base+'/admin/news#news-drafts',{waitUntil:'domcontentloaded'});
        await page.getByTestId('admin-news-drafts-empty').waitFor({state:'visible',timeout:20000});
        const newsNav=page.getByTestId('admin-news-workspace-navigation');
        await page.getByRole('button',{name:'+ ΝΕΟ ΠΡΟΧΕΙΡΟ',exact:true}).click();
        const draft=page.getByTestId('admin-news-draft-form');
        await draft.getByLabel('Τίτλος',{exact:true}).fill('Synthetic unsaved news');
        const priorDraftReads=editorialReads.drafts;
        await newsNav.locator('a[href="#news-published"]').click();
        await page.getByTestId('admin-news-empty').waitFor({state:'visible'});
        assert.equal(await draft.isVisible(),false);
        await page.goBack();await draft.waitFor({state:'visible'});
        assert.equal(await draft.getByLabel('Τίτλος',{exact:true}).inputValue(),'Synthetic unsaved news');
        assert.equal(editorialReads.drafts,priorDraftReads,'Editing/tab navigation must not reload draft list');
        await page.screenshot({path:path.join(artifacts,'admin-news-drafts-'+viewport.name+'.png'),fullPage:true,animations:'disabled',timeout:30000});
        await page.goto(base+'/admin/hub',{waitUntil:'domcontentloaded'});
        await page.getByText('Δεν υπάρχουν καταχωρίσεις.',{exact:true}).waitFor({state:'visible',timeout:20000});
        const hubNav=page.getByTestId('admin-hub-workspace-navigation');
        const priorHubReads=editorialReads.hub;
        await hubNav.locator('a[href="#hub-create"]').click();
        await page.locator('#hub-create').waitFor({state:'visible'});
        assert.equal(await page.locator('#hub-library').isVisible(),false);
        await page.locator('#hub-create input[maxlength="180"]').fill('Synthetic unsaved lesson');
        await hubNav.locator('a[href="#hub-ai"]').click();
        await page.locator('#hub-ai').waitFor({state:'visible'});
        await page.goBack();await page.locator('#hub-create').waitFor({state:'visible'});
        assert.equal(await page.locator('#hub-create input[maxlength="180"]').inputValue(),'Synthetic unsaved lesson');
        assert.equal(editorialReads.hub,priorHubReads,'HUB tabs must not reissue list reads');
        assert.deepEqual(editorialErrors,[],'Authenticated editorial routes must not crash');
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'HUB horizontal overflow');
        await page.screenshot({path:path.join(artifacts,'admin-hub-create-'+viewport.name+'.png'),fullPage:true,animations:'disabled',timeout:30000});
        measurements.push({viewport:viewport.name,route:'news-and-hub-editorial-navigation',status:'passed'});
        const groupPath='/admin/groups?organization_id=lefteria_fc_academy&group_id=11111111-1111-4111-8111-111111111119';
        await page.goto(base+groupPath+'&tab=players',{waitUntil:'domcontentloaded'});
        const groupNav=page.getByTestId('admin-group-tabs');
        await groupNav.waitFor({state:'visible',timeout:20000});
        const roster=groupNav.getByTestId('admin-group-players-link');
        assert.equal(await roster.getAttribute('aria-current'),'page');
        const matches=groupNav.getByTestId('admin-group-matches-link');
        await matches.click();
        await page.waitForURL(url=>url.searchParams.get('tab')==='matches');
        await page.waitForFunction(()=>document.querySelector('[data-testid="admin-group-matches-link"]')?.getAttribute('aria-current')==='page');
        assert.equal(new URL(page.url()).searchParams.get('group_id'),'11111111-1111-4111-8111-111111111119');
        await page.goBack();
        await page.waitForFunction(()=>document.querySelector('[data-testid="admin-group-players-link"]')?.getAttribute('aria-current')==='page');
        await page.goForward();
        await page.waitForFunction(()=>document.querySelector('[data-testid="admin-group-matches-link"]')?.getAttribute('aria-current')==='page');
        await page.reload({waitUntil:'domcontentloaded'});
        await page.waitForFunction(()=>document.querySelector('[data-testid="admin-group-matches-link"]')?.getAttribute('aria-current')==='page');
        assert.deepEqual(editorialErrors,[],'Group workspace navigation must not crash');
        measurements.push({viewport:viewport.name,route:'group-workspace-history',status:'passed'});
      }
      if(viewport.name==='desktop'){
        await page.goto(base+'/admin/finance?organization_id=lefteria_fc_academy#finance-supplier-bills',{waitUntil:'domcontentloaded'});
        const financeNav=page.getByTestId('finance-workspace-navigation');
        await financeNav.waitFor({state:'visible',timeout:20000});
        await page.locator('#finance-supplier-bills').waitFor({state:'visible'});
        assert.equal(await page.locator('#finance-overview').isVisible(),false,'Finance deep link must hide inactive overview');
        await financeNav.locator('a[href="#finance-overview"]').click();
        await page.locator('#finance-overview').waitFor({state:'visible'});
        assert.equal(await page.locator('#finance-supplier-bills').isVisible(),false,'Finance tab must switch panels instead of scroll');
        await page.goBack();
        await page.locator('#finance-supplier-bills').waitFor({state:'visible'});
        await page.goto(base+'/admin/pos#pos-categories-heading',{waitUntil:'domcontentloaded'});
        const posNav=page.getByRole('navigation',{name:'Γρήγορες ενέργειες POS'});
        await posNav.waitFor({state:'visible',timeout:20000});
        await page.getByTestId('admin-pos-category-editor').waitFor({state:'visible'});
        assert.equal(await page.locator('#pos-basket').isVisible(),false,'POS category deep link must hide basket');
        await page.getByRole('button',{name:'Προσθήκη κατηγορίας',exact:true}).click();
        await page.locator('#pos-category-name').fill('Synthetic draft');
        await posNav.locator('a[href="#pos-products-heading"]').click();
        await page.getByTestId('admin-pos-product-editor').waitFor({state:'visible'});
        assert.equal(await page.getByTestId('admin-pos-category-editor').isVisible(),false);
        await posNav.locator('a[href="#pos-categories-heading"]').click();
        await page.getByTestId('admin-pos-category-editor').waitFor({state:'visible'});
        assert.equal(await page.locator('#pos-category-name').inputValue(),'Synthetic draft','Tab switching must retain unsaved form state');
        await page.screenshot({path:path.join(artifacts,'admin-pos-category-workspace-desktop.png'),fullPage:true,animations:'disabled',timeout:30000});
        measurements.push({viewport:viewport.name,route:'finance-and-pos-section-switching',status:'passed'});
      }
    } finally {await context.close();}
  }
  // The same controller must not expose unrelated modules to an Academy editor
  // without the finance/club/football grants.
  const context = await browser.newContext({viewport:{width:1440,height:900}});
  try {
    const page = await context.newPage();
    const editor = {...session,user:{...session.user,role:'editor',permissions:['news:read'],
      organizations:[{id:'lefteria_fc_academy',name:'Lefteria FC Academy'}]}};
    await page.route('**/api/admin/**',route => route.fulfill({
      status:new URL(route.request().url()).pathname==='/api/admin/auth/me'?200:503,
      contentType:'application/json',body:JSON.stringify(new URL(route.request().url()).pathname==='/api/admin/auth/me'?editor:{code:'unavailable'})
    }));
    await page.goto(base+'/admin',{waitUntil:'domcontentloaded'});
    await page.getByTestId('admin-website-category').click();
    await page.getByTestId('admin-news-link').waitFor({state:'visible'});
    assert.equal(await page.getByTestId('admin-payabl-link').count(),0,'Editor must not see finance');
    assert.equal(await page.getByTestId('admin-groups-link').count(),0,'Editor must not see Academy groups without grants');
    assert.equal(await page.getByTestId('admin-club-link').count(),0,'Editor must not see club settings without grants');
    measurements.push({viewport:'restricted-academy-editor',permissionGates:'verified'});
  } finally {await context.close();}
  return measurements;
}

let server;
let browser;
let ownArtifacts = !process.env.LEFTERIA_UI_ARTIFACTS;
let failures = [];
try {
  await mkdir(artifacts, { recursive:true });
  const probe = createServer();
  probe.listen(0, '127.0.0.1');
  await once(probe, 'listening');
  const port = probe.address().port;
  await new Promise((resolve, reject) => probe.close(error => error ? reject(error) : resolve()));
  const base = 'http://127.0.0.1:' + port;
  server = spawn(process.execPath, ['node_modules/vite/bin/vite.js', '--host', '127.0.0.1', '--port', String(port), '--strictPort'], {
    cwd:frontend, stdio:['ignore','pipe','pipe'], windowsHide:true,
    env:{...process.env, INTERNAL_API_ORIGIN:'http://127.0.0.1:1', HOST:'127.0.0.1'}
  });
  let serverLogs = '';
  for (const stream of [server.stdout, server.stderr]) stream.on('data', chunk => {
    serverLogs = (serverLogs + chunk.toString()).slice(-4000);
  });
  let ready = false;
  for (let attempt = 0; attempt < 120; attempt++) {
    assert.equal(server.exitCode, null, 'Dev server exited: ' + serverLogs);
    try {
      const response = await fetch(base + '/app/login', { signal:AbortSignal.timeout(1500) });
      if (response.ok) { ready = true; break; }
    } catch { /* Starting */ }
    await delay(250);
  }
  assert.ok(ready, 'UI server did not start: ' + serverLogs);
  browser = await chromium.launch({headless:true});
  if(process.argv.includes('--player360-only')){
    console.log(JSON.stringify(await verifyPlayer360Navigation(browser,base)));
  }else{
  const results = [];
  for (const viewport of viewports) {
    const context = await browser.newContext({
      viewport:{width:viewport.width,height:viewport.height},
      deviceScaleFactor:1,
      reducedMotion:'reduce',
      locale:'el-GR',
      colorScheme:'dark'
    });
    for (const route of routes) {
      const page = await context.newPage();
      const url = base + route.path;
      // Synthetic anonymous response exercises the actual login form, without credentials or a backend.
      if (route.name === 'admin-login') {
        await page.route('**/api/admin/auth/me', request => request.fulfill({status:401,contentType:'application/json',body:'{}'}));
      }
      const response = await page.goto(url, { waitUntil:'domcontentloaded', timeout:30000 });
      await page.locator('body').waitFor();
      if (route.name === 'admin-login') await page.getByTestId('admin-login-username').waitFor();
      if (route.name === 'app-login') await page.getByTestId('phone-step').waitFor();
      await page.evaluate(() => document.fonts.ready);
      const typography = await page.evaluate(async () => {
        const faces = await document.fonts.load('italic 800 32px "Fira Sans Extra Condensed"', 'ΛΕΥΤΕΡΙΑ');
        return {
          italicLoaded: faces.length > 0 && faces.every(face => face.status === 'loaded'),
          headings: [...document.querySelectorAll('h1,h2')].slice(0,12).map(element => {
            const style = getComputedStyle(element);
            return {text:element.textContent?.slice(0,80),family:style.fontFamily,size:style.fontSize,weight:style.fontWeight,style:style.fontStyle,lineHeight:style.lineHeight};
          })
        };
      });
      if (!typography.italicLoaded) failures.push(route.path + ' ' + viewport.name + ': real Greek italic font did not load');
      // Lefteria-FC source public skin uses Fira Sans body and condensed Fira
      // display: keep 16px reading baseline and 38px/58px catalog headings.
      // A former live-screenshot snapshot used Manrope; the source-repository
      // CSS is now the explicit migration reference.
      const publicFont = await page.evaluate(() => {
        const root = document.querySelector('.public-site');
        const headline = document.querySelector('[data-testid="academy-groups-hero"] h1, .catalog-heading h1');
        return root ? {
          family:getComputedStyle(root).fontFamily,
          size:parseFloat(getComputedStyle(root).fontSize),
          headlineSize:headline ? parseFloat(getComputedStyle(headline).fontSize) : null
        } : null;
      });
      if(publicFont) {
        if(await page.getByTestId('public-site').getAttribute('data-experience')!=='stadium')
          failures.push(route.path+' '+viewport.name+': public page missing Stadium experience');
        if(!publicFont.family.replace(/^['\"]/, '').startsWith('Fira Sans') || publicFont.size !== 16)
          failures.push(route.path+' '+viewport.name+': source public Fira Sans 16px mismatch: '+JSON.stringify(publicFont));
        if(publicFont.headlineSize !== null) {
          const originalSize = viewport.width <= 650 ? 38 : 58;
          if(Math.abs(publicFont.headlineSize-originalSize) > .5)
            failures.push(route.path+' '+viewport.name+': measured original heading '+originalSize+'px vs '+publicFont.headlineSize+'px');
        }
      }
      // Public footer navigation is contextual: Academy pages cannot inherit
      // the First Team's single-city banner or links to its roster/results.
      if(route.name === 'academy' || route.name === 'first-team'){
        const footer = page.getByTestId('footer');
        const footerScope = await footer.getAttribute('data-organization');
        const bannerLabel = (await page.getByTestId('public-city-banner').locator('strong').innerText()).trim();
        if(route.name === 'academy'){
          if(footerScope !== 'lefteria_fc_academy' || bannerLabel !== 'ΑΚΑΔΗΜΙΑ' ||
              await page.getByTestId('footer-nav-team').count() !== 0 ||
              await page.getByTestId('footer-nav-groups').count() !== 1)
            failures.push('Academy: footer must keep verified Academy city/link scope '+JSON.stringify({footerScope,bannerLabel}));
        }else if(footerScope !== 'lefteria_fc' || bannerLabel !== 'ΛΕΜΕΣΟΣ' ||
            await page.getByTestId('footer-nav-team').count() !== 1){
          failures.push('First Team: footer must keep First Team navigation '+JSON.stringify({footerScope,bannerLabel}));
        }
      }
      const metrics = await page.evaluate(() => ({
        scrollWidth:document.documentElement.scrollWidth,
        clientWidth:document.documentElement.clientWidth,
        title:document.title,
        main:document.querySelectorAll('main').length
      }));
      // Typography audit: source screenshots exposed oversized display type.
      // Check actual computed CSS, not just tokens, at every viewport including
      // phone and 4K. Body text and the fixed Academy groups baseline stay intact.
      const displayType = await page.evaluate(kind => {
        const selectors = {
          home:'.home-reference .public-hero-copy h1',
          academy:'.academy-intro h1',
          'first-team':'.team-heading:not(.matches-reference-heading) > h1',
          'team-schedule':'.matches-reference-banner h1',
          'app-login':'.login-welcome h2'
        };
        const selector = selectors[kind];
        if (!selector) return null;
        const element = document.querySelector(selector);
        return element ? {
          selector,px:Math.round(parseFloat(getComputedStyle(element).fontSize)*10)/10,
          text:element.textContent?.trim().slice(0,65)
        } : {selector,px:null};
      },route.name);
      if(displayType) {
        const caps = {
          home:viewport.width<=767?47:80,
          academy:viewport.width<=767?55:76,
          'first-team':viewport.width<=767?55:76,
          'team-schedule':viewport.width<=767?40:68,
          'app-login':viewport.width<=720?35:57
        };
        const cap=caps[route.name];
        if(displayType.px===null || !Number.isFinite(displayType.px) || displayType.px>cap)
          failures.push(route.path+' '+viewport.name+': display typography '+JSON.stringify(displayType)+' exceeds '+cap+'px');
      }
      // Source reference pictures are 1672×941. Measure actual browser
      // geometry against their major visible regions without pretending
      // that bounds alone establish photographic/pixel parity.
      let referenceLayout = null;
      if (viewport.name === 'reference' &&
          ['admin-login','app-login','academy-registration','home','contact','first-team'].includes(route.name)) {
        referenceLayout = await page.evaluate(kind => {
          const rect = selector => {
            const element = document.querySelector(selector);
            if (!element) return null;
            const r = element.getBoundingClientRect();
            return {x:Math.round(r.x),y:Math.round(r.y),
              width:Math.round(r.width),height:Math.round(r.height),
              bottom:Math.round(r.bottom),right:Math.round(r.right)};
          };
          const result = {
            viewport:{width:innerWidth,height:innerHeight},
            documentHeight:document.documentElement.scrollHeight,
            adminHeader:rect('.admin-access-header'),
            adminStory:rect('.admin-signin-story'),
            adminPanel:rect('.admin-signin-grid>.admin-panel'),
            adminAction:rect('[data-testid="admin-login-submit"]'),
            adminFooter:rect('.admin-access-footer'),
            memberSidebar:rect('.login-sidebar'),
            memberTopbar:rect('.login-topbar'),
            memberWelcome:rect('.login-welcome'),
            memberPanel:rect('.login-form-panel'),
            memberRoles:rect('.login-audience-grid'),
            memberAction:rect('[data-testid="request-otp-btn"]'),
            memberBenefits:rect('.login-benefits'),
            registrationSteps:rect('[data-testid="step-indicator"]'),
            registrationCard:rect('[data-testid="form-card"]'),
            hero:rect('.public-hero-stage,.home-hero,.hero,.public-hero'),
            heroCopy:rect('.home-reference .public-hero-copy'),
            publicRail:rect('.public-rail'),
            publicTopbar:rect('.public-header'),
            homeFixture:rect('[data-testid="public-hero-fixture"]'),
            homeTiles:rect('[data-testid="public-destinations"]'),
            homeMotto:rect('[data-testid="home-brand-interval"]'),
            homeSupporter:rect('[data-testid="public-supporter-banner"]'),
            homeNews:rect('[data-testid="public-home-news"]'),
            homeMatchShowcase:rect('[data-testid="home-match-showcase"]'),
            teamHeading:rect('.team-heading:not(.matches-reference-heading)'),
            teamCover:rect('[data-testid="team-heading-photo"]'),
            teamTabs:rect('.team-heading .team-tabs')
          };
          if (kind === 'app-login') result.roleButtons =
            document.querySelectorAll('.login-audience-grid button').length;
          return result;
        },route.name);
        if (route.name==='home') {
          const {hero,heroCopy:copy,homeFixture:fixture,publicRail:rail,publicTopbar:top,homeTiles:tiles,
            homeMotto:motto,homeSupporter:supporter,homeNews:news,homeMatchShowcase:showcase}=referenceLayout;
          if(!hero||!rail||!top||!tiles||!motto||!supporter||!news){
            failures.push('home 1672×941: one or more reference sections are missing');
          }else{
            if(rail.width<150||rail.width>160)
              failures.push('home: club rail should be 154px wide (actual '+rail.width+')');
            if(top.height<60||top.height>68)
              failures.push('home: reference topbar should be 64px tall (actual '+top.height+')');
            if(hero.y<59||hero.y>70||hero.height<590||hero.height>950)
              failures.push('home: Stadium editorial hero must be spacious, responsive and contained '+JSON.stringify(hero));
            if(tiles.y<hero.bottom-2||tiles.y>hero.bottom+12||tiles.height<210||tiles.height>380)
              failures.push('home: immersive photo destinations should follow the hero '+JSON.stringify(tiles));
            if(!fixture || !copy || fixture.width<290 || fixture.width>410 ||
               fixture.height<200 || fixture.right > hero.right+2 ||
               fixture.x < copy.right+12)
              failures.push('home: next-match must not overlap the editorial headline '+JSON.stringify({fixture,hero,copy}));
            if(motto.y<tiles.bottom-2 || motto.y>tiles.bottom+4 || motto.height<120 || motto.height>400)
              failures.push('home: club identity and live-data pulse must follow destinations '+JSON.stringify(motto));
            if(supporter.y<motto.bottom-2||supporter.y>motto.bottom+100||supporter.height<120)
              failures.push('home: original supporter artwork must follow the retained identity band '+JSON.stringify({supporter,motto}));
            if(news.y<supporter.bottom-2||news.y>supporter.bottom+100)
              failures.push('home: CMS news must follow the original supporter banner '+JSON.stringify({news,supporter}));
            if(showcase&&showcase.y<news.bottom-2)
              failures.push('home: original next/last match showcase must follow news');
            if(Math.abs(top.x-rail.width)>2)
              failures.push('home: topbar should begin at the rail boundary');
          }
        }
        if (route.name==='first-team') {
          const {teamHeading,teamCover,teamTabs}=referenceLayout;
          if(!teamHeading||!teamCover||!teamTabs ||
            teamHeading.height<320 ||
            teamCover.height<teamHeading.height-2 ||
            teamCover.width<teamHeading.width-2 ||
            teamTabs.height<44 ||
            teamTabs.bottom>teamHeading.bottom+4) {
            failures.push('first-team: photographic club hero and working tabs are not aligned '+JSON.stringify({teamHeading,teamCover,teamTabs}));
          }
        }
        if (route.name==='admin-login') {
          const {adminHeader:header,adminPanel:panel,adminAction:action,adminFooter:footer,documentHeight} = referenceLayout;
          if (!header||!panel||!action||!footer)
            failures.push('admin login 1672×941: missing reference sections');
          else {
            if (header.height<50||header.height>85)
              failures.push('admin login: reference topbar differs sharply in height');
            if (panel.x<825 || panel.width<560 || panel.x+panel.width>1680)
              failures.push('admin login: right login panel is not in the reference column');
            if (panel.y>150 || panel.bottom>875)
              failures.push('admin login: panel obscured below the reference viewport');
            if (action.bottom>890)
              failures.push('admin login: submit action requires the user to scroll');
            if (footer.y>910)
              failures.push('admin login: bottom support/footer strip is below the viewport');
            if (documentHeight>viewport.height+3)
              failures.push('admin login: page scrolls in reference desktop viewport ('+documentHeight+' > '+viewport.height+')');
          }
        }
        if (route.name==='app-login') {
          const {memberSidebar:rail,memberTopbar:top,memberWelcome:welcome,
            memberPanel:panel,memberRoles:roles,memberAction:action,memberBenefits:benefits,roleButtons} = referenceLayout;
          if(!rail||!top||!welcome||!panel||!roles||!action||!benefits)
            failures.push('member login: missing photographic/role or benefits reference sections');
          else {
            if(rail.width<140||rail.width>160)
              failures.push('member login: reference vertical club navigation is not ~154px');
            if(top.height<50||top.height>85)
              failures.push('member login: top header height is not the reference size');
            if(panel.x<800||panel.width<570||panel.right>1672)
              failures.push('member login: role/OTP form outside the reference right column');
            if(panel.y>180||roles.y>410)
              failures.push('member login: role choices not visible at top of form');
            if(roleButtons!==3)
              failures.push('member login: missing one of the three photographic audience cards');
            if(action.bottom>850)
              failures.push('member login: OTP request is below first reference viewport');
            if(benefits.y>960)
              failures.push('member login: reference app benefits section pushed below the fold');
          }
        }
      }
      // Record real computed styles per public page and section; a single
      // global CSS assertion cannot detect oversized nested headings, gutters
      // or inconsistent card padding. Evidence stays in isolated CI artifacts.
      const sectionDesign = await page.evaluate(() => {
        const site = document.querySelector('.public-site');
        if (!site) return null;
        const details = (node) => {
          const css = getComputedStyle(node);
          const box = node.getBoundingClientRect();
          return {
            tag:node.tagName.toLowerCase(),
            className:typeof node.className==='string'?node.className.slice(0,120):'',
            fontFamily:css.fontFamily,fontSize:css.fontSize,fontWeight:css.fontWeight,
            fontStyle:css.fontStyle,lineHeight:css.lineHeight,letterSpacing:css.letterSpacing,
            color:css.color,backgroundColor:css.backgroundColor,
            padding:[css.paddingTop,css.paddingRight,css.paddingBottom,css.paddingLeft],
            margin:[css.marginTop,css.marginRight,css.marginBottom,css.marginLeft],
            width:Math.round(box.width),left:Math.round(box.left),
            maxWidth:css.maxWidth
          };
        };
        const candidates = [
          '.public-header','.public-rail','.public-main','.public-footer',
          '.public-page-heading','.public-section','.section-heading',
          '.public-news-grid','.public-group-grid','.public-group-card',
          '.article-body','.public-hero-stage'
        ];
        const sections = candidates.flatMap(selector =>
          [...site.querySelectorAll(selector)].slice(0,20).map(element => ({
            selector,...details(element),
            heading:(element.matches('h1,h2,h3')?element:
              element.querySelector('h1,h2,h3')) || null
          })).map(({heading,...item})=>({
            ...item,heading:heading?details(heading):null
          }))).slice(0,90);
        return {root:details(site),sections};
      });
      if (sectionDesign && (!sectionDesign.root.fontFamily.includes('Fira Sans') ||
          !sectionDesign.root.color || sectionDesign.root.width<=0)) {
        failures.push(route.path+' '+viewport.name+': invalid public design root');
      }
      if (route.name==='about' && sectionDesign) {
        const aboutHeadings=sectionDesign.sections
          .filter(item=>item.selector==='.section-heading' && item.heading)
          .map(item=>parseFloat(item.heading.fontSize));
        if(aboutHeadings.length!==2 || aboutHeadings.some(size=>size<20||size>34))
          failures.push('About '+viewport.name+': section headings differ from the shared Academy hierarchy: '+JSON.stringify(aboutHeadings));
      }
      const screenshot = `${route.name}-${viewport.name}.png`;
      await page.screenshot({path:path.join(artifacts,screenshot),fullPage:true,animations:'disabled',timeout:30000});
      const status = response?.status() ?? 0;
      results.push({route:route.path,viewport:viewport.name,width:viewport.width,status,...metrics,typography,publicFont,displayType,referenceLayout,sectionDesign,screenshot});
      // Status assertions distinguish real rendering from a redirect, missing page, or server error.
      // The isolated backend is intentionally absent: the roster must render its explicit 503 fallback.
      if (status !== route.expectedStatus) failures.push(`${route.path} ${viewport.name}: HTTP ${status}, expected ${route.expectedStatus}`);
      if (metrics.scrollWidth > metrics.clientWidth + 2) failures.push(`${route.path} ${viewport.name}: horizontal overflow ${metrics.scrollWidth} > ${metrics.clientWidth}`);
      if (metrics.main < 1 && route.name !== 'app-login') failures.push(`${route.path} ${viewport.name}: missing main landmark`);
      if (!metrics.title.trim()) failures.push(`${route.path} ${viewport.name}: empty document title`);
      // Real Chromium search check at phone + reference desktop widths.
      // Search remains organization-specific even when the news API is absent.
      if (['academy','first-team'].includes(route.name) &&
          ['phone','reference'].includes(viewport.name)) {
        // The audit navigates with DOMContentLoaded for screenshot speed.
        // Wait for client hydration before exercising a real event handler,
        // then retry a few times instead of mistaking SSR markup for a click.
        await page.waitForLoadState('load',{timeout:12000}).catch(()=>{});
        const trigger=page.getByTestId('public-search-open');
        const dialog=page.getByTestId('public-search-dialog');
        let opened=false;
        for(let attempt=0;attempt<3 && !opened;attempt++){
          await trigger.click();
          try {await dialog.waitFor({state:'visible',timeout:2000});opened=true;}
          catch { /* allow client hydration to complete */ }
        }
        if(!opened) {
          failures.push(route.name+' '+viewport.name+': search did not open after client hydration');
        }else{
        const contextText=await page.getByTestId('public-search-context').innerText();
        const input=page.getByTestId('public-search-input');
        if(route.name==='academy'){
          if(!contextText.includes('Ακαδημία'))
            failures.push('Academy search context is not Academy-scoped on '+viewport.name);
          await input.fill('ΑΠΟΤΕΛΕΣΜΑΤΑ');
          if(await page.getByTestId('public-search-results').locator('a[href="/team?tab=results"]').count()!==0)
            failures.push('Academy search exposed First Team results on '+viewport.name);
          await input.fill('Ηλικιακά τμήματα');
          if(await page.getByTestId('public-search-result-academy-groups').count()!==1)
            failures.push('Academy search lost its age-group directory on '+viewport.name);
        }else{
          if(!contextText.includes('Πρώτη ομάδα'))
            failures.push('First Team search context is not club-scoped on '+viewport.name);
          await input.fill('ΑΠΟΤΕΛΕΣΜΑΤΑ');
          if(await page.getByTestId('public-search-results').locator('a[href="/team?tab=results"]').count()!==1)
            failures.push('First Team search lost verified match results link on '+viewport.name);
          await input.fill('Ηλικιακά τμήματα');
          if(await page.getByTestId('public-search-result-academy-groups').count()!==0)
            failures.push('First Team search exposed Academy groups on '+viewport.name);
        }
        const countText=await page.getByTestId('public-search-count').innerText();
        if(!/(?:αποτέλεσμα|αποτελέσματα)/u.test(countText))
          failures.push('Search live result counter is absent on '+viewport.name);
        // Preserve a real, inspectable screenshot of the open search surface.
        await input.fill(route.name==='academy' ? 'Ηλικιακά τμήματα' : 'ΑΠΟΤΕΛΕΣΜΑΤΑ');
        await page.screenshot({
          path:path.join(artifacts,route.name+'-search-'+viewport.name+'.png'),
          animations:'disabled',timeout:30000
        });
        await page.keyboard.press('Escape');
        await page.getByTestId('public-search-dialog').waitFor({state:'hidden'});
        }
      }
      await page.close();
    }
    await context.close();
  }
  let publishedTheme={};
  try {publishedTheme=await verifyPublishedThemeControls(browser,base);}
  catch(error){failures.push('Published WYSIWYG theme override: '+(error.stack??error.message));}
  let nativeThemePages=[];
  try {nativeThemePages=await verifyNativeThemePages(browser,base);}
  catch(error){failures.push('Native WYSIWYG palette override: '+(error.stack??error.message));}
  let installation = [];
  try { installation = await verifyAppInstall(browser, base, artifacts); }
  catch (error) { failures.push('App installation: ' + (error.stack ?? error.message)); }
  let adminNavigation=[];
  try { adminNavigation=await verifyAuthenticatedAdminNavigation(browser,base,artifacts); }
  catch(error) { failures.push('Authenticated admin sidebar visual check: '+(error.stack ?? error.message)); }
  let player360Navigation=[];
  try { player360Navigation=await verifyPlayer360Navigation(browser,base); }
  catch(error) { failures.push('Academy Player 360 browser check: '+(error.stack ?? error.message)); }
  await writeFile(path.join(artifacts, 'results.json'), JSON.stringify({ results, publishedTheme, nativeThemePages, installation, adminNavigation, player360Navigation, failures }, null, 2) + '\n');
  console.log(JSON.stringify({results:results.length,installation,failures},null,2));
  assert.equal(failures.length,0,'UI viewport smoke detected regressions; inspect results.json and screenshots');
  }
} finally {
  await browser?.close();
  if (server && server.exitCode === null) {
    const stopped = once(server,'exit');
    server.kill('SIGTERM');
    await Promise.race([stopped,delay(3000).then(()=>server.kill('SIGKILL'))]);
  }
  if (ownArtifacts) await rm(artifacts,{recursive:true,force:true});
}
