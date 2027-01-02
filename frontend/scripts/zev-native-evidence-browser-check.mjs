import assert from 'node:assert/strict';
import {nativeEvidenceBoard} from '../src/lib/admin/zev-native-evidence.ts';

const endpoint='/api/admin/zev/native-evidence';
const logoutEndpoint='/api/admin/auth/logout',sessionCookieName='__Host-lefteria-admin';
const defaults=['fresh','expired','superseded','local-expiry','read-age','hidden-resume','transport-failure','malformed',
  'switch-success','switch-401','current-401','current-403','owner-isolation','wrong-role','narrow-role'];
const sizes=[{name:'desktop',width:1440,height:1000},{name:'phone',width:390,height:844}];
function origin(value){
  const url=new URL(value);
  assert.ok(['http:','https:'].includes(url.protocol)&&['127.0.0.1','localhost','[::1]'].includes(url.hostname)&&
    !url.username&&!url.password&&!url.search&&!url.hash&&url.pathname==='/','The native evidence audit requires an isolated loopback origin.');
  return url.origin;
}
function credentials(value){
  assert.ok(value&&typeof value.username==='string'&&value.username&&typeof value.password==='string'&&value.password,
    'A real synthetic password-login fixture is required.');
  return value;
}
function apiFailureAllowances(entries=[]){
  assert.ok(Array.isArray(entries),'allowedApiFailures must be an explicit list.');
  const paths=new Set();
  for(const entry of entries){
    assert.ok(entry&&Object.keys(entry).sort().join(',')==='path,reason,statuses'&&
      typeof entry.path==='string'&&/^\/api\/admin\/[A-Za-z0-9][A-Za-z0-9_/-]*$/.test(entry.path)&&
      entry.path!==endpoint&&!entry.path.startsWith('/api/admin/auth/')&&!paths.has(entry.path)&&
      Array.isArray(entry.statuses)&&entry.statuses.length>0&&new Set(entry.statuses).size===entry.statuses.length&&
      entry.statuses.every(status=>[403,404,503].includes(status))&&typeof entry.reason==='string'&&
      entry.reason.trim().length>=12&&entry.reason.length<=240,
      'An unavailable existing-panel API read requires an exact path, permitted statuses and a fixture justification.');
    paths.add(entry.path);
  }
  return entries;
}
export function nativeEvidenceOwnPhotoQuery(query){
  if(query==='')return true;
  if(typeof query!=='string')return false;
  const match=/^\?revision=(0|[1-9][0-9]{0,15})$/.exec(query);
  return !!match&&Number.isSafeInteger(Number(match[1]));
}
/** Test-only accounting: own-photo absence is an explicit authenticated fixture fact, never a general asset allowance. */
export function nativeEvidenceHttpFailureReason(failure,allowances=[]){
  apiFailureAllowances(allowances);
  if(failure.forwarding_failure||!failure.same_origin||failure.method!=='GET')return null;
  if(failure.path==='/api/admin/auth/profile/photo'&&failure.resource_type==='image'&&failure.status===404&&
    failure.fixture_own_photo_absent===true&&failure.authenticated_request===true&&
    (!failure.has_query||failure.own_photo_revision_query===true))
    return 'actual_authenticated_own_photo_absent_in_fixture';
  if(!['fetch','xhr'].includes(failure.resource_type))return null;
  if(failure.path===endpoint){
    if(failure.intentional_status===failure.status&&[401,403,503].includes(failure.status))return 'deliberate_native_negative_fault';
    return failure.expected_role_denial&&failure.status===403?'actual_wrong_role_denial':null;
  }
  if(failure.path==='/api/admin/auth/me'&&failure.status===401&&failure.anonymous_auth_read)
    return 'actual_anonymous_session_read';
  const allowed=allowances.find(entry=>entry.path===failure.path&&entry.statuses.includes(failure.status));
  return allowed?'isolated_existing_panel: '+allowed.reason:null;
}
export function nativeEvidenceRequestFailureReason(request,error,expectedRefusals,cancellations,completedLogouts){
  if(error!=='net::ERR_ABORTED')return null;
  const refusal=expectedRefusals.get(request);
  if(refusal)return 'completed_expected_http_refusal: '+refusal.status+' '+refusal.reason;
  const logout=completedLogouts?.get(request);
  if(logout?.same_origin===true&&logout.path===logoutEndpoint&&logout.has_query===false&&logout.method==='POST'&&
    logout.resource_type==='fetch'&&logout.browser_status===204&&logout.upstream_status===204&&logout.upstream_body_bytes===0&&
    logout.old_session_status_before===200&&logout.old_session_owner_matches===true&&logout.cookie_removed===true&&
    logout.old_session_status_after===401)return 'completed_logout_empty_body_cancellation';
  return cancellations.get(request)??null;
}
export function nativeEvidenceDashboardDataQuery(query){
  return typeof query==='string'&&/^\?x-sveltekit-invalidated=[01]{3}$/.test(query);
}
export function nativeEvidenceAbandonedDashboardRead(request){
  return request.same_origin===true&&request.method==='GET'&&request.resource_type==='fetch'&&
    request.path==='/admin/__data.json'&&request.dashboard_data_query===true;
}
export function nativeEvidenceNavigationReadAllowed(request,allowances,activeOnSamePage){
  apiFailureAllowances(allowances);
  return activeOnSamePage===true&&request.same_origin===true&&request.method==='GET'&&
    ['fetch','xhr'].includes(request.resource_type)&&
    (allowances.some(entry=>entry.path===request.path)||nativeEvidenceAbandonedDashboardRead(request));
}
export async function nativeEvidencePhase(label,run,timeoutMs=15000){
  assert.ok(typeof label==='string'&&label&&typeof run==='function'&&Number.isSafeInteger(timeoutMs)&&
    timeoutMs>0&&timeoutMs<=15000,'A browser phase requires a named bounded deadline.');
  let timer;
  try{
    return await Promise.race([Promise.resolve().then(run),new Promise((_,reject)=>{
      timer=setTimeout(()=>reject(new Error('Timed out after '+timeoutMs+'ms.')),timeoutMs);
    })]);
  }catch(error){throw new Error(label+': '+String(error?.message??error));}
  finally{clearTimeout(timer);}
}
async function signIn(page,base,account,zevHome){
  credentials(account);
  // After real logout the app is already navigating to its login form. Reuse
  // that route instead of interrupting it with a redundant document reload.
  if(page.url()!==base+'/admin/login')await page.goto(base+'/admin/login');
  await page.getByTestId('admin-login-username').fill(account.username);
  await page.getByTestId('admin-login-password').fill(account.password);
  const response=page.waitForResponse(reply=>new URL(reply.url()).pathname==='/api/admin/auth/login'&&reply.request().method()==='POST');
  const dashboard=page.waitForResponse(reply=>{
    const url=new URL(reply.url()),request=reply.request();
    return url.origin===base&&url.pathname==='/admin/__data.json'&&nativeEvidenceDashboardDataQuery(url.search)&&
      request.method()==='GET'&&request.resourceType()==='fetch';
  });
  // Keep the rejection handled if the real password check itself fails first.
  dashboard.catch(()=>{});
  await page.getByTestId('admin-login-submit').click();
  assert.equal((await response).status(),200,'The fixture must complete the real password check; SMS is not bypassed.');
  const loaded=await dashboard;
  assert.equal(loaded.status(),200,'Login must load the actual dashboard route data.');
  assert.equal(await nativeEvidencePhase('sign-in dashboard response body',()=>loaded.finished()),null,
    'The actual login dashboard data response must finish before the next navigation.');
  // SvelteKit can update the URL before the role-specific home has rendered.
  await page.waitForURL(url=>url.pathname==='/admin');
  await page.getByTestId(zevHome?'admin-zev-home':'admin-dashboard-heading').waitFor();
  assert.equal(await page.getByTestId(zevHome?'admin-dashboard-heading':'zev-voice-panel').count(),0);
  await settled(page,'sign-in dashboard render settlement');
}
async function settled(page,label='native panel render settlement'){
  await nativeEvidencePhase(label,()=>page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)))));
}
async function readCookieSession(context,apiBase,cookie,owner){
  let response;
  try{
    // Explicit Cookie overrides the jar: the post-logout read must test this
    // identical old credential, rather than merely an anonymous empty jar.
    response=await context.request.get(apiBase+'/api/admin/auth/me',{
      headers:{Cookie:cookie.name+'='+cookie.value},timeout:15000,maxRedirects:0});
    const status=response.status();
    if(status!==200||!owner)return {status,owner_matches:false};
    const session=await response.json();
    return {status,owner_matches:session?.user?.username===owner.username&&(!owner.id||session?.user?.id===owner.id)};
  }catch{throw new Error('Actual session-cookie probe failed; credential-bearing diagnostics omitted.');}
  finally{await response?.dispose().catch(()=>{});}
}

/**
 * Run inside the existing isolated Playwright/Vite audit. Positive native
 * reports and all auth responses come from the real API. No successful report
 * or session is manufactured here. Negative-only HTTP faults and delayed
 * continuations exercise lifecycle boundaries after a real authenticated read.
 *
 * options.fixture is the private host handshake: base_url, owner_a, owner_b,
 * wrong_role and narrow (each account has username/password and optionally id).
 * prepareFixture(viewport,scenario) supplies/overlays reportId and optional
 * expected {candidate_commit_sha,artifact_sha256,source_path,repaired_path}.
 * It prepares actual fresh/expired/superseded DB rows before their scenarios.
 * The callback, SQL seeding and host startup belong to the isolated API fixture.
 * onScenarioComplete({page,panel,viewport,scenario,result}) may inspect or capture
 * the actual mounted panel before context cleanup. No screenshots are saved by default.
 * allowedApiFailures is an explicit [{path,statuses,reason}] list for unrelated
 * existing-panel GET403/404/503 reads in the minimal host. It cannot cover auth,
 * native evidence, assets, arbitrary origins or transport failures.
 * fixtureOwnPhotoAbsent:true declares that all synthetic accounts have no own
 * photo. Only a real authenticated image GET to /api/admin/auth/profile/photo
 * returning404, with no query or its exact ?revision=<nonnegative safe integer>
 * cache-buster, is then the expected initials fallback.
 */
export async function verifyZevNativeEvidence(browser,base,options){
  base=origin(base);
  assert.ok(options&&typeof options==='object','The real API fixture is required.');
  const scenarios=options.scenarios??defaults,viewports=options.viewports??sizes,results=[];
  const allowances=apiFailureAllowances(options.allowedApiFailures);
  assert.ok(options.fixtureOwnPhotoAbsent===undefined||typeof options.fixtureOwnPhotoAbsent==='boolean');
  assert.ok(scenarios.length&&scenarios.every(scenario=>defaults.includes(scenario)),'Unknown native evidence audit scenario.');
  for(const viewport of viewports)for(const scenario of scenarios){
    const prepared=options.prepareFixture?await options.prepareFixture(viewport,scenario):{};
    const fixture={...options.fixture,...prepared};
    const apiBase=origin(options.apiBase??fixture.base_url??base);
    const reportId=fixture.reportId??fixture.report_id;
    assert.match(reportId??'',/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/,'An actual signed report identifier is required.');
    const owner=credentials(fixture.owner_a),other=credentials(fixture.owner_b);
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-CY',reducedMotion:'reduce'});
    const pageErrors=[],consoleErrors=[],resourceConsole=[],unexpectedWrites=[],routeErrors=[],realReads=[],faults=[],authReads=[],http=[],
      httpFailures=[],requestFailures=[],logoutConfirmations=[],credentialRedactions=[];
    const intentionalFaults=new WeakMap(),anonymousReads=new WeakSet(),authenticatedReads=new WeakSet(),cancellations=new WeakMap(),
      inflight=new Set(),forwardingFailures=new WeakSet(),expectedRefusals=new WeakMap(),upstreamLogouts=new WeakMap(),
      completedLogouts=new WeakMap(),failedRequests=new WeakMap();
    const safeMessage=error=>[...credentialRedactions,...[fixture.owner_a,fixture.owner_b,fixture.wrong_role,fixture.narrow].map(account=>account?.password)]
      .reduce((message,secret)=>typeof secret==='string'&&secret?
        message.replaceAll(secret,'[redacted]'):message,String(error?.message??error));
    let authenticated=false,navigationReadWindow=null,auditFailure=null;
    const describe=request=>{const url=new URL(request.url());return {path:url.pathname,origin:url.origin,
      same_origin:url.origin===base,has_query:url.search.length>0,
      own_photo_revision_query:url.pathname==='/api/admin/auth/profile/photo'&&nativeEvidenceOwnPhotoQuery(url.search),
      dashboard_data_query:url.pathname==='/admin/__data.json'&&nativeEvidenceDashboardDataQuery(url.search),
      method:request.method(),resource_type:request.resourceType()};};
    const markApiCancellations=(reason,includeDashboardData=false)=>{
      for(const request of inflight)if(request.method()==='GET'&&new URL(request.url()).pathname.startsWith('/api/')||
        includeDashboardData&&nativeEvidenceAbandonedDashboardRead(describe(request)))cancellations.set(request,reason);
    };
    const attach=page=>{
      page.on('pageerror',error=>pageErrors.push(error.message));
      page.on('crash',()=>pageErrors.push('Chromium page crashed'));
      page.on('console',message=>{
        if(message.type()!=='error')return;
        if(message.text().startsWith('Failed to load resource:')){
          const location=message.location();let url=null;
          try{url=new URL(location.url);}catch{}
          resourceConsole.push({path:url?.pathname??null,origin:url?.origin??null,text:message.text()});
        }else consoleErrors.push(message.text());
      });
    };
    context.on('page',attach);
    context.on('request',request=>{
      inflight.add(request);
      if(authenticated)authenticatedReads.add(request);
      if(!authenticated&&request.method()==='GET'&&new URL(request.url()).pathname==='/api/admin/auth/me')anonymousReads.add(request);
      let samePage=false;
      try{samePage=navigationReadWindow!==null&&request.frame().page()===navigationReadWindow;}catch{}
      if(nativeEvidenceNavigationReadAllowed(describe(request),allowances,samePage))
        cancellations.set(request,'deliberate_navigation_existing_panel_read');
    });
    context.on('requestfinished',request=>inflight.delete(request));
    context.on('requestfailed',request=>{
      inflight.delete(request);const error=request.failure()?.errorText??'unknown_request_failure';
      const failure={...describe(request),error,
        expected_reason:nativeEvidenceRequestFailureReason(request,error,expectedRefusals,cancellations,completedLogouts)};
      failedRequests.set(failure,request);requestFailures.push(failure);
    });
    context.on('response',response=>{
      const request=response.request(),path=new URL(response.url()).pathname,status=response.status();
      if(path==='/api/admin/auth/login'&&status===200)authenticated=true;
      if(path==='/api/admin/auth/me'&&status===200)authenticated=true;
      if(path==='/api/admin/auth/logout'&&[200,204].includes(status))authenticated=false;
      if(status<400)return;
      const failure={...describe(request),status,intentional_status:intentionalFaults.get(request),
        anonymous_auth_read:anonymousReads.has(request),expected_role_denial:scenario==='wrong-role'||scenario==='narrow-role',
        forwarding_failure:forwardingFailures.has(request),authenticated_request:authenticatedReads.has(request),
        fixture_own_photo_absent:options.fixtureOwnPhotoAbsent===true};
      const reason=nativeEvidenceHttpFailureReason(failure,allowances);
      if(reason)expectedRefusals.set(request,{status,reason});
      httpFailures.push({...failure,expected_reason:reason});
    });
    const failureDetails=()=>({http:httpFailures.filter(failure=>!failure.expected_reason),
      requests:requestFailures.filter(failure=>!failure.expected_reason),page_errors:pageErrors,console_errors:consoleErrors,
      resource_console:resourceConsole.filter(message=>!httpFailures.some(failure=>failure.expected_reason&&failure.path===message.path&&
        failure.origin===message.origin&&message.text.includes(String(failure.status)))&&
        !requestFailures.some(failure=>failure.expected_reason&&failure.path===message.path&&failure.origin===message.origin))});
    try{
      const page=await context.newPage();page.setDefaultTimeout(15000);
      let mode='real',lastRealBoard=null;
      await context.addInitScript(()=>{
        Object.defineProperty(window,'SpeechRecognition',{configurable:true,value:undefined});
        Object.defineProperty(window,'webkitSpeechRecognition',{configurable:true,value:undefined});
        let hidden=false;
        Object.defineProperty(document,'hidden',{configurable:true,get:()=>hidden});
        window.__nativeVisibility=value=>{hidden=value;document.dispatchEvent(new Event('visibilitychange'));};
        window.__nativeHoldNext=false;window.__nativeHoldAll=false;window.__nativeHeld=[];
        const original=window.fetch;
        window.fetch=async(...args)=>{
          const input=args[0],pathname=new URL(typeof input==='string'?input:input.url,location.origin).pathname;
          const response=await original(...args);
          if(pathname!=='/api/admin/zev/native-evidence'||(!window.__nativeHoldNext&&!window.__nativeHoldAll))return response;
          window.__nativeHoldNext=false;
          const bytes=await response.arrayBuffer();
          // Deliberately delay a received response. A queued continuation can
          // still run after its AbortController was cancelled by the product.
          await new Promise(resolve=>window.__nativeHeld.push(resolve));
          return new Response(bytes,{status:response.status,headers:response.headers});
        };
      });
      if(scenario==='local-expiry'||scenario==='read-age')await page.clock.install();
      await context.route(base+'/api/**',async route=>{
        const request=route.request(),url=new URL(request.url()),method=request.method();
        try{
          if(method!=='GET'&&!['/api/admin/auth/login','/api/admin/auth/logout'].includes(url.pathname)){
            unexpectedWrites.push(method+' '+url.pathname);
            return await route.fulfill({status:503,json:{code:'isolated_unexpected_write'}});
          }
          if(url.pathname===endpoint&&/^error-/.test(mode)){
            const status=Number(mode.slice(6));faults.push(status);
            intentionalFaults.set(request,status);
            if(status===401)markApiCancellations('deliberate_current_session_denial');
            return await route.fulfill({status,json:{code:'isolated_negative_fault'}});
          }
          const response=await route.fetch({url:apiBase+url.pathname+url.search,timeout:15000,maxRedirects:0});
          http.push({path:url.pathname,method,status:response.status()});
          if(url.origin===base&&url.pathname===logoutEndpoint&&!url.search&&method==='POST')
            upstreamLogouts.set(request,{upstream_status:response.status(),upstream_body_bytes:(await response.body()).length});
          if(url.pathname==='/api/admin/auth/me'&&response.status()===200){
            const session=await response.json();authReads.push(session.user?.id);
          }
          if(url.pathname===endpoint){
            const data=await response.json();realReads.push({status:response.status(),data});
            if(response.status()===200)lastRealBoard=data;
            if(mode==='malformed'){
              assert.equal(response.status(),200,'Malformed negative fixture must begin with the real successful API read.');
              faults.push('scope-escalation');
              const invalid=structuredClone(data);
              assert.ok(invalid.reports?.length,'A real report is required for the negative scope mutation.');
              invalid.reports[0].report.release_authorized=true;
              return await route.fulfill({response,json:invalid});
            }
          }
          await route.fulfill({response});
        }catch(error){
          forwardingFailures.add(request);
          if(!(cancellations.has(request)&&request.failure()?.errorText==='net::ERR_ABORTED'))
            routeErrors.push({path:url.pathname,error:safeMessage(error).split('\n')[0]});
          await route.fulfill({status:503,json:{code:'isolated_forwarding_failed'}}).catch(()=>{});
        }
      });
      const panel=page.getByTestId('zev-native-evidence');
      const row=()=>panel.locator('[data-report-id="'+reportId+'"]');
      const readButton=()=>panel.getByRole('button',{name:'Ανανέωση αποδεικτικών',exact:true});
      const release=()=>nativeEvidencePhase('release delayed native continuation',
        ()=>page.evaluate(()=>window.__nativeHeld.splice(0).forEach(resolve=>resolve())));
      const hold=async()=>{
        await page.evaluate(()=>{window.__nativeHoldNext=true;});
        await readButton().click();
        await page.waitForFunction(()=>window.__nativeHeld.length===1);
      };
      const getActual=()=>{
        const parsed=nativeEvidenceBoard(lastRealBoard,Date.now());
        assert.ok(parsed?.configured,'The real API must return a configured, valid board.');
        const actual=parsed.reports.find(entry=>entry.report.report_id===reportId);
        assert.ok(actual,'The expected actual report must be present in the owner response.');
        for(const [key,value] of Object.entries(fixture.expected??{}))assert.equal(actual.report[key],value,'Actual fixture identity '+key);
        return actual;
      };
      const roleCase=scenario==='wrong-role'||scenario==='narrow-role';
      await signIn(page,base,roleCase?credentials(scenario==='wrong-role'?fixture.wrong_role:fixture.narrow):
        scenario==='owner-isolation'?other:owner,!roleCase);
      markApiCancellations('deliberate_navigation_to_zev',true);
      // The old dashboard may dispatch another optional read while navigation
      // is already starting. Bound attribution to this same-page goto and only
      // declared unrelated-panel paths or its exact3-node SvelteKit data route,
      // never newly started native/auth/assets or other data routes.
      navigationReadWindow=page;
      try{await page.goto(base+'/admin/zev#zev-native-evidence-title');}finally{navigationReadWindow=null;}
      if(!roleCase){
        await page.locator('#zev-technical[open]').waitFor();
        assert.equal(await page.locator('#zev-operations[open], #zev-knowledge[open]').count(),0);
      }
      if(roleCase){
        await page.getByRole('heading',{name:'Δεν έχεις πρόσβαση στο ZÆVROX',exact:true}).waitFor();
        assert.equal(await panel.count(),0);
        const status=await page.evaluate(async path=>(await fetch(path,{credentials:'same-origin',cache:'no-store'})).status,endpoint);
        assert.equal(status,403,'The real API must deny the role independently of the page guard.');
      }else if(scenario==='owner-isolation'){
        await panel.waitFor();
        await page.waitForFunction(()=>document.querySelector('[data-testid="zev-native-evidence"]')?.getAttribute('aria-busy')==='false');
        assert.ok(realReads.some(reply=>reply.status===200));
        assert.ok(nativeEvidenceBoard(lastRealBoard,Date.now()));
        assert.ok(!lastRealBoard.reports.some(entry=>entry.report.report_id===reportId),'Owner B must not receive owner A report bytes.');
        assert.equal(await row().count(),0);
      }else{
        await panel.waitFor();await row().waitFor();
        let actual=getActual();const expected=scenario==='expired'||scenario==='superseded'?scenario:'fresh';
        assert.equal(actual.status,expected,'The real server projection must establish the scenario.');
        assert.equal(await row().getAttribute('data-evidence-status'),expected);
        if(scenario==='fresh'){
          const summary=row().locator('summary');await summary.focus();await summary.press('Enter');
          assert.notEqual(await row().getAttribute('open'),null,'Enter must open the real report details.');
          const before=realReads.length;
          const refreshed=page.waitForResponse(reply=>new URL(reply.url()).pathname===endpoint&&reply.status()===200);
          await readButton().focus();await readButton().press('Enter');await refreshed;
          await page.waitForFunction(()=>document.querySelector('[data-testid="zev-native-evidence"]')?.getAttribute('aria-busy')==='false');
          assert.ok(realReads.length>before,'Keyboard refresh must perform another actual API read.');
          actual=getActual();assert.equal(actual.status,'fresh');
          assert.equal(await row().getAttribute('data-evidence-status'),'fresh');
        }else await row().locator('summary').click();
        const text=await row().innerText();
        for(const value of [actual.report.source_path,actual.report.contract_path,actual.report.repaired_path,
          actual.report.candidate_commit_sha,actual.report.artifact_sha256])assert.ok(text.includes(value),'The actual identity must be visible.');
        assert.ok(text.includes('Συμβόλαιο πηγαίου κώδικα')&&text.includes('Προέλευση native αρχείου'));
        assert.deepEqual(await panel.getByRole('button').allTextContents(),['Ανανέωση αποδεικτικών']);
        assert.equal(await panel.locator('form,input,select,a').count(),0,'The panel must not expose execution, import or release controls.');
        if(scenario==='local-expiry'||scenario==='read-age'){
          await page.evaluate(()=>{window.__nativeHoldAll=true;});
          if(scenario==='local-expiry'){
            const elapsed=Math.max(1,Date.parse(actual.report.valid_until)-(await page.evaluate(()=>Date.now()))+20);
            await page.clock.fastForward(elapsed);
            await page.waitForFunction(id=>document.querySelector('[data-report-id="'+id+'"]')?.getAttribute('data-evidence-status')==='expired',reportId);
          }else{
            assert.ok(Date.parse(actual.report.valid_until)-Date.parse(lastRealBoard.read_at)>65000,
              'Read-age fixture needs more than65seconds of underlying evidence validity.');
            await page.clock.fastForward(60020);
            await page.waitForFunction(id=>document.querySelector('[data-report-id="'+id+'"]')?.getAttribute('data-evidence-status')==='unconfirmed',reportId);
          }
          const remaining=await panel.locator('[data-evidence-status="fresh"]').count();
          assert.equal(await panel.getByTestId('zev-native-fresh-count').textContent(),String(remaining));
          if(scenario==='read-age')assert.equal(remaining,0);
          else assert.equal(await row().locator('summary strong.current').count(),0,
            'The expired target cannot retain its current-success indicator, even if another report is still fresh.');
        }else if(scenario==='hidden-resume'){
          markApiCancellations('deliberate_hidden_lifecycle');
          await page.evaluate(()=>window.__nativeVisibility(true));assert.equal(await row().count(),0);
          await page.evaluate(()=>{window.__nativeHoldNext=true;window.__nativeVisibility(false);});
          await page.waitForFunction(()=>window.__nativeHeld.length===1);
          assert.equal(await row().count(),0,'Resume must await a new authenticated read.');
          await release();await row().waitFor();
          assert.equal(await row().getAttribute('data-evidence-status'),'fresh');
        }else if(scenario==='transport-failure'||scenario==='malformed'){
          mode=scenario==='malformed'?'malformed':'error-503';await readButton().click();
          await panel.getByRole('alert').waitFor();assert.equal(await row().count(),0);
          assert.match(await panel.getByRole('alert').innerText(),/Δεν επιβεβαιώθηκαν/);
        }else if(scenario==='switch-success'||scenario==='switch-401'){
          mode=scenario==='switch-401'?'error-401':'real';await hold();mode='real';
          const switcher=await context.newPage();switcher.setDefaultTimeout(15000);
          await nativeEvidencePhase('session switch focus secondary tab',()=>switcher.bringToFront());
          await switcher.goto(base+'/admin');
          const profileMenu=switcher.getByTestId('admin-profile-menu');await profileMenu.waitFor();
          if(await profileMenu.getAttribute('open')===null)await switcher.getByTestId('admin-profile-menu-toggle').click();
          const oldCookies=(await context.cookies(base)).filter(cookie=>cookie.name===sessionCookieName);
          assert.equal(oldCookies.length,1,'The actual owner A browser session cookie must exist before logout.');
          const oldCookie=oldCookies[0];credentialRedactions.push(oldCookie.value);
          assert.ok(oldCookie.value&&oldCookie.secure&&oldCookie.httpOnly&&oldCookie.path==='/',
            'The original session must use the actual protected host cookie.');
          const before=await nativeEvidencePhase('session switch verify original cookie',()=>readCookieSession(context,apiBase,oldCookie,owner));
          assert.equal(before.status,200,'The exact original session cookie must authenticate immediately before logout.');
          assert.equal(before.owner_matches,true,'The exact original session cookie must belong to owner A.');
          markApiCancellations('deliberate_owner_session_change');
          const logout=switcher.waitForResponse(reply=>{
            const url=new URL(reply.url()),request=reply.request();
            return url.origin===base&&url.pathname===logoutEndpoint&&!url.search&&
              request.method()==='POST'&&request.resourceType()==='fetch';
          });
          const loginRoute=switcher.waitForResponse(reply=>{
            const url=new URL(reply.url()),request=reply.request();
            return url.origin===base&&url.pathname==='/admin/login/__data.json'&&nativeEvidenceDashboardDataQuery(url.search)&&
              request.method()==='GET'&&request.resourceType()==='fetch';
          });
          logout.catch(()=>{});
          loginRoute.catch(()=>{});
          await switcher.getByTestId('admin-logout').click();
          const loggedOut=await nativeEvidencePhase('session switch logout response',()=>logout);
          assert.equal(loggedOut.status(),204,'The actual logout UI must complete a successful server logout.');
          const logoutRequest=loggedOut.request(),upstream=upstreamLogouts.get(logoutRequest);
          assert.equal(upstream?.upstream_status,204,'The same UI request must have received an actual upstream logout204.');
          assert.equal(upstream?.upstream_body_bytes,0,'The actual upstream logout response must have an empty body.');
          const cookieRemoved=!(await context.cookies(base)).some(cookie=>cookie.name===sessionCookieName);
          assert.equal(cookieRemoved,true,'Actual logout must remove the protected browser session cookie.');
          const after=await nativeEvidencePhase('session switch verify revoked cookie',()=>readCookieSession(context,apiBase,oldCookie));
          assert.equal(after.status,401,'The identical old cookie must be rejected by the real server after logout.');
          // This Chromium reports an unread204 body as ERR_ABORTED even on a
          // direct HTTP request. Preserve product behavior; classify only this
          // exact Request after actual active-session, logout, and revocation
          // proofs. No status-only, path-wide, or other auth cancellation rule.
          const confirmation={...describe(logoutRequest),browser_status:loggedOut.status(),...upstream,
            old_session_status_before:before.status,old_session_owner_matches:before.owner_matches,cookie_removed:cookieRemoved,
            old_session_status_after:after.status};
          completedLogouts.set(logoutRequest,confirmation);
          for(const failure of requestFailures)if(failedRequests.get(failure)===logoutRequest)
            failure.expected_reason=nativeEvidenceRequestFailureReason(logoutRequest,failure.error,expectedRefusals,cancellations,completedLogouts);
          logoutConfirmations.push({...confirmation,request_identity_bound:true});
          // Anonymous state starts the real login-route navigation. Its form
          // can appear after the first streamed chunk; finish that response
          // before B's successful login initiates the next dashboard navigation.
          const loginData=await nativeEvidencePhase('session switch login route response',()=>loginRoute);
          assert.equal(loginData.status(),200,'Logout must load the actual login route data.');
          assert.equal(await nativeEvidencePhase('session switch login route response body',()=>loginData.finished()),null,
            'The actual login route data must finish before owner B signs in.');
          await switcher.waitForURL(url=>url.pathname==='/admin/login');
          await switcher.getByTestId('admin-login-username').waitFor();
          await settled(switcher,'session switch login form render settlement');
          await signIn(switcher,base,other,true);
          const me=page.waitForResponse(async reply=>new URL(reply.url()).pathname==='/api/admin/auth/me'&&reply.status()===200&&
            (await reply.json()).user?.username===other.username);
          markApiCancellations('deliberate_owner_session_change');
          await nativeEvidencePhase('session switch close secondary tab',()=>switcher.close());
          await nativeEvidencePhase('session switch focus original tab',()=>page.bringToFront());
          await nativeEvidencePhase('session switch request current session',()=>page.evaluate(()=>window.dispatchEvent(new Event('focus'))));
          const current=(await (await me).json()).user;
          if(other.id)assert.equal(current.id,other.id,'The actual server session must switch to B.');
          await page.waitForFunction(id=>!document.querySelector('[data-report-id="'+id+'"]'),reportId);
          await release();await settled(page,'session switch late-continuation render settlement');
          assert.equal(new URL(page.url()).pathname,'/admin/zev/settings','A late A denial must not log B out.');
          assert.equal(await row().count(),0,'A late A success must not render in B session.');
          await panel.waitFor();
        }else if(scenario==='current-401'){
          mode='error-401';await readButton().click();await page.waitForURL(url=>url.pathname==='/admin/login');
          assert.equal(await row().count(),0);
        }else if(scenario==='current-403'){
          mode='error-403';await readButton().click();
          await panel.getByRole('alert').waitFor();assert.equal(await row().count(),0);
          await page.waitForFunction(()=>document.querySelector('[data-testid="zev-native-evidence"]')?.getAttribute('aria-busy')==='false');
        }
      }
      if(await panel.count()){
        const metrics=await panel.evaluate(element=>({width:element.getBoundingClientRect().width,
          right:element.getBoundingClientRect().right,scroll:element.scrollWidth,client:element.clientWidth,viewport:innerWidth}));
        assert.ok(metrics.width>0&&metrics.right<=metrics.viewport+1&&metrics.scroll<=metrics.client+1,
          'The native evidence panel must fit the viewport without horizontal overflow.');
      }
      assert.deepEqual(unexpectedWrites,[]);assert.deepEqual(routeErrors,[]);
      assert.deepEqual(pageErrors,[]);assert.deepEqual(consoleErrors,[]);
      const failures=failureDetails();
      assert.deepEqual(failures.http,[],'Unexpected HTTP failures (including assets and positive native evidence).');
      assert.deepEqual(failures.requests,[],'Unexpected request/asset transport failures.');
      assert.deepEqual(failures.resource_console,[],'Unattributed or unexpected resource-loading console errors.');
      const result={viewport:viewport.name,scenario,path:new URL(page.url()).pathname,status:'passed',
        real_evidence_reads:realReads.map(reply=>reply.status),negative_faults:faults,auth_reads:authReads.length,
        expected_resource_errors:resourceConsole.length,expected_http_failures:httpFailures,
        expected_request_cancellations:requestFailures,unexpected_http_failures:0,unexpected_request_failures:0,
        logout_confirmations:logoutConfirmations,
        api_http_statuses:[...new Set(http.map(reply=>reply.status))].sort(),
        ...(scenario==='fresh'?{keyboard_controls_verified:true,report_id:reportId,candidate_commit_sha:getActual().report.candidate_commit_sha,
          artifact_sha256:getActual().report.artifact_sha256}:{}),page_errors:0,console_errors:0,unexpected_writes:0};
      results.push(result);
      if(options.onScenarioComplete)await options.onScenarioComplete({page,panel,viewport,scenario,result});
    }catch(error){
      auditFailure=new Error(viewport.name+'/'+scenario+': '+safeMessage(error)+'\nBrowser failure evidence: '+JSON.stringify(failureDetails()));
      throw auditFailure;
    }finally{
      try{await nativeEvidencePhase('browser context cleanup',()=>context.close(),5000);}
      catch(error){if(auditFailure)auditFailure.message+='\nCleanup: '+safeMessage(error);else throw error;}
    }
  }
  return results;
}
