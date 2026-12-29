// Isolated, data-free visual smoke for the public and login experiences.
// This uses only an ephemeral loopback Vite server and never targets Hostinger.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { mkdtemp, mkdir, writeFile, rm } from 'node:fs/promises';
import { createServer } from 'node:net';
import { createServer as createFixtureServer } from 'node:http';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { setTimeout as delay } from 'node:timers/promises';
import { chromium } from 'playwright';
import { ADMIN_ROLE_NAMES } from '../src/lib/admin/permissions.ts';
import { assertClubTypefaces } from './club-typeface-browser-check.mjs';
import { verifyPublicPartnerDirectory } from './public-partner-directory-browser-check.mjs';
import { verifyPosTerminalSms } from './pos-terminal-sms-browser-check.mjs';
import { verifyPlayer360Navigation, verifyLocationPlayer360Progress } from './player360-browser-check.mjs';
import { verifyAdminCoachingOrganization } from './admin-coaching-organization-browser-check.mjs';
import { verifyCoachPhotoRefresh } from './admin-coach-photo-browser-check.mjs';
import { verifyAdminFacilityDirectory } from './admin-facility-directory-browser-check.mjs';
import { verifyAdminClubMedia } from './admin-club-media-browser-check.mjs';
import { verifyAdminPosProductMedia } from './admin-pos-product-media-browser-check.mjs';
import { verifyAdminShopImages } from './admin-shop-images-browser-check.mjs';
import { verifyDrillGraphics } from './drill-graphics-browser-check.mjs';
import { resolveVisualAuditScope, assertDrillGraphicsCoverage } from './ui-visual-audit-scope.mjs';
import { educationalCatalog } from '../src/lib/mobile/training-achievements.ts';

const {scope,runRoutes,runDrillGraphics,reportFile} = resolveVisualAuditScope(process.argv.slice(2));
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
  { name:'registration-legacy', path:'/registration', expectedStatus:200 },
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
// Independent pixel expectations for the three native title roles in
// public-section-type.css. Keep role assignment tied to the audited routes.
function nativeTitleSize(name, width) {
  if (['home','first-team','academy'].includes(name))
    return width <= 767 ? Math.min(64, Math.max(32, .1025 * width))
      : Math.min(92, Math.max(46, .05 * width));
  if (['team-schedule','team-roster-unavailable','news','news-academy','shop','potm-unavailable',
       'academy-groups-unavailable','academy-philosophy','about','contact'].includes(name))
    return Math.min(72, Math.max(36, 24 + .028 * width));
  return Math.min(56, Math.max(32, 24 + .019 * width));
}

const routeFilter = process.env.LEFTERIA_UI_ROUTE_FILTER?.trim();
const viewportFilter = process.env.LEFTERIA_UI_VIEWPORT_FILTER?.trim();
const skipScreenshots = process.env.LEFTERIA_UI_SKIP_SCREENSHOTS === '1';
const selectedRoutes = routeFilter
  ? routes.filter(route => route.name === routeFilter || route.path === routeFilter)
  : routes;
const selectedViewports = viewportFilter
  ? viewports.filter(viewport => viewport.name === viewportFilter)
  : viewports;
assert.ok(selectedRoutes.length, 'LEFTERIA_UI_ROUTE_FILTER did not match a known route');
assert.ok(selectedViewports.length, 'LEFTERIA_UI_VIEWPORT_FILTER did not match a known viewport');

/* No production content or API mutation: simulate a validated published
 * WYSIWYG theme in a throwaway Chromium context and inspect computed CSS. */
async function verifyPublishedThemeControls(browser, base) {
  const context = await browser.newContext({viewport:{width:1440,height:900},reducedMotion:'reduce'});
  try {
    const page=await context.newPage();
    await page.goto(base+'/',{waitUntil:'domcontentloaded'});
    const computed=await page.evaluate(()=>{
      const site=document.querySelector('[data-testid="public-site"]');
      const tile=document.querySelector('[data-testid="public-destinations"] .club-quicklink');
      const tiles=document.querySelector('[data-testid="public-destinations"]');
      const button=document.querySelector('.club-hero-actions .public-button');
      const motto=document.querySelector('[data-testid="home-brand-interval"]');
      const header=document.querySelector('.public-header');
      const heading=document.querySelector('.club-hero-copy h1');
      const headingTwo=document.querySelector('#home-next-fixture');
      const sectionTitle=document.querySelector('[data-testid="public-home-news"] [data-section-title]');
      const heroLayout=document.querySelector('.club-hero-layout');
      const heroFixture=document.querySelector('.club-fixture-strip');
      const homeInner=document.querySelector('.club-home-inner');
      const paragraph=document.querySelector('[data-testid="public-hero-description"]');
      const navigation=document.querySelector('.club-rail-links > a');
      const navButton=document.querySelector('.club-main-navigation button');
      const footerHeading=document.querySelector('.public-footer-grid h2');
      const footerLink=document.querySelector('.public-footer-account a');
      if(!site||!tile||!tiles||!button||!motto||!header||!heading||!headingTwo||!sectionTitle||!heroLayout||!heroFixture||!homeInner||!paragraph||!navigation||!navButton||!footerHeading||!footerLink)
        throw Error('missing real public UI nodes');
      site.setAttribute('data-global-design','true');
      for(const [key,value] of Object.entries({
        '--lf-color-bg':'#f5f5f0','--lf-color-text':'#151515',
        '--lf-color-accent':'#145db3','--lf-color-surface':'#ffffff',
        '--lf-color-border':'#666666','--lf-color-muted':'#4d4d4d',
        '--lf-color-link':'#145db3','--lf-color-on-accent':'#fff','--lf-layout-card-radius':'24px',
        '--lf-layout-gutter':'40px','--lf-layout-section-gap':'48px','--lf-layout-page-gap':'32px',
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
        sectionSize:style(sectionTitle).fontSize,sectionFamily:style(sectionTitle).fontFamily,
        sectionWeight:style(sectionTitle).fontWeight,sectionLine:parseFloat(style(sectionTitle).lineHeight),
        h2Size:style(headingTwo).fontSize,h2Family:style(headingTwo).fontFamily,
        paragraphSize:style(paragraph).fontSize,paragraphFamily:style(paragraph).fontFamily,
        navigationSize:style(navigation).fontSize,navigationFamily:style(navigation).fontFamily,
        navButtonSize:style(navButton).fontSize,navButtonFamily:style(navButton).fontFamily,
        footerHeadingSize:style(footerHeading).fontSize,footerLinkSize:style(footerLink).fontSize,
        buttonSize:style(button).fontSize,buttonFamily:style(button).fontFamily,
        tileRadius:style(tile).borderTopLeftRadius,
        tilesGap:style(tiles).columnGap,
        buttonRadius:style(button).borderTopLeftRadius,
        mottoHeight:style(motto.closest('.club-hero-controls')).minHeight,
        headingSize:style(heading).fontSize,
        headingFamily:style(heading).fontFamily,
        headerBackground:style(header).backgroundColor,
        accent:style(site).getPropertyValue('--public-gold').trim(),
        bodyBackground:style(site).backgroundColor,
        sectionGutter:style(heroLayout).columnGap,
        sectionGap:style(homeInner).rowGap,
        nativePageTop:style(document.querySelector('.public-main')).paddingTop,
        nativePageBottom:style(document.querySelector('.public-main')).paddingBottom,
        globalWidth:style(site).getPropertyValue('--public-content-width').trim(),
        globalSide:style(heroFixture).paddingRight,
        pageGap:style(site).getPropertyValue('--lf-layout-page-gap').trim()
      };
    });
    assert.equal(computed.tileRadius,'24px','Published card radius must override redesign');
    assert.equal(computed.legacyCardRadius,'24px','Original generic cards must inherit global card radius');
    assert.equal(computed.legacyButtonRadius,'16px','Original generic buttons must inherit global button radius');
    assert.equal(computed.nativeInputRadius,'16px','Native inputs must inherit global control radius');
    assert.equal(computed.h2Size,'33px','Published H2 role applies to the fixture card');
    assert.match(computed.h2Family,/Georgia/,'Published H2 font family must override original');
    assert.equal(computed.sectionSize,'33px','Published H2 size must also control section titles');
    assert.match(computed.sectionFamily,/Georgia/);
    assert.equal(computed.sectionWeight,'600');
    assert.ok(Math.abs(computed.sectionLine - 33 * 1.35) < .1, 'Published H2 line height must control section titles');
    assert.equal(computed.paragraphSize,'17px','Published paragraph size must override original');
    assert.match(computed.paragraphFamily,/Georgia/,'Published paragraph family must override original');
    assert.equal(computed.navigationSize,'16px','Published navigation size must override original');
    assert.match(computed.navigationFamily,/Georgia/,'Published navigation font must override original');
    assert.equal(computed.navButtonSize,'16px','Published navigation role must also control menu buttons');
    assert.match(computed.navButtonFamily,/Georgia/);
    assert.equal(computed.footerHeadingSize,'19px','Footer navigation uses the compact published heading role');
    assert.equal(computed.footerLinkSize,'16px','Account links use the same published navigation role');
    assert.equal(computed.buttonSize,'16px','Published button size must override original');
    assert.match(computed.buttonFamily,/Georgia/,'Published button font must override original');
    assert.equal(computed.tilesGap,'40px','Published card spacing must override redesign');
    assert.equal(computed.buttonRadius,'16px','Published button radius must override redesign');
    assert.equal(computed.mottoHeight,'160px','Published motto height must override redesign');
    assert.equal(computed.sectionGutter,'40px','Hero columns use the published section gutter');
    assert.equal(computed.sectionGap,'48px','Homepage uses the published section gap');
    assert.equal(computed.pageGap,'32px','Published CMS block gap is inherited');
    assert.equal(computed.nativePageTop,'48px','Native public page must follow global top margin');
    assert.equal(computed.nativePageBottom,'64px','Native public page must follow global bottom margin');
    assert.equal(computed.globalWidth,'1120px','Native content width must inherit published global setting');
    assert.equal(computed.globalSide,'32px','Native side padding must inherit published global setting');
    assert.equal(computed.headingSize,'44px','Published H1 size must override redesign');
    assert.match(computed.headingFamily,/Georgia/,'Published H1 family must override redesign');
    assert.equal(computed.bodyBackground,'rgb(245, 245, 240)');
    assert.equal(computed.headerBackground,'rgb(245, 245, 240)');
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
      {route:'/contact',selector:'.contact-masthead h1',property:'color',expected:'rgb(21, 21, 21)'},
      {route:'/team?tab=schedule',selector:'.team-tabs a[aria-current="page"]',property:'borderBottomColor',expected:'rgb(20, 93, 179)'},
      {route:'/about',selector:'.source-about .max-w-7xl',property:'maxWidth',expected:'1120px'},
      {route:'/shop',selector:'.club-store',property:'width',expected:'1120px'},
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

async function verifyPublicNavigation(browser, base) {
  for (const viewport of [viewports[0], viewports[2]]) {
    const context = await browser.newContext({viewport, reducedMotion:'reduce'});
    try {
      const page = await context.newPage();
      await page.goto(base + '/', {waitUntil:'domcontentloaded'});
      await page.waitForLoadState('networkidle');
      const consent = page.getByTestId('consent-decline');
      if (await consent.isVisible()) {
        await consent.click();
        await consent.waitFor({state:'hidden'});
      }
      const masthead = page.getByTestId('main-navigation');
      const navigation = page.getByTestId('public-sidebar');
      const desktop = viewport.name === 'desktop';
      assert.equal(await navigation.isVisible(), desktop, viewport.name + ' sidebar visibility');
      if (desktop) {
        const navBox = await navigation.boundingBox();
        const mainBox = await page.getByTestId('public-main').boundingBox();
        assert.ok(navBox && mainBox && navBox.height > navBox.width &&
          navBox.x + navBox.width <= mainBox.x + 2, 'Desktop navigation must be beside the page content');
      }
      assert.equal(await masthead.getByTestId('public-account-link').getAttribute('href'), '/app');
      assert.equal(await masthead.getByTestId('public-cart-link').getAttribute('href'), '/shop?tab=merchandise');
      for (const [id,href] of Object.entries({
        'account-profile':'/app/login','account-access':'/login','account-tickets':'/shop',
        'account-cart':'/shop?tab=merchandise','customer-register':'/academy/registration'
      })) assert.equal(await page.getByTestId('footer-'+id).getAttribute('href'),href);
      assert.equal(await page.getByTestId('footer-app-download').count(), 0, 'Installation stays inside the app');
      assert.equal(await page.getByTestId('footer-app-link').getAttribute('href'), '/app');
      assert.equal(await masthead.getByTestId('public-header-logo').locator('img').isVisible(), !desktop);
      const favicon = new URL(await page.locator('link[rel=icon]').getAttribute('href'), page.url());
      assert.equal(favicon.origin, new URL(base).origin);
      assert.equal(favicon.pathname, '/club/logo512.png');
      const trigger = masthead.getByTestId('public-menu-open');
      assert.equal(await trigger.isVisible(), !desktop);
      if (desktop) {
        const team = navigation.getByTestId('public-rail-team');
        await team.click();
        assert.equal(await team.getAttribute('aria-expanded'), 'true');
        const schedule = navigation.locator('#rail-links-team a[href="/team?tab=schedule"]:visible');
        await schedule.waitFor();
        await team.focus();
        await page.keyboard.press('ArrowDown');
        assert.equal(await page.evaluate(() => document.activeElement?.getAttribute('href')), '/team');
        const rail = await navigation.boundingBox();
        const panel = await navigation.locator('#rail-links-team').boundingBox();
        assert.ok(rail && panel && Math.abs(panel.x - rail.x - rail.width) <= 2, 'Submenu opens beside the rail');
        await schedule.focus();
        await page.keyboard.press('Escape');
        await page.waitForFunction(() => document.activeElement?.getAttribute('data-testid') === 'public-rail-team');
        assert.equal(await team.getAttribute('aria-expanded'), 'false');
        const tools = await masthead.boundingBox();
        assert.ok(tools && tools.x >= 0 && tools.x + tools.width <= rail.width + 2, 'Desktop controls belong in the side menu');
        for (const landmark of [page.getByTestId('public-main'), page.getByTestId('footer')]) {
          const box = await landmark.boundingBox();
          assert.ok(box && Math.abs(box.x - rail.width) <= 2 && Math.abs(box.x + box.width - viewport.width) <= 2,
            'Desktop main and footer start at the rail edge and fill the content width');
        }
        const crest = await navigation.getByTestId('public-rail-logo').locator('img').boundingBox();
        const firstRow = await navigation.locator('.public-menu-row').first().boundingBox();
        const wordmark = await navigation.getByTestId('public-rail-logo').locator('strong').boundingBox();
        assert.ok(crest && firstRow && wordmark && wordmark.x < rail.width && crest.y + crest.height <= wordmark.y && wordmark.y < firstRow.y &&
          Math.abs(crest.x + crest.width / 2 - rail.width / 2) <= 2, 'Crest is centered above the desktop menu');
        await page.keyboard.press('Control+k');
        await page.getByTestId('public-search-input').waitFor();
        await page.getByTestId('public-search-input').fill('αγωνων προγραμμα');
        await page.keyboard.press('ArrowDown');
        assert.equal(await page.evaluate(() => document.activeElement?.getAttribute('href')), '/team?tab=schedule');
        await page.keyboard.press('ArrowUp');
        assert.equal(await page.evaluate(() => document.activeElement?.id), 'public-search');
        await page.keyboard.press('Escape');
        await page.getByTestId('public-search-dialog').waitFor({state:'hidden'});
        await page.getByTestId('footer').scrollIntoViewIfNeeded();
        assert.ok(await navigation.getByTestId('public-rail-team').isVisible(), 'Rail remains visible at footer');
      } else {
        await trigger.click();
        const menu = page.getByTestId('public-menu-drawer');
        await menu.waitFor();
        assert.equal(await menu.evaluate(element => getComputedStyle(element).animationName), 'none');
        assert.equal(await menu.getByTestId('public-menu-matches').count(), 0);
        await menu.getByTestId('public-menu-team').click();
        await page.waitForFunction(() => document.activeElement?.id === 'public-menu-heading');
        for (const [tab, path] of [['schedule','/team?tab=schedule'],['results','/team?tab=results'],['standings','/team/standings']]) {
          assert.equal(await menu.getByTestId('public-submenu-team-'+tab).getAttribute('href'),path);
        }
        await menu.getByRole('button',{name:'Όλες οι ενότητες'}).click();
        await page.waitForFunction(() => document.activeElement?.getAttribute('data-testid') === 'public-menu-team');
        await menu.getByTestId('public-menu-academy').click();
        assert.equal(await menu.getByTestId('public-submenu-academy-registration').getAttribute('href'), '/academy/registration');
        await page.keyboard.press('Escape');
        await menu.waitFor({state:'hidden'});
        await page.waitForFunction(() => document.activeElement?.getAttribute('data-testid') === 'public-menu-open');
        await page.emulateMedia({reducedMotion:'no-preference'});
        await page.setViewportSize({width:viewport.width,height:420});
        await trigger.click();
        await menu.waitFor();
        assert.equal(await menu.evaluate(element => getComputedStyle(element).animationName), 'club-menu-enter');
        await menu.evaluate(element => Promise.all(element.getAnimations().map(animation => animation.finished)));
        const dismiss = menu.getByTestId('public-menu-close');
        const before = await dismiss.boundingBox();
        // The drawer can scroll independently of its heading and close button.
        const scrollTop = await menu.locator('.club-menu-body').evaluate(element => {
          element.scrollTop = element.scrollHeight;
          return element.scrollTop;
        });
        assert.ok(scrollTop > 0);
        assert.deepEqual(await dismiss.boundingBox(), before);
        await dismiss.click();
        await page.setViewportSize({width:viewport.width,height:viewport.height});
        await page.emulateMedia({reducedMotion:'reduce'});
      }
      await page.getByRole('button',{name:'Προβολή εικόνας: Ομάδα'}).click();
      assert.equal(await page.getByTestId('hero-carousel').getAttribute('data-slide'), 'first-team');
      assert.equal(await page.getByTestId('hero-first-team-link').getAttribute('href'), '/team');
      assert.equal(await page.getByTestId('footer-privacy-link').getAttribute('href'), '/privacy');
      assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 2), true);
    } finally { await context.close(); }
  }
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
    assert.equal(await page.getByTestId('official-app-install').count(),0,'The public site does not offer installation');
    await page.goto(base + '/app/login', {waitUntil:'domcontentloaded'});
    await page.getByTestId('mobile-login-os-install').waitFor();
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
    assert.ok(manifest.icons.some(icon => icon.sizes==='192x192' && new URL(icon.src,base).pathname==='/os/crest-192.png'));
    assert.ok(manifest.icons.some(icon => icon.sizes==='512x512' && new URL(icon.src,base).pathname==='/os/crest-512.png'));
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
    assert.equal(await page.getByTestId('official-app-install').count(),0,'The public site does not offer installation');
    await page.goto(base + '/app/login', {waitUntil:'domcontentloaded'});
    await page.getByTestId('mobile-login-os-install').waitFor();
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
    assert.equal(await page.getByTestId('official-app-install').count(),0,'The public site does not offer installation');
    await page.goto(base + '/app/login', {waitUntil:'domcontentloaded'});
    await page.getByTestId('mobile-login-os-install').waitFor();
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

  const installed = await browser.newContext({viewport:{width:1440,height:900},locale:'el-GR'});
  try {
    const page=await installed.newPage(),owner='lefteria_fc';
    await page.route(base+'/api/admin/auth/me',route=>route.fulfill({json:{
      user:{id:'11111111-1111-4111-8111-111111111151',username:'synthetic-cashier',name:'Synthetic Cashier',
        role:'cashier',permissions:['pos:read'],organizations:[{id:owner,name:'Synthetic Club'}]},
      expires_at:'2090-01-01T00:00:00Z'
    }}));
    await page.route(base+'/api/admin/pos/cashier/registers?**',route=>{
      assert.equal(route.request().method(),'GET');
      assert.equal(new URL(route.request().url()).searchParams.get('organization_id'),owner);
      return route.fulfill({json:{organization_id:owner,total:0,registers:[]}});
    });
    const checkIdentity=async(pathname,href,appleTitle)=>{
      const response=await page.goto(base+pathname,{waitUntil:'domcontentloaded'});
      assert.equal(response?.status(),200);
      assert.equal(new URL(page.url()).pathname,pathname);
      assert.deepEqual(await page.locator('head link[rel="manifest"]').evaluateAll(nodes=>nodes.map(node=>node.getAttribute('href'))),[href]);
      assert.deepEqual(await page.locator('head meta[name="apple-mobile-web-app-title"]').evaluateAll(nodes=>nodes.map(node=>node.content)),[appleTitle]);
    };
    await checkIdentity('/','/manifest.webmanifest','ΛΕΥΤΕΡΙΑ FC');
    assert.equal(await page.getByTestId('official-app-install').count(),0,'The public site still does not offer installation');
    await checkIdentity('/app','/manifest.webmanifest','ΛΕΥΤΕΡΙΑ FC');
    await checkIdentity('/admin/pos/terminal','/pos.webmanifest','ΛΕΥΤΕΡΙΑ POS');
    await page.getByTestId('admin-pos-cashier-shifts').waitFor();
    for(const [href,id,start,scope,name,short] of [
      ['/manifest.webmanifest','/lefteria-fc-os','/app','/','ΛΕΥΤΕΡΙΑ FC · Επίσημη Εφαρμογή','ΛΕΥΤΕΡΙΑ FC'],
      ['/pos.webmanifest','/lefteria-fc-os-pos','/admin/pos/terminal','/admin/pos/terminal','ΛΕΥΤΕΡΙΑ POS · Ταμείο','ΛΕΥΤΕΡΙΑ POS']
    ]){
      const response=await installed.request.get(base+href);
      assert.equal(response.status(),200);
      assert.match(response.headers()['content-type']??'',/application\/(?:manifest\+json|json)/);
      const manifest=await response.json();
      assert.deepEqual([manifest.id,manifest.start_url,manifest.scope,manifest.name,manifest.short_name],
        [id,start,scope,name,short]);
    }
    const svg=await installed.request.get(base+'/os/app-icon.svg');
    assert.equal(svg.status(),200);
    const official=await installed.request.get(base+'/club/app-icon.svg');
    assert.equal(official.status(),200);
    assert.equal(await svg.text(),await official.text(),'the old launcher URL must serve the official crest');
    checks.push('Unchanged public/app and synthetic cashier POS manifest identity with Greek installed display names');
  } finally { await installed.close(); }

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

// This private Player 360 journey uses the real layout, roster and auth-refresh
// lifecycle. Responses are synthetic; restricted HTTP/SQL checks are separate.
async function verifyPlayerTrainingUnitTiming(browser,base,artifacts){
  const owner='lefteria_fc_academy',group='11111111-1111-4111-8111-111111111119';
  const alpha={id:'qa-unit-alpha',name:'Synthetic Unit Alpha',team_id:null,academy_group_ids:[group]};
  const beta={id:'qa-unit-beta',name:'Synthetic Unit Beta',team_id:null,academy_group_ids:[group]};
  const directory='/admin/groups?organization_id='+owner+'&view=players';
  const groupDirectory='/admin/groups?organization_id='+owner+'&group_id='+group+'&tab=players';
  const firstActor='11111111-1111-4111-8111-111111111131',secondActor='11111111-1111-4111-8111-111111111132';
  const result=[],released='2026-03-27T09:10:11Z';
  const at=hours=>new Date(Date.parse(released)+hours*3600000).toISOString();
  function fixture(playerId,variant,latest){
    const root={organization_id:owner,player_id:playerId,evaluated_at:'2026-12-14T12:00:00Z',status:'recorded'};
    if(['not_enrolled','not_assigned'].includes(variant))return {...root,status:variant,unit:null};
    const release=latest?.released_at??released,after=hours=>new Date(Date.parse(release)+hours*3600000).toISOString();
    const unit={unit_number:latest?.unit_number??(playerId===alpha.id?60:13),released_at:release,lesson_completed:true,assessment_completed:false,
      practice_at:after(72),quiz_at:after(240),next_at:after(336),
      cadence:{next_hours:336,practice_hours:72,band:'U10',all_revision:2,band_revision:4},
      assessment:{quiz_hours:240,band:'U12',all_revision:7,band_revision:1}};
    if(['baseline','reset','practice-later','assessment-later'].includes(variant)){
      unit.cadence={next_hours:168,practice_hours:48,band:null,all_revision:0,band_revision:0};
      unit.assessment={quiz_hours:96,band:null,all_revision:0,band_revision:0};
      if(variant==='reset'){
        unit.cadence={...unit.cadence,band:'U10',all_revision:9};
        unit.assessment={...unit.assessment,band:'U14',band_revision:12};
      }else if(variant==='practice-later')unit.cadence={next_hours:168,practice_hours:168,band:'U12',all_revision:1,band_revision:0};
      else if(variant==='assessment-later')unit.assessment={quiz_hours:672,band:'U10',all_revision:0,band_revision:3};
      unit.practice_at=after(unit.cadence.practice_hours);unit.quiz_at=after(unit.assessment.quiz_hours);unit.next_at=after(unit.cadence.next_hours);
    }
    if(variant==='replacement')unit.lesson_completed=false;
    return {...root,unit};
  }
  for(const viewport of [{name:'phone',width:390,height:844},{name:'desktop',width:1440,height:900}]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',reducedMotion:'reduce'});
    const releases=new Set();
    try{
      const page=await context.newPage();page.setDefaultTimeout(12000);
      await page.clock.install({time:new Date('2026-12-14T12:00:00Z')});
      let actor=firstActor,role='super_admin',expired=false,academyGranted=true,variant='recorded',timingStatus=200,badgeStatus=200,historyStatus=200,historyState='compact';
      let timingGate=null,badgeGate=null,historyGate=null,badgeReads=0;
      const timingRequests=[],historyRequests=[],nonGetRequests=[],errors=[];
      const historyRow=(playerId,unit_number,attempt=0,assessment=null,lesson_completed=assessment!==null)=>({unit_number,attempt,
        released_at:unit_number===(playerId===alpha.id?60:13)?released:at((unit_number-(playerId===alpha.id?60:13))*168),lesson_completed,assessment});
      const historyRecords=new Map([
        [alpha.id,[...Array.from({length:23},(_,index)=>historyRow(alpha.id,60-index,0,index===0?null:index===1?{score:0,total:3}:{score:3,total:3},true)),
          historyRow(alpha.id,37,3,{score:3,total:3}),historyRow(alpha.id,37,2),historyRow(alpha.id,37,1),historyRow(alpha.id,37,0,null,true),
          historyRow(alpha.id,12,0,{score:0,total:3}),historyRow(alpha.id,4,0,{score:20,total:20})]],
        [beta.id,[historyRow(beta.id,13,0,null,true),historyRow(beta.id,9,0,{score:2,total:3}),historyRow(beta.id,4,0,{score:3,total:3})]]
      ]);
      function historyFixture(playerId,url){
        const query=url.searchParams,unit=query.get('before_unit_number'),attempt=query.get('before_attempt');
        assert.deepEqual([...query.keys()].sort(),unit===null?[]:['before_attempt','before_unit_number']);
        if(unit!==null){assert.match(unit,/^[1-9][0-9]*$/);assert.match(attempt,/^(0|[1-9][0-9]*)$/);assert.ok(Number(unit)<=520&&Number(attempt)<=2147483647);}
        const root={organization_id:owner,player_id:playerId,evaluated_at:'2026-12-14T12:00:00Z',status:'recorded'};
        if(['not_enrolled','not_assigned'].includes(historyState))return {...root,status:historyState,next_before:null,entries:[]};
        // A short populated display fixture makes the complete card readable
        // in screenshots; the full pagination journey follows separately.
        if(historyState==='compact')return {...root,next_before:null,entries:[
          historyRow(playerId,playerId===alpha.id?60:13,1,{score:0,total:3}),
          historyRow(playerId,playerId===alpha.id?60:13,0,null,true)]};
        // Exercise the permitted exhausted-cursor response shape. Actual
        // append-only data/pagination semantics are covered by HTTP/SQL checks.
        if(historyState==='exhausted-older'&&unit!==null)return {...root,next_before:null,entries:[]};
        const older=historyRecords.get(playerId).filter(row=>unit===null||row.unit_number<Number(unit)||
          row.unit_number===Number(unit)&&row.attempt<Number(attempt));
        const entries=structuredClone(older.slice(0,25)),last=entries.at(-1);
        if(historyState==='malformed-second')entries[1]={...entries[1],answer_digest:'private-history-fixture'};
        return {...root,next_before:older.length>25?{unit_number:last.unit_number,attempt:last.attempt}:null,entries};
      }
      const session=()=>({user:{id:actor,username:'qa-unit-'+actor.slice(-3),name:'Synthetic Unit '+role,role,
        permissions:role==='super_admin'?['*:*']:role==='manager'?['academy:read','academy:write','training:read']:['academy:read','training:read_assigned'],
        organizations:academyGranted?[{id:owner,name:'Synthetic Academy'}]:[{id:'lefteria_fc',name:'Synthetic First Team'}]},expires_at:'2090-01-01T00:00:00Z'});
      const achievements=playerId=>({organization_id:owner,player_id:playerId,status:'available',catalog_version:1,
        items:educationalCatalog.map((item,index)=>({code:item.code,target:item.target,progress:index===0?1:0,earned:index===0}))});
      page.on('pageerror',error=>errors.push(error.stack??error.message));
      await context.route('**/*',route=>new URL(route.request().url()).origin===new URL(base).origin?route.continue():route.abort());
      await page.route('**/api/admin/**',async route=>{
        const request=route.request(),url=new URL(request.url()),pathname=url.pathname;
        const send=(status,json)=>route.fulfill({status,json});
        if(request.method()!=='GET'){nonGetRequests.push({role,method:request.method(),pathname});return send(403,{});}
        if(pathname==='/api/admin/auth/me')return send(expired?401:200,expired?{code:'not_authenticated'}:session());
        const selectedOwner=url.searchParams.get('organization_id');
        if(pathname==='/api/admin/football/audiences')return send(200,{organization_id:selectedOwner,ready:true,unassigned_players:0,
          groups:selectedOwner===owner?[{id:group,name:'Synthetic Unit Group',kind:'academy_group',active_players:2}]:[]});
        if(pathname==='/api/admin/football/players'||pathname==='/api/admin/football/group-players')return send(200,{
          organization_id:selectedOwner,ready:true,offset:0,limit:Number(url.searchParams.get('limit')??20),total:selectedOwner===owner?2:0,players:selectedOwner===owner?[alpha,beta]:[],
          ...(pathname.endsWith('group-players')?{group_id:group}:{})});
        const timingMatch=/^\/api\/admin\/hub\/players\/([^/]+)\/training-unit-timing$/.exec(pathname);
        if(timingMatch){
          const playerId=decodeURIComponent(timingMatch[1]);
          assert.ok([alpha.id,beta.id].includes(playerId));assert.equal(url.search,'');assert.equal(request.postData(),null);
          timingRequests.push({actor,role,player_id:playerId,method:request.method()});
          if(role!=='super_admin'||!academyGranted)return send(403,{code:'training_unit_timing_denied'});
          if(timingStatus===401)expired=true;
          if(timingStatus!==200)return send(timingStatus,{code:timingStatus===401?'not_authenticated':timingStatus===403?'training_unit_timing_denied':'training_unit_timing_unavailable'});
          const payload=fixture(playerId,variant,historyRecords.get(playerId)[0]),gate=timingGate;
          if(gate){
            timingGate=null;if(payload.unit)payload.unit.unit_number=499;gate.entered();
            try{await gate.wait;await send(200,payload);}catch{/* A cleared card may abort its held reply. */}finally{gate.finished();}
            return;
          }
          return send(200,payload);
        }
        const historyMatch=/^\/api\/admin\/hub\/players\/([^/]+)\/training-unit-history$/.exec(pathname);
        if(historyMatch){
          const playerId=decodeURIComponent(historyMatch[1]);assert.ok(historyRecords.has(playerId));assert.equal(request.postData(),null);
          historyRequests.push({actor,role,player_id:playerId,method:request.method(),query:url.search});
          if(role!=='super_admin'||!academyGranted)return send(403,{code:'training_unit_history_denied'});
          if(historyStatus===401)expired=true;
          if(historyStatus!==200)return send(historyStatus,{code:historyStatus===401?'not_authenticated':historyStatus===403?'training_unit_history_denied':'training_unit_history_unavailable'});
          const payload=historyFixture(playerId,url),gate=historyGate;
          if(gate){
            historyGate=null;if(payload.entries.length)payload.entries[0]={...payload.entries[0],unit_number:499};gate.entered();
            try{await gate.wait;await send(200,payload);}catch{/* Context invalidation may abort a held history reply. */}finally{gate.finished();}
            return;
          }
          return send(200,payload);
        }
        const badgeMatch=/^\/api\/admin\/hub\/players\/([^/]+)\/training-progress$/.exec(pathname);
        if(badgeMatch){
          badgeReads++;const playerId=decodeURIComponent(badgeMatch[1]),status=badgeStatus,gate=badgeGate;if(status===401)expired=true;
          if(gate){badgeGate=null;gate.entered();try{await gate.wait;return await send(status,status===200?achievements(playerId):{});}
            catch{return;}finally{gate.finished();}}
          return send(status,status===200?achievements(playerId):{code:status===401?'not_authenticated':'training_progress_denied'});
        }
        const scopedMatch=/^\/api\/admin\/hub\/groups\/[^/]+\/players\/([^/]+)\/training-progress$/.exec(pathname);
        if(scopedMatch)return send(200,{organization_id:owner,player_id:decodeURIComponent(scopedMatch[1]),group_id:group,status:'available',scope:'location',
          released_units:7,completed_lessons:5,assessed_units:3,practice_units:2});
        return send(503,{code:'isolated_backend_unavailable'});
      });
      const roster=page.getByTestId('admin-players-list'),workspace=page.getByTestId('admin-player-360-workspace');
      const progress=workspace.getByTestId('admin-player-training-progress'),card=progress.getByTestId('admin-player-training-unit-timing');
      const openCard=card.getByRole('button',{name:'Προβολή χρόνων ενότητας',exact:true});
      const refreshCard=card.getByRole('button',{name:'Επανέλεγχος χρόνων ενότητας',exact:true});
      const refreshBadges=progress.getByRole('button',{name:'Ανανέωση',exact:true});
      const record=card.getByTestId('player-unit-timing-record');
      const history=progress.getByTestId('admin-player-training-unit-history'),historyPage=history.getByTestId('player-unit-history-page');
      const openHistory=history.getByRole('button',{name:'Προβολή ιστορικού μάθησης',exact:true});
      const refreshHistory=history.getByRole('button',{name:'Νεότερες καταγραφές μάθησης',exact:true});
      const olderHistory=history.getByRole('button',{name:'Παλαιότερες καταγραφές μάθησης',exact:true});
      const historyEntries=history.getByTestId('player-unit-history-entries').locator('li');
      const waitHistory=async(playerId=alpha.id,status='recorded',before=null)=>{
        await history.locator('[data-testid="player-unit-history-page"][data-player-id="'+playerId+'"][data-status="'+status+
          '"][data-before-unit="'+(before?.unit_number??'')+'"][data-before-attempt="'+(before?.attempt??'')+'"]').waitFor();
      };
      const openPlayer=async player=>{
        await roster.getByRole('listitem').filter({hasText:player.name}).getByTestId('admin-open-player-360').click();
        await workspace.getByTestId('admin-player360-training-tab').click();await openCard.waitFor();
      };
      const back=()=>workspace.getByRole('button',{name:'Πίσω στους παίκτες',exact:true}).click();
      const waitRecord=async(playerId=alpha.id,status='recorded')=>{
        await card.locator('[data-testid="player-unit-timing-record"][data-player-id="'+playerId+'"][data-status="'+status+'"]').waitFor();
      };
      function gate(){
        let release,entered,finished;
        const wait=new Promise(resolve=>{release=resolve;}),started=new Promise(resolve=>{entered=resolve;}),done=new Promise(resolve=>{finished=resolve;});
        releases.add(release);return {wait,entered,finished,started,release:async()=>{release();await done;releases.delete(release);}};
      }
      async function holdTiming(){
        const held=gate();timingGate=held;await refreshCard.click();await held.started;
        return async()=>{await held.release();await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>resolve())));};
      }
      async function holdHistory(){
        const held=gate();historyGate=held;await refreshHistory.click();await held.started;
        return async()=>{await held.release();await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>resolve())));};
      }
      async function holdBoth(){
        const timing=await holdTiming(),history=await holdHistory();return async()=>{await timing();await history();};
      }
      const refreshSession=async expected=>{
        const response=page.waitForResponse(async response=>{
          if(new URL(response.url()).pathname!=='/api/admin/auth/me'||response.status()!==200)return false;
          const value=await response.json();return Object.entries(expected).every(([key,wanted])=>value.user[key]===wanted);
        });
        await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
        const value=await(await response).json();for(const [key,wanted] of Object.entries(expected))assert.equal(value.user[key],wanted);
        return value;
      };
      await page.goto(base+directory,{waitUntil:'domcontentloaded'});await roster.waitFor();
      await page.evaluate(()=>{window.__lfUnitTimingDocument='same-document';});
      await openPlayer(alpha);assert.equal(timingRequests.length,0,'Timing must load only on demand');assert.equal(historyRequests.length,0,'History must load only on demand');
      await openCard.click();await waitRecord();
      await openHistory.click();await waitHistory();assert.equal(await historyEntries.count(),2);
      assert.equal(await history.getByTestId('player-unit-history-entry-60-1').getByTestId('player-unit-history-score').innerText(),'0 / 3');
      assert.equal(await history.getByTestId('player-unit-history-entry-60-0').getByTestId('player-unit-history-no-assessment').innerText(),'Δεν έχει καταγραφεί');
      await history.screenshot({path:path.join(artifacts,'admin-player-training-unit-history-'+viewport.name+'.png'),animations:'disabled'});
      historyState='recorded';await refreshHistory.click();await waitHistory();assert.equal(await historyEntries.count(),25);
      assert.equal(await history.getByTestId('player-unit-history-entry-59-0').getByTestId('player-unit-history-score').innerText(),'0 / 3');
      assert.match(await history.getByTestId('player-unit-history-replacement-note').innerText(),/δεν μετρά προσπάθειες αξιολόγησης/);
      const cyprus=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
      for(const [field,hours] of [['practice',72],['quiz',240],['next',336]]){
        const time=card.getByTestId('player-unit-timing-'+field);
        assert.equal(await time.getAttribute('datetime'),at(hours));assert.equal(await time.innerText(),cyprus.format(new Date(at(hours))));
      }
      assert.equal(await card.getByTestId('player-unit-timing-released').getAttribute('datetime'),released);
      assert.match(await card.getByTestId('player-unit-timing-cadence-pin').innerText(),/Σχολή #2 · U10 #4/);
      assert.match(await card.getByTestId('player-unit-timing-assessment-pin').innerText(),/Σχολή #7 · U12 #1/);
      assert.match(await card.getByTestId('player-unit-timing-boundary').innerText(),/δεν επιβεβαιώνουν σημερινή πρόσβαση ή παράδοση/);
      assert.equal(await progress.getByTestId('admin-training-progress-count').locator('strong').innerText(),'1 / 7');
      assert.ok(await card.evaluate(node=>node.scrollWidth<=node.clientWidth+1),'Unit timing card overflow '+viewport.name);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'Player360 horizontal overflow '+viewport.name);
      await card.screenshot({path:path.join(artifacts,'admin-player-training-unit-timing-'+viewport.name+'.png'),animations:'disabled'});

      // Run the real 30-second badge timer while its response is held. The
      // open timing and history records must survive loading and success.
      await record.evaluate(node=>{node.dataset.fixtureIdentity='preserved';});
      await historyPage.evaluate(node=>{node.dataset.fixtureIdentity='preserved';});
      const priorTiming=timingRequests.length,priorHistory=historyRequests.length,priorBadges=badgeReads,badges=gate();badgeGate=badges;
      await page.clock.fastForward(30100);await badges.started;
      await progress.getByText('Επαλήθευση πρόσβασης…',{exact:true}).waitFor();
      assert.equal(await record.getAttribute('data-fixture-identity'),'preserved');
      assert.equal(await historyPage.getAttribute('data-fixture-identity'),'preserved');
      await badges.release();await progress.getByTestId('admin-training-progress-count').waitFor();
      assert.equal(await record.getAttribute('data-fixture-identity'),'preserved');assert.equal(timingRequests.length,priorTiming);assert.ok(badgeReads>priorBadges);
      assert.equal(await historyPage.getAttribute('data-fixture-identity'),'preserved');assert.equal(historyRequests.length,priorHistory);

      for(const state of ['not_enrolled','not_assigned']){
        variant=state;await refreshCard.click();await waitRecord(alpha.id,state);
        assert.equal(await card.getByTestId('player-unit-timing-number').count(),0);assert.ok(await card.getByTestId('player-unit-timing-empty').isVisible());
      }
      variant='baseline';await refreshCard.click();await waitRecord();
      assert.equal(await card.getByTestId('player-unit-timing-cadence-pin').innerText(),'Αρχικοί χρόνοι · εκδόσεις 0');
      assert.equal(await card.getByTestId('player-unit-timing-assessment-pin').innerText(),'Αρχικοί χρόνοι · εκδόσεις 0');
      variant='reset';await refreshCard.click();await waitRecord();
      assert.match(await card.getByTestId('player-unit-timing-cadence-pin').innerText(),/Σχολή #9 · U10 #0/);
      assert.match(await card.getByTestId('player-unit-timing-assessment-pin').innerText(),/Σχολή #0 · U14 #12/);
      for(const state of ['practice-later','assessment-later']){
        variant=state;await refreshCard.click();await waitRecord();
        const expected=fixture(alpha.id,state).unit;
        assert.equal(await card.getByTestId('player-unit-timing-practice').getAttribute('datetime'),expected.practice_at);
        assert.equal(await card.getByTestId('player-unit-timing-quiz').getAttribute('datetime'),expected.quiz_at);
        assert.equal(await card.getByTestId('player-unit-timing-next').getAttribute('datetime'),expected.next_at);
      }
      variant='replacement';await refreshCard.click();await waitRecord();
      assert.equal(await card.getByTestId('player-unit-timing-lesson').innerText(),'Δεν έχει καταγραφεί');
      assert.equal(await card.getByTestId('player-unit-timing-released').getAttribute('datetime'),released);
      variant='recorded';timingStatus=503;await refreshCard.click();await card.getByRole('alert').waitFor();assert.equal(await record.count(),0);
      timingStatus=200;await refreshCard.click();await waitRecord();

      const timingBeforeHistory=timingRequests.length;
      for(const state of ['not_enrolled','not_assigned']){
        historyState=state;await refreshHistory.click();await waitHistory(alpha.id,state);
        assert.equal(await historyEntries.count(),0);assert.ok(await history.getByTestId('player-unit-history-empty').isVisible());
      }
      historyState='recorded';await refreshHistory.click();await waitHistory();assert.equal(await historyEntries.count(),25);
      assert.equal(await historyEntries.last().getAttribute('data-testid'),'player-unit-history-entry-37-2');
      historyRecords.get(alpha.id).unshift(historyRow(alpha.id,61));
      await olderHistory.click();await waitHistory(alpha.id,'recorded',{unit_number:37,attempt:2});
      assert.deepEqual(await historyEntries.evaluateAll(nodes=>nodes.map(node=>node.getAttribute('data-testid'))),[
        'player-unit-history-entry-37-1','player-unit-history-entry-37-0','player-unit-history-entry-12-0','player-unit-history-entry-4-0']);
      const replacement=history.getByTestId('player-unit-history-entry-37-1'),original=history.getByTestId('player-unit-history-entry-37-0');
      assert.equal(await replacement.locator('.kind').innerText(),'Αντικατάσταση ενότητας #1');
      assert.equal(await original.locator('.kind').innerText(),'Αρχική ανάθεση');
      assert.equal(await replacement.locator('time').getAttribute('datetime'),await original.locator('time').getAttribute('datetime'));
      assert.equal(await original.getByTestId('player-unit-history-lesson').innerText(),'Έχει καταγραφεί');
      assert.equal(await replacement.getByTestId('player-unit-history-lesson').innerText(),'Δεν έχει καταγραφεί');
      assert.equal(await original.getByTestId('player-unit-history-no-assessment').innerText(),'Δεν έχει καταγραφεί');
      assert.equal(await history.getByTestId('player-unit-history-entry-12-0').getByTestId('player-unit-history-score').innerText(),'0 / 3');
      assert.equal(await history.getByTestId('player-unit-history-entry-4-0').getByTestId('player-unit-history-score').innerText(),'20 / 20');
      assert.equal(await olderHistory.count(),0);
      assert.ok(await history.evaluate(node=>node.scrollWidth<=node.clientWidth+1),'History overflow '+viewport.name);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'History page overflow '+viewport.name);
      await history.screenshot({path:path.join(artifacts,'admin-player-training-unit-history-older-'+viewport.name+'.png'),animations:'disabled'});
      await refreshHistory.click();await waitHistory();assert.equal(await historyEntries.count(),25);
      assert.equal(await historyEntries.first().getAttribute('data-testid'),'player-unit-history-entry-61-0');
      assert.equal(await original.count(),0,'A new page must replace prior entries');
      historyState='exhausted-older';await olderHistory.click();await waitHistory(alpha.id,'recorded',{unit_number:37,attempt:3});
      assert.equal(await historyEntries.count(),0);assert.match(await history.getByTestId('player-unit-history-empty').innerText(),/Δεν υπάρχουν παλαιότερες καταγραφές/);
      historyState='recorded';await refreshHistory.click();await waitHistory();
      historyStatus=503;await refreshHistory.click();await history.getByRole('alert').waitFor();assert.equal(await historyEntries.count(),0);assert.equal(await record.count(),1);
      historyStatus=200;await refreshHistory.click();await waitHistory();
      historyState='malformed-second';await refreshHistory.click();await history.getByRole('alert').waitFor();assert.equal(await historyEntries.count(),0);
      assert.doesNotMatch(await history.innerText(),/private-history-fixture/);
      historyState='recorded';await refreshHistory.click();await waitHistory();
      let releaseHistory=await holdHistory();await history.getByRole('button',{name:'Απόκρυψη ιστορικού μάθησης',exact:true}).click();
      assert.equal(await historyPage.count(),0);await openHistory.click();await waitHistory();await releaseHistory();
      assert.equal(await historyEntries.first().getAttribute('data-testid'),'player-unit-history-entry-61-0');
      assert.equal(timingRequests.length,timingBeforeHistory,'History actions must not reload the timing sibling');

      let releaseHeld=await holdBoth();await back();await openPlayer(beta);
      assert.equal(await record.count(),0);assert.equal(await historyPage.count(),0);
      await openCard.click();await waitRecord(beta.id);await openHistory.click();await waitHistory(beta.id);await releaseHeld();
      assert.equal(await card.getByTestId('player-unit-timing-number').innerText(),'Ενότητα 13');
      assert.equal(await historyEntries.count(),3);assert.equal(await historyEntries.first().getAttribute('data-testid'),'player-unit-history-entry-13-0');
      assert.equal(await page.evaluate(()=>window.__lfUnitTimingDocument),'same-document');

      // A real auth/me refresh changes only the Super Admin identity in this
      // document. The old actor's private response must not restore any card.
      releaseHeld=await holdBoth();const actorReads=timingRequests.length,actorHistoryReads=historyRequests.length,actorUrl=page.url();actor=secondActor;
      await refreshSession({id:secondActor,role:'super_admin'});await card.waitFor({state:'hidden'});
      await releaseHeld();assert.equal(await record.count(),0);assert.equal(timingRequests.length,actorReads);
      assert.equal(await historyPage.count(),0);assert.equal(historyRequests.length,actorHistoryReads);
      assert.equal(page.url(),actorUrl);assert.equal(await page.evaluate(()=>window.__lfUnitTimingDocument),'same-document');
      await openPlayer(alpha);assert.equal(await record.count(),0);await openCard.click();await waitRecord();
      await openHistory.click();await waitHistory();

      releaseHeld=await holdBoth();
      await page.evaluate(()=>{
        Object.defineProperty(document,'hidden',{configurable:true,value:true});
        Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
        document.dispatchEvent(new Event('visibilitychange'));
      });
      assert.equal(await record.count(),0);assert.equal(await historyPage.count(),0);await releaseHeld();assert.equal(await record.count(),0);assert.equal(await historyPage.count(),0);
      await page.evaluate(()=>{delete document.hidden;delete document.visibilityState;document.dispatchEvent(new Event('visibilitychange'));});
      await openCard.waitFor();await openCard.click();await waitRecord();await openHistory.click();await waitHistory();
      releaseHeld=await holdBoth();await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
      assert.equal(await record.count(),0);assert.equal(await historyPage.count(),0);await releaseHeld();assert.equal(await record.count(),0);assert.equal(await historyPage.count(),0);
      await openCard.click();await waitRecord();await openHistory.click();await waitHistory();

      releaseHeld=await holdBoth();const ownerReads=timingRequests.length,ownerHistoryReads=historyRequests.length;academyGranted=false;
      const ownerSession=await refreshSession({id:actor,role:'super_admin'});
      assert.deepEqual(ownerSession.user.organizations,[{id:'lefteria_fc',name:'Synthetic First Team'}]);
      await card.waitFor({state:'hidden'});await releaseHeld();assert.equal(await record.count(),0);assert.equal(timingRequests.length,ownerReads);
      assert.equal(await historyPage.count(),0);assert.equal(historyRequests.length,ownerHistoryReads);
      academyGranted=true;await page.goto(base+directory,{waitUntil:'domcontentloaded'});await openPlayer(alpha);await openCard.click();await waitRecord();
      await openHistory.click();await waitHistory();

      // An observed denial from the achievements endpoint invalidates an
      // open/held detail siblings even when auth/me still says Super Admin.
      releaseHeld=await holdBoth();badgeStatus=403;await refreshBadges.click();
      await progress.getByText('Δεν επιτρέπεται η προβολή της εκπαιδευτικής προόδου.',{exact:true}).waitFor();
      await card.waitFor({state:'hidden'});await releaseHeld();assert.equal(await record.count(),0);
      assert.equal(await historyPage.count(),0);
      badgeStatus=200;await refreshBadges.click();await openCard.waitFor();await openCard.click();await waitRecord();
      await openHistory.click();await waitHistory();
      // A timing denial must discard a held history reply; a history denial
      // must independently discard a held timing reply. No stale score returns.
      releaseHistory=await holdHistory();timingStatus=403;await refreshCard.click();await card.waitFor({state:'hidden'});await releaseHistory();
      assert.equal(await progress.getByTestId('admin-training-progress-count').count(),0);
      assert.equal(await historyPage.count(),0);assert.equal(await history.count(),0);
      timingStatus=200;await refreshBadges.click();await openCard.waitFor();await openCard.click();await waitRecord();
      await openHistory.click();await waitHistory();
      releaseHeld=await holdTiming();historyStatus=403;await refreshHistory.click();await history.waitFor({state:'hidden'});await releaseHeld();
      assert.equal(await card.count(),0);assert.equal(await record.count(),0);assert.equal(await historyPage.count(),0);
      historyStatus=200;await refreshBadges.click();await openCard.waitFor();await openCard.click();await waitRecord();await openHistory.click();await waitHistory();

      releaseHeld=await holdBoth();const roleReads=timingRequests.length,roleHistoryReads=historyRequests.length;role='manager';
      await refreshSession({role:'manager'});await card.waitFor({state:'hidden'});await releaseHeld();
      assert.equal(await record.count(),0);assert.equal(timingRequests.length,roleReads);
      assert.equal(await historyPage.count(),0);assert.equal(historyRequests.length,roleHistoryReads);
      await page.goto(base+groupDirectory,{waitUntil:'domcontentloaded'});await roster.waitFor();
      await roster.getByRole('listitem').filter({hasText:alpha.name}).getByTestId('admin-open-player-360').click();
      await workspace.getByTestId('admin-player360-training-tab').click();
      await workspace.getByTestId('admin-scoped-training-progress').locator('.metrics strong').first().waitFor();
      assert.equal(await page.getByTestId('admin-player-training-unit-timing').count(),0);
      assert.equal(await page.getByTestId('admin-player-training-unit-history').count(),0);
      assert.equal(timingRequests.length,roleReads,'Manager requested Super Admin unit timing');
      assert.equal(historyRequests.length,roleHistoryReads,'Manager requested Super Admin unit history');
      role='coach';await refreshSession({role:'coach'});
      await page.getByText('Δεν υπάρχουν διαθέσιμες ενέργειες για αυτό το τμήμα.',{exact:true}).waitFor();
      assert.equal(await page.getByTestId('admin-player-training-unit-timing').count(),0);assert.equal(timingRequests.length,roleReads,'Coach requested Super Admin unit timing');
      assert.equal(await page.getByTestId('admin-player-training-unit-history').count(),0);assert.equal(historyRequests.length,roleHistoryReads,'Coach requested Super Admin unit history');

      // Cover both parent and child expiry through the actual login redirect.
      role='super_admin';await page.goto(base+directory,{waitUntil:'domcontentloaded'});await openPlayer(alpha);await openCard.click();await waitRecord();
      await openHistory.click();await waitHistory();
      releaseHeld=await holdBoth();badgeStatus=401;await refreshBadges.click();await page.waitForURL(url=>url.pathname==='/admin/login');
      await releaseHeld();assert.equal(await page.getByTestId('player-unit-timing-record').count(),0);
      assert.equal(await page.getByTestId('player-unit-history-page').count(),0);
      badgeStatus=200;expired=false;await page.goto(base+directory,{waitUntil:'domcontentloaded'});await openPlayer(alpha);await openCard.click();await waitRecord();
      await openHistory.click();await waitHistory();releaseHistory=await holdHistory();
      timingStatus=401;await refreshCard.click();await page.waitForURL(url=>url.pathname==='/admin/login');await releaseHistory();
      assert.equal(await page.getByTestId('player-unit-timing-record').count(),0);
      assert.equal(await page.getByTestId('player-unit-history-page').count(),0);
      timingStatus=200;expired=false;await page.goto(base+directory,{waitUntil:'domcontentloaded'});await openPlayer(alpha);await openCard.click();await waitRecord();
      await openHistory.click();await waitHistory();releaseHeld=await holdTiming();
      historyStatus=401;await refreshHistory.click();await page.waitForURL(url=>url.pathname==='/admin/login');await releaseHeld();
      assert.equal(await page.getByTestId('player-unit-timing-record').count(),0);assert.equal(await page.getByTestId('player-unit-history-page').count(),0);
      assert.deepEqual(timingRequests.filter(request=>request.role!=='super_admin'),[]);assert.deepEqual(historyRequests.filter(request=>request.role!=='super_admin'),[]);
      assert.deepEqual(nonGetRequests,[]);assert.deepEqual(errors,[]);
      result.push({viewport:viewport.name,route:'academy-player360-recorded-unit-timing',status:'passed',timingReads:timingRequests.length,badgeReads,
        requests:timingRequests,expectedStatuses:[401,403,503],checks:['on-demand','recorded-pins','both-empty-states','defaults-and-reset',
          'independent-thresholds','replacement-own-completion','badge-timer-preserves-card','unavailable-retry','held-player-change',
          'held-same-role-actor-change','visibility-clear','pagehide-clear','held-owner-revocation','parent-denial','child-denial','held-role-downgrade',
          'manager-scoped-progress-unchanged','zero-manager-coach-requests','parent-expiry','child-expiry','zero-writes']});
      result.push({viewport:viewport.name,route:'academy-player360-recorded-unit-history',status:'passed',historyReads:historyRequests.length,
        requests:historyRequests,expectedStatuses:[401,403,503],checks:['on-demand','original-and-replacement','zero-and-maximum-score',
          'both-native-empty-states','split-replacement-chain','non-one-unit-gaps','exclusive-older-page-after-append','newest-refresh',
          'page-replacement','older-empty-response','unavailable-retry','malformed-nonfirst-row','badge-timer-preserves-both',
          'held-close-and-reopen','held-player-unmount','held-same-role-actor-change','visibility-clear','pagehide-clear','held-owner-revocation',
          'parent-denial','timing-denial-clears-held-history','history-denial-clears-held-timing','held-role-downgrade',
          'zero-manager-coach-requests','parent-expiry','either-sibling-expiry','zero-writes']});
    }finally{for(const release of releases)release();await context.close();}
  }
  return result;
}

async function verifyPlayerTrainingSchoolCalendar(browser,base,artifacts){
  const owner='lefteria_fc_academy',group='11111111-1111-4111-8111-111111111149';
  const alpha={id:'qa-calendar-alpha',name:'Synthetic Calendar Alpha',team_id:null,academy_group_ids:[group]};
  const beta={id:'qa-calendar-beta',name:'Synthetic Calendar Beta',team_id:null,academy_group_ids:[]};
  const directory='/admin/groups?organization_id='+owner+'&view=players';
  const groupDirectory='/admin/groups?organization_id='+owner+'&group_id='+group+'&tab=players';
  const firstActor='11111111-1111-4111-8111-111111111141',secondActor='11111111-1111-4111-8111-111111111142';
  const evaluated='2026-12-14T12:00:00Z',released='2026-12-01T10:00:00Z',results=[];
  const at=hours=>new Date(Date.parse(released)+hours*3600000).toISOString();
  for(const viewport of [{name:'phone',width:390,height:844},{name:'desktop',width:1440,height:900}]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',reducedMotion:'reduce'});
    const releases=new Set();
    try{
      const page=await context.newPage();page.setDefaultTimeout(12000);
      await page.clock.install({time:new Date(evaluated)});
      let actor=firstActor,role='super_admin',expired=false,academyGranted=true,progressStatus=200,progressState='not_enrolled';
      let calendarStatus=200,writeStatus=200,readVariant='valid',receiptVariant='valid',committedUnavailable=false,heldNext=null,badgeReads=0;
      let personalHistoryStatus=200,personalHistoryVariant='valid',heldHistoryNext=null;
      const requests=[],personalHistoryRequests=[],otherMutations=[],errors=[],detailReads={timing:0,history:0};
      const initial=id=>({player_id:id,revision:0,mode:'normal',not_before:null,not_before_local:null,reason:null,changed_at:null});
      const rules=new Map([[alpha.id,initial(alpha.id)],[beta.id,initial(beta.id)]]),requestIds=new Set();
      const personalEvents=new Map([[alpha.id,[]],[beta.id,[]]]);
      function recordRule(playerId,rule){
        const events=personalEvents.get(playerId),previous=events.at(-1)?.after??{mode:'normal',not_before:null};
        assert.equal(rule.revision,events.length+1);
        events.push({revision:rule.revision,recorded_at:rule.changed_at,reason:rule.reason,before:structuredClone(previous),
          after:{mode:rule.mode,not_before:rule.not_before}});rules.set(playerId,rule);
      }
      function personalHistoryFixture(playerId,cursor){
        const events=personalEvents.get(playerId),entries=structuredClone(events.filter(row=>cursor===null||row.revision<cursor).slice(-25).reverse());
        return {organization_id:owner,can_view_reasons:true,player_id:playerId,latest_revision:rules.get(playerId).revision,
          initial_values:{mode:'normal',not_before:null},next_before_revision:entries.at(-1)?.revision>1?entries.at(-1).revision:null,entries};
      }
      const snapshot=id=>({organization_id:owner,can_edit:true,evaluated_at:evaluated,rule:structuredClone(rules.get(id))});
      const session=()=>({user:{id:actor,username:'qa-player-calendar-'+actor.slice(-3),name:'Synthetic Calendar '+role,role,
        permissions:role==='super_admin'?['*:*']:role==='manager'?['academy:read','academy:write','training:read']:['academy:read','training:read_assigned'],
        organizations:academyGranted?[{id:owner,name:'Synthetic Academy'}]:[{id:'lefteria_fc',name:'Synthetic First Team'}]},expires_at:'2090-01-01T00:00:00Z'});
      const progress=id=>({organization_id:owner,player_id:id,status:progressState,catalog_version:1,items:progressState==='not_enrolled'?[]:
        educationalCatalog.map((item,index)=>({code:item.code,target:item.target,progress:index===0?1:0,earned:index===0}))});
      page.on('pageerror',error=>errors.push(error.stack??error.message));
      await context.route('**/*',route=>new URL(route.request().url()).origin===new URL(base).origin?route.continue():route.abort());
      await page.route('**/api/admin/**',async route=>{
        const request=route.request(),url=new URL(request.url()),pathname=url.pathname,method=request.method();
        const send=(status,json)=>route.fulfill({status,json});
        const match=/^\/api\/admin\/hub\/players\/([^/]+)\/school-calendar$/.exec(pathname);
        if(match){
          const playerId=decodeURIComponent(match[1]),trace={actor,role,player_id:playerId,method};requests.push(trace);
          assert.ok(rules.has(playerId));assert.equal(url.search,'');assert.ok(['GET','POST'].includes(method));
          if(method==='GET')assert.equal(request.postData(),null);
          else{
            trace.decision=request.postDataJSON();
            assert.deepEqual(Object.keys(trace.decision).sort(),['confirmed','expected_revision','mode','not_before_local','reason','request_id']);
            assert.equal(request.headers()['x-lefteria-admin'],'1');assert.equal(trace.decision.confirmed,true);
            assert.ok(Number.isInteger(trace.decision.expected_revision)&&trace.decision.expected_revision>=0);
            assert.ok(['normal','paused','not_before'].includes(trace.decision.mode));
            assert.equal(trace.decision.reason,trace.decision.reason.trim());assert.ok(trace.decision.reason.length>=8&&trace.decision.reason.length<=250);
            assert.match(trace.decision.request_id,/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i);
            assert.ok(!requestIds.has(trace.decision.request_id),'An unrelated save reused a request identifier');requestIds.add(trace.decision.request_id);
          }
          if(role!=='super_admin'||!academyGranted)return send(403,{code:'training_school_player_calendar_denied'});
          const status=method==='POST'?writeStatus:calendarStatus;
          if(status===401)expired=true;
          if(status!==200)return send(status,{code:status===401?'not_authenticated':status===403?'training_school_player_calendar_denied':
            status===409?'training_school_player_calendar_conflict':status===422?'training_school_player_calendar_invalid':'training_school_player_calendar_unavailable'});
          if(method==='POST'){
            const decision=trace.decision,prior=rules.get(playerId);
            assert.equal(decision.expected_revision,prior.revision);
            if(decision.mode==='not_before'&&['2027-03-28T03:30','2027-10-31T03:30'].includes(decision.not_before_local))
              return send(422,{code:'training_school_player_calendar_invalid'});
            const dates={'2026-12-20T10:00':'2026-12-20T08:00:00Z','2027-07-20T10:00':'2027-07-20T07:00:00Z'};
            if(decision.mode==='not_before')assert.ok(Object.hasOwn(dates,decision.not_before_local));else assert.equal(decision.not_before_local,null);
            recordRule(playerId,{player_id:playerId,revision:prior.revision+1,mode:decision.mode,
              not_before:decision.mode==='not_before'?dates[decision.not_before_local]:null,not_before_local:decision.not_before_local,
              reason:decision.reason,changed_at:evaluated});
            if(committedUnavailable){committedUnavailable=false;return send(503,{code:'training_school_player_calendar_unavailable'});}
          }
          const payload=snapshot(playerId),held=heldNext;
          if(method==='GET'&&readVariant==='wrong-player')payload.rule.player_id=playerId===alpha.id?beta.id:alpha.id;
          if(method==='GET'&&readVariant==='extra-private-field')payload.rule.learner_id='must-not-be-projected';
          if(method==='POST'&&receiptVariant==='wrong-revision')payload.rule.revision++;
          if(method==='POST'&&receiptVariant==='wrong-reason')payload.rule.reason='Synthetic wrong saved receipt';
          if(held){
            assert.equal(method,held.method);heldNext=null;
            // A held read stays a valid closed projection, so rejection must
            // come from context disposal rather than malformed fixture data.
            if(method==='GET'&&!held.keepSnapshot)payload.rule={...initial(playerId),revision:999,mode:'paused',reason:'Synthetic private held read',changed_at:evaluated};
            held.entered();try{await held.wait;await send(200,payload);}catch{/* Context disposal aborts a held reply. */}finally{held.finished();}
            return;
          }
          return send(200,payload);
        }
        const personalHistoryMatch=/^\/api\/admin\/hub\/players\/([^/]+)\/school-calendar-history$/.exec(pathname);
        if(personalHistoryMatch){
          const playerId=decodeURIComponent(personalHistoryMatch[1]),rawCursor=url.searchParams.get('before_revision');
          personalHistoryRequests.push({actor,role,player_id:playerId,method,query:url.search});
          assert.ok(rules.has(playerId));assert.equal(method,'GET');assert.equal(request.postData(),null);
          assert.deepEqual([...url.searchParams.keys()],rawCursor===null?[]:['before_revision']);
          if(rawCursor!==null){assert.match(rawCursor,/^[1-9][0-9]*$/);assert.ok(Number(rawCursor)<=2147483646);}
          if(role!=='super_admin'||!academyGranted)return send(403,{code:'training_school_player_history_denied'});
          if(personalHistoryStatus===401)expired=true;
          if(personalHistoryStatus!==200)return send(personalHistoryStatus,{code:personalHistoryStatus===401?'not_authenticated':
            personalHistoryStatus===403?'training_school_player_history_denied':'training_school_player_history_unavailable'});
          const payload=personalHistoryFixture(playerId,rawCursor===null?null:Number(rawCursor)),held=heldHistoryNext;
          if(personalHistoryVariant==='wrong-player')payload.player_id=playerId===alpha.id?beta.id:alpha.id;
          if(personalHistoryVariant==='private-second-entry')payload.entries[1].actor_id='must-not-be-projected';
          if(held){
            heldHistoryNext=null;assert.ok(payload.entries.length>0);
            payload.entries[0].reason='Synthetic private held history';
            held.entered();try{await held.wait;await send(200,payload);}catch{/* An invalidated history may abort its held reply. */}finally{held.finished();}
            return;
          }
          return send(200,payload);
        }
        if(method!=='GET'){otherMutations.push({actor,role,method,pathname});return send(403,{});}
        if(pathname==='/api/admin/auth/me')return send(expired?401:200,expired?{code:'not_authenticated'}:session());
        const selectedOwner=url.searchParams.get('organization_id');
        if(pathname==='/api/admin/football/audiences')return send(200,{organization_id:selectedOwner,ready:true,unassigned_players:1,
          groups:selectedOwner===owner?[{id:group,name:'Synthetic Calendar Group',kind:'academy_group',active_players:1}]:[]});
        if(pathname==='/api/admin/football/players'||pathname==='/api/admin/football/group-players')return send(200,{
          organization_id:selectedOwner,ready:true,offset:0,limit:Number(url.searchParams.get('limit')??20),
          total:selectedOwner===owner?(pathname.endsWith('group-players')?1:2):0,
          players:selectedOwner===owner?(pathname.endsWith('group-players')?[alpha]:[alpha,beta]):[],
          ...(pathname.endsWith('group-players')?{group_id:group}:{})});
        const badgeMatch=/^\/api\/admin\/hub\/players\/([^/]+)\/training-progress$/.exec(pathname);
        if(badgeMatch){badgeReads++;if(progressStatus===401)expired=true;return send(progressStatus,progressStatus===200?progress(decodeURIComponent(badgeMatch[1])):
          {code:progressStatus===401?'not_authenticated':progressStatus===403?'training_progress_denied':'training_progress_disabled'});}
        const timingMatch=/^\/api\/admin\/hub\/players\/([^/]+)\/training-unit-timing$/.exec(pathname);
        if(timingMatch){detailReads.timing++;return send(200,{organization_id:owner,player_id:decodeURIComponent(timingMatch[1]),evaluated_at:evaluated,status:'recorded',unit:{
          unit_number:3,released_at:released,lesson_completed:true,assessment_completed:false,practice_at:at(48),quiz_at:at(96),next_at:at(168),
          cadence:{next_hours:168,practice_hours:48,band:null,all_revision:0,band_revision:0},assessment:{quiz_hours:96,band:null,all_revision:0,band_revision:0}}});}
        const historyMatch=/^\/api\/admin\/hub\/players\/([^/]+)\/training-unit-history$/.exec(pathname);
        if(historyMatch){detailReads.history++;return send(200,{organization_id:owner,player_id:decodeURIComponent(historyMatch[1]),evaluated_at:evaluated,
          status:'recorded',next_before:null,entries:[{unit_number:3,attempt:0,released_at:released,lesson_completed:true,assessment:null}]});}
        const scopedMatch=/^\/api\/admin\/hub\/groups\/[^/]+\/players\/([^/]+)\/training-progress$/.exec(pathname);
        if(scopedMatch)return send(200,{organization_id:owner,player_id:decodeURIComponent(scopedMatch[1]),group_id:group,status:'available',scope:'location',
          released_units:7,completed_lessons:5,assessed_units:3,practice_units:2});
        return send(503,{code:'isolated_backend_unavailable'});
      });
      const roster=page.getByTestId('admin-players-list'),workspace=page.getByTestId('admin-player-360-workspace');
      const panel=workspace.getByTestId('school-player-calendar'),saved=panel.getByTestId('school-player-calendar-saved');
      const open=panel.getByRole('button',{name:'Ρύθμιση νέων ενοτήτων',exact:true});
      const refresh=panel.getByRole('button',{name:'Επανέλεγχος ατομικού κανόνα',exact:true});
      const mode=panel.getByLabel('Ατομικός κανόνας νέων ενοτήτων',{exact:true}),reason=panel.getByLabel('Αιτιολογία ατομικού κανόνα',{exact:true});
      const save=panel.getByRole('button',{name:'Αποθήκευση ατομικού κανόνα',exact:true});
      const personalHistory=panel.getByTestId('school-player-calendar-history'),personalPage=personalHistory.getByTestId('school-player-history-page');
      const personalRows=personalHistory.getByTestId('school-player-history-entries').locator('li');
      const openPersonal=personalHistory.getByRole('button',{name:'Προβολή ατομικού ιστορικού',exact:true});
      const refreshPersonal=personalHistory.getByRole('button',{name:'Νεότερες ατομικές αποφάσεις',exact:true});
      const olderPersonal=personalHistory.getByRole('button',{name:'Παλαιότερες ατομικές αποφάσεις',exact:true});
      const waitPersonal=async(player=alpha,before=null)=>{
        await personalHistory.locator('[data-testid="school-player-history-page"][data-player-id="'+player.id+'"][data-latest="'+rules.get(player.id).revision+
          '"][data-before="'+(before??'')+'"]').waitFor();
      };
      const progressPanel=workspace.getByTestId('admin-player-training-progress'),refreshProgress=progressPanel.getByRole('button',{name:'Ανανέωση',exact:true});
      const back=workspace.getByRole('button',{name:'Πίσω στους παίκτες',exact:true});
      const waitSaved=async(player=alpha,revision=rules.get(player.id).revision)=>{
        await panel.locator('[data-testid="school-player-calendar-saved"][data-player-id="'+player.id+'"][data-revision="'+revision+'"]').waitFor();
      };
      const openPlayer=async player=>{
        await roster.getByRole('listitem').filter({hasText:player.name}).getByTestId('admin-open-player-360').click();
        await workspace.getByTestId('admin-player360-training-tab').click();await open.waitFor();
      };
      const reopen=async(player=alpha)=>{await page.goto(base+directory,{waitUntil:'domcontentloaded'});await openPlayer(player);await open.click();await waitSaved(player);};
      let decisionNumber=0;
      const draft=async(next='paused',date='')=>{
        await mode.selectOption(next);
        if(next==='not_before')await panel.getByLabel('Ημερομηνία ατομικού κανόνα',{exact:true}).fill(date);
        await reason.fill('Synthetic personal decision '+(++decisionNumber));await panel.getByRole('checkbox').check();
        assert.equal(await save.isEnabled(),true);
      };
      const nextMode=player=>rules.get(player.id).mode==='paused'?'normal':'paused';
      const submit=async(next,date='',player=alpha)=>{
        const revision=rules.get(player.id).revision+1;await draft(next,date);await save.click();await waitSaved(player,revision);
      };
      function gate(method){
        let release,entered,finished;const wait=new Promise(resolve=>{release=resolve;}),started=new Promise(resolve=>{entered=resolve;}),done=new Promise(resolve=>{finished=resolve;});
        releases.add(release);return {method,wait,entered,finished,started,release:async()=>{release();await done;releases.delete(release);await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>resolve())));}};
      }
      const hold=async(method,player=alpha)=>{
        const held=gate(method);heldNext=held;
        if(method==='POST'){await draft(nextMode(player));await save.click();}else await refresh.click();
        await held.started;return held;
      };
      const holdPersonal=async()=>{
        const held=gate('GET');heldHistoryNext=held;await refreshPersonal.click();await held.started;return held;
      };
      const refreshSession=async expected=>{
        const response=page.waitForResponse(async response=>{
          if(new URL(response.url()).pathname!=='/api/admin/auth/me'||response.status()!==200)return false;
          const value=await response.json();return Object.entries(expected).every(([key,wanted])=>value.user[key]===wanted);
        });
        await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
        const value=await(await response).json();for(const [key,wanted] of Object.entries(expected))assert.equal(value.user[key],wanted);return value;
      };
      const noPrivate=async()=>{
        assert.equal(await page.getByTestId('school-player-calendar-saved').count(),0);
        assert.equal(await page.getByTestId('school-player-calendar-reason').count(),0);
        assert.equal(await page.getByTestId('school-player-calendar-notice').count(),0);
        assert.equal(await page.getByTestId('school-player-history-page').count(),0);
        assert.equal(await page.getByTestId('school-player-history-reason').count(),0);
      };

      await page.goto(base+directory,{waitUntil:'domcontentloaded'});await openPlayer(alpha);
      await page.evaluate(()=>{window.__lfPlayerCalendarDocument='same-document';});
      assert.equal(requests.length,0,'The personal rule must load only on demand');
      await progressPanel.getByText('Δεν έχει ξεκινήσει η εκπαιδευτική διαδρομή.',{exact:true}).waitFor();
      await open.click();await waitSaved();assert.equal(requests.filter(row=>row.method==='POST').length,0);
      assert.equal(personalHistoryRequests.length,0,'Decision history must load only on demand');
      await openPersonal.click();await waitPersonal();assert.equal(await personalRows.count(),0);
      assert.match(await personalHistory.getByTestId('school-player-history-empty').innerText(),/Δεν υπάρχουν καταγεγραμμένες ατομικές αποφάσεις/);
      assert.match(await saved.innerText(),/Δεν έχει καταγραφεί ατομική απόφαση/);
      await draft();await workspace.getByTestId('player360-unsaved-status').waitFor();
      page.once('dialog',dialog=>dialog.dismiss());await workspace.getByRole('button',{name:'Επισκόπηση',exact:true}).click();
      assert.equal(await mode.inputValue(),'paused');assert.equal(await panel.isVisible(),true);
      page.once('dialog',dialog=>dialog.dismiss());await refresh.click();assert.equal(await save.isEnabled(),true);
      await save.click();await waitSaved(alpha,1);await panel.getByTestId('school-player-calendar-notice').waitFor();
      assert.equal(await personalPage.count(),0,'Saving must close history at the beginning of the operation');
      await openPersonal.click();await waitPersonal();assert.equal(await personalRows.count(),1);
      assert.match(await personalHistory.getByTestId('school-player-history-before').innerText(),/Χωρίς πρόσθετο ατομικό περιορισμό/);
      assert.match(await personalHistory.getByTestId('school-player-history-after').innerText(),/Παύση νέων ψηφιακών ενοτήτων/);
      assert.match(await personalHistory.getByTestId('school-player-history-reason').innerText(),/Synthetic personal decision 1/);
      assert.ok(await personalHistory.evaluate(node=>node.scrollWidth<=node.clientWidth+1),'Personal history overflow '+viewport.name);
      const historyViewport=await personalHistory.evaluate(node=>{
        const header=document.querySelector('.admin-header');if(!header)throw Error('Missing admin header');
        window.scrollBy({top:node.getBoundingClientRect().top-header.getBoundingClientRect().bottom-12,behavior:'instant'});
        const box=node.getBoundingClientRect();return {top:box.top,bottom:box.bottom,height:box.height,
          headerBottom:header.getBoundingClientRect().bottom,viewportHeight:window.innerHeight};
      });
      assert.ok(historyViewport.top>=historyViewport.headerBottom+11,'History title must clear the visible admin header: '+JSON.stringify(historyViewport));
      assert.ok(historyViewport.bottom<=historyViewport.viewportHeight-1,'Compact history must fit the actual viewport: '+JSON.stringify(historyViewport));
      await personalHistory.screenshot({path:path.join(artifacts,'admin-training-school-player-calendar-history-'+viewport.name+'.png'),animations:'disabled'});
      assert.equal(await workspace.getByTestId('player360-unsaved-status').count(),0);
      await refresh.click();await waitSaved(alpha,1);assert.equal(await reason.inputValue(),'');assert.equal(await panel.getByRole('checkbox').isChecked(),false);
      await submit('not_before','2026-12-20T10:00');assert.match(await saved.innerText(),/20 Δεκ/);
      await submit('not_before','2027-07-20T10:00');assert.equal(rules.get(alpha.id).not_before,'2027-07-20T07:00:00Z');
      await submit('normal');assert.match(await saved.innerText(),/Χωρίς πρόσθετο ατομικό περιορισμό/);
      assert.match(await panel.getByTestId('school-player-calendar-boundary').innerText(),/αφαιρεί μόνο τον προσωπικό περιορισμό/);
      assert.match(await panel.getByTestId('school-player-calendar-existing').innerText(),/πριν από την εγγραφή/);
      assert.match(await panel.getByTestId('school-player-calendar-existing').innerText(),/υπενθυμίσεις/);
      assert.ok(await panel.evaluate(node=>node.scrollWidth<=node.clientWidth+1),'Personal calendar overflow '+viewport.name);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'Calendar page overflow '+viewport.name);
      await panel.screenshot({path:path.join(artifacts,'admin-training-school-player-calendar-'+viewport.name+'.png'),animations:'disabled'});
      await saved.screenshot({path:path.join(artifacts,'admin-training-school-player-calendar-saved-'+viewport.name+'.png'),animations:'disabled'});
      await panel.locator('fieldset').screenshot({path:path.join(artifacts,'admin-training-school-player-calendar-form-'+viewport.name+'.png'),animations:'disabled'});

      recordRule(alpha.id,{...rules.get(alpha.id),revision:5,mode:'not_before',not_before:'2025-07-20T08:00:00Z',not_before_local:'2025-07-20T11:00'});
      const beforeHistorical=requests.filter(row=>row.method==='POST').length;
      await refresh.click();await waitSaved(alpha,5);assert.match(await saved.innerText(),/έχει περάσει/);
      assert.equal(requests.filter(row=>row.method==='POST').length,beforeHistorical,'Expiry must not fabricate a reset');
      for(const variant of ['wrong-player','extra-private-field']){
        readVariant=variant;await refresh.click();await panel.getByRole('alert').waitFor();await noPrivate();
        readVariant='valid';await refresh.click();await waitSaved();
      }
      calendarStatus=503;await refresh.click();await panel.getByRole('alert').waitFor();await noPrivate();
      await openPersonal.click();await waitPersonal();assert.equal(await saved.count(),0,'History can load independently after a current-rule failure');
      calendarStatus=200;await refresh.click();await waitSaved();
      writeStatus=409;await draft();await save.click();await panel.getByRole('alert').waitFor();await noPrivate();
      writeStatus=200;await refresh.click();await waitSaved();
      for(const date of ['2027-03-28T03:30','2027-10-31T03:30']){
        const revision=rules.get(alpha.id).revision;await draft('not_before',date);await save.click();
        await panel.getByRole('alert').waitFor();assert.match(await panel.getByRole('alert').innerText(),/έγκυρη ώρα Κύπρου/);await noPrivate();
        assert.equal(rules.get(alpha.id).revision,revision);await refresh.click();await waitSaved();
      }
      committedUnavailable=true;const beforeLost=requests.filter(row=>row.method==='POST').length;
      await draft();await save.click();await panel.getByRole('alert').waitFor();await noPrivate();
      await refresh.click();await waitSaved();assert.equal(rules.get(alpha.id).mode,'paused');
      assert.equal(requests.filter(row=>row.method==='POST').length,beforeLost+1,'An uncertain save must be read back before another decision');
      for(const variant of ['wrong-revision','wrong-reason']){
        receiptVariant=variant;await draft(nextMode(alpha));await save.click();await panel.getByRole('alert').waitFor();await noPrivate();
        receiptVariant='valid';await refresh.click();await waitSaved();
      }

      // These actual UI states mirror the distinct API boundaries: feature or
      // release disabled -> 503, unusable learning geography -> progress 403.
      for(const status of [503,403]){
        await openPersonal.click();await waitPersonal();await personalPage.evaluate(node=>{node.dataset.fixtureIdentity='progress-independent';});
        await saved.evaluate(node=>{node.dataset.fixtureIdentity='independent';});progressStatus=status;await refreshProgress.click();
        await progressPanel.getByText(status===503?'Η εκπαιδευτική πρόοδος δεν είναι διαθέσιμη.':'Δεν επιτρέπεται η προβολή της εκπαιδευτικής προόδου.',{exact:true}).waitFor();
        assert.equal(await saved.getAttribute('data-fixture-identity'),'independent');
        assert.equal(await personalPage.getAttribute('data-fixture-identity'),'progress-independent');
        await submit(nextMode(alpha));await refresh.click();await waitSaved();
      }
      progressStatus=200;progressState='available';await refreshProgress.click();await progressPanel.getByTestId('admin-training-progress-count').waitFor();
      const timing=progressPanel.getByTestId('admin-player-training-unit-timing'),history=progressPanel.getByTestId('admin-player-training-unit-history');
      await timing.getByRole('button',{name:'Προβολή χρόνων ενότητας',exact:true}).click();await timing.getByTestId('player-unit-timing-record').waitFor();
      await history.getByRole('button',{name:'Προβολή ιστορικού μάθησης',exact:true}).click();await history.getByTestId('player-unit-history-page').waitFor();
      const timingRecord=timing.getByTestId('player-unit-timing-record'),historyPage=history.getByTestId('player-unit-history-page');
      await timingRecord.evaluate(node=>{node.dataset.fixtureIdentity='preserved';});await historyPage.evaluate(node=>{node.dataset.fixtureIdentity='preserved';});
      const detailCounts={...detailReads};await refresh.click();await waitSaved();await submit(nextMode(alpha));
      assert.equal(await timingRecord.getAttribute('data-fixture-identity'),'preserved');assert.equal(await historyPage.getAttribute('data-fixture-identity'),'preserved');
      assert.deepEqual(detailReads,detailCounts,'Personal calendar actions must preserve the open recorded detail siblings');
      await openPersonal.click();await waitPersonal();await personalPage.evaluate(node=>{node.dataset.fixtureIdentity='badge-timer';});
      const timerHistoryReads=personalHistoryRequests.length;
      await saved.evaluate(node=>{node.dataset.fixtureIdentity='badge-timer';});const timerRequests=requests.length,timerReads=badgeReads;
      const badgeRequest=page.waitForRequest(request=>new URL(request.url()).pathname.endsWith('/training-progress'));
      await page.clock.fastForward(30100);await badgeRequest;await progressPanel.getByTestId('admin-training-progress-count').waitFor();
      assert.ok(badgeReads>timerReads);assert.equal(await saved.getAttribute('data-fixture-identity'),'badge-timer');assert.equal(requests.length,timerRequests);
      assert.equal(await personalPage.getAttribute('data-fixture-identity'),'badge-timer');assert.equal(personalHistoryRequests.length,timerHistoryReads);

      // Extend the same synthetic immutable ledger for bounded history pages.
      // The API/SQL suite separately proves persistence and snapshot isolation.
      function appendHistory(){
        const revision=rules.get(alpha.id).revision+1,mode=revision%3===0?'normal':revision%3===1?'paused':'not_before';
        recordRule(alpha.id,{player_id:alpha.id,revision,mode,
          not_before:mode==='not_before'?'2025-07-20T08:00:00Z':null,not_before_local:mode==='not_before'?'2025-07-20T11:00':null,
          reason:'Synthetic recorded personal decision '+revision,changed_at:revision%2?'2026-12-12T12:00:00Z':evaluated});
      }
      while(rules.get(alpha.id).revision<30)appendHistory();
      await refresh.click();await waitSaved(alpha,30);await openPersonal.click();await waitPersonal();
      assert.equal(await personalRows.count(),25);assert.equal(await personalRows.first().getAttribute('data-testid'),'school-player-history-revision-30');
      assert.equal(await personalRows.last().getAttribute('data-testid'),'school-player-history-revision-6');
      await draft('not_before','2026-12-20T10:00');
      const draftSnapshot=async()=>({mode:await mode.inputValue(),date:await panel.getByLabel('Ημερομηνία ατομικού κανόνα',{exact:true}).inputValue(),
        reason:await reason.inputValue(),confirmed:await panel.getByRole('checkbox').isChecked(),guard:await workspace.getByTestId('player360-unsaved-status').innerText()});
      const dirtySnapshot=await draftSnapshot(),historyOnlyWrites=requests.filter(row=>row.method==='POST').length;
      appendHistory();await olderPersonal.click();await waitPersonal(alpha,6);
      assert.deepEqual(await personalRows.evaluateAll(nodes=>nodes.map(node=>node.getAttribute('data-testid'))),
        [5,4,3,2,1].map(revision=>'school-player-history-revision-'+revision));
      assert.equal(await olderPersonal.count(),0,'The oldest ordinary page must stop at revision1');
      assert.match(await personalHistory.getByTestId('school-player-history-revision-5').getByTestId('school-player-history-after').innerText(),/2025/);
      assert.deepEqual(await draftSnapshot(),dirtySnapshot);
      await refreshPersonal.click();await waitPersonal();assert.equal(await personalRows.first().getAttribute('data-testid'),'school-player-history-revision-31');
      assert.equal(await personalRows.first().locator('time').getAttribute('datetime'),'2026-12-12T12:00:00Z','Revision order must win over timestamp order');
      assert.deepEqual(await draftSnapshot(),dirtySnapshot);assert.equal(await saved.getAttribute('data-revision'),'30','History cannot overwrite the current-rule snapshot');
      page.once('dialog',dialog=>dialog.dismiss());await workspace.getByRole('button',{name:'Επισκόπηση',exact:true}).click();
      assert.deepEqual(await draftSnapshot(),dirtySnapshot);assert.equal(await personalPage.count(),1);
      for(const variant of ['wrong-player','private-second-entry']){
        personalHistoryVariant=variant;await refreshPersonal.click();await personalHistory.getByRole('alert').waitFor();
        assert.equal(await personalRows.count(),0);assert.doesNotMatch(await personalHistory.innerText(),/must-not-be-projected/);assert.deepEqual(await draftSnapshot(),dirtySnapshot);
        personalHistoryVariant='valid';await refreshPersonal.click();await waitPersonal();
      }
      personalHistoryStatus=503;await refreshPersonal.click();await personalHistory.getByRole('alert').waitFor();assert.equal(await personalPage.count(),0);
      assert.deepEqual(await draftSnapshot(),dirtySnapshot);personalHistoryStatus=200;await refreshPersonal.click();await waitPersonal();
      assert.equal(requests.filter(row=>row.method==='POST').length,historyOnlyWrites,'History navigation or recovery must not submit a decision');

      let heldPersonal=await holdPersonal();
      page.once('dialog',dialog=>dialog.accept());await refresh.click();await waitSaved(alpha,31);assert.equal(await personalPage.count(),0);
      await heldPersonal.release();assert.equal(await personalPage.count(),0);assert.doesNotMatch(await panel.innerText(),/Synthetic private held history/);
      await openPersonal.click();await waitPersonal();
      const pendingParent=gate('GET');pendingParent.keepSnapshot=true;heldNext=pendingParent;
      await refresh.click();await pendingParent.started;const pendingHistoryReads=personalHistoryRequests.length;
      assert.equal(await personalHistory.count(),0,'History must not reopen during a pending parent operation');
      await pendingParent.release();await waitSaved(alpha,31);assert.equal(personalHistoryRequests.length,pendingHistoryReads);
      await openPersonal.click();await waitPersonal();heldPersonal=await holdPersonal();
      await submit(nextMode(alpha));assert.equal(await personalPage.count(),0);await heldPersonal.release();assert.equal(await personalPage.count(),0);
      await openPersonal.click();await waitPersonal();heldPersonal=await holdPersonal();
      committedUnavailable=true;await draft(nextMode(alpha));await save.click();await panel.getByRole('alert').waitFor();await noPrivate();
      await heldPersonal.release();await noPrivate();await openPersonal.click();await waitPersonal();
      assert.equal(await saved.count(),0,'History after an uncertain save must not recreate or overwrite form state');
      assert.equal(await personalRows.first().getByTestId('school-player-history-reason').innerText(),'Αιτιολογία: '+rules.get(alpha.id).reason);
      await refresh.click();await waitSaved();assert.equal(await personalPage.count(),0);
      assert.equal(await timingRecord.getAttribute('data-fixture-identity'),'preserved');assert.equal(await historyPage.getAttribute('data-fixture-identity'),'preserved');
      assert.deepEqual(detailReads,detailCounts);

      await draft(nextMode(alpha));page.once('dialog',dialog=>dialog.accept());await workspace.getByRole('button',{name:'Επισκόπηση',exact:true}).click();
      assert.equal(await panel.count(),0);await workspace.getByTestId('admin-player360-training-tab').click();await open.click();await waitSaved();
      let held=await hold('GET');await back.click();await openPlayer(beta);await open.click();await waitSaved(beta);await held.release();
      assert.equal(await saved.getAttribute('data-player-id'),beta.id);assert.doesNotMatch(await panel.innerText(),/Synthetic private held read/);
      assert.equal(await saved.getAttribute('data-revision'),'0','An unassigned canonical player can have an independent baseline');
      await submit('paused','',beta);assert.equal(rules.get(beta.id).mode,'paused');
      await back.click();await openPlayer(alpha);await open.click();await waitSaved();
      held=await hold('GET');await panel.getByRole('button',{name:'Απόκρυψη ατομικού κανόνα',exact:true}).click();await noPrivate();
      await open.click();await waitSaved();await held.release();assert.notEqual(await saved.getAttribute('data-revision'),'999');

      // Saving blocks ordinary tab/return navigation; authority and visibility
      // changes still discard held mutation receipts without a discard prompt.
      held=await hold('POST');assert.equal(await back.isDisabled(),true);
      assert.equal(await workspace.getByRole('button',{name:'Επισκόπηση',exact:true}).isDisabled(),true);
      assert.equal(await panel.getByRole('button',{name:'Απόκρυψη ατομικού κανόνα',exact:true}).isDisabled(),true);
      const actorRequests=requests.length,actorUrl=page.url();actor=secondActor;
      await refreshSession({id:secondActor,role:'super_admin'});await panel.waitFor({state:'hidden'});await noPrivate();await held.release();await noPrivate();
      assert.equal(requests.length,actorRequests);assert.equal(page.url(),actorUrl);assert.equal(await page.evaluate(()=>window.__lfPlayerCalendarDocument),'same-document');
      await openPlayer(alpha);await open.click();await waitSaved();assert.equal(await panel.getByTestId('school-player-calendar-notice').count(),0);

      // Exercise the history response itself across actual context changes;
      // a held parent mutation would already invalidate it at operation start.
      await openPersonal.click();await waitPersonal();heldPersonal=await holdPersonal();
      const historyActorReads=personalHistoryRequests.length,historyActorUrl=page.url();actor=firstActor;
      await refreshSession({id:firstActor,role:'super_admin'});await panel.waitFor({state:'hidden'});await noPrivate();
      await heldPersonal.release();await noPrivate();assert.equal(personalHistoryRequests.length,historyActorReads);
      assert.equal(page.url(),historyActorUrl);assert.equal(await page.evaluate(()=>window.__lfPlayerCalendarDocument),'same-document');
      await openPlayer(alpha);await open.click();await waitSaved();await openPersonal.click();await waitPersonal();
      heldPersonal=await holdPersonal();await back.click();await openPlayer(beta);await open.click();await waitSaved(beta);
      await openPersonal.click();await waitPersonal(beta);await heldPersonal.release();assert.equal(await personalPage.getAttribute('data-player-id'),beta.id);
      assert.doesNotMatch(await personalHistory.innerText(),/Synthetic private held history/);
      await back.click();await openPlayer(alpha);await open.click();await waitSaved();await openPersonal.click();await waitPersonal();
      heldPersonal=await holdPersonal();await personalHistory.getByRole('button',{name:'Απόκρυψη ατομικού ιστορικού',exact:true}).click();
      assert.equal(await personalPage.count(),0);await openPersonal.click();await waitPersonal();await heldPersonal.release();
      assert.doesNotMatch(await personalHistory.innerText(),/Synthetic private held history/);
      heldPersonal=await holdPersonal();await workspace.getByRole('button',{name:'Επισκόπηση',exact:true}).click();await noPrivate();
      await heldPersonal.release();await noPrivate();await workspace.getByTestId('admin-player360-training-tab').click();await open.click();await waitSaved();
      for(const boundary of ['visibility','pagehide']){
        await openPersonal.click();await waitPersonal();heldPersonal=await holdPersonal();
        if(boundary==='visibility')await page.evaluate(()=>{
          Object.defineProperty(document,'hidden',{configurable:true,value:true});Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
          document.dispatchEvent(new Event('visibilitychange'));
        });else await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
        await noPrivate();await heldPersonal.release();await noPrivate();
        if(boundary==='visibility')await page.evaluate(()=>{delete document.hidden;delete document.visibilityState;document.dispatchEvent(new Event('visibilitychange'));});
        await open.click();await waitSaved();assert.equal(await personalPage.count(),0);
      }
      await openPersonal.click();await waitPersonal();heldPersonal=await holdPersonal();const historyOwnerReads=personalHistoryRequests.length;
      academyGranted=false;await refreshSession({id:actor,role:'super_admin'});await panel.waitFor({state:'hidden'});
      await heldPersonal.release();await noPrivate();assert.equal(personalHistoryRequests.length,historyOwnerReads);
      academyGranted=true;await reopen();await openPersonal.click();await waitPersonal();heldPersonal=await holdPersonal();
      const historyRoleReads=personalHistoryRequests.length;role='manager';await refreshSession({role:'manager'});await panel.waitFor({state:'hidden'});
      await heldPersonal.release();await noPrivate();
      await page.goto(base+groupDirectory,{waitUntil:'domcontentloaded'});await roster.waitFor();
      await roster.getByRole('listitem').filter({hasText:alpha.name}).getByTestId('admin-open-player-360').click();await workspace.getByTestId('admin-player360-training-tab').click();
      await workspace.getByTestId('admin-scoped-training-progress').locator('.metrics strong').first().waitFor();
      assert.equal(await personalHistory.count(),0);assert.equal(personalHistoryRequests.length,historyRoleReads);
      role='coach';await refreshSession({role:'coach'});await page.getByText('Δεν υπάρχουν διαθέσιμες ενέργειες για αυτό το τμήμα.',{exact:true}).waitFor();
      assert.equal(await personalHistory.count(),0);assert.equal(personalHistoryRequests.length,historyRoleReads);
      role='super_admin';await reopen();

      // A current history denial revokes the whole calendar family even while
      // its parent has unsaved inputs. Progress-only denial remains local.
      for(const status of [403,401]){
        await openPersonal.click();await waitPersonal();await draft(nextMode(alpha));personalHistoryStatus=status;
        await refreshPersonal.click();
        if(status===401)await page.waitForURL(url=>url.pathname==='/admin/login');else await panel.waitFor({state:'hidden'});
        await noPrivate();assert.equal(await page.getByTestId('admin-player-360-workspace').count(),0);
        personalHistoryStatus=200;expired=false;await reopen();
      }
      for(const boundary of ['visibility','pagehide']){
        held=await hold('POST');
        if(boundary==='visibility')await page.evaluate(()=>{
          Object.defineProperty(document,'hidden',{configurable:true,value:true});Object.defineProperty(document,'visibilityState',{configurable:true,value:'hidden'});
          document.dispatchEvent(new Event('visibilitychange'));
        });else await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
        await noPrivate();await held.release();await noPrivate();
        assert.equal(await workspace.getByTestId('player360-unsaved-status').count(),0);
        if(boundary==='visibility')await page.evaluate(()=>{delete document.hidden;delete document.visibilityState;document.dispatchEvent(new Event('visibilitychange'));});
        await open.click();await waitSaved();assert.equal(await reason.inputValue(),'');assert.equal(await panel.getByRole('checkbox').isChecked(),false);
        assert.equal(await panel.getByTestId('school-player-calendar-notice').count(),0);
      }
      held=await hold('POST');const ownerRequests=requests.length;academyGranted=false;
      const revokedOwner=await refreshSession({id:actor,role:'super_admin'});assert.deepEqual(revokedOwner.user.organizations,[{id:'lefteria_fc',name:'Synthetic First Team'}]);
      await panel.waitFor({state:'hidden'});await held.release();await noPrivate();assert.equal(requests.length,ownerRequests);
      academyGranted=true;await reopen();held=await hold('POST');const roleRequests=requests.length;role='manager';
      await refreshSession({role:'manager'});await panel.waitFor({state:'hidden'});await held.release();await noPrivate();assert.equal(requests.length,roleRequests);
      await page.goto(base+groupDirectory,{waitUntil:'domcontentloaded'});await roster.waitFor();
      await roster.getByRole('listitem').filter({hasText:alpha.name}).getByTestId('admin-open-player-360').click();await workspace.getByTestId('admin-player360-training-tab').click();
      await workspace.getByTestId('admin-scoped-training-progress').locator('.metrics strong').first().waitFor();assert.equal(await panel.count(),0);assert.equal(requests.length,roleRequests);
      role='coach';await refreshSession({role:'coach'});await page.getByText('Δεν υπάρχουν διαθέσιμες ενέργειες για αυτό το τμήμα.',{exact:true}).waitFor();
      assert.equal(await panel.count(),0);assert.equal(requests.length,roleRequests);

      role='super_admin';await reopen();await openPersonal.click();await waitPersonal();heldPersonal=await holdPersonal();
      calendarStatus=403;await refresh.click();await panel.waitFor({state:'hidden'});await noPrivate();await heldPersonal.release();await noPrivate();
      assert.equal(await page.getByTestId('admin-player-360-workspace').count(),0,'Calendar denial must clear the parent player workspace');
      calendarStatus=200;await reopen();writeStatus=403;await draft(nextMode(alpha));await save.click();await panel.waitFor({state:'hidden'});await noPrivate();
      writeStatus=200;await reopen();held=await hold('GET');progressStatus=401;await refreshProgress.click();await page.waitForURL(url=>url.pathname==='/admin/login');
      await held.release();await noPrivate();
      expired=false;progressStatus=200;await reopen();writeStatus=401;await draft(nextMode(alpha));await save.click();await page.waitForURL(url=>url.pathname==='/admin/login');await noPrivate();
      assert.deepEqual(requests.filter(row=>row.role!=='super_admin'),[]);assert.deepEqual(otherMutations,[]);assert.deepEqual(errors,[]);
      assert.deepEqual(personalHistoryRequests.filter(row=>row.role!=='super_admin'||row.method!=='GET'),[]);
      results.push({viewport:viewport.name,route:'academy-player360-prospective-lesson-calendar',status:'passed',requests,
        reads:requests.filter(row=>row.method==='GET').length,writes:requests.filter(row=>row.method==='POST').length,
        expectedStatuses:[401,403,409,422,503],checks:['on-demand','pre-enrollment-default-and-save','unassigned-player','pause-date-reset-readback',
          'Cyprus-winter-and-summer','DST-gap-and-fold-rejection','historical-expiry-no-write','closed-selected-player-projection','strict-save-receipts',
          'unsaved-discard-guard','saving-navigation-guard','conflict-readback','unavailable-read-retry','uncertain-write-readback',
          'progress-flags-off-503-independence','progress-geography-403-independence','preserved-progress-timing-history','badge-timer-preserves-calendar',
          'held-player-read','held-close-reopen','held-mutation-same-role-actor','held-mutation-visibility','held-mutation-pagehide','held-mutation-owner',
          'held-mutation-role','zero-manager-coach-requests','read-and-save-denial-clear-parent','parent-expiry-discards-held-read','save-expiry']});
      results.push({viewport:viewport.name,route:'academy-player360-personal-calendar-history',status:'passed',requests:personalHistoryRequests,
        reads:personalHistoryRequests.length,writes:personalHistoryRequests.filter(row=>row.method!=='GET').length,expectedStatuses:[401,403,503],
        checks:['on-demand','baseline-empty','saved-before-after-reason','pre-enrollment','unassigned-player','fixed25-page-replacement','oldest-page-stops-at-revision1',
          'append-between-pages','live-head-refresh','historical-dates','revision-order-with-backward-timestamps','closed-nonfirst-entry','unavailable-retry',
          'draft-mode-date-reason-confirmation-preserved','dirty-navigation-guard-preserved','no-history-mutations','progress503-and403-independence',
          'current-rule-failure-independent-history','parent-read-start-invalidates-history','parent-busy-blocks-history','confirmed-save-invalidates-held-history',
          'committed503-save-history-recovery','adjacent-recorded-cards-preserved','badge-timer-preserves-history','held-same-role-actor','held-player',
          'held-close-reopen','held-tab-unmount','held-visibility','held-pagehide','held-owner','held-role','zero-manager-coach-requests',
          'history401-and403-clear-dirty-parent','parent403-discards-held-history']});
    }finally{for(const release of releases)release();await context.close();}
  }
  return results;
}

// The real admin layout + auth controller run in a browser against an isolated
// Vite server. A synthetic authorized /auth/me response exercises the actual
// authenticated rendering path, without credentials or production API access.
// This does not substitute for a real staging auth/session penetration test.
async function checkAdminTitle(title) {
  await title.waitFor({state:'visible'});
  const metrics = await title.evaluate(async el => {
    await document.fonts.ready;
    // Let the responsive header and sidebar settle after the viewport changes.
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    const style = getComputedStyle(el);
    const root = parseFloat(getComputedStyle(document.documentElement).fontSize);
    // At desktop widths a matching authorized location can carry the visible title.
    // Check that label's text and fit as well as the semantic heading's size.
    const repeated = el.matches('.admin-workspace[data-admin-location] h1.admin-repeat-title') &&
      matchMedia('(min-width:1024px)').matches;
    const footVers = el.matches('[data-testid="footvers-admin"] .heading h1');
    const displayed = repeated ? document.querySelector('[data-testid="admin-current-location"]') : el;
    const rect = displayed?.getBoundingClientRect();
    return {
      label:el.textContent, size:parseFloat(style.fontSize), line:parseFloat(style.lineHeight),
      expected:footVers ? Math.max(1.75*root,Math.min(2.5*root,.04*innerWidth))
        : Math.max(1.25*root,Math.min(1.5*root,1.0625*root+.006*innerWidth)),
      footVers,
      matches:!repeated || (el.offsetWidth===1 && displayed?.textContent.trim()===el.textContent.trim()),
      fits:rect && rect.width>1 && rect.height>1 && rect.left >= -1 && rect.right <= innerWidth+1 &&
        displayed.scrollWidth <= displayed.clientWidth+1 && displayed.scrollHeight <= displayed.clientHeight+1
    };
  });
  assert.ok(metrics.matches && Math.abs(metrics.size - metrics.expected)<.1 &&
    (metrics.footVers ? Math.abs(metrics.line - metrics.size*1.1)<.1 : metrics.line >= metrics.size*1.15) &&
    metrics.fits, JSON.stringify(metrics));
  return metrics.size;
}

async function verifyAdminRoleHeadings(browser, base, session, artifacts) {
  const page = await browser.newPage({locale:'el-GR', reducedMotion:'reduce'});
  try {
    let actor = session;
    let officeReads = 0;
    await page.route('**/api/admin/**',route => {
      const {pathname} = new URL(route.request().url());
      if (pathname === '/api/admin/auth/me') return route.fulfill({json:actor});
      if (actor.user.role === 'footvers_manager' && route.request().method() === 'GET') {
        if (pathname === '/api/admin/footvers/settings') return route.fulfill({json:{
          revision:1,registration:false,posts:false,stories:false,messages:false,ads:false,
          paid_listings:false,meetups:false,presence:false,alerts:false
        }});
        if (pathname === '/api/admin/footvers/world') return route.fulfill({json:{businesses:[],payment_status:'missing'}});
      }
      if (pathname.startsWith('/api/admin/academy/office/')) {
        officeReads++;
        return route.fulfill({json:[]});
      }
      if (pathname === '/api/admin/football/territories') return route.fulfill({
        json:{organization_id:'lefteria_fc_academy',cities:[],locations:[],groups:[]}
      });
      return route.fulfill({status:503,json:{code:'isolated_backend_unavailable'}});
    });
    for (const role of Object.keys(ADMIN_ROLE_NAMES)) {
      const footVers = role === 'footvers_manager';
      const permissions = role === 'super_admin' ? ['*:*'] : role === 'manager' ? ['academy:read']
        : footVers ? ['footvers:manage'] : [];
      const organizations = footVers ? session.user.organizations.filter(org=>org.id==='lefteria_fc')
        : session.user.organizations;
      actor = {...session,user:{...session.user,role,permissions,organizations}};
      await page.goto(base+'/admin',{waitUntil:'domcontentloaded'});
      // This role opens its own console and must never render the club dashboard.
      const dashboard = page.getByTestId(footVers ? 'footvers-admin' : 'admin-dashboard-heading').locator('h1');
      if (footVers) {
        await page.waitForURL(base+'/footvers-admin');
        await page.getByTestId('footvers-admin').locator('.cards a[href="?section=settings"]').waitFor();
        assert.equal(await dashboard.innerText(),'Επισκόπηση');
        assert.equal(await page.getByTestId('admin-dashboard-heading').count(),0);
      }
      for (const width of [390,1440]) {
        await page.setViewportSize({width,height:900});
        await checkAdminTitle(dashboard);
      }
      const before = officeReads;
      await page.goto(base+'/admin/academy-office',{waitUntil:'domcontentloaded'});
      if (role !== 'super_admin' && role !== 'manager') {
        await page.locator('#admin-main [role="alert"]').waitFor();
        assert.equal(officeReads,before,role+' requested restricted registrations');
        assert.equal(await page.getByTestId('academy-registration-unified-inbox').count(),0);
        continue;
      }
      const inbox = page.getByTestId('academy-registration-unified-inbox');
      await inbox.waitFor();
      const title = page.getByRole('heading',{name:'Εγγραφές Ακαδημίας',exact:true});
      if (role === 'super_admin')
        assert.equal(await page.getByTestId('admin-unified-crm-tabs').locator('[aria-current="page"]').getAttribute('href'),'/admin/academy-office');
      for (const width of [320,390,767,768,1440,3840]) {
        await page.setViewportSize({width,height:900});
        const size = await checkAdminTitle(title);
        assert.ok(await inbox.evaluate(el=>parseFloat(getComputedStyle(el).fontSize)) < size);
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth <= innerWidth+1));
        assert.ok(await page.locator('#admin-main .admin-workspace-tabs :is(a,button)').evaluateAll(
          controls => controls.length >= 2 && controls.every(el=>el.offsetHeight >= 44)));
        if (role === 'super_admin' && [390,1440].includes(width))
          await page.screenshot({path:path.join(artifacts,'admin-registrations-'+width+'.png')});
        if (role === 'super_admin' && width === 390) {
          const toggle = page.getByTestId('admin-crm-switcher');
          const links = page.getByTestId('admin-unified-crm-tabs').getByRole('link');
          assert.equal(await toggle.getAttribute('aria-expanded'),'false');
          assert.equal(await links.count(),1);
          await toggle.click();
          assert.equal(await toggle.getAttribute('aria-expanded'),'true');
          assert.ok(await links.count() > 1);
          await toggle.click();
          const search = page.getByTestId('academy-inbox-search');
          const status = page.getByTestId('academy-inbox-status');
          await search.fill('δοκιμη');
          for (const key of ['action','needs_information','linked','all']) {
            const filter = page.getByTestId('academy-queue-'+key);
            await filter.click();
            assert.equal(await filter.getAttribute('aria-pressed'),'true');
            assert.equal(await status.inputValue(),key);
            assert.equal(await search.inputValue(),'δοκιμη');
          }
          await page.getByTestId('academy-inbox-clear').click();
          assert.equal(await search.inputValue(),'');
          assert.equal(await page.locator('.registration-help a').getAttribute('href'),'/admin/groups?organization_id=lefteria_fc_academy');
          await page.evaluate(()=>window.scrollTo(0,0));
        }
      }
      await page.setViewportSize({width:390,height:844});
      const orders = page.getByRole('button',{name:'Εσωτερικές παραγγελίες',exact:true});
      const registrations = page.getByRole('button',{name:'Εγγραφές παικτών',exact:true});
      await registrations.focus();
      await page.keyboard.press('Tab');
      assert.ok(await orders.evaluate(el=>document.activeElement===el && parseFloat(getComputedStyle(el).outlineWidth)>=2));
      await page.keyboard.press('Enter');
      await page.getByRole('heading',{name:'Παραγγελίες',exact:true}).waitFor();
      assert.equal(await orders.getAttribute('aria-pressed'),'true');
      await page.keyboard.press('Shift+Tab');
      assert.ok(await registrations.evaluate(el=>document.activeElement===el && el.getBoundingClientRect().top >=
        parseFloat(getComputedStyle(el).getPropertyValue('--admin-header-height'))));
      await page.keyboard.press('Space');
      await inbox.waitFor();
      assert.ok(officeReads > before);
    }
  } finally { await page.close(); }
}

async function verifyAuthenticatedAdminNavigation(browser, base, artifacts) {
  const measurements = [];
  const historyKinds=['calendar','cadence','assessment'];
  const historyScopes=['all','U6','U8','U10','U12','U14','U16','U18'];
  const schoolGroupIds=['11111111-1111-4111-8111-111111111119','synthetic-academy-secondary'];
  const schoolGroupChoices=schoolGroupIds.map((id,index)=>({id,name:index?'Synthetic Secondary Group':'Synthetic Group',kind:'academy_group',active_players:0}));
  const emptySchoolGroupRule=group_id=>({group_id,revision:0,mode:'normal',not_before:null,not_before_local:null,reason:null,changed_at:null});
  function groupHistoryFixture(){
    const streams=new Map(schoolGroupIds.map(id=>[id,[]]));
    return {
      append(groupId,after,reason,recorded_at='2026-12-14T12:00:00Z'){
        const rows=streams.get(groupId);assert.ok(rows);
        const entry={revision:rows.length+1,recorded_at,reason,before:structuredClone(rows.at(-1)?.after??{mode:'normal',not_before:null}),after:structuredClone(after)};
        rows.push(entry);return entry;
      },
      response(url){
        const query=new URL(url).searchParams,group_id=query.get('group_id'),cursor=query.get('before_revision');
        assert.deepEqual([...query.keys()].sort(),cursor===null?['group_id']:['before_revision','group_id']);
        if(cursor!==null)assert.match(cursor,/^[1-9][0-9]*$/);
        const rows=streams.get(group_id);assert.ok(rows);
        const entries=rows.filter(row=>cursor===null||row.revision<Number(cursor)).slice(-25).reverse().map(row=>structuredClone(row));
        return {organization_id:'lefteria_fc_academy',can_view_reasons:true,group_id,latest_revision:rows.length,
          initial_values:{mode:'normal',not_before:null},next_before_revision:entries.at(-1)?.revision>1?entries.at(-1).revision:null,entries};
      }
    };
  }
  const historyDefaults={calendar:{mode:'normal',not_before:null},cadence:{next_days:7,practice_hours:48},assessment:{quiz_hours:96}};
  function historyFixture(){
    const streams=Object.fromEntries(historyKinds.map(kind=>[kind,Object.fromEntries(historyScopes.map(scope=>[scope,[]]))]));
    return {
      append(kind,scope,after,reason,recorded_at='2026-12-14T12:00:00Z'){
        const rows=streams[kind][scope],previous=rows.at(-1);
        const entry={revision:rows.length+1,recorded_at,reason,before:structuredClone(previous?.after??historyDefaults[kind]),after:structuredClone(after)};
        rows.push(entry);return entry;
      },
      response(url,canViewReasons=true){
        const query=new URL(url).searchParams,kind=query.get('kind'),scope=query.get('scope'),cursor=query.get('before_revision');
        assert.deepEqual([...query.keys()].sort(),cursor===null?['kind','scope']:['before_revision','kind','scope']);
        assert.ok(historyKinds.includes(kind));assert.ok(historyScopes.includes(scope));
        if(cursor!==null)assert.match(cursor,/^[1-9][0-9]*$/);
        const rows=streams[kind][scope];
        const entries=rows.filter(row=>cursor===null||row.revision<Number(cursor)).slice(-25).reverse()
          .map(row=>({...structuredClone(row),reason:canViewReasons?row.reason:null}));
        return {organization_id:'lefteria_fc_academy',can_view_reasons:canViewReasons,kind,scope,latest_revision:rows.length,
          initial_values:structuredClone(historyDefaults[kind]),next_before_revision:entries.at(-1)?.revision>1?entries.at(-1).revision:null,entries};
      }
    };
  }
  async function selectHistory(panel,kind,scope){
    await panel.getByLabel('Είδος ρύθμισης ιστορικού',{exact:true}).selectOption(kind);
    await panel.locator('[data-testid="school-history-page"][data-kind="'+kind+'"]').waitFor();
    await panel.getByLabel('Πεδίο ιστορικού',{exact:true}).selectOption(scope);
    await panel.locator('[data-testid="school-history-page"][data-kind="'+kind+'"][data-scope="'+scope+'"]').waitFor();
  }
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
  await verifyAdminRoleHeadings(browser,base,session,artifacts);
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
      let groupHistoryActorId=session.user.id;
      const editorialErrors=[];const editorialReads={news:0,drafts:0,hub:0};
      const schoolRules=['all','U6','U8','U10','U12','U14','U16','U18'].map(scope=>({
        scope,revision:0,mode:'normal',not_before:null,not_before_local:null,reason:null,changed_at:null
      }));
      let schoolWrites=0,cadenceWrites=0,assessmentWrites=0,assessmentConflict=false,assessmentUnavailable=false;
      const cadenceRules=schoolRules.map(r=>({scope:r.scope,revision:0,next_days:7,practice_hours:48,reason:null,changed_at:null}));
      const assessmentRules=schoolRules.map(r=>({scope:r.scope,revision:0,quiz_hours:96,reason:null,changed_at:null}));
      const schoolHistory=historyFixture();
      let historyReads=0,historyWrites=0,historyUnavailable=false,historyHold=false,releaseHistory=null;
      const schoolGroupRules=new Map(schoolGroupIds.map(id=>[id,emptySchoolGroupRule(id)]));
      const schoolGroupHistory=groupHistoryFixture();
      let groupHistoryReads=0,groupHistoryWrites=0,groupHistoryUnavailable=false,groupHistoryDenied=false,groupHistoryHold=false,releaseGroupHistory=null;
      let schoolGroupReads=0,schoolGroupWrites=0,schoolGroupDirectory='original',schoolGroupUnavailable=false,
        schoolGroupConflict=false,schoolGroupInvalidDate=false,schoolGroupDenied=false,schoolGroupExpired=false,schoolGroupHold=false,releaseSchoolGroup=null;
      for(let revision=1;revision<=28;revision++){
        const entry=schoolHistory.append('calendar','U18',revision===1?{mode:'not_before',not_before:'2025-01-10T08:00:00Z'}:
          {mode:revision%2===0?'normal':'paused',not_before:null},'Synthetic calendar decision '+revision,'2025-01-01T10:00:00Z');
        Object.assign(schoolRules.find(row=>row.scope==='U18'),entry.after,{revision:entry.revision,reason:entry.reason,changed_at:entry.recorded_at});
      }
      page.on('pageerror',error=>editorialErrors.push(error.message));
      await page.route('**/api/admin/**',route => {
        const pathname = new URL(route.request().url()).pathname;
        if (pathname === '/api/admin/auth/me') {
          if(schoolGroupExpired)return route.fulfill({status:401,json:{code:'not_authenticated'}});
          return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify(groupHistoryActorId===session.user.id?session:
            {...session,user:{...session.user,id:groupHistoryActorId,username:'visual-admin-second',name:'Visual Audit Second'}})});
        }
        if(pathname==='/api/admin/hub/school-group-calendar-history'){
          const request=route.request();if(request.method()!=='GET')groupHistoryWrites++;
          assert.equal(request.method(),'GET');groupHistoryReads++;
          if(schoolGroupExpired)return route.fulfill({status:401,json:{code:'not_authenticated'}});
          if(groupHistoryDenied){groupHistoryDenied=false;return route.fulfill({status:403,json:{code:'training_school_group_history_denied'}});}
          if(groupHistoryUnavailable)return route.fulfill({status:503,json:{code:'training_school_group_history_unavailable'}});
          const payload=schoolGroupHistory.response(request.url());
          if(groupHistoryHold){groupHistoryHold=false;
            return new Promise(resolve=>{releaseGroupHistory=async()=>{try{await route.fulfill({json:payload});}catch{}finally{resolve();}};});}
          return route.fulfill({json:payload});
        }
        if(pathname==='/api/admin/hub/school-group-calendar'){
          const request=route.request(),url=new URL(request.url());
          if(schoolGroupExpired)return route.fulfill({status:401,json:{code:'not_authenticated'}});
          if(schoolGroupDenied){schoolGroupDenied=false;return route.fulfill({status:403,json:{code:'training_school_group_calendar_denied'}});}
          if(schoolGroupUnavailable)return route.fulfill({status:503,json:{code:'training_school_group_calendar_unavailable'}});
          let row;
          if(request.method()==='POST'){
            assert.equal(url.search,'');assert.equal(request.headers()['x-lefteria-admin'],'1');
            const body=request.postDataJSON();
            assert.deepEqual(Object.keys(body).sort(),['confirmed','expected_revision','group_id','mode','not_before_local','reason','request_id']);
            row=schoolGroupRules.get(body.group_id);assert.ok(row);assert.equal(body.expected_revision,row.revision);
            assert.equal(body.confirmed,true);assert.ok(['normal','paused','not_before'].includes(body.mode));
            assert.match(body.reason,/^Synthetic /);assert.match(body.request_id,/^[a-f0-9-]{36}$/);
            if(schoolGroupInvalidDate){schoolGroupInvalidDate=false;assert.equal(body.not_before_local,'2027-03-28T03:30');
              return route.fulfill({status:422,json:{code:'training_school_group_calendar_invalid'}});}
            if(schoolGroupConflict){schoolGroupConflict=false;return route.fulfill({status:409,json:{code:'training_school_group_calendar_conflict'}});}
            if(body.mode==='not_before')assert.equal(body.not_before_local,'2026-12-20T10:00');else assert.equal(body.not_before_local,null);
            Object.assign(row,{revision:row.revision+1,mode:body.mode,not_before:body.mode==='not_before'?'2026-12-20T08:00:00Z':null,
              not_before_local:body.not_before_local,reason:body.reason,changed_at:'2026-12-14T12:00:00Z'});schoolGroupWrites++;
            assert.equal(schoolGroupHistory.append(row.group_id,{mode:row.mode,not_before:row.not_before},row.reason,row.changed_at).revision,row.revision);
          }else{
            assert.equal(request.method(),'GET');assert.deepEqual([...url.searchParams.keys()],['group_id']);
            row=schoolGroupRules.get(url.searchParams.get('group_id'));assert.ok(row);schoolGroupReads++;
          }
          const payload={organization_id:'lefteria_fc_academy',can_edit:true,evaluated_at:'2026-12-14T14:00:00Z',rule:structuredClone(row)};
          if(schoolGroupHold&&request.method()==='GET'){
            schoolGroupHold=false;
            return new Promise(resolve=>{releaseSchoolGroup=async()=>{try{await route.fulfill({json:payload});}catch{}finally{resolve();}};});
          }
          return route.fulfill({json:payload});
        }
        if(pathname==='/api/admin/hub/school-settings-history'){
          if(route.request().method()!=='GET')historyWrites++;
          assert.equal(route.request().method(),'GET');historyReads++;
          if(historyUnavailable)return route.fulfill({status:503,json:{code:'training_school_history_unavailable'}});
          const payload=schoolHistory.response(route.request().url());
          if(historyHold){
            historyHold=false;
            return new Promise(resolve=>{releaseHistory=async()=>{try{await route.fulfill({json:payload});}catch{}finally{resolve();}};});
          }
          return route.fulfill({json:payload});
        }
        if (pathname === '/api/admin/crm/academy/leads') {
          return route.fulfill({json:{organization_id:'lefteria_fc_academy',offset:0,limit:25,total:0,leads:[]}});
        }
        if (pathname === '/api/admin/academy/drills') {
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
        if(pathname==='/api/admin/hub/school-assessment'){
          assert.equal(new URL(route.request().url()).search,'');
          if(assessmentUnavailable)return route.fulfill({status:503,json:{code:'training_school_assessment_unavailable'}});
          if(route.request().method()==='POST'){
            assert.equal(route.request().headers()['x-lefteria-admin'],'1');
            const body=route.request().postDataJSON(),row=assessmentRules.find(r=>r.scope===body.scope);
            assert.deepEqual(Object.keys(body).sort(),['confirmed','expected_revision','quiz_hours','reason','request_id','scope']);
            assert.ok(row);assert.equal(body.expected_revision,row.revision);assert.equal(body.confirmed,true);
            assert.ok(Number.isInteger(body.quiz_hours)&&body.quiz_hours>=96&&body.quiz_hours<=672);
            assert.match(body.reason,/^Synthetic /);assert.match(body.request_id,/^[a-f0-9-]{36}$/);
            if(assessmentConflict){assessmentConflict=false;return route.fulfill({status:409,json:{code:'training_school_assessment_conflict'}});}
            Object.assign(row,{revision:row.revision+1,quiz_hours:body.quiz_hours,reason:body.reason,changed_at:'2026-12-14T12:00:00Z'});
            assert.equal(schoolHistory.append('assessment',row.scope,{quiz_hours:row.quiz_hours},row.reason,row.changed_at).revision,row.revision);
            assessmentWrites++;
          }else assert.equal(route.request().method(),'GET');
          return route.fulfill({status:200,json:{organization_id:'lefteria_fc_academy',can_edit:true,rules:assessmentRules}});
        }
        if(pathname==='/api/admin/hub/school-cadence'){
          assert.equal(new URL(route.request().url()).search,'');
          if(route.request().method()==='POST'){
            assert.equal(route.request().headers()['x-lefteria-admin'],'1');
            const body=route.request().postDataJSON(),row=cadenceRules.find(r=>r.scope===body.scope);
            assert.ok(row);assert.equal(body.expected_revision,row.revision);assert.equal(body.confirmed,true);
            assert.ok(Number.isInteger(body.next_days)&&body.next_days>=7&&body.next_days<=28);
            assert.ok(Number.isInteger(body.practice_hours)&&body.practice_hours>=48&&body.practice_hours<=168);
            assert.match(body.reason,/^Synthetic /);assert.match(body.request_id,/^[a-f0-9-]{36}$/);
            Object.assign(row,{revision:row.revision+1,next_days:body.next_days,practice_hours:body.practice_hours,reason:body.reason,changed_at:'2026-12-09T12:00:00Z'});
            assert.equal(schoolHistory.append('cadence',row.scope,{next_days:row.next_days,practice_hours:row.practice_hours},row.reason,row.changed_at).revision,row.revision);
            cadenceWrites++;
          }else assert.equal(route.request().method(),'GET');
          return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify({
            organization_id:'lefteria_fc_academy',can_edit:true,rules:cadenceRules})});
        }
        if(pathname==='/api/admin/hub/school-calendar'){
          assert.equal(new URL(route.request().url()).search,'');
          if(route.request().method()==='POST'){
            assert.equal(route.request().headers()['x-lefteria-admin'],'1');
            const body=route.request().postDataJSON();
            const row=schoolRules.find(r=>r.scope===body.scope);
            assert.ok(row);
            assert.equal(body.expected_revision,row.revision);
            assert.equal(body.confirmed,true);
            assert.ok(['paused','normal'].includes(body.mode));
            assert.equal(body.not_before_local,null);
            assert.match(body.reason,/^Synthetic /);
            assert.match(body.request_id,/^[a-f0-9-]{36}$/);
            Object.assign(row,{revision:row.revision+1,mode:body.mode,reason:body.reason,changed_at:'2026-12-09T12:00:00Z'});
            assert.equal(schoolHistory.append('calendar',row.scope,{mode:row.mode,not_before:row.not_before},row.reason,row.changed_at).revision,row.revision);
            schoolWrites++;
          }else assert.equal(route.request().method(),'GET');
          return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify({
            organization_id:'lefteria_fc_academy',can_edit:true,evaluated_at:'2026-12-14T14:00:00Z',rules:schoolRules})});
        }
        if(pathname==='/api/admin/website/news'||pathname==='/api/admin/website/news-drafts'||pathname==='/api/admin/hub/editorial'){
          const q=new URL(route.request().url()).searchParams,owner=q.get('organization_id');
          const body=pathname.endsWith('/news')?(editorialReads.news++,{items:[],total:0,offset:Number(q.get('offset')),limit:Number(q.get('limit'))}):
            pathname.endsWith('/news-drafts')?(editorialReads.drafts++,{organization_id:owner,drafts:[]}):
            (editorialReads.hub++,{organization_id:owner,items:[]});
          return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify(body)});
        }
        if(pathname==='/api/admin/health'){
          assert.equal(route.request().method(),'GET');
          return route.fulfill({json:{status:'ready'}});
        }
        if(['/api/admin/website/contact-inbox','/api/admin/pos/sites','/api/admin/football/calendar'].includes(pathname)){
          assert.equal(route.request().method(),'GET');
          const query=new URL(route.request().url()).searchParams;
          const organization_id=query.get('organization_id');
          assert.ok(session.user.organizations.some(org=>org.id===organization_id));
          if(pathname.endsWith('/sites'))return route.fulfill({json:{organization_id,sites:[]}});
          if(pathname.endsWith('/contact-inbox')){
            const items=organization_id==='lefteria_fc'?[{
              organization_id,id:'11111111-2222-4333-8444-555555555555',sender_name:'Synthetic Contact',
              sender_email:'inquiry@example.invalid',subject:'general',message:'Synthetic inquiry',
              received_at:'2026-12-01T10:00:00Z',archived:false
            }]:[];
            return route.fulfill({json:{organization_id,offset:0,limit:50,total:items.length,items}});
          }
          const month=query.get('month'),day=month+'-12',academy=organization_id==='lefteria_fc_academy';
          return route.fulfill({json:{organization_id,month,events:[{
            id:'synthetic-'+organization_id,kind:academy?'training':'match',day,end_day:day,
            time:academy?'15:00':'18:00',title:academy?'Προπόνηση Κ12':'Αγώνας πρώτης ομάδας',
            location:null,is_cancelled:false,groups:[{id:'one',name:academy?'Κ12':'Ανδρών'}]
          }]}});
        }
        if(pathname==='/api/admin/football/audiences'){
          const owner=new URL(route.request().url()).searchParams.get('organization_id');
          if(owner==='lefteria_fc_academy'&&schoolGroupDirectory!=='original'){
            assert.equal(route.request().method(),'GET');
            if(schoolGroupDirectory==='unavailable')return route.fulfill({status:503,json:{code:'isolated_directory_unavailable'}});
            return route.fulfill({json:{organization_id:owner,ready:true,unassigned_players:0,
              groups:schoolGroupDirectory==='empty'?[]:schoolGroupChoices}});
          }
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
      const actions = page.getByTestId('admin-role-action-list');
      await actions.waitFor({state:'visible',timeout:20000});
      const calendar=page.getByTestId('admin-dashboard-calendar');
      await calendar.getByText('Προπόνηση Κ12',{exact:true}).waitFor();
      await calendar.getByRole('button',{name:'Πρώτη ομάδα',exact:true}).click();
      assert.equal(await calendar.locator('article').count(),1);
      assert.equal(await calendar.getByText('Αγώνας πρώτης ομάδας',{exact:true}).count(),1);
      await calendar.getByRole('button',{name:'Όλα',exact:true}).click();
      await page.getByTestId('admin-inbox-badge').filter({hasText:/^1$/}).waitFor();
      await page.getByTestId('admin-inbox-bell').click();
      await page.getByTestId('admin-inbox-popup').waitFor();
      await page.keyboard.press('Escape');
      await page.getByTestId('admin-health-trigger').click();
      await page.getByTestId('admin-health-center').getByText('Οι έλεγχοι ολοκληρώθηκαν επιτυχώς.').waitFor();
      await page.keyboard.press('Escape');
      await page.evaluate(()=>window.scrollTo(0,0));
      const clubMetrics = page.getByRole('region',{name:'Στατιστικά συλλόγου',exact:true});
      await clubMetrics.locator('.admin-club-metrics-grid[aria-busy="false"]').waitFor({state:'visible'});
      const metricValues = clubMetrics.locator('.admin-club-metrics-grid strong');
      await metricValues.first().filter({hasText:/^1$/}).waitFor({state:'visible'});
      assert.deepEqual(await metricValues.allTextContents(),['1','0','0','0']);
      const cards = actions.getByRole('link');
      assert.equal(await cards.count(),6);
      const actionBox = await actions.boundingBox(), panelBox = await clubMetrics.boundingBox();
      assert.ok(actionBox && panelBox && panelBox.y >= actionBox.y + actionBox.height);
      assert.ok(Math.abs(actionBox.x-panelBox.x) < 2 && Math.abs(actionBox.width-panelBox.width) < 2);
      if (viewport.width >= 1440) {
        const actionTops = await cards.evaluateAll(links => links.map(link => link.getBoundingClientRect().top));
        const metricTops = await metricValues.evaluateAll(items => items.map(item => item.parentElement.getBoundingClientRect().top));
        assert.equal(new Set(actionTops).size,1,'Six actions should share a desktop row');
        assert.equal(new Set(metricTops).size,1,'Club counts should share a desktop row');
      }
      await page.screenshot({path:path.join(artifacts,'admin-dashboard-cards-'+viewport.name+'.png'),animations:'disabled'});
      const sidebar = page.getByTestId('admin-structured-navigation');
      const compactAdmin = viewport.width < 1024;
      const toggle = page.locator('button[aria-controls="admin-navigation"]');
      if (compactAdmin) {
        const drawer = page.getByRole('dialog',{name:'Πλοήγηση'});
        const close = drawer.getByRole('button',{name:'Κλείσιμο μενού'});
        const main = page.locator('#admin-main');
        await toggle.waitFor({state:'visible',timeout:20000});
        const mainBefore = await main.boundingBox();
        assert.equal(await toggle.getAttribute('aria-expanded'), 'false');
        assert.equal(await sidebar.isVisible(), false);
        await toggle.click();
        await close.waitFor({state:'visible'});
        assert.equal(await toggle.getAttribute('aria-expanded'), 'true');
        assert.ok(await drawer.evaluate(dialog => dialog.matches(':modal')));
        assert.ok(await close.evaluate(button => button === document.activeElement));
        const box = await drawer.boundingBox();
        const mainAfter = await main.boundingBox();
        assert.ok(box && box.x === 0 && box.y === 0 && box.width === 288 && box.height === viewport.height);
        assert.equal(mainAfter?.y,mainBefore?.y,'Opening the drawer moved the workspace');
        assert.ok(await main.evaluate(el => { el.focus(); return document.activeElement !== el; }));
        await page.keyboard.press('Escape');
        await drawer.waitFor({state:'hidden'});
        assert.ok(await toggle.evaluate(button => button === document.activeElement));
        await toggle.click();
        await close.click();
        await drawer.waitFor({state:'hidden'});
        await toggle.click();
        await page.mouse.click(viewport.width-4,56);
        await drawer.waitFor({state:'hidden'});
        await toggle.click();
        await page.setViewportSize({width:1100,height:viewport.height});
        await toggle.waitFor({state:'hidden'});
        await sidebar.waitFor({state:'visible'});
        // CSS exposes the desktop sidebar as soon as the viewport changes; wait for its media-query listener to dismiss the modal and release the scroll lock.
        await page.waitForFunction(()=>!document.querySelector('dialog:modal')&&document.body.style.overflow!=='hidden');
        assert.equal(await page.locator('dialog:modal').count(),0);
        assert.notEqual(await page.evaluate(()=>document.body.style.overflow),'hidden');
        await page.setViewportSize({width:viewport.width,height:viewport.height});
        await toggle.waitFor({state:'visible'});
        await toggle.click();
        await close.waitFor({state:'visible'});
      }
      await sidebar.waitFor({state:'visible',timeout:20000});
      // The new sidebar is deliberately compact: only work-area headers show
      // until a user opens a permission-scoped, single-level disclosure.
      const marketingCategory = page.getByTestId('admin-marketing-category');
      await marketingCategory.waitFor({state:'visible'});
      assert.equal(await page.getByTestId('admin-news-link').isVisible(),false,
        'Collapsed Marketing category must hide its child links');
      await marketingCategory.click();
      await page.getByTestId('admin-news-link').waitFor({state:'visible'});
      const filter = page.getByRole('searchbox',{name:'Αναζήτηση στο μενού'});
      await filter.fill('νεα');
      await page.getByTestId('admin-news-link').waitFor({state:'visible'});
      await page.getByTestId('admin-settings-link').waitFor({state:'hidden'});
      await filter.press('Escape');
      assert.equal(await filter.inputValue(),'');
      assert.ok(await sidebar.isVisible(), 'Clearing a menu search keeps the sidebar open');
      await page.getByTestId('admin-news-link').waitFor({state:'visible'});
      assert.equal(await page.getByTestId('admin-hub-link').isVisible(),false,
        'Unselected sections should remain collapsed by default');
      await assertClubTypefaces(page, {
        '[data-testid="admin-marketing-category"] > span': 'FiraSansExtraCondensed',
        '[data-testid="admin-news-link"]': 'FiraSansExtraCondensed'
      });
      const values = await sidebar.evaluate(nav => {
        const tool = nav.querySelector('[data-testid="admin-news-link"]');
        const section = nav.querySelector('[data-testid="admin-marketing-navigation"] .admin-nav-section');
        const category = nav.querySelector('[data-testid="admin-marketing-category"]');
        if (!tool || !section || !category) throw new Error('Missing authorized navigation elements');
        const linkCss = getComputedStyle(tool), navCss = getComputedStyle(nav);
        const navRect = nav.getBoundingClientRect();
        return {
          fontSize:parseFloat(linkCss.fontSize),
          sectionSize:parseFloat(getComputedStyle(section).fontSize),
          categorySize:parseFloat(getComputedStyle(category).fontSize),
          categoryWeight:parseInt(getComputedStyle(category).fontWeight,10),
          linkWeight:parseInt(linkCss.fontWeight,10),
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
      assert.ok(values.fontSize >= 13,
        viewport.name+' nav child link font is too small');
      assert.ok(values.sectionSize >= 13,
        viewport.name+' nav section link font is too small');
      assert.ok(values.categorySize >= 14,
        viewport.name+' nav category heading is too small');
      assert.ok(values.categorySize >= values.fontSize && values.categoryWeight > values.linkWeight,
        viewport.name+' category heading must stand out from its links');
      assert.ok(values.linkHeight >= 44 && values.categoryHeight >= 44,
        viewport.name+' navigation targets must reach 44px');
      assert.equal(values.openCount,1,viewport.name+' only the selected work area should be open');
      assert.ok(values.linkCount >= 12,'All granted admin modules should remain reachable');
      assert.ok(textContrast(values.linkColor,values.navColor) >= 4.5,
        viewport.name+' navigation contrast below WCAG AA');
      assert.ok(values.pageWidth <= values.viewportWidth + 2,
        viewport.name+' authenticated admin overflows document');
      assert.ok(values.sidebarScrollWidth <= values.sidebarClientWidth + 2,
        viewport.name+' admin menu should not scroll horizontally');
      if (!compactAdmin) {
        assert.ok(values.sidebarWidth >= 204 && values.sidebarWidth <= 249,
          viewport.name+' admin sidebar must fit the shared work area');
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
      assert.ok(focus.focused && focus.outlineWidth >= 2 && focus.outlineStyle !== 'none',
        viewport.name + ' nav keyboard focus is not visible');
      await page.keyboard.press('Tab');
      assert.equal(await page.evaluate(() => document.activeElement?.tagName), 'A',
        'Keyboard Tab should move to the next accessible navigation link');
      const screenshot = 'admin-auth-sidebar-' + viewport.name + '.png';
      await page.screenshot({path:path.join(artifacts,screenshot),fullPage:!routeFilter,animations:'disabled',timeout:30000});
      measurements.push({viewport:viewport.name,screenshot,...values,contrast:Math.round(textContrast(values.linkColor,values.navColor)*100)/100});
      if (compactAdmin) {
        await news.click();
        await page.waitForURL(url => url.pathname === '/admin/news');
        await toggle.waitFor({state:'visible'});
        assert.equal(await toggle.getAttribute('aria-expanded'),'false');
        assert.equal(await page.locator('dialog:modal').count(),0);
      }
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
        assert.ok(metrics.headingFont.includes('Fira Sans'),route+' heading typography');
        await checkAdminTitle(workspace.locator('h1'));
        assert.ok(metrics.bodyFont.includes('Fira Sans')&&!metrics.bodyFont.includes('Fira Sans Extra Condensed'),route+' body typography');
        assert.ok(metrics.documentWidth<=metrics.viewportWidth+2,viewport.name+' '+route+' document overflow');
        const image='admin-'+testid+'-'+viewport.name+'.png';
        await page.screenshot({path:path.join(artifacts,image),fullPage:true,animations:'disabled',timeout:30000});
        measurements.push({viewport:viewport.name,route,screenshot:image,...metrics});
      }
      if(viewport.name==='phone'||viewport.name==='desktop'){
        await page.goto(base+'/admin/drills',{waitUntil:'domcontentloaded'});
        await page.getByTestId('central-academy-drills').getByRole('status')
          .getByRole('heading',{name:'Δεν υπάρχουν εγκεκριμένες ασκήσεις.',exact:true}).waitFor({state:'visible',timeout:20000});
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
        await editor.locator('[data-testid="drill-perspective-pitch"][data-renderer="ready"]').waitFor({state:'visible',timeout:60000});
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
        const hubOrganization=page.getByTestId('admin-hub-organization-select');
        if(await hubOrganization.inputValue()!=='lefteria_fc_academy'){
          // This real workspace intentionally confirms leaving unsaved
          // editorial work before switching the organization.
          let accepted=false;
          page.once('dialog',async dialog=>{
            accepted=dialog.type()==='confirm'&&dialog.message().includes('Οι μη αποθηκευμένες αλλαγές θα χαθούν');
            if(accepted)await dialog.accept();else await dialog.dismiss();
          });
          await hubOrganization.selectOption('lefteria_fc_academy');
          assert.ok(accepted,'Organization switch must confirm discarding the unsaved draft.');
          await page.waitForURL(url=>url.searchParams.get('organization_id')==='lefteria_fc_academy');
          assert.equal(await hubOrganization.inputValue(),'lefteria_fc_academy');
        }
        await hubNav.locator('a[href="#hub-settings"]').click();
        const school=page.getByTestId('training-school-settings');
        const calendarPanel=school.locator('section[aria-labelledby="school-calendar-title"]');
        await school.getByTestId('school-calendar-scope-U10').waitFor({state:'visible',timeout:20000});
        await school.getByTestId('school-calendar-scope-U10').click();
        const history=school.getByTestId('school-settings-history');
        await history.getByRole('button',{name:'Προβολή ιστορικού',exact:true}).click();
        await selectHistory(history,'calendar','U10');
        await history.getByTestId('school-history-empty').waitFor();
        await school.getByLabel('Τρόπος παράδοσης',{exact:true}).selectOption('paused');
        await school.getByLabel('Αιτιολογία αλλαγής (χωρίς προσωπικά στοιχεία)',{exact:true}).fill('Synthetic holiday pause');
        const saveSchool=school.getByRole('button',{name:'Αποθήκευση ρύθμισης',exact:true});
        assert.equal(await saveSchool.isEnabled(),false);
        await calendarPanel.getByRole('checkbox').check();
        await saveSchool.click();
        await school.getByText('Η ρύθμιση αποθηκεύτηκε. Ισχύει για τις επόμενες νέες αναθέσεις μαθημάτων.',{exact:true}).waitFor();
        assert.equal(schoolWrites,1);
        assert.equal(schoolRules.find(r=>r.scope==='U10').mode,'paused');
        await history.getByTestId('school-history-revision-1').waitFor();
        assert.match(await history.getByTestId('school-history-after').innerText(),/Παύση νέων μαθημάτων/);
        assert.match(await history.getByTestId('school-history-reason').innerText(),/Synthetic holiday pause/);
        const effective=school.getByTestId('school-calendar-effective');
        assert.match(await effective.innerText(),/Σε παύση — χωρίς εγγυημένη ημερομηνία/);
        assert.match(await effective.innerText(),/U10: Σε παύση/);
        assert.match(await effective.innerText(),/Synthetic holiday pause/);
        await school.getByRole('button',{name:'Επανέλεγχος',exact:true}).click();
        await school.getByTestId('school-calendar-scope-U10').waitFor({state:'visible'});
        assert.match(await school.getByTestId('school-calendar-scope-U10').innerText(),/Σε παύση/);
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'School settings horizontal overflow');
        await page.screenshot({path:path.join(artifacts,'admin-training-school-settings-'+viewport.name+'.png'),fullPage:true,animations:'disabled',timeout:30000});
        await school.getByLabel('Τρόπος παράδοσης',{exact:true}).selectOption('normal');
        await school.getByLabel('Αιτιολογία αλλαγής (χωρίς προσωπικά στοιχεία)',{exact:true}).fill('Synthetic holiday ended');
        await calendarPanel.getByRole('checkbox').check();
        await saveSchool.click();
        await school.getByText('Η ρύθμιση αποθηκεύτηκε. Ισχύει για τις επόμενες νέες αναθέσεις μαθημάτων.',{exact:true}).waitFor();
        assert.equal(schoolWrites,2);
        assert.equal(schoolRules.find(r=>r.scope==='U10').revision,2);
        assert.equal(schoolRules.find(r=>r.scope==='U10').mode,'normal');
        assert.match(await effective.innerText(),/Οι κανόνες σχολής και ηλικίας δεν προσθέτουν περιορισμό/);
        await history.getByTestId('school-history-revision-2').waitFor();
        assert.match(await history.getByTestId('school-history-revision-2').getByTestId('school-history-after').innerText(),/Κανονική ροή/);
        const cadence=school.getByTestId('school-lesson-cadence');
        await selectHistory(history,'cadence','all');
        await cadence.getByTestId('school-cadence-scope-all').waitFor();
        await cadence.getByTestId('school-cadence-scope-all').click();
        const interval=cadence.getByLabel('Διάστημα σε ημέρες',{exact:true});
        await interval.fill('10');
        const practice=cadence.getByLabel('Άνοιγμα εξάσκησης Football IQ (ώρες)',{exact:true});
        await practice.fill('72');
        await cadence.getByLabel('Αιτιολογία αλλαγής ρυθμού',{exact:true}).fill('Synthetic school pace');
        const saveCadence=cadence.getByRole('button',{name:'Αποθήκευση ρυθμού',exact:true});
        assert.equal(await saveCadence.isEnabled(),false);
        await cadence.getByRole('checkbox').check();await saveCadence.click();
        await cadence.getByText('Ο κύκλος μάθησης αποθηκεύτηκε για νέες αναθέσεις.',{exact:true}).waitFor();
        await history.getByTestId('school-history-revision-1').waitFor();
        assert.match(await history.getByTestId('school-history-after').innerText(),/10 ημέρες.*72 ώρες/);
        await selectHistory(history,'cadence','U10');
        await cadence.getByTestId('school-cadence-scope-U10').click();
        assert.match(await cadence.getByTestId('school-cadence-effective').innerText(),/10 ημέρες \(240 ώρες\)/);
        assert.match(await cadence.getByTestId('school-cadence-effective').innerText(),/Football IQ: μετά από 72 ώρες/);
        await interval.fill('14');
        await practice.fill('108');
        await cadence.getByLabel('Αιτιολογία αλλαγής ρυθμού',{exact:true}).fill('Synthetic category pace');
        await cadence.getByRole('checkbox').check();await saveCadence.click();
        await cadence.getByText('Ο κύκλος μάθησης αποθηκεύτηκε για νέες αναθέσεις.',{exact:true}).waitFor();
        assert.equal(cadenceWrites,2);
        assert.equal(cadenceRules.find(r=>r.scope==='U10').next_days,14);
        assert.equal(cadenceRules.find(r=>r.scope==='U10').practice_hours,108);
        await history.getByTestId('school-history-revision-1').waitFor();
        assert.match(await history.getByTestId('school-history-after').innerText(),/14 ημέρες.*108 ώρες/);
        assert.match(await cadence.getByTestId('school-cadence-effective').innerText(),/Football IQ: μετά από 108 ώρες/);
        await cadence.getByRole('button',{name:'Επανέλεγχος ρυθμού',exact:true}).click();
        await cadence.getByTestId('school-cadence-effective').waitFor({state:'visible'});
        assert.equal(await practice.inputValue(),'108');
        assert.match(await cadence.getByTestId('school-cadence-effective').innerText(),/14 ημέρες \(336 ώρες\)/);
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'School cadence horizontal overflow');
        await page.screenshot({path:path.join(artifacts,'admin-training-school-cadence-'+viewport.name+'.png'),fullPage:true,animations:'disabled',timeout:30000});
        measurements.push({viewport:viewport.name,route:'admin-training-school-cadence',status:'passed'});
        const assessment=school.getByTestId('school-assessment-settings');
        await selectHistory(history,'assessment','all');
        await assessment.getByTestId('school-assessment-scope-all').waitFor();
        await assessment.getByTestId('school-assessment-scope-all').click();
        const assessmentHours=assessment.getByLabel('Άνοιγμα αξιολόγησης (ώρες)',{exact:true});
        const assessmentReason=assessment.getByLabel('Αιτιολογία αλλαγής αξιολόγησης',{exact:true});
        const saveAssessment=assessment.getByRole('button',{name:'Αποθήκευση αξιολόγησης',exact:true});
        const assessmentEffective=assessment.getByTestId('school-assessment-effective');
        await assessmentHours.fill('240');await assessmentReason.fill('Synthetic school assessment opening');
        assert.equal(await saveAssessment.isEnabled(),false,'Assessment save requires confirmation');
        await assessment.getByRole('checkbox').check();await saveAssessment.click();
        await assessment.getByText('Το άνοιγμα αξιολόγησης αποθηκεύτηκε για νέες αναθέσεις.',{exact:true}).waitFor();
        assert.equal(assessmentWrites,1);
        await history.getByTestId('school-history-revision-1').waitFor();
        assert.match(await history.getByTestId('school-history-after').innerText(),/240 ώρες/);
        await selectHistory(history,'assessment','U10');
        await assessment.getByTestId('school-assessment-scope-U10').click();
        assert.match(await assessmentEffective.innerText(),/Ερωτήσεις: μετά από 240 ώρες/);
        assert.equal(await assessmentHours.inputValue(),'96','The inherited school restriction must not overwrite the band rule');
        await assessmentHours.fill('120');
        assert.match(await assessment.getByTestId('school-assessment-preview').innerText(),/μετά από 240 ώρες/);
        await assessmentHours.fill('336');await assessmentReason.fill('Synthetic category assessment opening');
        await assessment.getByTestId('school-assessment-draft-warning').waitFor();
        await assessment.getByRole('checkbox').check();await saveAssessment.click();
        await assessment.getByText('Το άνοιγμα αξιολόγησης αποθηκεύτηκε για νέες αναθέσεις.',{exact:true}).waitFor();
        assert.equal(assessmentWrites,2);
        await history.getByTestId('school-history-revision-1').waitFor();
        assert.match(await history.getByTestId('school-history-after').innerText(),/336 ώρες/);
        assert.match(await assessmentEffective.innerText(),/Ερωτήσεις: μετά από 336 ώρες/);
        assert.match(await assessmentEffective.innerText(),/υπενθύμιση: μετά από 384 ώρες/);
        await assessment.getByTestId('school-assessment-cadence-warning').waitFor();
        // A successful save in the adjacent cadence panel must invalidate
        // the comparison instead of retaining the old 336-hour warning.
        await interval.fill('21');
        await cadence.getByLabel('Αιτιολογία αλλαγής ρυθμού',{exact:true}).fill('Synthetic extended category pace');
        await cadence.getByRole('checkbox').check();await saveCadence.click();
        await cadence.getByText('Ο κύκλος μάθησης αποθηκεύτηκε για νέες αναθέσεις.',{exact:true}).waitFor();
        await page.waitForFunction(()=>document.querySelector('[data-testid="school-assessment-effective"]')?.textContent?.includes('Ελάχιστο διάστημα επόμενης ενότητας: 504 ώρες'));
        assert.equal(await assessment.getByTestId('school-assessment-cadence-warning').count(),0,'Cadence save left a stale warning');
        assert.equal(await assessmentHours.inputValue(),'336');
        assert.equal(cadenceWrites,3);
        // Boundary input and a stale server revision cannot silently save.
        await assessmentHours.fill('673');await assessmentReason.fill('Synthetic outside range');
        await assessment.getByRole('checkbox').check();assert.equal(await saveAssessment.isEnabled(),false);
        await assessmentHours.fill('672');await assessmentReason.fill('Synthetic stale assessment request');
        await assessment.getByRole('checkbox').check();assessmentConflict=true;await saveAssessment.click();
        await assessment.getByRole('alert').waitFor();
        assert.match(await assessment.getByRole('alert').innerText(),/Οι ρυθμίσεις άλλαξαν/);
        assert.equal(await assessmentHours.count(),0,'Conflict must clear the unconfirmed settings');
        assert.equal(assessmentWrites,2);
        await assessment.getByRole('button',{name:'Επανέλεγχος αξιολόγησης',exact:true}).click();
        await assessmentHours.waitFor();assert.equal(await assessmentHours.inputValue(),'336');
        assessmentUnavailable=true;
        await assessment.getByRole('button',{name:'Επανέλεγχος αξιολόγησης',exact:true}).click();
        await assessment.getByRole('alert').waitFor();assert.equal(await assessmentEffective.count(),0);
        assessmentUnavailable=false;
        await assessment.getByRole('button',{name:'Επανέλεγχος αξιολόγησης',exact:true}).click();
        await assessmentEffective.waitFor();assert.equal(await assessmentHours.inputValue(),'336');
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'School assessment horizontal overflow');
        await assessment.screenshot({path:path.join(artifacts,'admin-training-school-assessment-'+viewport.name+'.png'),animations:'disabled',timeout:30000});
        measurements.push({viewport:viewport.name,route:'admin-training-school-assessment',status:'passed',assessmentWrites,
          expectedStatuses:[409,503],checks:['confirmed-save','school-band-precedence','cadence-refresh','range','conflict','unavailable-retry']});
        for(const kind of historyKinds)for(const scope of historyScopes){
          await selectHistory(history,kind,scope);
          assert.ok(await history.getByTestId('school-history-initial').isVisible());
          assert.ok(await history.locator('[data-testid="school-history-entries"]>li').count()<=25);
        }
        await selectHistory(history,'calendar','all');await history.getByTestId('school-history-empty').waitFor();
        assert.equal(await history.locator('[data-testid="school-history-entries"]>li').count(),0,'Defaults must not create a revision-zero event');
        await selectHistory(history,'calendar','U18');
        assert.equal(await history.locator('[data-testid="school-history-entries"]>li').count(),25);
        await history.getByTestId('school-history-revision-4').locator('summary').click();
        assert.match(await history.getByTestId('school-history-revision-4').getByTestId('school-history-before').innerText(),/Παύση νέων μαθημάτων/);
        const intervening=schoolHistory.append('calendar','U18',{mode:'paused',not_before:null},'Synthetic concurrent calendar decision');
        Object.assign(schoolRules.find(row=>row.scope==='U18'),intervening.after,{revision:intervening.revision,reason:intervening.reason,changed_at:intervening.recorded_at});
        await history.getByRole('button',{name:'Παλαιότερες αποφάσεις',exact:true}).click();
        await history.getByTestId('school-history-revision-3').waitFor();
        assert.equal(await history.locator('[data-testid="school-history-entries"]>li').count(),3,'Older page must replace the first page');
        assert.equal(await history.getByTestId('school-history-revision-29').count(),0,'A concurrent save entered an older revision page');
        assert.equal(await history.getByTestId('school-history-page').getAttribute('data-latest'),'29');
        await history.getByTestId('school-history-revision-1').locator('summary').click();
        const historicalDate=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'}).format(new Date('2025-01-10T08:00:00Z'));
        assert.ok((await history.getByTestId('school-history-revision-1').getByTestId('school-history-after').innerText()).includes(historicalDate));
        assert.equal(await history.getByRole('button',{name:'Παλαιότερες αποφάσεις',exact:true}).count(),0);
        const refreshHistory=history.getByRole('button',{name:'Επανέλεγχος νεότερων αποφάσεων',exact:true});
        await refreshHistory.click();await history.getByTestId('school-history-revision-29').waitFor();
        assert.equal(await history.locator('[data-testid="school-history-entries"]>li').count(),25);
        historyUnavailable=true;await refreshHistory.click();await history.getByRole('alert').waitFor();
        assert.equal(await history.getByTestId('school-history-entries').count(),0);
        assert.equal(await history.getByRole('button',{name:'Παλαιότερες αποφάσεις',exact:true}).count(),0);
        historyUnavailable=false;await refreshHistory.click();await history.getByTestId('school-history-revision-29').waitFor();
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'School history horizontal overflow');
        await history.screenshot({path:path.join(artifacts,'admin-training-school-settings-history-'+viewport.name+'.png'),animations:'disabled',timeout:30000});
        historyHold=true;
        const delayedHistory=page.waitForRequest(request=>new URL(request.url()).pathname==='/api/admin/hub/school-settings-history'&&new URL(request.url()).searchParams.get('scope')==='U18');
        await history.getByLabel('Πεδίο ιστορικού',{exact:true}).selectOption('U18');await delayedHistory;
        await history.getByTestId('school-history-loading').waitFor();
        assert.equal(await history.getByTestId('school-history-entries').count(),0,'A new request retained old reasons');
        await history.getByLabel('Πεδίο ιστορικού',{exact:true}).selectOption('U8');
        await history.locator('[data-testid="school-history-page"][data-scope="U8"]').waitFor();
        assert.equal(typeof releaseHistory,'function');await releaseHistory();
        await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
        assert.equal(await history.getByTestId('school-history-revision-29').count(),0,'A late response repopulated a different scope');
        await history.getByTestId('school-history-empty').waitFor();
        await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
        await history.waitFor({state:'hidden'});
        await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true})));
        await school.getByTestId('school-settings-history').getByRole('button',{name:'Προβολή ιστορικού',exact:true}).waitFor();
        assert.equal(await school.getByTestId('school-settings-history').getByTestId('school-history-entries').count(),0);
        assert.equal(historyWrites,0);assert.deepEqual(editorialErrors,[]);
        measurements.push({viewport:viewport.name,route:'admin-training-school-settings-history',status:'passed',historyReads,historyWrites,
          expectedStatuses:[503],checks:['all-families-and-scopes','confirmed-save-refresh','empty-defaults','recorded-reset','bounded-paging','true-predecessor',
            'concurrent-save','historical-date','unavailable-retry','late-response-discard','pagehide-clear']});
        const groupCalendar=school.getByTestId('school-group-calendar');
        const openGroup=groupCalendar.getByRole('button',{name:'Ρύθμιση τμήματος',exact:true});
        const groupSelect=groupCalendar.getByLabel('Τμήμα ψηφιακών μαθημάτων',{exact:true});
        const groupMode=groupCalendar.getByLabel('Κανόνας ψηφιακών μαθημάτων τμήματος',{exact:true});
        const groupReason=groupCalendar.getByLabel('Αιτιολογία κανόνα τμήματος',{exact:true});
        const saveGroup=groupCalendar.getByRole('button',{name:'Αποθήκευση κανόνα τμήματος',exact:true});
        const refreshGroups=groupCalendar.getByRole('button',{name:'Επανέλεγχος τμημάτων',exact:true});
        const refreshGroupRule=groupCalendar.getByRole('button',{name:'Επανέλεγχος κανόνα τμήματος',exact:true});
        const savedGroup=groupCalendar.getByTestId('school-group-calendar-saved');
        const groupHistory=groupCalendar.getByTestId('school-group-calendar-history');
        const openGroupHistory=groupHistory.getByRole('button',{name:'Προβολή ιστορικού τμήματος',exact:true});
        const refreshGroupHistory=groupHistory.getByRole('button',{name:'Επανέλεγχος ιστορικού τμήματος',exact:true});
        async function waitGroup(id,revision){
          await groupCalendar.locator('[data-testid="school-group-calendar-saved"][data-group-id="'+id+'"][data-revision="'+revision+'"]').waitFor();
        }
        async function waitGroupHistory(id,revision){
          await groupHistory.locator('[data-testid="school-group-history-page"][data-group-id="'+id+'"][data-latest="'+revision+'"]').waitFor();
        }
        async function groupDraft(){
          const date=groupCalendar.getByLabel('Ημερομηνία μαθημάτων τμήματος',{exact:true});
          return {mode:await groupMode.inputValue(),date:await date.count()?await date.inputValue():null,
            reason:await groupReason.inputValue(),confirmed:await groupCalendar.getByRole('checkbox').isChecked()};
        }
        async function holdGroupHistory(){
          groupHistoryHold=true;
          const delayed=page.waitForRequest(request=>new URL(request.url()).pathname==='/api/admin/hub/school-group-calendar-history');
          await refreshGroupHistory.click();await delayed;await groupHistory.getByTestId('school-group-history-loading').waitFor();
          assert.equal(await groupHistory.getByTestId('school-group-history-entries').count(),0);
        }
        async function releaseHeldGroupHistory(){
          assert.equal(typeof releaseGroupHistory,'function');await releaseGroupHistory();
          await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
        }
        async function returnToAcademySettings(){
          await page.goto(base+'/admin/hub#hub-settings',{waitUntil:'domcontentloaded'});
          // A fresh Hub has no draft to discard. Verify the granted owner in
          // both the URL and the selector after switching back to the Academy.
          await hubOrganization.waitFor();assert.equal(await hubOrganization.inputValue(),'lefteria_fc');
          await hubOrganization.selectOption('lefteria_fc_academy');
          await page.waitForURL(url=>url.searchParams.get('organization_id')==='lefteria_fc_academy');
          assert.equal(await hubOrganization.inputValue(),'lefteria_fc_academy');
          await hubNav.locator('a[href="#hub-settings"]').click();await openGroup.waitFor();
        }
        assert.equal(schoolGroupReads,0,'A collapsed group panel requested private rules');
        assert.equal(groupHistoryReads,0,'A closed group panel requested decision history');
        assert.equal(await groupSelect.count(),0);
        schoolGroupDirectory='unavailable';await openGroup.click();await groupCalendar.getByRole('alert').waitFor();
        assert.equal(await groupSelect.count(),0);assert.equal(await savedGroup.count(),0);
        schoolGroupDirectory='empty';await refreshGroups.click();await groupCalendar.getByTestId('school-group-calendar-empty').waitFor();
        assert.equal(await groupSelect.count(),0);assert.equal(schoolGroupReads,0);
        schoolGroupDirectory='ready';await refreshGroups.click();await groupSelect.waitFor();
        assert.equal(await groupSelect.inputValue(),'');assert.equal(await savedGroup.count(),0);
        assert.deepEqual(await groupSelect.locator('option').allTextContents(),['Επιλέξτε τμήμα','Synthetic Group','Synthetic Secondary Group']);
        await groupSelect.selectOption(schoolGroupIds[0]);await waitGroup(schoolGroupIds[0],0);
        assert.equal(await groupCalendar.getByTestId('school-group-calendar-reason').count(),0);
        assert.equal(groupHistoryReads,0,'Selecting a group must not automatically request its history');
        await openGroupHistory.click();await groupHistory.getByTestId('school-group-history-empty').waitFor();
        assert.equal(await groupHistory.getByTestId('school-group-history-revision-0').count(),0);
        assert.equal(await groupHistory.locator('[data-testid="school-group-history-entries"]>li').count(),0);
        await groupMode.selectOption('paused');await groupReason.fill('Synthetic group pause');
        assert.equal(await saveGroup.isEnabled(),false,'Group decision needs explicit confirmation');
        await groupCalendar.getByRole('checkbox').check();await saveGroup.click();await waitGroup(schoolGroupIds[0],1);
        assert.match(await savedGroup.innerText(),/Παύση νέων ψηφιακών μαθημάτων/);
        assert.match(await groupCalendar.getByTestId('school-group-calendar-reason').innerText(),/Synthetic group pause/);
        await openGroupHistory.waitFor();assert.equal(await groupHistory.getByTestId('school-group-history-page').count(),0,'Saving must discard open history');
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],1);
        assert.match(await groupHistory.getByTestId('school-group-history-after').innerText(),/Παύση νέων ψηφιακών μαθημάτων/);
        await groupSelect.selectOption(schoolGroupIds[1]);await waitGroup(schoolGroupIds[1],0);
        assert.equal(await groupCalendar.getByTestId('school-group-calendar-reason').count(),0);
        assert.equal(await groupHistory.getByTestId('school-group-history-reason').count(),0,'Switching groups retained prior history');
        await groupSelect.selectOption(schoolGroupIds[0]);await waitGroup(schoolGroupIds[0],1);
        assert.equal(await groupMode.inputValue(),'paused','Changing groups lost the persisted rule');
        await groupMode.selectOption('not_before');await groupCalendar.getByLabel('Ημερομηνία μαθημάτων τμήματος',{exact:true}).fill('2026-12-20T10:00');
        await groupReason.fill('Synthetic group opening date');await groupCalendar.getByRole('checkbox').check();
        const pendingDateDecision=await groupDraft();
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],1);
        await refreshGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],1);
        assert.deepEqual(await groupDraft(),pendingDateDecision,'Reading history changed an unsaved decision');
        await saveGroup.click();await waitGroup(schoolGroupIds[0],2);
        await openGroupHistory.waitFor();assert.equal(await groupHistory.getByTestId('school-group-history-page').count(),0);
        assert.equal(await groupCalendar.getByLabel('Ημερομηνία μαθημάτων τμήματος',{exact:true}).inputValue(),'2026-12-20T10:00');
        const groupOpening=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'}).format(new Date('2026-12-20T08:00:00Z'));
        assert.ok((await savedGroup.innerText()).includes(groupOpening));
        assert.match(await groupCalendar.getByTestId('school-group-calendar-boundary').innerText(),/κύριων ή πρόσθετων τμημάτων/);
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'Group calendar horizontal overflow');
        await groupCalendar.screenshot({path:path.join(artifacts,'admin-training-school-group-calendar-'+viewport.name+'.png'),animations:'disabled',timeout:30000});
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],2);
        await groupMode.selectOption('normal');await groupReason.fill('Synthetic group restriction reset');await groupCalendar.getByRole('checkbox').check();
        await holdGroupHistory();
        await saveGroup.click();await waitGroup(schoolGroupIds[0],3);
        await releaseHeldGroupHistory();assert.equal(await groupHistory.getByTestId('school-group-history-page').count(),0,'Late history survived a confirmed rule save');
        await openGroupHistory.waitFor();await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],3);
        assert.match(await groupHistory.getByTestId('school-group-history-revision-3').getByTestId('school-group-history-after').innerText(),/Χωρίς πρόσθετο περιορισμό τμήματος/);
        assert.match(await savedGroup.innerText(),/Χωρίς πρόσθετο περιορισμό τμήματος/);
        assert.equal(await groupCalendar.getByLabel('Ημερομηνία μαθημάτων τμήματος',{exact:true}).count(),0);
        await groupReason.fill('Synthetic unchanged group decision');await groupCalendar.getByRole('checkbox').check();
        assert.equal(await saveGroup.isEnabled(),false);assert.equal(schoolGroupWrites,3);
        // The API rejects invalid Cyprus civil times; a denial must clear the
        // unconfirmed draft and require a fresh saved-rule read.
        await groupMode.selectOption('not_before');await groupCalendar.getByLabel('Ημερομηνία μαθημάτων τμήματος',{exact:true}).fill('2027-03-28T03:30');
        await groupReason.fill('Synthetic invalid Cyprus group time');await groupCalendar.getByRole('checkbox').check();
        schoolGroupInvalidDate=true;await saveGroup.click();await groupCalendar.getByRole('alert').waitFor();
        assert.equal(await savedGroup.count(),0);assert.equal(await groupMode.count(),0);assert.equal(schoolGroupWrites,3);
        await refreshGroupRule.click();await waitGroup(schoolGroupIds[0],3);
        await groupMode.selectOption('paused');await groupReason.fill('Synthetic stale group revision');await groupCalendar.getByRole('checkbox').check();
        schoolGroupConflict=true;await saveGroup.click();await groupCalendar.getByRole('alert').waitFor();
        assert.match(await groupCalendar.getByRole('alert').innerText(),/Ο κανόνας του τμήματος άλλαξε/);
        assert.equal(await savedGroup.count(),0);assert.equal(await groupMode.count(),0);
        await refreshGroupRule.click();await waitGroup(schoolGroupIds[0],3);
        schoolGroupUnavailable=true;await refreshGroupRule.click();await groupCalendar.getByRole('alert').waitFor();
        assert.equal(await savedGroup.count(),0);assert.equal(await groupCalendar.getByTestId('school-group-calendar-reason').count(),0);
        schoolGroupUnavailable=false;await refreshGroupRule.click();await waitGroup(schoolGroupIds[0],3);
        schoolGroupHold=true;
        const delayedGroup=page.waitForRequest(request=>new URL(request.url()).pathname==='/api/admin/hub/school-group-calendar'&&new URL(request.url()).searchParams.get('group_id')===schoolGroupIds[0]);
        await refreshGroupRule.click();await delayedGroup;await groupCalendar.getByTestId('school-group-calendar-loading').waitFor();
        assert.equal(await savedGroup.count(),0);
        await groupSelect.selectOption(schoolGroupIds[1]);await waitGroup(schoolGroupIds[1],0);
        assert.equal(typeof releaseSchoolGroup,'function');await releaseSchoolGroup();
        await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
        assert.equal(await savedGroup.getAttribute('data-group-id'),schoolGroupIds[1]);
        assert.equal(await groupCalendar.getByTestId('school-group-calendar-reason').count(),0,'A late response exposed the previous group reason');
        await openGroupHistory.click();await groupHistory.getByTestId('school-group-history-empty').waitFor();
        for(let revision=1;revision<=28;revision++){
          const entry=schoolGroupHistory.append(schoolGroupIds[1],revision===1?{mode:'not_before',not_before:'2025-01-10T08:00:00Z'}:
            {mode:revision%2===0?'normal':'paused',not_before:null},'Synthetic secondary group decision '+revision,
            revision===28?'2024-12-01T10:00:00Z':'2025-01-01T10:00:00Z');
          Object.assign(schoolGroupRules.get(schoolGroupIds[1]),entry.after,{revision:entry.revision,not_before_local:null,reason:entry.reason,changed_at:entry.recorded_at});
        }
        await refreshGroupRule.click();await waitGroup(schoolGroupIds[1],28);
        assert.equal(await groupHistory.getByTestId('school-group-history-page').count(),0,'Current-rule refresh retained a history snapshot');
        await groupMode.selectOption('not_before');await groupCalendar.getByLabel('Ημερομηνία μαθημάτων τμήματος',{exact:true}).fill('2026-12-20T10:00');
        await groupReason.fill('Synthetic unsaved history comparison');await groupCalendar.getByRole('checkbox').check();
        const historyDraft=await groupDraft();
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[1],28);
        assert.equal(await groupHistory.locator('[data-testid="school-group-history-entries"]>li').count(),25);
        await groupHistory.getByTestId('school-group-history-revision-4').locator('summary').click();
        assert.match(await groupHistory.getByTestId('school-group-history-revision-4').getByTestId('school-group-history-before').innerText(),/Παύση νέων ψηφιακών μαθημάτων/);
        const groupAppend=schoolGroupHistory.append(schoolGroupIds[1],{mode:'paused',not_before:null},'Synthetic concurrent group decision');
        Object.assign(schoolGroupRules.get(schoolGroupIds[1]),groupAppend.after,{revision:groupAppend.revision,reason:groupAppend.reason,changed_at:groupAppend.recorded_at});
        await groupHistory.getByRole('button',{name:'Παλαιότερες αποφάσεις τμήματος',exact:true}).click();
        await groupHistory.getByTestId('school-group-history-revision-3').waitFor();
        assert.equal(await groupHistory.locator('[data-testid="school-group-history-entries"]>li').count(),3,'Older group history must replace the first page');
        assert.equal(await groupHistory.getByTestId('school-group-history-page').getAttribute('data-latest'),'29');
        assert.equal(await groupHistory.getByTestId('school-group-history-revision-29').count(),0);
        await groupHistory.getByTestId('school-group-history-revision-1').locator('summary').click();
        assert.ok((await groupHistory.getByTestId('school-group-history-revision-1').getByTestId('school-group-history-after').innerText()).includes(historicalDate));
        assert.equal(await groupHistory.getByRole('button',{name:'Παλαιότερες αποφάσεις τμήματος',exact:true}).count(),0);
        assert.deepEqual(await groupDraft(),historyDraft,'Paging history changed an unsaved decision');
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'Group history horizontal overflow');
        await groupHistory.screenshot({path:path.join(artifacts,'admin-training-school-group-calendar-history-'+viewport.name+'.png'),animations:'disabled',timeout:30000});
        await refreshGroupHistory.click();await groupHistory.getByTestId('school-group-history-revision-29').waitFor();
        assert.equal(await groupHistory.locator('[data-testid="school-group-history-entries"]>li').count(),25);
        groupHistoryUnavailable=true;await refreshGroupHistory.click();await groupHistory.getByRole('alert').waitFor();
        assert.equal(await groupHistory.getByTestId('school-group-history-entries').count(),0);
        assert.equal(await groupHistory.getByRole('button',{name:'Παλαιότερες αποφάσεις τμήματος',exact:true}).count(),0);
        groupHistoryUnavailable=false;await refreshGroupHistory.click();await waitGroupHistory(schoolGroupIds[1],29);
        assert.deepEqual(await groupDraft(),historyDraft,'History refresh/retry changed an unsaved decision');
        assert.equal(schoolGroupWrites,3);assert.equal(groupHistoryWrites,0);
        await holdGroupHistory();await refreshGroupRule.click();await waitGroup(schoolGroupIds[1],29);
        await releaseHeldGroupHistory();assert.equal(await groupHistory.getByTestId('school-group-history-page').count(),0,'Late history survived a current-rule refresh');
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[1],29);
        await holdGroupHistory();await refreshGroups.click();await groupSelect.waitFor();
        await releaseHeldGroupHistory();assert.equal(await groupHistory.count(),0,'Late history survived directory refresh');
        assert.equal(await groupSelect.inputValue(),'');
        await groupSelect.selectOption(schoolGroupIds[1]);await waitGroup(schoolGroupIds[1],29);
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[1],29);
        await holdGroupHistory();await groupSelect.selectOption(schoolGroupIds[0]);await waitGroup(schoolGroupIds[0],3);
        await releaseHeldGroupHistory();assert.equal(await groupHistory.getByTestId('school-group-history-revision-29').count(),0,'A previous group history response reappeared');
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],3);
        assert.doesNotMatch(await groupHistory.innerText(),/Synthetic secondary|Synthetic concurrent group/);
        // Change only the authenticated actor, keeping Super Admin authority.
        // The layout's existing focus handler must recheck the session and
        // discard an old actor's held response without a page navigation.
        await holdGroupHistory();
        const secondActor='11111111-1111-4111-8111-111111111121',actorHistoryReads=groupHistoryReads,actorUrl=page.url();
        const actorRefresh=page.waitForResponse(async response=>new URL(response.url()).pathname==='/api/admin/auth/me'&&
          response.status()===200&&(await response.json()).user?.id===secondActor);
        groupHistoryActorId=secondActor;
        await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
        const actorReply=await (await actorRefresh).json();
        assert.equal(actorReply.user.role,'super_admin');assert.deepEqual(actorReply.user.permissions,session.user.permissions);
        assert.deepEqual(actorReply.user.organizations,session.user.organizations);
        await openGroup.waitFor();assert.equal(page.url(),actorUrl,'Actor clearing must happen in the same page');
        assert.equal(await savedGroup.count(),0);assert.equal(await groupHistory.count(),0);assert.equal(await groupSelect.count(),0);
        await releaseHeldGroupHistory();
        assert.equal(await savedGroup.count(),0);assert.equal(await groupHistory.count(),0);assert.equal(await groupSelect.count(),0);
        assert.equal(groupHistoryReads,actorHistoryReads,'An actor change automatically reloaded private group history');
        await openGroup.click();await groupSelect.waitFor();await groupSelect.selectOption(schoolGroupIds[0]);await waitGroup(schoolGroupIds[0],3);
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],3);
        await page.evaluate(()=>{
          Object.defineProperty(document,'visibilityState',{configurable:true,get:()=> 'hidden'});
          document.dispatchEvent(new Event('visibilitychange'));
        });
        assert.equal(await savedGroup.count(),0);assert.equal(await groupSelect.count(),0);
        assert.equal(await page.getByTestId('school-group-history-entries').count(),0);
        await page.evaluate(()=>{delete document.visibilityState;document.dispatchEvent(new Event('visibilitychange'));});
        await openGroup.waitFor();await openGroup.click();await groupSelect.waitFor();
        await groupSelect.selectOption(schoolGroupIds[0]);await waitGroup(schoolGroupIds[0],3);
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],3);
        await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pagehide')));
        await groupCalendar.waitFor({state:'hidden'});assert.equal(await savedGroup.count(),0);
        assert.equal(await page.getByTestId('school-group-history-entries').count(),0);
        await page.evaluate(()=>window.dispatchEvent(new PageTransitionEvent('pageshow',{persisted:true})));
        await openGroup.waitFor();assert.equal(await groupSelect.count(),0);
        await openGroup.click();await groupSelect.waitFor();await groupSelect.selectOption(schoolGroupIds[0]);await waitGroup(schoolGroupIds[0],3);
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],3);
        groupHistoryDenied=true;await refreshGroupHistory.click();await openGroup.waitFor();
        assert.equal(await savedGroup.count(),0);assert.equal(await groupHistory.count(),0);assert.equal(await groupSelect.count(),0);
        await openGroup.click();await groupSelect.waitFor();await groupSelect.selectOption(schoolGroupIds[0]);await waitGroup(schoolGroupIds[0],3);
        schoolGroupDenied=true;await refreshGroupRule.click();await openGroup.waitFor();
        assert.equal(await groupCalendar.getByTestId('school-group-calendar-reason').count(),0);assert.equal(await groupSelect.count(),0);
        await openGroup.click();await groupSelect.waitFor();await groupSelect.selectOption(schoolGroupIds[0]);await waitGroup(schoolGroupIds[0],3);
        await openGroupHistory.click();await waitGroupHistory(schoolGroupIds[0],3);
        schoolGroupExpired=true;await refreshGroupHistory.click();await page.waitForURL(url=>url.pathname==='/admin/login');
        await page.getByTestId('admin-login-page').waitFor();assert.equal(await savedGroup.count(),0);assert.equal(await groupHistory.count(),0);
        schoolGroupExpired=false;await returnToAcademySettings();
        await openGroup.click();await groupSelect.waitFor();await groupSelect.selectOption(schoolGroupIds[0]);await waitGroup(schoolGroupIds[0],3);
        schoolGroupExpired=true;await refreshGroupRule.click();await page.waitForURL(url=>url.pathname==='/admin/login');
        await page.getByTestId('admin-login-page').waitFor();
        assert.equal(await savedGroup.count(),0);assert.equal(await groupCalendar.count(),0);
        schoolGroupExpired=false;schoolGroupDirectory='original';
        await returnToAcademySettings();
        await openGroup.waitFor();assert.equal(await groupSelect.count(),0);assert.equal(schoolGroupWrites,3);
        assert.deepEqual(editorialErrors,[]);
        measurements.push({viewport:viewport.name,route:'admin-training-school-group-calendar',status:'passed',schoolGroupReads,schoolGroupWrites,
          expectedStatuses:[401,403,409,422,503],checks:['on-demand-directory','empty-directory','directory-retry','canonical-selection','confirmed-pause',
            'persisted-readback','cyprus-date','reset','invalid-time','conflict','unavailable-retry','late-response-discard','visibility-clear','pagehide-clear','denial-clear','expiry']});
        assert.equal(groupHistoryWrites,0);assert.equal(schoolGroupWrites,3);
        measurements.push({viewport:viewport.name,route:'admin-training-school-group-calendar-history',status:'passed',groupHistoryReads,groupHistoryWrites,
          expectedStatuses:[401,403,503],checks:['on-demand','empty-baseline','recorded-pause-date-reset','true-predecessor','bounded-paging','concurrent-append',
            'historical-date','draft-preservation','save-invalidation','unavailable-retry','late-rule-refresh','late-directory-refresh','late-group-switch',
            'same-role-actor-change-held-response','visibility-clear','pagehide-clear','denial-clear','expiry','zero-writes']});
        measurements.push({viewport:viewport.name,route:'admin-training-school-settings',status:'passed'});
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
  // Territory managers see structured school rules without global decision
  // reasons or writable controls, on both supported application widths.
  for(const viewport of [{name:'phone',width:390,height:844},{name:'desktop',width:1440,height:900}]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR'});
    try{
      let revoked=false,expired=false,historyDeniedOnce=false,activeRole='manager',writes=0,historyReads=0;const errors=[],nonGetRequests=[],groupRequests=[];
      const manager={...session,user:{...session.user,role:'manager',permissions:['news:read','academy:read'],
        organizations:[{id:'lefteria_fc_academy',name:'Lefteria FC Academy'}]}};
      const scopes=['all','U6','U8','U10','U12','U14','U16','U18'];
      const schoolHistory=historyFixture();
      const privateGroupHistory=groupHistoryFixture();
      privateGroupHistory.append(schoolGroupIds[0],{mode:'paused',not_before:null},'Synthetic private group decision');
      for(const scope of scopes)schoolHistory.append('assessment',scope,{quiz_hours:scope==='all'?240:96},'Synthetic private assessment decision');
      for(let revision=1;revision<=28;revision++)schoolHistory.append('calendar','U18',
        {mode:revision%2===0?'normal':'paused',not_before:null},'Synthetic private calendar decision','2026-12-09T12:00:00Z');
      const page=await context.newPage();page.on('pageerror',error=>errors.push(error.message));
      await page.route('**/api/admin/**',route=>{
        const request=route.request(),pathname=new URL(request.url()).pathname;
        const canViewReasons=activeRole==='super_admin';
        if(pathname==='/api/admin/hub/school-group-calendar'||pathname==='/api/admin/hub/school-group-calendar-history'||pathname==='/api/admin/football/audiences')
          groupRequests.push({role:activeRole,method:request.method(),path:pathname});
        if(request.method()!=='GET'){
          const attribution={role:activeRole,method:request.method(),path:pathname};
          if(request.method()==='POST'&&pathname==='/api/admin/hub/training-reviews'){
            // Opening the Super Admin review tab performs a read via POST.
            // Track its exact operation separately from any settings writes.
            assert.deepEqual(request.postDataJSON(),{operation:'availability'});
            attribution.operation='availability';
          }
          nonGetRequests.push(attribution);
          if(activeRole!=='super_admin')writes++;
          if(canViewReasons&&attribution.operation==='availability')return route.fulfill({json:{status:'disabled'}});
        }
        if(pathname==='/api/admin/auth/me')return route.fulfill(expired?{status:401,json:{code:'not_authenticated'}}:
          {json:revoked?{...manager,user:{...manager.user,permissions:['news:read']}}:
            canViewReasons?{...session,user:{...session.user,organizations:manager.user.organizations}}:manager});
        if(pathname==='/api/admin/hub/editorial')return route.fulfill({json:{organization_id:'lefteria_fc_academy',items:[]}});
        if(pathname==='/api/admin/football/audiences'){
          assert.equal(canViewReasons,true,'Manager requested the new group directory panel');assert.equal(request.method(),'GET');
          assert.equal(new URL(request.url()).searchParams.get('organization_id'),'lefteria_fc_academy');
          return route.fulfill({json:{organization_id:'lefteria_fc_academy',ready:true,unassigned_players:0,groups:schoolGroupChoices}});
        }
        if(pathname==='/api/admin/hub/school-group-calendar'){
          assert.equal(canViewReasons,true,'Manager requested a private group rule');assert.equal(request.method(),'GET');
          assert.equal(new URL(request.url()).searchParams.get('group_id'),schoolGroupIds[0]);
          return route.fulfill({json:{organization_id:'lefteria_fc_academy',can_edit:true,evaluated_at:'2026-12-14T14:00:00Z',
            rule:{...emptySchoolGroupRule(schoolGroupIds[0]),revision:1,mode:'paused',reason:'Synthetic private group decision',changed_at:'2026-12-14T12:00:00Z'}}});
        }
        if(pathname==='/api/admin/hub/school-group-calendar-history'){
          assert.equal(canViewReasons,true,'Manager requested private group decision history');assert.equal(request.method(),'GET');
          return route.fulfill({json:privateGroupHistory.response(request.url())});
        }
        if(pathname==='/api/admin/hub/school-settings-history'){
          assert.equal(request.method(),'GET');historyReads++;
          if(expired)return route.fulfill({status:401,json:{code:'not_authenticated'}});
          if(revoked||historyDeniedOnce){historyDeniedOnce=false;return route.fulfill({status:403,json:{code:'training_school_history_denied'}});}
          return route.fulfill({json:schoolHistory.response(request.url(),canViewReasons)});
        }
        if(pathname==='/api/admin/hub/school-assessment')return route.fulfill(revoked?{status:403,json:{code:'training_school_assessment_denied'}}:
          {json:{organization_id:'lefteria_fc_academy',can_edit:canViewReasons,rules:scopes.map(scope=>({scope,revision:1,
            quiz_hours:scope==='all'?240:96,reason:canViewReasons?'Synthetic private assessment decision':null,changed_at:'2026-12-14T12:00:00Z'}))}});
        if(pathname==='/api/admin/hub/school-cadence')return route.fulfill({json:{organization_id:'lefteria_fc_academy',can_edit:canViewReasons,
          rules:scopes.map(scope=>({scope,revision:0,next_days:7,practice_hours:48,reason:null,changed_at:null}))}});
        if(pathname==='/api/admin/hub/school-calendar')return route.fulfill({json:{organization_id:'lefteria_fc_academy',can_edit:canViewReasons,
          evaluated_at:'2026-12-14T14:00:00Z',rules:scopes.map(scope=>({scope,revision:scope==='U18'?28:0,mode:'normal',
            not_before:null,not_before_local:null,reason:scope==='U18'&&canViewReasons?'Synthetic private calendar decision':null,
            changed_at:scope==='U18'?'2026-12-09T12:00:00Z':null}))}});
        return route.fulfill({status:503,json:{code:'isolated_private_api_unavailable'}});
      });
      await page.goto(base+'/admin/hub?organization_id=lefteria_fc_academy#hub-settings',{waitUntil:'domcontentloaded'});
      const assessment=page.getByTestId('school-assessment-settings');
      await assessment.getByTestId('school-assessment-scope-U10').waitFor();await assessment.getByTestId('school-assessment-scope-U10').click();
      assert.equal(await page.getByTestId('school-group-calendar').count(),0);assert.deepEqual(groupRequests,[]);
      assert.equal(await page.getByTestId('school-group-calendar-history').count(),0);
      assert.match(await assessment.getByTestId('school-assessment-effective').innerText(),/Ερωτήσεις: μετά από 240 ώρες/);
      assert.equal(await assessment.getByRole('textbox').count(),0);
      assert.equal(await assessment.getByRole('spinbutton').count(),0);
      assert.equal(await assessment.getByRole('button',{name:'Αποθήκευση αξιολόγησης',exact:true}).count(),0);
      assert.doesNotMatch(await assessment.innerText(),/Αιτιολογία τελευταίας αλλαγής/);
      await assessment.screenshot({path:path.join(artifacts,'manager-training-school-assessment-'+viewport.name+'.png'),animations:'disabled'});
      const history=page.getByTestId('school-settings-history');
      await history.getByRole('button',{name:'Προβολή ιστορικού',exact:true}).click();
      for(const kind of historyKinds)for(const scope of historyScopes){
        await selectHistory(history,kind,scope);
        assert.equal(await history.getByTestId('school-history-reason').count(),0);
        assert.doesNotMatch(await history.innerText(),/Synthetic private/);
      }
      await selectHistory(history,'calendar','U18');
      assert.equal(await history.locator('[data-testid="school-history-entries"]>li').count(),25);
      await history.getByRole('button',{name:'Παλαιότερες αποφάσεις',exact:true}).click();
      await history.getByTestId('school-history-revision-3').waitFor();
      assert.equal(await history.locator('[data-testid="school-history-entries"]>li').count(),3);
      assert.equal(await history.getByRole('textbox').count(),0);assert.equal(await history.getByRole('spinbutton').count(),0);
      assert.equal(await history.getByRole('button',{name:/Αποθήκευση/}).count(),0);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2),'Manager school history horizontal overflow');
      await history.screenshot({path:path.join(artifacts,'manager-training-school-settings-history-'+viewport.name+'.png'),animations:'disabled'});
      // Reusing the actual auth controller must clear previously visible
      // Super Admin reasons when a fresh session becomes a manager session.
      activeRole='super_admin';await page.reload({waitUntil:'domcontentloaded'});
      const privateGroup=page.getByTestId('school-group-calendar');
      await privateGroup.waitFor();
      assert.deepEqual(nonGetRequests,[],'An unopened review tab must not request availability');
      const workspaceNav=page.getByTestId('admin-hub-workspace-navigation');
      const availability=page.waitForResponse(response=>new URL(response.url()).pathname==='/api/admin/hub/training-reviews');
      await workspaceNav.locator('a[href="#hub-review"]').click();
      assert.equal((await availability).status(),200);
      await workspaceNav.locator('a[href="#hub-settings"]').click();
      await privateGroup.getByRole('button',{name:'Ρύθμιση τμήματος',exact:true}).click();
      await privateGroup.getByLabel('Τμήμα ψηφιακών μαθημάτων',{exact:true}).selectOption(schoolGroupIds[0]);
      await privateGroup.getByTestId('school-group-calendar-reason').waitFor();
      assert.match(await privateGroup.getByTestId('school-group-calendar-reason').innerText(),/Synthetic private group decision/);
      const privateHistory=privateGroup.getByTestId('school-group-calendar-history');
      await privateHistory.getByRole('button',{name:'Προβολή ιστορικού τμήματος',exact:true}).click();
      await privateHistory.getByTestId('school-group-history-reason').waitFor();
      assert.match(await privateHistory.getByTestId('school-group-history-reason').innerText(),/Synthetic private group decision/);
      await history.getByRole('button',{name:'Προβολή ιστορικού',exact:true}).click();
      await selectHistory(history,'assessment','all');
      await history.getByTestId('school-history-reason').waitFor();
      assert.match(await history.getByTestId('school-history-reason').innerText(),/Synthetic private assessment decision/);
      activeRole='manager';historyDeniedOnce=true;
      await history.getByRole('button',{name:'Επανέλεγχος νεότερων αποφάσεων',exact:true}).click();
      await history.getByRole('button',{name:'Προβολή ιστορικού',exact:true}).waitFor();
      assert.equal(await privateGroup.count(),0);assert.equal(await page.getByTestId('school-group-calendar-reason').count(),0);
      assert.equal(await page.getByTestId('school-group-history-reason').count(),0);
      assert.equal(await history.getByTestId('school-history-reason').count(),0);
      await history.getByRole('button',{name:'Προβολή ιστορικού',exact:true}).click();
      await selectHistory(history,'assessment','all');
      assert.equal(await history.getByTestId('school-history-reason').count(),0);
      assert.equal(await page.getByRole('button',{name:'Αποθήκευση αξιολόγησης',exact:true}).count(),0);
      revoked=true;await history.getByRole('button',{name:'Επανέλεγχος νεότερων αποφάσεων',exact:true}).click();
      await history.waitFor({state:'hidden'});
      assert.equal(await page.getByTestId('school-history-reason').count(),0);
      revoked=false;await page.reload({waitUntil:'domcontentloaded'});
      await history.getByRole('button',{name:'Προβολή ιστορικού',exact:true}).click();
      await selectHistory(history,'assessment','all');
      expired=true;await history.getByRole('button',{name:'Επανέλεγχος νεότερων αποφάσεων',exact:true}).click();
      await history.waitFor({state:'hidden'});
      await page.waitForURL(url=>url.pathname==='/admin/login');
      assert.equal(await page.getByTestId('school-history-entries').count(),0);
      measurements.push({viewport:viewport.name,route:'manager-training-school-settings-history',status:'passed',historyReads,writes,
        nonGetRequests:structuredClone(nonGetRequests),expectedStatuses:[401,403,503],
        checks:['all-families-and-scopes','redacted-reasons','bounded-paging','zero-writes','role-downgrade','revocation','expiry']});
      expired=false;await page.goto(base+'/admin/hub?organization_id=lefteria_fc_academy#hub-settings',{waitUntil:'domcontentloaded'});
      await assessment.getByTestId('school-assessment-scope-U10').waitFor();
      revoked=true;await assessment.getByRole('button',{name:'Επανέλεγχος αξιολόγησης',exact:true}).click();
      await assessment.waitFor({state:'hidden'});
      assert.equal(writes,0,'Read-only manager sent a settings mutation: '+JSON.stringify(nonGetRequests.filter(request=>request.role!=='super_admin')));
      assert.deepEqual(nonGetRequests.filter(request=>request.path.startsWith('/api/admin/hub/school-')),[],'School Settings sent a mutation during read-only journeys');
      assert.deepEqual(nonGetRequests,[{role:'super_admin',method:'POST',path:'/api/admin/hub/training-reviews',operation:'availability'}],
        'The role-change journey may only perform the existing Super Admin availability read');
      assert.deepEqual(groupRequests,[{role:'super_admin',method:'GET',path:'/api/admin/football/audiences'},
        {role:'super_admin',method:'GET',path:'/api/admin/hub/school-group-calendar'},
        {role:'super_admin',method:'GET',path:'/api/admin/hub/school-group-calendar-history'}],
        'Only explicitly opened Super Admin panels may request the group directory, rule and history');
      assert.deepEqual(errors,[]);
      measurements.push({viewport:viewport.name,route:'manager-training-school-assessment',status:'passed',writes,expectedStatuses:[403]});
      measurements.push({viewport:viewport.name,route:'manager-training-school-group-calendar',status:'passed',groupRequests,
        checks:['no-manager-panel','zero-manager-requests','super-admin-private-read','role-downgrade-clears-group']});
      measurements.push({viewport:viewport.name,route:'manager-training-school-group-calendar-history',status:'passed',
        historyRequests:groupRequests.filter(request=>request.path.endsWith('/school-group-calendar-history')),
        checks:['no-manager-history-panel','zero-manager-history-requests','super-admin-private-history-read','role-downgrade-clears-history']});
    }finally{await context.close();}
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
    await page.getByTestId('admin-marketing-category').click();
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
// The normal route pass exercises an unavailable backend. For a second home
// reference only, distinguish a verified empty CMS from a failed public read.
// All other requests stay isolated, including every non-GET request.
let serveEmptyCms = false;
const cmsFixture = createFixtureServer((request, response) => {
  const empty = serveEmptyCms && request.method === 'GET' &&
    ['/api/public/website/pages?organization_id=lefteria_fc',
     '/api/public/website/pages?organization_id=lefteria_fc_academy'].includes(request.url);
  response.writeHead(empty ? 200 : 503, {'Content-Type':'application/json','Cache-Control':'no-store'});
  response.end(empty ? '[]' : '{"code":"isolated_backend_unavailable"}');
});
let ownArtifacts = !process.env.LEFTERIA_UI_ARTIFACTS;
let failures = [];
const auditStarted = performance.now();
const elapsedSeconds = {bootstrap:0,routes:null,drillGraphics:null,total:0};
const secondsSince = started => Math.round(performance.now()-started)/1000;
try {
  await mkdir(artifacts, { recursive:true });
  let apiOrigin = 'http://127.0.0.1:1';
  if (runRoutes && selectedRoutes.some(route=>route.name==='home') && selectedViewports.some(view=>view.name==='reference')) {
    cmsFixture.listen(0, '127.0.0.1');
    await once(cmsFixture, 'listening');
    apiOrigin = 'http://127.0.0.1:'+cmsFixture.address().port;
  }
  const probe = createServer();
  browser = await chromium.launch({headless:true,args:['--enable-unsafe-swiftshader','--use-angle=swiftshader'],
    ...(process.env.LEFTERIA_UI_BROWSER_EXECUTABLE
      ? {executablePath:process.env.LEFTERIA_UI_BROWSER_EXECUTABLE} : {})});
  // Vite allows a single dev server per project. Finish the isolated partner
  // fixture before binding a port for the main audit's unavailable-backend pass.
  if (runRoutes && !routeFilter && !viewportFilter) try {
    const publicPartners = await verifyPublicPartnerDirectory(browser);
    await writeFile(path.join(artifacts,'public-partner-directory.json'),JSON.stringify(publicPartners,null,2)+'\n');
  } catch(error) { failures.push('Public partner directory browser check: '+(error.stack??error.message)); }
  probe.listen(0, '127.0.0.1');
  await once(probe, 'listening');
  const port = probe.address().port;
  await new Promise((resolve, reject) => probe.close(error => error ? reject(error) : resolve()));
  const base = 'http://127.0.0.1:' + port;
  server = spawn(process.execPath, ['node_modules/vite/bin/vite.js', '--host', '127.0.0.1', '--port', String(port), '--strictPort'], {
    cwd:frontend, stdio:['ignore','pipe','pipe'], windowsHide:true,
    env:{...process.env, INTERNAL_API_ORIGIN:apiOrigin, HOST:'127.0.0.1'}
  });
  let serverLogs = '';
  for (const stream of [server.stdout, server.stderr]) stream.on('data', chunk => {
    serverLogs = (serverLogs + chunk.toString()).slice(-4000);
  });
  let ready = false;
  const readyDeadline = Date.now() + 180000;
  while (Date.now() < readyDeadline) {
    assert.equal(server.exitCode, null, 'Dev server exited: ' + serverLogs);
    try {
      const response = await fetch(base + (runRoutes ? '/app/login' : '/admin/login'), {
        signal: AbortSignal.timeout(Math.max(1, Math.min(60000, readyDeadline - Date.now())))
      });
      if (response.ok) { ready = true; break; }
    } catch { /* Starting */ }
    await delay(250);
  }
  assert.ok(ready, 'UI server did not start: ' + serverLogs);
  elapsedSeconds.bootstrap = secondsSince(auditStarted);
  const results = [];
  let publishedTheme={},nativeThemePages=[],installation=[],adminNavigation=[],player360Navigation=[],coachingOrganization=[],facilityDirectory=[],clubMedia=[],posProductMedia=[],shopImages=[];
  if (runRoutes) {
  const routesStarted = performance.now();
  for (const viewport of selectedViewports) {
    const context = await browser.newContext({
      viewport:{width:viewport.width,height:viewport.height},
      deviceScaleFactor:1,
      reducedMotion:'reduce',
      locale:'el-GR',
      colorScheme:'dark'
    });
    for (const route of selectedRoutes) {
      const page = await context.newPage();
      const url = base + route.path;
      // Synthetic anonymous response exercises the actual login form, without credentials or a backend.
      if (route.name === 'admin-login') {
        await page.route('**/api/admin/auth/me', request => request.fulfill({status:401,contentType:'application/json',body:'{}'}));
      }
      const response = await page.goto(url, { waitUntil:'domcontentloaded', timeout:30000 });
      await page.locator('body').waitFor();
      const status = response?.status() ?? 0;
      if (status !== route.expectedStatus) {
        failures.push(`${route.path} ${viewport.name}: HTTP ${status}, expected ${route.expectedStatus}`);
        if (!skipScreenshots) await page.screenshot({path:path.join(artifacts,`${route.name}-${viewport.name}-error.png`),animations:'disabled'});
        await page.close();
        continue;
      }
      if (route.name === 'team-roster-unavailable') {
        const nav = page.getByTestId('team-view-navigation');
        const active = nav.locator('a[aria-current="page"]');
        const unavailable = await page.getByTestId('public-content-unavailable').count();
        if (!(await nav.count()) || !unavailable) failures.push('team roster unavailable: preserve Team navigation and a local content state');
        if (await active.count() !== 1 || !(await active.innerText()).trim()) failures.push('team roster unavailable: keep the current Team tab label visible');
        else if (await active.evaluate(element => getComputedStyle(element).color === getComputedStyle(element).backgroundColor))
          failures.push('team roster unavailable: current Team tab text and background must have contrast');
      }
      if (route.name === 'academy-groups-unavailable') {
        const heading = await page.getByTestId('academy-groups-hero').count();
        const unavailable = await page.getByTestId('public-content-unavailable').count();
        if (!heading || !unavailable) failures.push('Academy groups unavailable: preserve its page heading and local content state');
      }
      if (route.name === 'admin-login') await page.getByTestId('admin-login-username').waitFor();
      if (route.name === 'registration-legacy' && new URL(page.url()).pathname === '/registration')
        failures.push('/registration must resolve to the dedicated Academy intake page');
      if (route.name === 'admin-login' && viewport.width <= 760 && await page.locator('.admin-signin-story').isVisible())
        failures.push('admin login: artwork overlaps the compact sign-in layout');
      if (route.name === 'app-login') {
        await page.getByTestId('phone-step').waitFor();
        if (await page.locator('.phone-brand p').isVisible()) {
          await assertClubTypefaces(page, { '.phone-brand p': 'FiraSansExtraCondensed' });
        }
      }
      const declineConsent = page.getByTestId('consent-decline');
      if (await declineConsent.count() && await declineConsent.isVisible()) {
        await declineConsent.click();
        await page.getByTestId('cookie-consent').waitFor({state:'hidden'});
      }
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
      // Measure native page headings independently of published CMS settings.
      // The public reading baseline remains 16px.
      const publicFont = await page.evaluate(() => {
        const root = document.querySelector('.public-site');
        const headline = root?.matches('[data-global-design="true"]') ? null : root?.querySelector('.public-main h1');
        return root ? {
          family:getComputedStyle(root).fontFamily,
          size:parseFloat(getComputedStyle(root).fontSize),
          headlineSize:headline ? parseFloat(getComputedStyle(headline).fontSize) : null
        } : null;
      });
      if(publicFont) {
        if(await page.getByTestId('public-site').getAttribute('data-experience')!=='club')
          failures.push(route.path+' '+viewport.name+': public page missing the club frame');
        if(!publicFont.family.replace(/^['\"]/, '').startsWith('Fira Sans') || publicFont.size !== 16)
          failures.push(route.path+' '+viewport.name+': source public Fira Sans 16px mismatch: '+JSON.stringify(publicFont));
        if(publicFont.headlineSize !== null) {
          const expected = nativeTitleSize(route.name,viewport.width);
          if(!Number.isFinite(publicFont.headlineSize) || Math.abs(publicFont.headlineSize - expected) > .1)
            failures.push(route.path+' '+viewport.name+': native page heading '+publicFont.headlineSize+'px, expected '+expected+'px');
        }
      }
      // Public footer navigation is contextual: Academy pages cannot inherit
      // the First Team's single-city banner or links to its roster/results.
      if(route.name === 'academy' || route.name === 'first-team'){
        const footer = page.getByTestId('footer');
        const footerScope = await footer.getAttribute('data-organization');
        const banner=page.getByTestId('public-city-banner');
        // The visual smoke intentionally runs without a backend, so scope and
        // destination assertions apply only when the public projection exists.
        if(await banner.count()){
          const bannerLink=banner.locator('a');
          const bannerDestination=await bannerLink.count()?await bannerLink.getAttribute('href'):null;
          if(route.name === 'academy'){
            if(footerScope !== 'lefteria_fc_academy' || bannerDestination !== null && bannerDestination !== '/academy/groups' ||
                await page.getByTestId('footer-nav-team').count() !== 0 ||
                await page.getByTestId('footer-nav-groups').count() !== 1)
              failures.push('Academy: footer must keep verified Academy link scope '+JSON.stringify({footerScope,bannerDestination}));
          }else if(footerScope !== 'lefteria_fc' || bannerDestination !== null && bannerDestination !== '/about' ||
              await page.getByTestId('footer-nav-team').count() !== 1){
            failures.push('First Team: footer must keep First Team navigation '+JSON.stringify({footerScope,bannerDestination}));
          }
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
      // phone and 4K. Preserve the route-specific selector checks.
      const displayType = await page.evaluate(kind => {
        const selectors = {
          home:'.club-hero-copy h1',
          academy:'.academy-intro h1',
          'first-team':'.team-heading:not(.team-secondary-page) .team-identity h1',
          'team-schedule':'.team-secondary-page .team-identity h1',
          'app-login':'.login-form-panel h1'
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
          home:viewport.width<=767?64:92,
          academy:viewport.width<=767?64:92,
          'first-team':viewport.width<=767?64:92,
          'team-schedule':viewport.width<=767?46:72,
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
        const measureReference = () => {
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
            memberTopbar:rect('.login-topbar'),
            memberContent:rect('.login-content'),
            memberWelcome:rect('.login-welcome'),
            memberPanel:rect('.login-form-panel'),
            memberPhone:rect('[data-testid="phone-input"]'),
            memberAction:rect('[data-testid="request-otp-btn"]'),
            registrationSteps:rect('[data-testid="step-indicator"]'),
            registrationCard:rect('[data-testid="form-card"]'),
            hero:rect('.club-hero-layout'),
            heroCopy:rect('.club-hero-copy'),
            heroImage:rect('.club-hero-media'),
            publicNavigation:rect('[data-testid="public-sidebar"]'),
            publicTopbar:rect('.public-header'),
            homeFixture:rect('[data-testid="public-hero-fixture"]'),
            homeTiles:rect('[data-testid="public-destinations"]'),
            homeMotto:rect('[data-testid="home-brand-interval"]'),
            homeSupporter:rect('[data-testid="public-supporter-banner"]'),
            homeNews:rect('[data-testid="public-home-news"]'),
            homeMatches:rect('[data-testid="home-match-showcase"]'),
            homeStandings:rect('[data-testid="home-standings-preview"]'),
            teamHeading:rect('.team-heading:not(.team-secondary-page)'),
            teamCover:rect('[data-testid="team-heading-photo"]'),
            teamTabs:rect('.team-heading .team-tabs')
          };
          return result;
        };
        referenceLayout = await page.evaluate(measureReference);
        if (route.name==='home') {
          const checkHomeLayout = (layout, cmsAvailable) => {
            const {hero,heroCopy:copy,heroImage:image,homeFixture:fixture,publicNavigation:navigation,publicTopbar:top,
              homeTiles:tiles,homeMotto:motto,homeSupporter:supporter,homeNews:news,
              homeMatches:matches,homeStandings:standings}=layout;
            if(!hero||!copy||!image||!fixture||!navigation||!top||!tiles||!motto||!news||!matches||!standings){
              failures.push('home 1672×941: one or more club sections are missing '+JSON.stringify(layout));
              return;
            }
            if(top.right>viewport.width+2||navigation.width<=0||navigation.height<=navigation.width||
               navigation.right>hero.x+2)
              failures.push('home: desktop sidebar must fit beside the page content');
            if(top.right>navigation.right+2||Math.abs(hero.y)>2||Math.abs(image.x-hero.x)>2||Math.abs(image.right-hero.right)>2||
               Math.abs(image.y-hero.y)>2||image.height<300||image.right>viewport.width+2)
              failures.push('home: the editorial image must span the hero '+JSON.stringify({hero,copy,image}));
            if(fixture.x<image.x-2||fixture.right>image.right+2||fixture.y<image.bottom-2||fixture.bottom>hero.bottom+2||fixture.width<hero.width*.7)
              failures.push('home: next match strip must span the page below the photograph '+JSON.stringify({fixture,hero,copy,image}));
            if(news.y<hero.bottom-2||matches.y<news.bottom-2||tiles.y<matches.bottom-2||
               news.height<=0||matches.height<=0||tiles.height<=0)
              failures.push('home: news, match centre and destination cards must follow the hero in sequence');
            if(standings.x<matches.x+matches.width/2||standings.right>matches.right+2||
               standings.y<matches.y-2||standings.bottom>matches.bottom+2||standings.height<=0)
              failures.push('home: standings must fit in the right column of the desktop match centre');
            if(motto.y<hero.y-2||motto.bottom>hero.bottom+2||motto.height<=0)
              failures.push('home: the club motto must remain visible inside the hero');
            if(cmsAvailable && (!supporter||supporter.y<tiles.bottom-2||supporter.height<120))
              failures.push('home: supporter artwork must remain visible after destinations');
            if(!cmsAvailable && supporter!==null)
              failures.push('home: an unavailable CMS must never enable a campaign');
          };
          checkHomeLayout(referenceLayout,false);
          if(!await page.getByTestId('home-source-unavailable').getByRole('button').isVisible())
            failures.push('home: an unavailable CMS must show the retry state');
          const defaultHome = await context.newPage();
          try {
            serveEmptyCms = true;
            const loaded = await defaultHome.goto(base+'/',{waitUntil:'domcontentloaded'});
            await defaultHome.evaluate(async()=>{ await document.fonts.ready; });
            referenceLayout.defaultSections = await defaultHome.evaluate(measureReference);
            checkHomeLayout(referenceLayout.defaultSections,true);
            if(loaded?.status()!==200 || !await defaultHome.locator('[data-testid="public-supporter-shop"][href="/shop?tab=merchandise"]').isVisible())
              failures.push('home: the default supporter campaign must link to merchandise');
            if (!skipScreenshots) await defaultHome.screenshot({path:path.join(artifacts,'home-default-reference.png'),fullPage:true,animations:'disabled'});
          } finally {
            serveEmptyCms = false;
            await defaultHome.close();
          }
        }
        if (route.name==='first-team') {
          const {teamHeading,teamCover,teamTabs}=referenceLayout;
          if(!teamHeading||!teamCover||!teamTabs ||
            teamHeading.height<180 || teamCover.height<120 ||
            teamCover.right>viewport.width+2 ||
            teamTabs.height<44 ||
            teamTabs.bottom>teamHeading.bottom+4) {
            failures.push('first-team: photographic club hero and working tabs are not aligned '+JSON.stringify({teamHeading,teamCover,teamTabs}));
          }
        }
        if (route.name==='admin-login') {
          const {adminHeader:header,adminStory:story,adminPanel:panel,adminAction:action,adminFooter:footer} = referenceLayout;
          if (!header||!story||!panel||!action||!footer)
            failures.push('admin login: missing sign-in, club artwork or support links');
          else if (story.height<240 || panel.right>story.x+2 || panel.width<300 ||
            story.right>viewport.width+2 || panel.right>viewport.width+2 || panel.y<header.bottom-2 ||
            action.bottom>viewport.height || footer.y<panel.bottom-2)
            failures.push('admin login: desktop artwork and sign-in controls must fit adjacent columns');
        }
        if (route.name==='app-login') {
          const {memberTopbar:top,memberContent:content,memberWelcome:welcome,
            memberPanel:panel,memberPhone:phone,memberAction:action} = referenceLayout;
          if(!top||!content||!welcome||!panel||!phone||!action)
            failures.push('member login: missing welcome or phone sign-in controls');
          else if(panel.x<welcome.right-2||panel.right>content.right+2||phone.y<panel.y||
             action.y<phone.bottom-2||action.bottom>viewport.height)
            failures.push('member login: phone entry and OTP request must be visible within the sign-in panel');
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
          '.public-header','.club-main-navigation','.public-main','.public-footer',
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
        const sectionSize=Math.min(40,Math.max(24,19.2 + .011 * viewport.width));
        if(aboutHeadings.length!==2 || aboutHeadings.some(size=>!Number.isFinite(size) || Math.abs(size-sectionSize)>.1))
          failures.push('About '+viewport.name+': section headings differ from the shared Academy hierarchy: '+JSON.stringify(aboutHeadings));
      }
      const screenshot = `${route.name}-${viewport.name}.png`;
      if (!skipScreenshots) await page.screenshot({path:path.join(artifacts,screenshot),fullPage:true,animations:'disabled',timeout:30000});
      results.push({route:route.path,viewport:viewport.name,width:viewport.width,status,...metrics,typography,publicFont,displayType,referenceLayout,sectionDesign,screenshot:skipScreenshots?null:screenshot});
      if (metrics.scrollWidth > metrics.clientWidth + 2) failures.push(`${route.path} ${viewport.name}: horizontal overflow ${metrics.scrollWidth} > ${metrics.clientWidth}`);
      if (metrics.main < 1 && route.name !== 'app-login') failures.push(`${route.path} ${viewport.name}: missing main landmark`);
      if (!metrics.title.trim()) failures.push(`${route.path} ${viewport.name}: empty document title`);
      // Real Chromium search check at phone + reference desktop widths.
      // Search remains organization-specific even when the news API is absent.
      if (['academy','first-team'].includes(route.name) &&
          ['phone','reference'].includes(viewport.name)) {
        // A visible SSR button is not proof of hydration. Playwright waits for
        // the mounted control to be enabled, then dispatches one real click.
        const trigger=page.getByTestId('public-search-open');
        const dialog=page.getByTestId('public-search-dialog');
        try {
          await trigger.click({timeout:12000});
          await dialog.waitFor({state:'visible',timeout:2000});
        } catch (error) {
          failures.push(route.name+' '+viewport.name+': search failed on first click: '+error.message);
          await page.close();
          continue;
        }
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
        await dialog.waitFor({state:'hidden'});
      }
      await page.close();
    }
    await context.close();
  }
  if (!routeFilter && !viewportFilter) try {publishedTheme=await verifyPublishedThemeControls(browser,base);}
  catch(error){failures.push('Published WYSIWYG theme override: '+(error.stack??error.message));}
  if (!routeFilter && !viewportFilter) try {nativeThemePages=await verifyNativeThemePages(browser,base);}
  catch(error){failures.push('Native WYSIWYG palette override: '+(error.stack??error.message));}
  if (!routeFilter && !viewportFilter) try {await verifyPublicNavigation(browser,base);}
  catch(error){failures.push('Public menu and homepage navigation: '+(error.stack??error.message));}
  if (!routeFilter && !viewportFilter) try { installation = await verifyAppInstall(browser, base, artifacts); }
  catch (error) { failures.push('App installation: ' + (error.stack ?? error.message)); }
  if (!routeFilter && !viewportFilter) try { adminNavigation=await verifyAuthenticatedAdminNavigation(browser,base,artifacts); }
  catch(error) { failures.push('Authenticated admin sidebar visual check: '+(error.stack ?? error.message)); }
  try {await verifyPosTerminalSms(browser,base,skipScreenshots?null:artifacts);}
  catch(error) {failures.push('POS cashier SMS: '+(error.stack??error.message));}
  try { player360Navigation=[...await verifyPlayer360Navigation(browser,base,artifacts),...await verifyLocationPlayer360Progress(browser,base),
    ...await verifyPlayerTrainingUnitTiming(browser,base,artifacts),...await verifyPlayerTrainingSchoolCalendar(browser,base,artifacts)]; }
  catch(error) { failures.push('Academy Player 360 browser check: '+(error.stack ?? error.message)); }
  try {coachingOrganization=await verifyAdminCoachingOrganization(browser,base,artifacts);}
  catch(error) {failures.push('Admin coaching organization: '+(error.stack??error.message));}
  try {await verifyCoachPhotoRefresh(browser,base,skipScreenshots?null:artifacts);}
  catch(error) {failures.push('Private coach portrait: '+(error.stack??error.message));}
  try {facilityDirectory=await verifyAdminFacilityDirectory(browser,base,artifacts);}
  catch(error) {failures.push('Admin facility directory: '+(error.stack??error.message));}
  try {clubMedia=await verifyAdminClubMedia(browser,base,skipScreenshots?null:artifacts);}
  catch(error) {failures.push('Admin club media: '+(error.stack??error.message));}
  try {posProductMedia=await verifyAdminPosProductMedia(browser,base,skipScreenshots?null:artifacts);}
  catch(error) {failures.push('Admin POS product media: '+(error.stack??error.message));}
  try {shopImages=await verifyAdminShopImages(browser,base,skipScreenshots?null:artifacts);}
  catch(error) {failures.push('Admin shop images: '+(error.stack??error.message));}
  elapsedSeconds.routes = secondsSince(routesStarted);
  }
  let drillGraphics=[];
  let drillCoverage=null;
  if (runDrillGraphics) {
    const drillStarted = performance.now();
    try {
      drillGraphics=await verifyDrillGraphics(browser,base,artifacts);
      drillCoverage=assertDrillGraphicsCoverage(drillGraphics);
    } catch(error) {failures.push('Shared football drill graphics: '+(error.stack??error.message));}
    elapsedSeconds.drillGraphics = secondsSince(drillStarted);
  }
  elapsedSeconds.total = secondsSince(auditStarted);
  const coverage = {routes:runRoutes,drillGraphics:drillCoverage};
  const diagnostics = {routeFilter:routeFilter??null,viewportFilter:viewportFilter??null,skipScreenshots};
  await writeFile(path.join(artifacts, reportFile), JSON.stringify({ scope, elapsedSeconds, coverage, diagnostics, results, publishedTheme, nativeThemePages, installation, adminNavigation, player360Navigation, coachingOrganization, facilityDirectory, clubMedia, posProductMedia, shopImages, drillGraphics, failures }, null, 2) + '\n');
  console.log(JSON.stringify({scope,elapsedSeconds,coverage,results:results.length,installation,failures},null,2));
  assert.equal(failures.length,0,'UI viewport smoke detected regressions; inspect '+reportFile+' and screenshots');
} finally {
  await browser?.close();
  if (server && server.exitCode === null) {
    const stopped = once(server,'exit');
    server.kill('SIGTERM');
    await Promise.race([stopped,delay(3000).then(()=>server.kill('SIGKILL'))]);
  }
  if (cmsFixture.listening) await new Promise(resolve => cmsFixture.close(resolve));
  if (ownArtifacts) await rm(artifacts,{recursive:true,force:true});
}
