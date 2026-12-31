/** Actual /app navigation with synthetic, loopback-only identity/API responses. */
import assert from 'node:assert/strict';
import { mkdir, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { allowedTabs, clubTab, clubPrimaryTabs } from '../src/lib/mobile/navigation.ts';
import { GUEST_PRIMARY_TABS, GUEST_PUBLIC_LINKS } from '../src/lib/mobile/guest-navigation.ts';
import { classroomTopics } from '../src/lib/mobile/player-classrooms.ts';
import { achievementDefinitions } from '../src/lib/mobile/matchday.ts';
import { verifyParentFinanceCap } from './parent-finance-cap-browser-check.mjs';

const roles = ['player', 'parent', 'coach', 'management', 'fan'];
const viewports = [
  { name: 'small-phone', width: 320, height: 640 },
  { name: 'phone', width: 390, height: 844 },
  { name: 'desktop', width: 1440, height: 1000 }
];
const bearer = 'synthetic-experience-navigation';
const actorId = role => '44444444-4444-4444-8444-' + String(roles.indexOf(role) + 1).padStart(12, '0');
const sorted = items => [...items].sort();
const expectedEntries = role => allowedTabs(role).filter(tab =>
  tab !== 'hub' || !['player', 'fan'].includes(role));
function isAppLocation(value, origin) {
  const url = new URL(value);
  return url.origin === origin && (url.pathname === '/app' || url.pathname.startsWith('/app/'));
}

async function createApp(browser, origin, viewport, role, options = {}) {
  assert.ok(['127.0.0.1', 'localhost', '[::1]'].includes(new URL(origin).hostname), 'Only loopback app verification is allowed');
  const context = await browser.newContext({ viewport: { width: viewport.width, height: viewport.height },
    hasTouch: viewport.width < 1024, isMobile: viewport.width < 1024, deviceScaleFactor: 1,
    locale: 'el-GR', timezoneId: 'Asia/Nicosia', colorScheme: 'dark', reducedMotion: 'reduce' });
  const state = { role, actor: actorId(role), grants: options.grants ?? [role], errors: [], consoleErrors: [],
    unhandled: [], failures: [], expectedFailures: [], requests: [], switches: 0, meReads: 0,
    calendarFailure: false, holdCalendar: false, releaseCalendar: null, navigationEscapes: [], inboxReads: [], activityReads: [] };
  let session=bearer;
  if(options.pushChanges){
    state.deviceWrites=[];
    state.activeDevices=options.pushChanges==='DELETE'?1:0;
  }
  const identity = () => ({ id: state.actor, role: state.role, name: state.role === 'player' ? 'Alex' : 'Μέλος Λευτερίας',
    phone: '+35700000000', platform: 'Web/PWA', created_at: '2026-09-01T08:00:00Z', last_login: '2026-12-16T08:00:00Z',
    available_roles: state.grants, current_role_available: true, avatar_url: null, linked_player_id: null,
    team_id: null, academy_group_ids: [], linked_player_ids: [] });
  if (!options.guest) await context.addInitScript(({ token }) => {
    localStorage.setItem('mobile_token', token);
    // Forged browser hints never add capabilities to the verified active role.
    localStorage.setItem('mobile_available_roles', '["player","parent","coach","management","fan"]');
  }, { token: bearer });
  await context.route('**/*', async route => {
    const request = route.request(), url = new URL(request.url()), endpoint = url.pathname;
    const send = (status, body) => route.fulfill({ status, contentType: 'application/json',
      headers: { 'Cache-Control': 'private, no-store' }, body: JSON.stringify(body) });
    // Record a top-level escape attempt even if the isolated network guard blocks it.
    if (request.isNavigationRequest()) {
      let topLevel = true;
      try { topLevel = request.frame().parentFrame() === null; }
      catch { /* An initial navigation may not yet have a frame. Fail closed. */ }
      if (topLevel && !isAppLocation(url, origin))
        state.navigationEscapes.push({ kind: 'navigation-request', origin: url.origin, path: url.pathname });
    }
    if (url.origin !== origin) return route.abort();
    if (endpoint === '/api/public/site') {
      const owner = url.searchParams.get('organization_id') ?? 'lefteria_fc';
      return send(200, { organization_id: owner, club: { organization_id: owner,
        name: owner === 'lefteria_fc_academy' ? 'ΛΕΥΤΕΡΙΑ FC ACADEMY' : 'ΛΕΥΤΕΡΙΑ FC', logo_url: '/mobile/club-logo.png' } });
    }
    if (endpoint === '/app/fan-feed.json') return send(200, { partial: false, items: [] });
    if (!endpoint.startsWith('/api/mobile/')) return route.continue();
    state.requests.push({ method: request.method(), endpoint });
    if(options.pushChanges&&request.method()==='POST'&&endpoint==='/api/mobile/auth/request-otp'){
      return send(200,{phone:'+35700000000',role_detected:role});
    }
    if(options.pushChanges&&request.method()==='POST'&&endpoint==='/api/mobile/auth/verify-otp'){
      state.actor='44444444-4444-4444-8444-888888888888';
      state.activeDevices=2;
      session=bearer+'-replacement';
      return send(200,{token:session,user:identity(),role,available_roles:state.grants});
    }
    if (options.guest || request.headers().authorization !== 'Bearer ' + session) return send(401, { code: 'invalid_bearer' });
    if (endpoint === '/api/mobile/auth/me') { state.meReads++; return send(200, identity()); }
    if (endpoint === '/api/mobile/auth/switch-role' && request.method() === 'POST') {
      const next = request.postDataJSON().role;
      assert.ok(state.grants.includes(next), 'Only a verified role may be selected');
      state.role = next; state.actor = actorId(next); state.switches++;
      return send(200, { token: bearer, user: identity(), role: next, available_roles: state.grants });
    }
    if (endpoint === '/api/mobile/management/workspace') return send(200, {
      scope_mode: 'super_admin', organization_id: null, organization_name: null,
      available_organizations: [{ id: 'lefteria_fc', name: 'Λευτεριά FC' }, { id: 'lefteria_fc_academy', name: 'Λευτεριά FC Academy' }],
      requires_organization_selection: false, locations: []
    });
    if (endpoint === '/api/mobile/app/notifications/unread-summary') return send(200, { unread_count: 0,
      announcements: { enabled: true, unread_count: 0 }, group_messages: { enabled: true, unread_count: 0 },
      private_messages: { enabled: false, unread_count: 0 } });
    if(options.pushChanges&&endpoint==='/api/mobile/app/push'&&request.method()==='GET'){
      const key=new Uint8Array(65);key[0]=4;
      return send(200,{enabled:true,public_key:Buffer.from(key).toString('base64url'),active_devices:state.activeDevices});
    }
    if(options.pushChanges&&endpoint==='/api/mobile/app/push/subscriptions'&&['POST','DELETE'].includes(request.method())){
      const method=request.method(),actor=state.actor,body=request.postDataJSON();
      const subscribed=method==='POST';
      if(subscribed&&(body.keys?.p256dh?.length!==87||body.keys?.auth?.length!==22))return send(400,{});
      state.deviceWrites.push({method,actor,endpoint:body.endpoint});
      if(state.holdDevice)await state.holdDevice;
      if(actor===state.actor)state.activeDevices=subscribed?1:0;
      return send(200,{subscribed});
    }
    if(options.notificationFixture||options.activityFixture||options.pushFixture||options.pushChanges){
      if(options.pushFixture&&endpoint==='/api/mobile/app/push'&&request.method()==='GET'){
        const reads=state.requests.filter(row=>row.endpoint===endpoint).length;
        if(reads===2){
          state.expectedFailures.push({endpoint,status:503});
          return send(503,{});
        }
        return send(200,{enabled:false,public_key:null,active_devices:reads===1?2:1});
      }
      if(options.activityFixture&&endpoint==='/api/mobile/app/notifications/activity'&&request.method()==='GET'){
        const index=state.activityReads.length;
        const response=await new Promise(resolve=>state.activityReads.push({kind:url.searchParams.get('kind'),offset:Number(url.searchParams.get('offset')),resolve}));
        const status=response.status??200;
        if(status>=400)state.expectedFailures.push({endpoint,status});
        return route.fulfill({status,contentType:'application/json',headers:{'Cache-Control':'private, no-store','X-Fixture-Activity-Read':String(index)},body:JSON.stringify(response.body)});
      }
      if((options.activityFixture||options.pushFixture||options.pushChanges)&&endpoint==='/api/mobile/app/notifications')return send(200,{enabled:true,notifications:[],unread_count:0,next_offset:null});
      if(endpoint==='/api/mobile/app/notifications'&&request.method()==='GET'){
        const index=state.inboxReads.length;
        const response=await new Promise(resolve=>state.inboxReads.push({offset:Number(url.searchParams.get('offset')),resolve}));
        const status=response.status??200;
        if(status>=400)state.expectedFailures.push({endpoint,status});
        return route.fulfill({status,contentType:'application/json',
          headers:{'Cache-Control':'private, no-store','X-Fixture-Inbox-Read':String(index)},
          body:JSON.stringify(response.body)});
      }
      if(endpoint==='/api/mobile/app/notifications/activity')return send(200,{items:[],next_offset:null});
      if(endpoint==='/api/mobile/app/push')return send(200,{enabled:false,public_key:null,active_devices:0});
      if(endpoint==='/api/mobile/chat/unread-summary'||endpoint==='/api/mobile/private/unread-summary')
        return send(200,{enabled:true,unread_count:0});
      if(endpoint==='/api/mobile/private/conversations')return send(200,{conversations:[]});
    }
    if (endpoint === '/api/mobile/polls') return send(200, []);
    if (endpoint === '/api/mobile/profile/matchday-awards') return send(200, {
      offset: 0, has_more: false, items: [], attendance_achievements: [], celebrations: [],
      collection: Object.entries(achievementDefinitions).map(([code, item]) => ({
        organization_id: 'lefteria_fc_academy', player_id: 'alex-demo', player_name: 'Alex', code,
        target: item.target, progress: 0, earned: false, match_evidence: null
      })),
      verified_statistics: [{ organization_id: 'lefteria_fc_academy', player_id: 'alex-demo', player_name: 'Alex',
        statistics: { verified_matches: 0, appearances: 0, minutes_played: 0, goals: 0, assists: 0, first_match_date: null, last_match_date: null } }]
    });
    if (endpoint === '/api/mobile/calendar') {
      if (state.holdCalendar) await new Promise(resolve => { state.releaseCalendar = resolve; });
      if (state.calendarFailure) {
        state.expectedFailures.push({ endpoint, status: 503 });
        return send(503, { detail: 'Το πρόγραμμα δεν είναι διαθέσιμο αυτή τη στιγμή.' });
      }
      return send(200, { identity_id: state.actor, role: state.role, organization_id: null,
        month: url.searchParams.get('month'), time_zone: 'Asia/Nicosia', players: [], selected_player_id: null, items: [], next_offset: null });
    }
    if (endpoint === '/api/mobile/coach/attendance/stats') return send(200, {
      month: url.searchParams.get('month'), organization_id: 'lefteria_fc_academy', sessions_with_marks: 0, present: 0, absent: 0
    });
    if (endpoint === '/api/mobile/fan-reels') return send(200, { items: [], next_offset: null });
    if (state.role === 'fan' && request.method() === 'GET') {
      if (endpoint === '/api/mobile/fan-community/social/feed') return send(200, { items: [], next_offset: null });
      if (endpoint === '/api/mobile/fan-community/social/advertisements')
        return send(200, { items: [], server_time: new Date().toISOString(), refresh_after_seconds: 30 });
      if (endpoint === '/api/mobile/hub/fan-subscription')
        return send(200, { organization_id: 'lefteria_fc_academy', status: 'age_review_required',
          audience_player: false, audience_parent: false, expires_at: null, checkout_url: null });
    }
    if (['player', 'fan'].includes(state.role) && endpoint === '/api/mobile/hub/training-enrollment' && request.method() === 'GET')
      return send(200, { status: 'not_started', created: false });
    if (state.role === 'player' && request.method() === 'GET' && endpoint === '/api/mobile/player/coach-feedback')
      return send(200, { items: [] });
    if (state.role === 'player' && url.searchParams.get('organization_id') === 'lefteria_fc_academy') {
      const owner = { organization_id: 'lefteria_fc_academy', audience: 'player' };
      if (endpoint === '/api/mobile/hub/learning/next') return send(200, { ...owner, next: null });
      if (endpoint === '/api/mobile/hub/learning/schedule' && request.method() === 'POST')
        return send(200, { ...owner, started_at: '2026-01-01T00:00:00Z', next_due_at: '2026-01-08T00:00:00Z', cadence_days: 7 });
      if (endpoint === '/api/mobile/hub/learning/deliveries') return send(200, { ...owner, items: [] });
      if (endpoint === '/api/mobile/hub/player-classrooms') return send(200, {
        ...owner, verified_position: 'all', lessons: { approved: 0, completed: 0, next_title: null, next_kind: null },
        quizzes: { started: false, completed_weeks: 0, current_week: 1, next_quiz_title: null, next_quiz_topic: null },
        subjects: classroomTopics.map(topic => ({ topic, published_quizzes: 0, completed_quizzes: 0,
          correct_answers: 0, total_answers: 0, approved_lessons: 0, completed_lessons: 0 })) });
      if (endpoint === '/api/mobile/hub/player-quizzes/next') return send(200, {
        organization_id: owner.organization_id, started: true, quiz: {
          id: actorId('player'), title: 'Δοκιμή κουίζ', topic: 'general', position: 'all', week_number: 1,
          questions: [1, 2, 3].map(sequence => ({ id: '22222222-2222-4222-8222-22222222222' + sequence,
            sequence, prompt: 'Τι επιλέγεις στο γήπεδο;', choices: ['Πάσα', 'Σουτ', 'Σέντρα', 'Κίνηση'] })) } });
    }
    if (endpoint === '/api/mobile/auth/logout') return send(200, {});
    state.unhandled.push({ method: request.method(), endpoint });
    return send(503, { code: 'isolated_fixture_unavailable' });
  });
  const page = await context.newPage();
  context.on('page', () => state.navigationEscapes.push({ kind: 'new-page' }));
  page.on('framenavigated', frame => {
    if (frame === page.mainFrame() && !isAppLocation(frame.url(), origin)) {
      const url = new URL(frame.url());
      state.navigationEscapes.push({ kind: 'navigation-commit', origin: url.origin, path: url.pathname });
    }
  });
  page.setDefaultTimeout(10000); page.setDefaultNavigationTimeout(30000);
  page.on('pageerror', error => state.errors.push(error.message));
  page.on('console', message => { if (message.type() === 'error') state.consoleErrors.push(message.text()); });
  page.on('response', response => {
    if (response.status() >= 400) state.failures.push({ endpoint: new URL(response.url()).pathname, status: response.status() });
  });
  await page.goto(origin + '/app?tab=more', { waitUntil: 'domcontentloaded' });
  // The first loopback visit also compiles the member shell and its route modules.
  await page.getByTestId(options.guest ? 'mobile-guest-app' : 'mobile-app').waitFor({timeout:60_000});
  if (!options.guest) await page.getByTestId('mobile-more-workspace').waitFor();
  await page.evaluate(() => document.fonts.ready);
  return { context, page, state, viewport };
}

async function capture(app, artifacts, name, fullPage = false) {
  await app.page.evaluate(() => document.fonts.ready);
  const file = path.join(artifacts, 'mobile-navigation-' + name + '.png');
  await app.page.screenshot({ path: file, fullPage, animations: 'disabled' });
  return file;
}

async function geometry(app, guest = false) {
  const { page, viewport, state } = app;
  const size = await page.evaluate(() => ({ viewport: innerWidth, width: document.documentElement.scrollWidth }));
  assert.ok(size.width <= size.viewport, 'App overflow: ' + JSON.stringify(size));
  const tabs = await page.locator('[data-testid^="bottom-tab-"]').evaluateAll(nodes => nodes.map(node => ({
    id: node.dataset.testid.slice('bottom-tab-'.length), width: node.getBoundingClientRect().width, height: node.getBoundingClientRect().height
  })));
  assert.deepEqual(tabs.map(tab => tab.id), guest ? GUEST_PRIMARY_TABS : clubPrimaryTabs(state.role));
  assert.ok(tabs.every(tab => tab.width >= 44 && tab.height >= 44), 'Primary touch targets are at least 44px');
  assert.equal(await page.getByTestId('mobile-menu-toggle').isVisible(), viewport.width < 1024,
    'Only narrow layouts need a drawer in addition to the bottom bar');
  const header = await page.locator('.header-inner').evaluate(node => {
    const controls = [...node.querySelectorAll('button')].filter(button =>
      button.dataset.testid !== 'mobile-menu-toggle' || innerWidth < 1024).map(button => {
      const rect = button.getBoundingClientRect();
      return { label: button.getAttribute('aria-label'), x: rect.x, right: rect.right, width: rect.width, height: rect.height };
    });
    return { controls, width: innerWidth };
  });
  assert.ok(header.controls.every(control => control.x >= 0 && control.right <= header.width && control.width >= 44 && control.height >= 44),
    'Header must fit without overlapping or undersized controls: ' + JSON.stringify(header));
  for (let i = 1; i < header.controls.length; i++)
    assert.ok(header.controls[i].x >= header.controls[i - 1].right - 1, 'Header controls must not overlap');
  const extra = page.getByTestId('desktop-extra-nav');
  assert.equal(await extra.isVisible(), viewport.width >= 1024);
  const visibleSecondary = await extra.locator('[data-testid^="desktop-tab-"]').evaluateAll(nodes => nodes.map(node => node.dataset.testid.slice('desktop-tab-'.length)));
  const expectedSecondary = guest ? GUEST_PUBLIC_LINKS.map(link => link.tab).filter(tab => !GUEST_PRIMARY_TABS.includes(tab))
    : expectedEntries(state.role).filter(tab => clubTab(tab) && !clubPrimaryTabs(state.role).includes(tab) && tab !== 'profile' && tab !== 'notifications');
  assert.deepEqual(sorted(visibleSecondary), sorted(expectedSecondary), 'Desktop hierarchy retains every allowed secondary destination');
  assert.equal(new Set(visibleSecondary).size, visibleSecondary.length);
  if (!guest) assert.equal(await page.locator('[data-mobile-directory]').count(), 1, 'Every signed-in role has one header directory entry');
}

function assertClean(state) {
  assert.deepEqual(state.navigationEscapes, [], 'App navigation must not leave the application or open another browser page');
  assert.deepEqual(state.errors, [], 'No uncaught app errors');
  assert.deepEqual(state.unhandled, [], 'Every API request has an explicit isolated fixture');
  assert.deepEqual(state.failures.filter(failure => !state.expectedFailures.some(expected =>
    expected.endpoint === failure.endpoint && expected.status === failure.status)), [], 'No unexpected API or asset failures');
  assert.deepEqual(state.consoleErrors.filter(error => !state.expectedFailures.length || !/^Failed to load resource:.*503/.test(error)), [],
    'No unexpected browser console errors');
}

/** Read-only comparison helper; run against the unchanged baseline checkout. */
export async function captureMobileNavigationBaseline(browser, origin, artifacts) {
  await mkdir(artifacts, { recursive: true });
  const screenshots = [];
  for (const viewport of viewports.filter(viewport => viewport.name !== 'small-phone')) {
    for (const role of ['player', 'coach', 'parent']) {
      const app = await createApp(browser, origin, viewport, role);
      try { screenshots.push(await capture(app, artifacts, role + '-' + viewport.name, true)); assertClean(app.state); }
      finally { await app.context.close(); }
    }
  }
  return { kind: 'actual-app-synthetic-navigation-baseline', screenshots };
}

/** Scope evidence to the intended destination, not unrelated app chrome.
 * This is a rendered smoke witness, not a complete occlusion or device audit.
 */
function inspectRenderedMain(element, marker) {
  const visible=node=>node.getClientRects().length>0 &&
    node.checkVisibility({checkOpacity:true,checkVisibilityCSS:true}) && !node.closest('[hidden],[inert]');
  const destination=Array.from(element.querySelectorAll('[data-testid]'))
    .find(node=>node.dataset.testid===marker&&visible(node));
  const selector='h1,h2,h3,p,a,button,[role="alert"],[role="status"]';
  const candidates=destination?[...(destination.matches(selector)?[destination]:[]),
    ...destination.querySelectorAll(selector)]:[];
  const meaningful=candidates.filter(node=>visible(node)&&Boolean(node.textContent?.trim()));
  const details=meaningful.filter(node=>{
    if(/^H[1-6]$/.test(node.tagName))return false;
    if(node.matches('a,button'))return !node.matches(':disabled')&&!node.closest('[aria-disabled="true"]')&&
      !/^(?:[‹←]\s*)?(?:πίσω|επιστροφή|back)(?:\s|$)/iu.test(node.textContent?.trim()??'');
    return true;
  });
  const unfinished=Array.from(element.querySelectorAll('[data-testid="under-developments"]')).some(visible);
  const loading=node=>/^(?:Φόρτωση|Έλεγχος σύνδεσης|Αναμονή)/iu.test(node.textContent?.trim()??'');
  const loadingOnly=details.length>0&&details.every(loading);
  // A bounded reachability witness, not a general pixel-visibility or WCAG oracle.
  // Scroll as a user could, reject changes to non-user-scrollable clipping
  // ancestors, and always restore the original scroll positions.
  const reachable=node=>{
    const ancestors=[];
    for(let parent=node.parentElement;parent;parent=parent.parentElement){
      const css=getComputedStyle(parent);
      ancestors.push({parent,x:parent.scrollLeft,y:parent.scrollTop,
        userX:parent===document.scrollingElement||/^(auto|scroll|overlay)$/.test(css.overflowX),
        userY:parent===document.scrollingElement||/^(auto|scroll|overlay)$/.test(css.overflowY)});
    }
    const hasHit=()=>{
      if(!visible(node))return false;
      const boxes=[];
      if(node.matches('a,button')){
        for(const rect of node.getClientRects())boxes.push({rect,owner:node});
      }else{
        // Sample actual text lines, not the empty area of a large status box.
        const walker=document.createTreeWalker(node,NodeFilter.SHOW_TEXT);
        while(walker.nextNode()){
          const text=walker.currentNode,owner=text.parentElement;
          if(!text.textContent?.trim()||!owner||!visible(owner))continue;
          const range=document.createRange();range.selectNodeContents(text);
          for(const rect of range.getClientRects())boxes.push({rect,owner});
        }
      }
      for(const {rect,owner} of boxes){
        const left=Math.max(0,rect.left),right=Math.min(innerWidth,rect.right);
        const top=Math.max(0,rect.top),bottom=Math.min(innerHeight,rect.bottom);
        if(right-left<1||bottom-top<1)continue;
        for(const fx of [.2,.5,.8])for(const fy of [.25,.5,.75]){
          const hit=document.elementFromPoint(left+(right-left)*fx,top+(bottom-top)*fy);
          if(hit&&(hit===owner||owner.contains(hit)))return true;
        }
      }
      return false;
    };
    if(hasHit())return true;
    try{
      node.scrollIntoView({block:'center',inline:'nearest',behavior:'instant'});
      if(ancestors.some(({parent,x,y,userX,userY})=>
        (!userX&&Math.abs(parent.scrollLeft-x)>1)||(!userY&&Math.abs(parent.scrollTop-y)>1)))return false;
      return hasHit();
    }finally{
      for(const {parent,x,y} of ancestors)if(parent.scrollLeft!==x||parent.scrollTop!==y)
        parent.scrollTo({left:x,top:y,behavior:'instant'});
    }
  };
  const hasReachableDetail=details.filter(node=>!loading(node)).some(reachable);
  return {text:element.innerText.trim(),expectedDestination:!!destination,
    meaningful:meaningful.length,details:details.length,unfinished,loadingOnly,hasReachableDetail};
}

function assertDestinationEvidence(actual, label) {
  assert.ok(actual.expectedDestination, label+' did not mount the intended destination');
  assert.ok(actual.text.length>=8&&actual.meaningful>0&&actual.details>0&&!actual.loadingOnly,
    label+' mounted an empty or loading-only destination: '+JSON.stringify(actual));
  assert.ok(actual.hasReachableDetail,label+' has no reachable non-loading content witness');
  assert.equal(actual.unfinished,false,label+' unexpectedly opened the unfinished-page fallback');
  assert.doesNotMatch(actual.text,/Η σελίδα δεν βρέθηκε|404 Not Found/i,
    label+' opened a missing destination');
}

const destinationMarkers={
  more:'mobile-more-workspace',calendar:'calendar-empty',gamehub:'mobile-gamehub',
  reports:'coach-reports-page',traininghub:'training-hub-workspace'
};
async function assertRenderedDestination(page, role, tab) {
  const url=new URL(page.url()), label=role+'/'+tab;
  assert.equal(url.pathname,'/app',label+' left the application route');
  assert.equal(url.searchParams.get('tab'),tab,label+' opened the wrong tab');
  const app=page.getByTestId('mobile-app');
  assert.equal(await app.getAttribute('data-mobile-role'),role,label+' changed the active role');
  const main=app.locator('main.mobile-content'),marker=destinationMarkers[tab];
  assert.ok(marker,label+' requires a route-specific marker');
  await main.waitFor({state:'visible'});
  await main.getByTestId(marker).waitFor({state:'visible'});
  assertDestinationEvidence(await main.evaluate(inspectRenderedMain,marker),label);
}

async function verifyRenderedDestinationOracle(browser, origin) {
  assert.equal(isAppLocation(origin+'/app?tab=home',origin),true);
  assert.equal(isAppLocation(origin+'/app/login',origin),true);
  assert.equal(isAppLocation(origin+'/news',origin),false);
  assert.equal(isAppLocation(origin+'/application',origin),false);
  assert.equal(isAppLocation('https://example.invalid/app',origin),false);
  const wrap=body=>'<section data-testid="expected"><h2>Πρόγραμμα</h2>'+body+'</section>';
  const cases=[
    ['empty state',wrap('<p>Δεν υπάρχουν γεγονότα για αυτή την ημέρα.</p>'),true],
    ['recovery',wrap('<p role="alert">Το πρόγραμμα δεν είναι διαθέσιμο.</p><button>Δοκίμασε ξανά</button>'),true],
    ['heading only',wrap(''),false],
    ['disabled only',wrap('<button disabled>Αποθήκευση</button>'),false],
    ['loading plus Back',wrap('<p>Φόρτωση προγράμματος…</p><button>Πίσω</button>'),false],
    ['wrong destination','<section data-testid="wrong"><h2>Προφίλ</h2><p>Το προφίλ είναι διαθέσιμο.</p></section>',false],
    ['hidden destination','<section data-testid="expected" style="display:none"><p>Δεν υπάρχουν γεγονότα.</p></section>',false],
    ['unfinished',wrap('<p>Περιεχόμενο.</p><div data-testid="under-developments">Σε εξέλιξη</div>'),false],
    ['404',wrap('<p>Η σελίδα δεν βρέθηκε</p>'),false],
    ['inert only',wrap('<div inert><button>Αποθήκευση</button></div>'),false],
    ['ARIA-disabled only',wrap('<button aria-disabled="true">Αποθήκευση</button>'),false],
    ['loading and disabled',wrap('<p>Φόρτωση προγράμματος…</p><button disabled>Αποθήκευση</button>'),false],
    ['paragraph marker','<p data-testid="expected">Δεν υπάρχουν γεγονότα.</p>',true],
    ['nested scroll',wrap('<div style="height:80px;overflow:auto"><div style="height:600px"></div><p>Περιεχόμενο.</p></div>'),true],
    ['clipped zero height',wrap('<div style="height:0;overflow:clip"><p>Περιεχόμενο.</p></div>'),false],
    ['opaque overlay',wrap('<p>Περιεχόμενο.</p><div style="position:fixed;inset:0;background:#000;z-index:99"></div>'),false],
    ['absolute outside clip',wrap('<div style="position:relative;height:100px;overflow:clip"><p style="position:absolute;top:800px">Περιεχόμενο.</p></div>'),false],
    ['programmatic hidden scroll',wrap('<div style="height:80px;overflow:hidden"><div style="height:600px"></div><p>Περιεχόμενο.</p></div>'),false],
    ['ordinary page scroll',wrap('<div style="height:1600px"></div><p>Περιεχόμενο.</p>'),true],
    ['partial overlay with visible line',wrap('<p>Περιεχόμενο.</p><div style="position:fixed;top:0;left:0;right:0;height:20px;background:#000;z-index:99"></div>'),true],
    ['visible text inside status box',wrap('<div role="status" style="height:100px"><span>Επιτυχής φόρτωση.</span></div>'),true],
    ['visible control with icon',wrap('<button><span>Δοκίμασε ξανά</span></button>'),true]
  ];
  for(const viewport of viewports){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height}});
    try{
      const page=await context.newPage();
      for(const [name,html,accepted] of cases){
        await page.setContent('<main>'+html+'</main>');
        const before=await page.evaluate(()=>Array.from(document.querySelectorAll('*'),node=>[node.scrollLeft,node.scrollTop]));
        const actual=await page.locator('main').evaluate(inspectRenderedMain,'expected');
        const after=await page.evaluate(()=>Array.from(document.querySelectorAll('*'),node=>[node.scrollLeft,node.scrollTop]));
        assert.deepEqual(after,before,name+' must restore scroll position');
        if(accepted)assert.doesNotThrow(()=>assertDestinationEvidence(actual,name));
        else assert.throws(()=>assertDestinationEvidence(actual,name),{name:'AssertionError'},name);
      }
    }finally{await context.close();}
  }
}

// The real account, inbox and sign-in views run against loopback fixtures.
// No worker, network subscription, SMS or permission sheet is created.
async function installPushFixture(page,origin,initial){
  await page.addInitScript(active=>{
    const probe=window.pushProbe={prompts:0,registrations:0,removals:0,receipts:0,active,failLocal:false};
    const request=window.fetch.bind(window);
    window.fetch=async (...args)=>{
      const response=await request(...args);
      if(new URL(response.url,location.href).pathname==='/api/mobile/app/push/subscriptions')probe.receipts++;
      return response;
    };
    const notifications={permission:active?'granted':'default',requestPermission:async()=>{
      probe.prompts++;notifications.permission='granted';return 'granted';
    }};
    const subscription=endpoint=>({endpoint,
      getKey:name=>{const bytes=new Uint8Array(name==='auth'?16:65);bytes[0]=4;return bytes.buffer;},
      unsubscribe:async()=>{
        probe.removals++;
        if(probe.failLocal||probe.active!==endpoint)return false;
        probe.active=null;return true;
      }
    });
    const registration={scope:location.origin+'/mobile/',active:{state:'activated'},pushManager:{
      getSubscription:async()=>probe.active?subscription(probe.active):null,
      subscribe:async options=>{
        if(!options.userVisibleOnly||options.applicationServerKey?.length!==65)throw Error('Unexpected push options');
        probe.active='https://push.example.test/device';
        return subscription(probe.active);
      }
    }};
    Object.defineProperty(window,'Notification',{value:notifications});
    Object.defineProperty(window,'PushManager',{value:class{}});
    Object.defineProperty(navigator.serviceWorker,'getRegistration',{value:async scope=>scope==='/mobile/'?registration:undefined});
    Object.defineProperty(navigator.serviceWorker,'register',{value:async (script,options)=>{
      if(script!=='/mobile/push-service-worker.js'||options.scope!=='/mobile/')throw Error('Unexpected worker scope');
      probe.registrations++;
      return registration;
    }});
  },initial);
  await page.goto(origin+'/app?tab=notifications',{waitUntil:'domcontentloaded'});
  const controls=page.getByTestId('web-push-controls');
  const summary=controls.getByTestId('device-push-readiness');
  const button=name=>controls.getByRole('button',{name,exact:true});
  await summary.getByText('Ενεργή',{exact:true}).waitFor();
  return {controls,summary,button,enable:button('Ενεργοποίηση ειδοποιήσεων'),remove:button('Απενεργοποίηση συσκευής')};
}

async function verifyDeviceChanges({page,state},origin){
  const {controls,summary,button,enable,remove}=await installPushFixture(page,origin,null);
  await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
  await button('Επανέλεγχος συσκευής').click();
  await summary.getByText('0',{exact:true}).waitFor();
  assert.deepEqual(await page.evaluate(()=>[pushProbe.prompts,pushProbe.registrations]),[0,0]);
  assert.equal(state.deviceWrites.length,0);
  await enable.click();
  await controls.getByText('Αποθηκεύτηκε η εγγραφή αυτής της συσκευής.').waitFor();
  assert.match(await controls.innerText(),/Δεν επιβεβαιώνει παράδοση/);
  assert.match(await summary.innerText(),/Χρειάζεται έλεγχος/);
  assert.deepEqual(await page.evaluate(()=>[pushProbe.prompts,pushProbe.registrations]),[1,1]);
  await button('Έλεγχος συσκευών').click();
  await summary.getByText('1',{exact:true}).waitFor();
  await page.evaluate(()=>pushProbe.failLocal=true);
  await remove.click();
  await controls.getByRole('alert').filter({hasText:'Η τοπική εγγραφή χρειάζεται επανέλεγχο'}).waitFor();
  assert.equal(await summary.getByText('1',{exact:true}).count(),0);
  await page.evaluate(()=>pushProbe.failLocal=false);
  await controls.getByTestId('device-push-retry').click();
  await summary.getByText('0',{exact:true}).waitFor();
  assert.match(await summary.innerText(),/Υπάρχει εγγραφή/);
  await remove.click();
  await controls.getByText('Απενεργοποιήθηκαν οι ειδοποιήσεις αυτής της συσκευής.').waitFor();
  assert.match(await summary.innerText(),/Χρειάζεται έλεγχος/);
  await button('Έλεγχος συσκευών').click();
  await summary.getByText('0',{exact:true}).waitFor();
  assert.match(await summary.innerText(),/Χωρίς εγγραφή/);
  assert.deepEqual(state.deviceWrites.map(w=>w.method),['POST','DELETE','DELETE']);
  assert.ok(state.deviceWrites.every(w=>w.endpoint==='https://push.example.test/device'));
  assert.deepEqual(await page.evaluate(()=>[pushProbe.prompts,pushProbe.registrations,pushProbe.removals]),[1,1,2]);
}

async function verifyPushAccountChange({page,state},origin,method){
  const {controls,summary,enable,remove}=await installPushFixture(page,origin,
    method==='DELETE'?'https://push.example.test/first':null);
  const old=state.actor;
  const isWrite=r=>new URL(r.url()).pathname==='/api/mobile/app/push/subscriptions'&&r.method()===method;
  const held=Promise.withResolvers();
  state.holdDevice=held.promise;
  try{
    await Promise.all([page.waitForRequest(isWrite),method==='POST'?enable.click():remove.click()]);
    assert.equal(await controls.getAttribute('aria-busy'),'true');
    await page.getByTestId('mobile-directory').click();
    await page.getByTestId('mobile-more-workspace').getByRole('button',{name:'Αποσύνδεση'}).click();
    await page.getByTestId('mobile-guest-app').waitFor();
    await page.getByTestId('bottom-tab-more').click();
    await page.getByTestId('guest-restricted-notifications').click();
    await page.getByTestId('phone-input').fill('+35700000000');
    await page.getByTestId('request-otp-btn').click();
    await page.getByTestId('otp-input').fill('000000');
    await page.evaluate(()=>pushProbe.active='https://push.example.test/next');
    await page.getByTestId('verify-otp-btn').click();
    await summary.getByText('2',{exact:true}).waitFor();
    assert.notEqual(state.actor,old);
    const received=page.waitForResponse(r=>isWrite(r.request()));
    held.resolve();
    // A changed identity intentionally discards the body without consuming it.
    assert.equal((await received).status(),200);
    await page.waitForFunction(()=>window.pushProbe.receipts===1);
    await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
    assert.deepEqual(state.deviceWrites.map(w=>[w.actor,w.method]),[[old,method]]);
    assert.deepEqual(await page.evaluate(()=>[pushProbe.active,pushProbe.removals]),['https://push.example.test/next',0]);
    assert.equal(await summary.getByText('2',{exact:true}).count(),1);
    assert.equal(await controls.getByRole('alert').count(),0);
    assert.equal(await controls.locator('p.registered').count(),0);
  }finally{held.resolve();}
}

async function verifyDevicePushReadiness({page,state,viewport},origin,artifacts){
  await page.addInitScript(()=>{
    window.promptCount=0;
    Object.defineProperty(window,'Notification',{value:{
      permission:'denied',requestPermission(){window.promptCount++;return Promise.resolve('denied');}
    }});
    Object.defineProperty(window,'PushManager',{value:class{}});
    Object.defineProperty(navigator.serviceWorker,'getRegistration',{value:async scope=>scope==='/mobile/'?
      {scope:location.origin+scope,pushManager:{getSubscription:async()=>({})}}:undefined});
  });
  await page.goto(origin+'/app?tab=notifications',{waitUntil:'domcontentloaded'});
  const controls=page.getByTestId('web-push-controls');
  const summary=controls.getByTestId('device-push-readiness');
  const remove=controls.getByRole('button',{name:'Απενεργοποίηση συσκευής'});
  await summary.getByText('2',{exact:true}).waitFor();
  assert.match(await summary.innerText(),/Αποκλεισμένη/);
  assert.match(await summary.innerText(),/Υπάρχει εγγραφή/);
  assert.match(await summary.innerText(),/Ανενεργή/);
  assert.ok(await remove.isEnabled());
  assert.equal(await controls.getByRole('button',{name:'Ενεργοποίηση ειδοποιήσεων'}).count(),0);
  assert.ok(await controls.evaluate(el=>el.scrollWidth<=el.clientWidth+1));
  const file=path.join(artifacts,'device-push-'+viewport.name+'.png');
  await controls.screenshot({path:file,animations:'disabled'});
  await controls.getByRole('button',{name:'Επανέλεγχος συσκευής'}).click();
  const retry=controls.getByTestId('device-push-retry');
  await retry.waitFor();
  assert.equal(await summary.getByText('2',{exact:true}).count(),0);
  assert.ok(await remove.isEnabled());
  await retry.click();
  await summary.getByText('1',{exact:true}).waitFor();
  assert.equal(await page.evaluate(()=>window.promptCount),0);
  assert.deepEqual(state.requests.filter(row=>row.endpoint==='/api/mobile/app/push').map(row=>row.method),['GET','GET','GET']);
  return file;
}

export async function verifyMobileNavigation(browser, origin, artifacts) {
  await mkdir(artifacts, { recursive: true });
  const report = { kind: 'actual-app-synthetic-navigation-api', checks: [], screenshots: [], failures: [], contexts: [] };
  await verifyRenderedDestinationOracle(browser, origin);
  report.checks.push('route-specific rendered witness negative controls at three viewports');
  async function check(name, viewport, role, options, run) {
    let app;
    try {
      app = await createApp(browser, origin, viewport, role, options);
      await run(app); assertClean(app.state);
      report.checks.push(name); console.log('Mobile navigation ' + name + ': passed');
    } catch (error) {
      report.failures.push({ name, error: error.stack || String(error) });
      if (app) await capture(app, artifacts, name + '-failure', true).catch(() => {});
    } finally {
      if (app) {
        app.state.releaseCalendar?.();
        for(const pending of app.state.inboxReads)pending.resolve({status:200,body:{enabled:true,notifications:[],unread_count:0,next_offset:null}});
        for(const pending of app.state.activityReads)pending.resolve({status:200,body:{items:[],next_offset:null}});
        report.contexts.push({ name, errors: app.state.errors, consoleErrors: app.state.consoleErrors,
          unhandled: app.state.unhandled, expectedFailures: app.state.expectedFailures, requests: app.state.requests,
          navigationEscapes: app.state.navigationEscapes });
        await app.context.close();
      }
    }
  }
  for (const viewport of viewports) {
    for (const role of roles) await check(role + '-' + viewport.name, viewport, role, {}, async app => {
      const { page, state } = app;
      await geometry(app);
      await assertRenderedDestination(page,role,'more');
      const directory = page.getByTestId('mobile-more-workspace');
      const search = page.getByTestId('mobile-directory-search');
      const descriptions = directory.getByTestId('mobile-directory-descriptions');
      const hints = directory.locator('.directory-entry small');
      assert.equal(await descriptions.getAttribute('aria-pressed'), 'false');
      assert.equal(await hints.count(), 0);
      if (viewport.width < 1024) await descriptions.tap();
      else await descriptions.press('Space');
      assert.equal(await hints.count(), await directory.locator('.directory-entry').count());
      assert.ok(await hints.evaluateAll(nodes => nodes.every(node =>
        node.clientHeight >= 12 && node.scrollWidth <= node.clientWidth + 1 &&
        node.closest('button')?.getAttribute('aria-describedby') === node.id)));
      await search.fill('πρόγραμμα');
      assert.equal(await descriptions.count(), 0);
      await search.press('Escape');
      assert.equal(await descriptions.getAttribute('aria-pressed'), 'true');
      await descriptions.click();
      await search.fill('πρόγραμμα');
      await hints.first().waitFor();
      await directory.getByTestId('mobile-directory-clear').click();
      assert.equal(await hints.count(), 0);
      // Social publishing belongs to the separate native client, for every club role.
      assert.equal(await page.getByTestId('mobile-create-post').count(), 0);
      assert.equal(await directory.getByTestId('directory-community-messages').count(), 0);
      assert.equal(await page.getByTestId('role-switcher').count(), 0);
      assert.equal(state.switches, 0);
      const writesBefore = state.requests.filter(request => request.method !== 'GET').length;
      await descriptions.focus();
      await descriptions.press('Space');
      assert.ok(await descriptions.evaluate(node => document.activeElement === node));
      assert.equal(await descriptions.getAttribute('aria-pressed'), 'true');
      await descriptions.press('Space');
      assert.equal(state.requests.filter(request => request.method !== 'GET').length, writesBefore);
      const expected = expectedEntries(role).filter(tab => clubTab(tab) && !['home', 'profile', 'more'].includes(tab));
      const displayed = await directory.locator('[data-testid^="directory-tab-"]').evaluateAll(nodes => nodes.map(node => node.dataset.testid.slice('directory-tab-'.length)));
      assert.deepEqual(sorted(displayed), sorted(expected), 'Complete directory covers the active role only');
      assert.equal(new Set(displayed).size, displayed.length);
      assert.equal(await page.locator('[data-testid^="bottom-tab-"][aria-current="page"]').count(), 0, 'Directory does not highlight an unrelated primary destination');
      const schoolTabs = expected.filter(tab => ['traininghub', 'hub', 'education'].includes(tab));
      const school = directory.locator('[data-directory-group="learning"]');
      assert.equal(await school.count(), Number(schoolTabs.length > 0), 'School appears only for authorized education destinations');
      if (schoolTabs.length) {
        assert.equal(await school.getByRole('heading').textContent(), 'Σχολή Ποδοσφαίρου');
        const displayedSchool = await school.locator('[data-testid^="directory-tab-"]').evaluateAll(nodes => nodes.map(node => node.dataset.testid.slice('directory-tab-'.length)));
        assert.deepEqual(sorted(displayedSchool), sorted(schoolTabs));
        assert.equal(displayedSchool.length, 1, 'Only one School destination for the active role');
        if (viewport.width >= 1024)
          assert.equal(await page.getByTestId('desktop-extra-nav').getByRole('heading', { name: 'Σχολή Ποδοσφαίρου', exact: true }).count(),
            Number(!clubPrimaryTabs(role).includes(schoolTabs[0])));
      }
      const communications = directory.locator('[data-directory-group="communication"]');
      if (role === 'fan') {
        assert.equal(await communications.count(), 0, 'Private fan messages stay in the native client');
        const family = directory.locator('[data-directory-group="family"]');
        assert.equal(await family.getByRole('heading').textContent(), 'Οικογένεια');
        assert.equal(await family.getByTestId('directory-tab-notifications').count(), 1);
      } else {
        assert.equal(await communications.getByRole('heading').textContent(), 'Εφαρμογή & Επικοινωνία');
      }
      report.screenshots.push(await capture(app, artifacts, role + '-' + viewport.name, true));
      if (role === 'player') {
        assert.equal(await directory.getByTestId('directory-tab-traininghub').getAttribute('aria-label'), 'Training Hub');
        assert.equal(await directory.getByTestId('directory-tab-hub').count(), 0);
        const label = await page.getByTestId('bottom-tab-traininghub').locator('.nav-label').evaluate(node => ({
          text: node.textContent, width: node.clientWidth, contentWidth: node.scrollWidth, height: node.clientHeight, contentHeight: node.scrollHeight
        }));
        assert.equal(label.text, 'Training Hub');
        assert.ok(label.contentWidth <= label.width + 1 && label.contentHeight <= label.height + 1, 'The full Training Hub label fits the primary navigation: ' + JSON.stringify(label));
      }
      await search.fill('no-such-navigation-section');
      await page.getByTestId('mobile-directory-empty').waitFor();
      assert.equal(await directory.locator('[data-testid^="directory-tab-"]').count(), 0);
      const clear = directory.getByTestId('mobile-directory-clear');
      const clearBox = await clear.boundingBox();
      assert.ok(clearBox && clearBox.width >= 44 && clearBox.height >= 44, 'Directory clear target stays touch sized');
      const field = await search.evaluate(node => {
        const frame = getComputedStyle(node.closest('.app-search-frame'), '::before');
        return {
          focused: node === document.activeElement,
          height: node.getBoundingClientRect().height,
          font: parseFloat(getComputedStyle(node).fontSize),
          shadow: getComputedStyle(node).boxShadow,
          frame: parseFloat(frame.height),
          style: frame.outlineStyle,
          outline: parseFloat(frame.outlineWidth)
        };
      });
      assert.ok(field.height >= 44 && field.font >= 16, 'Search remains readable and touch sized');
      assert.equal(field.shadow, 'none', 'The input shadow must not cover the search frame');
      assert.ok(field.focused && field.frame > 0 && field.frame < field.height && field.style === 'solid' && field.outline >= 2,
        'The inset frame shows the focused field: ' + JSON.stringify(field));
      await search.press('Escape');
      assert.equal(await search.inputValue(), '');
      assert.equal(await search.evaluate(node => node === document.activeElement), true, 'Escape clears search and keeps focus');
      await search.fill('no-such-navigation-section');
      await clear.press('Enter');
      assert.equal(await search.inputValue(), '');
      assert.ok(await search.evaluate(node => node === document.activeElement), 'Keyboard clear returns focus to search');
      await search.fill('no-such-navigation-section');
      await page.getByTestId('mobile-directory-empty').getByRole('button', { name: 'Όλες οι ενότητες' }).click();
      assert.equal(await search.inputValue(), '');
      assert.equal(await search.evaluate(node => node === document.activeElement), true, 'Empty state reset returns focus to search');
      const destination = role === 'fan' ? 'traininghub' : 'calendar';
      await search.fill(role === 'fan' ? 'σχολή ποδοσφαίρου' : 'ΠΡΟΓΡΑΜΜΑ');
      await directory.getByTestId('directory-tab-' + destination).click();
      await page.waitForURL(url => url.searchParams.get('tab') === destination);
      if (role !== 'fan') await page.getByTestId('calendar-empty').waitFor();
      else {
        await page.getByTestId('training-hub-workspace').waitFor();
        assert.equal(await page.getByTestId('mobile-gamehub').count(), 0);
        assert.equal(await page.getByTestId('bottom-tab-gamehub').count(), 0);
        report.screenshots.push(await capture(app, artifacts, 'fan-school-directory-' + viewport.name, true));
      }
      await assertRenderedDestination(page,role,destination);
      assert.equal(await page.getByTestId('bottom-tab-' + destination).getAttribute('aria-current'), 'page');
      const entry = page.locator('[data-mobile-directory]');
      await entry.focus(); await page.keyboard.press('Enter');
      await page.waitForURL(url => url.searchParams.get('tab') === 'more');
      await page.waitForFunction(() => document.activeElement?.tagName === 'MAIN');
      assert.equal(await search.inputValue(), '', 'Leaving and reentering the directory clears the old filter');
      await page.goBack();
      await page.waitForURL(url => url.searchParams.get('tab') === destination);
      await page.goBack();
      await page.waitForURL(url => url.searchParams.get('tab') === 'more');
      assert.equal(await search.inputValue(), '', 'Back navigation does not restore stale search');
      if (role === 'coach') {
        await search.fill('αναφορες');
        await directory.getByTestId('directory-tab-reports').click();
        await page.waitForURL(url => url.searchParams.get('tab') === 'reports');
        await page.getByTestId('coach-reports-page').getByText('Δεν υπάρχουν ολοκληρωμένοι αγώνες αυτόν τον μήνα.', { exact: true }).waitFor();
        await assertRenderedDestination(page,role,'reports');
        assert.equal(await page.locator('[data-testid^="bottom-tab-"][aria-current="page"]').count(), 0, 'A secondary page must not highlight an unrelated primary destination');
        if (viewport.width >= 1024) assert.equal(await page.getByTestId('desktop-tab-reports').getAttribute('aria-current'), 'page');
        await page.getByTestId('mobile-header-back').click();
        await page.waitForURL(url => url.searchParams.get('tab') === 'more');
        assert.equal(await search.inputValue(), '');
      }
      if (role === 'fan') {
        const beforeSchool = state.requests.length;
        if (viewport.width >= 1024) await page.getByTestId('bottom-tab-traininghub').click();
        else {
          await search.fill('σχολή ποδοσφαίρου');
          await directory.getByTestId('directory-tab-traininghub').click();
        }
        await page.waitForURL(url => url.searchParams.get('tab') === 'traininghub');
        await page.getByTestId('training-hub-workspace').getByRole('button', { name: 'Έναρξη μάθησης', exact: true }).waitFor();
        await assertRenderedDestination(page,role,'traininghub');
        assert.equal(await page.getByTestId('bottom-tab-gamehub').count(), 0, 'Social games stay out of the club navigation');
        if (viewport.width >= 1024) assert.equal(await page.getByTestId('bottom-tab-traininghub').getAttribute('aria-current'), 'page');
        assert.ok(state.requests.slice(beforeSchool).some(request => request.endpoint === '/api/mobile/hub/training-enrollment' && request.method === 'GET'));
        assert.ok(state.requests.slice(beforeSchool).every(request => request.method === 'GET'), 'Opening School must not enroll a learner or write preferences');
        await geometry(app);
        report.screenshots.push(await capture(app, artifacts, 'fan-school-' + viewport.name, true));
        await page.getByTestId('mobile-header-back').click();
        await page.waitForURL(url => url.searchParams.get('tab') === 'more');
        assert.equal(await search.inputValue(), '');
      }
      assert.equal(await page.getByTestId('mobile-app').getAttribute('data-mobile-role'), role);
      assert.equal(state.switches, 0, 'Navigation must never change identity');
    });
  }
  for (const viewport of viewports) for (const role of ['player', 'fan']) {
    await check('school-' + role + '-' + viewport.name, viewport, role, {}, async app => {
      const { page, state } = app;
      const directory = page.getByTestId('mobile-more-workspace');
      await page.getByTestId('mobile-directory-search').fill(role === 'player' ? 'Εκπαίδευση παίκτη' : 'συνδρομές');
      await directory.getByTestId('directory-tab-traininghub').click();
      const school = page.getByTestId('mobile-school-navigation');
      const journey = school.getByTestId('school-view-traininghub');
      const other = school.getByTestId('school-view-hub');
      await page.getByTestId('training-hub-workspace').getByText('Έναρξη μάθησης').waitFor();
      assert.equal(await journey.getAttribute('aria-current'), 'page');
      assert.ok(state.requests.every(r => r.method === 'GET'), 'No background enrollment before choosing the classroom');
      assert.equal(await school.getByRole('button').count(), 2);
      for (const button of [journey, other]) {
        const bounds = await button.boundingBox();
        assert.ok(bounds && bounds.height >= 44 && bounds.x >= 0 && bounds.x + bounds.width <= viewport.width + 1);
      }
      const enrollmentReads = () => state.requests.filter(r => r.endpoint === '/api/mobile/hub/training-enrollment').length;
      const reads = enrollmentReads();
      await other.press('Enter');
      await page.waitForURL(url => url.searchParams.get('tab') === 'hub');
      assert.equal(await other.getAttribute('aria-current'), 'page');
      assert.equal(await page.getByTestId('training-hub-workspace').count(), 0);
      assert.equal(await page.getByTestId('training-hub-entry').count(), 0);
      if (role === 'player') {
        const answer = page.getByTestId('player-weekly-quiz').getByRole('radio').first();
        await answer.check();
        page.once('dialog', dialog => dialog.dismiss());
        await journey.click();
        assert.ok(await answer.isChecked(), 'Cancelling navigation preserves the private answer');
        assert.equal(await page.getByTestId('bottom-tab-traininghub').getAttribute('aria-current'), 'location');
        page.once('dialog', dialog => dialog.accept());
      } else {
        await page.getByTestId('fan-payabl-verified-hub').getByText(/χρειάζεται επαλήθευση/).waitFor();
        assert.equal(await page.getByTestId('bottom-tab-traininghub').getAttribute('aria-current'), 'location');
      }
      assert.equal(enrollmentReads(), reads, 'Classroom and subscriptions never mount a second learner');
      await geometry(app);
      report.screenshots.push(await capture(app, artifacts, 'school-' + role + '-' + viewport.name, true));
      await page.getByTestId('mobile-header-back').click();
      await page.getByTestId('training-hub-workspace').waitFor();
      assert.equal(await journey.getAttribute('aria-current'), 'page');
      await page.getByTestId('mobile-header-back').click();
      await directory.waitFor();
      assert.equal(state.switches, 0);
      assert.ok(state.requests.filter(r => r.method !== 'GET').every(r =>
        role === 'player' && r.method === 'POST' && r.endpoint === '/api/mobile/hub/learning/schedule'));
    });
  }
  for (const viewport of viewports) await check('guest-' + viewport.name, viewport, 'fan', { guest: true }, async app => {
    await geometry(app, true);
    assert.equal(await app.page.locator('[data-mobile-directory]').count(), 0);
    assert.equal(await app.page.getByTestId('mobile-directory-search').count(), 0);
    assert.equal(app.state.requests.length, 0, 'Guest directory makes no private mobile requests');
    report.screenshots.push(await capture(app, artifacts, 'guest-' + viewport.name));
  });
  await check('role-and-actor-reset', viewports[0], 'player', { grants: ['player', 'fan'] }, async app => {
    const { page, state } = app;
    await geometry(app);
    const search = page.getByTestId('mobile-directory-search');
    await search.fill('Εκπαίδευση παίκτη');
    await page.evaluate(() => window.dispatchEvent(new Event('focus')));
    assert.equal(await search.inputValue(), 'Εκπαίδευση παίκτη', 'Unrelated badge refresh must not clear the query');
    // Even a multi-role account must make its selection at sign-in.
    assert.equal(await page.getByTestId('role-switcher').count(), 0);
    assert.equal(await page.locator('[data-testid^="switch-role-"]').count(), 0);
    assert.equal(state.switches, 0);
    state.role = 'fan';
    state.actor = actorId('fan');
    state.grants = ['fan'];
    await page.reload({ waitUntil: 'domcontentloaded' });
    await page.getByTestId('mobile-more-workspace').waitFor();
    assert.equal(await search.inputValue(), '', 'Newly authenticated role clears the query');
    assert.equal(await page.getByTestId('mobile-app').getAttribute('data-mobile-role'), 'fan');
    assert.equal(await page.getByTestId('directory-tab-chat').count(), 0, 'Player-only message tab does not leak to fan');
    assert.equal(await page.getByTestId('directory-community-messages').count(), 0);
    await search.fill('προσωπικη αναζητηση');
    state.actor = '44444444-4444-4444-8444-999999999999';
    await page.reload({ waitUntil: 'domcontentloaded' });
    await page.getByTestId('mobile-more-workspace').waitFor();
    assert.equal(await search.inputValue(), '', 'A new actor in the same role never receives a previous actor query');
    const retained = await page.evaluate(() => Object.entries(localStorage).some(([key, value]) => /directory|section.*query/.test(key) || value.includes('προσωπικη αναζητηση')));
    assert.equal(retained, false, 'Directory search must not persist to storage');
    assert.equal(state.switches, 0, 'Directory never requests an in-session identity change');
  });
  await check('loading-error-recovery', viewports[1], 'coach', {}, async app => {
    const { page, state } = app;
    state.holdCalendar = true; state.calendarFailure = true;
    await page.getByTestId('directory-tab-calendar').click();
    await page.getByTestId('calendar-loading').waitFor();
    assert.equal(await page.locator('[data-mobile-directory]').isEnabled(), true, 'Global navigation remains usable while a module loads');
    state.releaseCalendar?.();
    await page.getByTestId('calendar-unavailable').waitFor();
    report.screenshots.push(await capture(app, artifacts, 'module-error-phone'));
    await page.locator('[data-mobile-directory]').click();
    await page.getByTestId('mobile-more-workspace').waitFor();
    assert.equal(await page.getByTestId('directory-tab-reports').isVisible(), true);
  });
  for(const viewport of viewports)await check('device-push-'+viewport.name,viewport,'coach',{pushFixture:true},async app=>{
    report.screenshots.push(await verifyDevicePushReadiness(app,origin,artifacts));
  });
  for(const viewport of viewports)await check('device-changes-'+viewport.name,viewport,'coach',{pushChanges:true},
    app=>verifyDeviceChanges(app,origin));
  for(const method of ['POST','DELETE'])await check('device-account-change-'+method,viewports[1],'coach',{pushChanges:method},
    app=>verifyPushAccountChange(app,origin,method));
  for(const viewport of [viewports[1],viewports[2]])await check('notification-lifecycle-'+viewport.name,viewport,'coach',{notificationFixture:true},async app=>{
    const {page,state}=app;
    const inbox=page.getByTestId('mobile-app-notification-inbox');
    await page.goto(origin+'/app?tab=notifications',{waitUntil:'domcontentloaded'});
    await inbox.waitFor();
    const notice=(title,index)=>({announcement_id:'ann_'+String(index+1).padStart(32,'0'),
      organization_id:'lefteria_fc_academy',group_id:'synthetic-group',group_name:'Synthetic group',
      title,published_at:'2026-12-01T10:00:00Z',seen:false,audience:'both'});
    const waitRead=async(index,offset)=>{
      for(let tries=0;tries<200&&state.inboxReads.length<=index;tries++)await new Promise(resolve=>setTimeout(resolve,25));
      assert.ok(state.inboxReads[index],'Missing isolated inbox read '+index);
      assert.equal(state.inboxReads[index].offset,offset);
    };
    async function reply(index,title,next=null,status=200){
      const response=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/mobile/app/notifications'&&r.headers()['x-fixture-inbox-read']===String(index));
      state.inboxReads[index].resolve({status,body:status===200?{notifications:[notice(title,index)],enabled:true,unread_count:1,next_offset:next}:{code:'synthetic_unavailable'}});
      const result=await response;await result.finished();
      // Allow the browser's actual response handler and Svelte render to settle.
      await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
    }
    await page.evaluate(()=>{
      let visibility='visible',online=true;
      Object.defineProperty(document,'visibilityState',{configurable:true,get:()=>visibility});
      Object.defineProperty(navigator,'onLine',{configurable:true,get:()=>online});
      window.__inboxLifecycle={
        visibility(value){visibility=value;document.dispatchEvent(new Event('visibilitychange'));},
        connection(value){online=value;window.dispatchEvent(new Event(value?'online':'offline'));},
        transition(name){window.dispatchEvent(new PageTransitionEvent(name,{persisted:true}));}
      };
    });
    // The accessible name also includes the team, audience and unread status.
    const text=title=>inbox.getByRole('button',{name:title}).filter({has:page.getByText(title,{exact:true})});
    const rows=inbox.locator('ol.items li');
    await waitRead(0,0);await reply(0,'Synthetic initial',30);await text('Synthetic initial').waitFor();
    await inbox.getByRole('button',{name:'Επόμενη',exact:true}).click();
    await waitRead(1,30);
    // Keep an old second-page request pending while the app goes away.
    const hidden=await page.evaluate(()=>{
      window.__inboxLifecycle.visibility('hidden');
      return document.querySelectorAll('[data-testid="mobile-app-notification-inbox"] ol.items li').length;
    });
    assert.equal(hidden,0);
    await page.evaluate(()=>{window.__inboxLifecycle.visibility('visible');window.dispatchEvent(new Event('focus'));});
    await waitRead(2,0);assert.equal(state.inboxReads.length,3,'Focus must coalesce into the fresh pending read');
    await reply(1,'Synthetic stale page');assert.equal(await rows.count(),0,'Old generation cannot populate the resumed inbox');
    await reply(2,'Synthetic refreshed');await text('Synthetic refreshed').waitFor();
    // pagehide must clear even if visibilityState still reports visible.
    const stored=await page.evaluate(()=>{
      window.__inboxLifecycle.transition('pagehide');
      return document.querySelectorAll('[data-testid="mobile-app-notification-inbox"] ol.items li').length;
    });
    assert.equal(stored,0,'Protected rows must be absent synchronously at pagehide');
    await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
    assert.equal(state.inboxReads.length,3,'Focus before pageshow must not fetch');
    await page.evaluate(()=>{window.__inboxLifecycle.transition('pageshow');window.dispatchEvent(new Event('focus'));});
    await waitRead(3,0);
    // Simulated service denial after a restore requires a real retry.
    await reply(3,'Unused',null,503);
    await inbox.getByRole('alert').waitFor();assert.equal(await rows.count(),0);
    await inbox.getByRole('button',{name:'Δοκίμασε ξανά',exact:true}).click();
    await waitRead(4,0);await reply(4,'Synthetic authorized');await text('Synthetic authorized').waitFor();
    const offline=await page.evaluate(()=>{
      window.__inboxLifecycle.connection(false);
      return document.querySelectorAll('[data-testid="mobile-app-notification-inbox"] ol.items li').length;
    });
    assert.equal(offline,0);
    await inbox.getByRole('alert').getByText(/εκτός σύνδεσης/).waitFor();
    await page.evaluate(()=>{window.__inboxLifecycle.connection(true);window.dispatchEvent(new Event('focus'));});
    await waitRead(5,0);await reply(5,'Synthetic reconnected');await text('Synthetic reconnected').waitFor();
    assert.equal(await rows.count(),1);
    assert.deepEqual(state.inboxReads.map(row=>row.offset),[0,30,0,0,0,0]);
    assert.ok(state.requests.every(row=>row.method==='GET'),'Reading and restoring notification lists must not acknowledge or send anything');
    report.screenshots.push(await capture(app,artifacts,'notification-lifecycle-'+viewport.name,true));
  });

  for(const viewport of [viewports[1],viewports[2]])await check('notification-activity-recovery-'+viewport.name,viewport,'coach',{activityFixture:true},async app=>{
    const {page,state}=app;
    await page.goto(origin+'/app?tab=notifications',{waitUntil:'domcontentloaded'});
    const activity=page.getByTestId('mobile-notification-activity');
    await activity.waitFor();
    const rows=activity.locator('ol li');
    const waitRead=async(index,offset=0,kind='all')=>{
      for(let tries=0;tries<200&&state.activityReads.length<=index;tries++)await new Promise(resolve=>setTimeout(resolve,25));
      assert.ok(state.activityReads[index],'Missing isolated activity read '+index);
      assert.equal(state.activityReads[index].offset,offset);assert.equal(state.activityReads[index].kind,kind);
    };
    async function reply(index,title,next=null,status=200){
      const response=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/mobile/app/notifications/activity'&&r.headers()['x-fixture-activity-read']===String(index));
      const items=Array.from({length:next===null?1:30},(_,i)=>({kind:'announcement',entity_id:'ann_'+(index*100+i+1).toString(16).padStart(32,'0'),
        organization_id:'lefteria_fc_academy',group_id:'synthetic-group',conversation_id:null,
        occurred_at:'2026-12-01T10:00:00Z',title:i===0?title:title+' '+i,group_name:'Synthetic group',channel:null}));
      state.activityReads[index].resolve({status,body:status===200?{items,next_offset:next}:{code:'synthetic_unavailable'}});
      await (await response).finished();
      await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
    }
    await page.evaluate(()=>{
      let visible='visible',online=true;
      Object.defineProperty(document,'visibilityState',{configurable:true,get:()=>visible});
      Object.defineProperty(navigator,'onLine',{configurable:true,get:()=>online});
      window.__activityLifecycle={
        visibility(value){visible=value;document.dispatchEvent(new Event('visibilitychange'));},
        connection(value){online=value;window.dispatchEvent(new Event(value?'online':'offline'));},
        transition(name){window.dispatchEvent(new PageTransitionEvent(name,{persisted:true}));}
      };
    });
    const text=title=>activity.getByText(title,{exact:true});
    await waitRead(0);await reply(0,'Activity initial',30);await text('Activity initial').waitFor();
    const stored=await page.evaluate(()=>{
      window.__activityLifecycle.transition('pagehide');
      return document.querySelectorAll('[data-testid="mobile-notification-activity"] ol li').length;
    });
    assert.equal(stored,0,'Pagehide clears loaded activity synchronously');
    await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
    assert.equal(state.activityReads.length,1);
    await page.evaluate(()=>{window.__activityLifecycle.transition('pageshow');window.dispatchEvent(new Event('focus'));});
    await waitRead(1);assert.equal(state.activityReads.length,2);
    await reply(1,'Activity restored',30);await text('Activity restored').waitFor();
    await activity.getByRole('button',{name:'Επόμενη',exact:true}).click();
    await waitRead(2,30);
    await page.evaluate(()=>{
      window.__activityLifecycle.visibility('hidden');window.__activityLifecycle.transition('pagehide');
      window.__activityLifecycle.visibility('visible');window.dispatchEvent(new Event('focus'));
    });
    assert.equal(state.activityReads.length,3,'Focus before pageshow cannot fetch');
    await page.evaluate(()=>{window.__activityLifecycle.transition('pageshow');window.dispatchEvent(new Event('focus'));});
    await waitRead(3);
    await reply(2,'Activity stale page');assert.equal(await rows.count(),0);
    await reply(3,'Activity fresh');await text('Activity fresh').waitFor();
    const offline=await page.evaluate(()=>{
      window.__activityLifecycle.connection(false);
      return document.querySelectorAll('[data-testid="mobile-notification-activity"] ol li').length;
    });
    assert.equal(offline,0);await activity.getByRole('alert').getByText(/εκτός σύνδεσης/).waitFor();
    await page.evaluate(()=>{window.__activityLifecycle.connection(true);window.dispatchEvent(new Event('focus'));});
    await waitRead(4);
    await page.evaluate(()=>window.__activityLifecycle.connection(false));
    await reply(4,'Activity stale offline');assert.equal(await rows.count(),0);
    await page.evaluate(()=>{window.__activityLifecycle.connection(true);window.dispatchEvent(new Event('focus'));});
    await waitRead(5);
    await reply(5,'Unused',null,503);
    await activity.getByRole('alert').waitFor();assert.equal(await rows.count(),0);
    await activity.getByRole('button',{name:'Ανανέωση ενημερώσεων',exact:true}).click();
    await waitRead(6);await reply(6,'Activity authorized');await text('Activity authorized').waitFor();
    await activity.getByRole('button',{name:'Ανακοινώσεις',exact:true}).click();
    await waitRead(7,0,'announcement');await reply(7,'Activity filtered');await text('Activity filtered').waitFor();
    assert.deepEqual(state.activityReads.map(row=>row.offset),[0,0,30,0,0,0,0,0]);
    assert.ok(state.requests.every(row=>row.method==='GET'),'Activity reads never send a mutation');
    report.screenshots.push(await capture(app,artifacts,'notification-activity-recovery-'+viewport.name,true));
  });
  try {
    report.parentFinanceCap=await verifyParentFinanceCap(browser,origin,path.join(artifacts,'parent-finance-cap'));
    report.checks.push('parent-finance-partial-history-phone-desktop');
  } catch (error) {
    report.failures.push({name:'parent-finance-partial-history',error:error.stack||String(error)});
  }
  await writeFile(path.join(artifacts, 'mobile-navigation-report.json'), JSON.stringify(report, null, 2));
  assert.deepEqual(report.failures, [], 'Mobile navigation acceptance failed; see report');
  return report;
}
