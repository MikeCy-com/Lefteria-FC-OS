import { useFanComponentFixture, openFanComponentHome, fanMix, emptySocialRead } from './ui-fan-component-fixture.mjs';
/**
 * Actual /app routes and actual mobile auth controller, exercised with isolated
 * loopback-only mocked GET /api/mobile/auth/me. Unlike disconnected component
 * snapshots, hydration/bootstrap/route/navigation here are real. Unlike staging
 * authentication, identities, grants and API responses are synthetic: never
 * describe this as real credential or end-to-end backend verification.
 */
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {mkdir,writeFile} from 'node:fs/promises';
import {createServer} from 'node:net';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';
import {assertClubTypefaces} from './club-typeface-browser-check.mjs';
import {clickRecordAction} from './record-actions-browser-helpers.mjs';
import {clubPrimaryTabs,clubTab,allowedTabs,menuTabs,ROLE_NAMES,tabNameFor} from '../src/lib/mobile/navigation.ts';
import {verifyCoachTrainingClock} from './ui-mobile-training-clock-check.mjs';
import {verifyRotationClock} from './ui-mobile-rotation-clock-check.mjs';
import {verifyPostmatchReport} from './ui-mobile-postmatch-report-check.mjs';
import {verifyChatHistory} from './ui-mobile-chat-history-check.mjs';
import {verifyOfficialReels} from './ui-fan-reels-check.mjs';
import {verifyFanPredictions} from './ui-fan-predictions-check.mjs';
import {verifyFanSocial} from './ui-fan-social-check.mjs';
import {verifyFanAdvertising} from './ui-fan-advertising-check.mjs';
import {verifyFanSubscriptions} from './ui-mobile-fan-subscription-check.mjs';
import {verifyMobileFanWorker} from './ui-mobile-fan-worker-check.mjs';
import {verifyGuardianLearningSummary} from './ui-mobile-guardian-learning-check.mjs';
import {verifyMobilePushQuietHours} from './ui-mobile-push-quiet-hours-check.mjs';
import {verifyPlayerCommunication} from './player-communication-browser-check.mjs';
import {verifyPlayerTeam} from './player-team-browser-check.mjs';
import {verifyPlayerSchool3d} from './player-school-3d-browser-check.mjs';
import {mountStudioReference,verifyStudioFocus} from './playerx-studio-focus-browser-check.mjs';
import {verifyFootballIqCoaching} from './football-iq-coach-browser-check.mjs';

const frontend=fileURLToPath(new URL('../',import.meta.url));
const artifacts=process.env.LEFTERIA_UI_ARTIFACTS;
assert.ok(artifacts,'An isolated screenshot artifact directory is required');
const roles=['parent','player','coach','fan','management'];
const viewports=[
  {name:'phone',width:390,height:844},
  {name:'desktop',width:1440,height:900}
];
const roleTab={parent:'children',player:'hub',coach:'squad',fan:'matches',management:'teams'};
async function assertNoRoleSwitch(page) {
  assert.equal(await page.locator('[data-testid="role-switcher"],[data-testid^="switch-role-"],[data-testid^="profile-switch-role-"]').count(),0);
  assert.equal(await page.getByRole('button',{name:/Ο ρόλος μου|Αλλαγή ρόλου/,includeHidden:true}).count(),0);
}
async function openClubDirectory(page) {
  await page.getByTestId('mobile-profile').click();
  await page.waitForURL(url=>url.searchParams.get('tab')==='profile');
  await page.getByRole('main').getByRole('button',{name:'Ενότητες συλλόγου',exact:true}).click();
}
const results=[],failures=[];
let server,browser,studioReference,logs='';
try {
  await mkdir(artifacts,{recursive:true});
  if(process.argv.includes('--player-school-3d-only')||
    (!process.argv.some(arg=>arg.endsWith('-only'))&&!process.argv.includes('--skip-player-school-3d')))
    studioReference=await mountStudioReference();
  const portProbe=createServer();
  portProbe.listen(0,'127.0.0.1');
  await once(portProbe,'listening');
  const port=portProbe.address().port;
  await new Promise((resolve,reject)=>portProbe.close(error=>error?reject(error):resolve()));
  const origin='http://127.0.0.1:'+port;
  server=spawn(process.execPath,
    ['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
      cwd:frontend,stdio:['ignore','pipe','pipe'],windowsHide:true,
      env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:1',HOST:'127.0.0.1'}
    });
  server.on('error',error=>{logs+=String(error);});
  for(const stream of [server.stdout,server.stderr])
    stream.on('data',chunk=>{logs=(logs+chunk.toString()).slice(-6000);});
  let ready=false;
  const startupDeadline=Date.now()+120_000;
  while(Date.now()<startupDeadline){
    assert.equal(server.exitCode,null,'Isolated Vite server stopped: '+logs);
    try{
      // The first SSR response can require a cold Svelte compilation.
      const r=await fetch(origin+'/app?tab=home',{signal:AbortSignal.timeout(60_000)});
      if(r.ok){ready=true;break;}
    }catch{}
    await delay(250);
  }
  assert.ok(ready,'Isolated app routes did not start: '+logs);
  browser=await chromium.launch({headless:true,args:['--enable-unsafe-swiftshader','--use-angle=swiftshader',...(process.argv.includes('--fan-social-only')?['--use-fake-device-for-media-stream','--use-fake-ui-for-media-stream']:[])],
    ...(process.env.LEFTERIA_UI_BROWSER_EXECUTABLE
      ? {executablePath:process.env.LEFTERIA_UI_BROWSER_EXECUTABLE} : {})});
  const school3d=async()=>{
    try{
      if(studioReference){
        await verifyStudioFocus(browser,origin,studioReference.path);
        results.push({kind:'synthetic-playerx-studio-focus',status:'passed'});
      }
      const report=await verifyPlayerSchool3d(browser,origin,artifacts);
      results.push({kind:'synthetic-player-school-3d',checks:report.checks,screenshots:report.screenshots});
    }catch(error){failures.push('Player school 3D: '+(error.stack||error.message));}
  };
  const coaching=async()=>{
    try{
      const report=await verifyFootballIqCoaching(browser,origin,artifacts);
      results.push({kind:'synthetic-football-iq-coaching',checks:report.checks,screenshots:report.screenshots});
    }catch(error){failures.push('Football IQ coaching: '+(error.stack||error.message));}
  };
  const playerTeam=async()=>{
    try{
      const report=await verifyPlayerTeam(browser,origin,artifacts);
      results.push({kind:'synthetic-player-team',...report});
    }catch(error){failures.push('Player Team: '+(error.stack||error.message));}
  };
  const playerCommunication=async()=>{
    try{const report=await verifyPlayerCommunication(browser,origin,artifacts);results.push({kind:'synthetic-player-communication',...report});}
    catch(error){failures.push('Player communications: '+(error.stack||error.message));}
  };
  if(process.argv.includes('--football-iq-coaching-only')){
    await coaching();
  }else if(process.argv.includes('--player-communication-only')){
    await playerCommunication();
  }else if(process.argv.includes('--player-team-only')){
    await playerTeam();
  }else if(process.argv.includes('--player-school-3d-only')){
    await school3d();
  }else if(process.argv.includes('--training-clock-only')){
    await verifyCoachTrainingClock(browser,origin,viewports,results,failures);
  }else if(process.argv.includes('--rotation-clock-only')){
    await verifyRotationClock(browser,origin,viewports,results,failures);
    await verifyPostmatchReport(browser,origin,viewports,results,failures);
  }else if(process.argv.includes('--postmatch-report-only')){
    await verifyPostmatchReport(browser,origin,viewports,results,failures);
  }else if(process.argv.includes('--fan-social-only')){
    await verifyFanSocial(browser,origin,viewports,results,failures,artifacts);
  }else if(process.argv.includes('--fan-advertising-only')){
    await verifyFanAdvertising(browser,origin,viewports,results,failures,artifacts);
  }else if(process.argv.includes('--fan-reels-only')){
    await verifyOfficialReels(browser,origin,viewports,results,failures);
  }else if(process.argv.includes('--fan-predictions-only')){
    await verifyFanPredictions(browser,origin,viewports,results,failures);
  }else if(process.argv.includes('--fan-subscriptions-only')){
    await verifyFanSubscriptions(browser,origin,viewports,results,failures);
  }else if(process.argv.includes('--guardian-summary-only')){
    await verifyGuardianLearningSummary(browser,origin,viewports,results,failures);
  }else if(process.argv.includes('--fan-worker-only')){
    await verifyMobileFanWorker(browser,origin,viewports,results,failures);
  }else if(process.argv.includes('--quiet-hours-only')){
    await verifyMobilePushQuietHours(browser,origin,viewports,results,failures);
  }else{
  // Fail promptly with the focused report when coaching input is broken. A
  // successful preflight still runs every existing role and school check.
  await coaching();
  if(failures.length){
    await writeFile(path.join(artifacts,'authenticated-role-results.json'),JSON.stringify({
      kind:'real-app-controller-with-synthetic-identity-not-real-backend-auth',results,failures},null,2)+'\n');
    assert.equal(failures.length,0,'Football IQ coaching preflight failed');
  }
  for(const viewport of viewports){
    for(const role of roles){
      const context=await browser.newContext({
        viewport:{width:viewport.width,height:viewport.height},
        deviceScaleFactor:1,locale:'el-GR',colorScheme:'dark',reducedMotion:'reduce',
        ...(role==='fan'?{serviceWorkers:'block'}:{})
      });
      const identity={
        id:'11111111-1111-4111-8111-111111111111',phone:'+35799123456',
        role,name:'Verified synthetic '+role,platform:'Web/PWA',
        created_at:'2026-01-01T00:00:00Z',last_login:'2026-11-10T00:00:00Z',
        available_roles:[role],current_role_available:true,
        avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]
      };
      let meChecks=0,unexpected=0,privateWrites=0;
      let expectedMeChecks=1;
      let partialCoachMonth=false;
      const coachDirectory=Array.from({length:10},(_,i)=>({
        id:'directory-'+(i+1), organization_id:i===9?'lefteria_fc_academy':'lefteria_fc',
        name:i===9?'Ανδρέας Δοκιμή':'Δοκιμή '+(i+1)
      }));
      const goalReads=[];
      const bearer='Bearer mock-isolated-'+role;
      try{
        await context.addInitScript(({role})=>{
          localStorage.setItem('mobile_token','mock-isolated-'+role);
          // The cached roles are deliberately overbroad; the real auth
          // controller must replace them using only the verified /me reply.
          localStorage.setItem('mobile_available_roles',
            JSON.stringify(['parent','player','coach','fan','management']));
        },{role});
        await context.route('**/api/mobile/**',async route=>{
          const request=route.request();
          const apiPath=new URL(request.url()).pathname;
          if (!['GET','HEAD','OPTIONS'].includes(request.method())) privateWrites++;
          const response={status:503,contentType:'application/json',
            headers:{'Cache-Control':'no-store'},
            body:JSON.stringify({code:'isolated_private_api_unavailable',
              detail:'No private fixture was supplied'})};
          if(request.headers()['authorization']!==bearer){
            await route.fulfill({...response,status:401,
              body:JSON.stringify({code:'invalid_bearer'})});
            return;
          }
          if(apiPath==='/api/mobile/auth/me' && request.method()==='GET'){
            meChecks++;
            await route.fulfill({...response,status:200,body:JSON.stringify(identity)});
          }else if(role==='fan' && request.method()==='GET' && apiPath==='/api/mobile/fan-community/social/feed'){
            await route.fulfill({json:{items:[],next_offset:null}});
          }else if(role==='fan' && request.method()==='GET' && apiPath==='/api/mobile/fan-community/social/advertisements'){
            await route.fulfill({json:{items:[],server_time:new Date().toISOString(),refresh_after_seconds:30}});
          }else if(role==='fan' && request.method()==='GET' && apiPath==='/api/mobile/fan-community/social/capabilities'){
            await route.fulfill({json:{video_upload_enabled:true,max_video_bytes:50*1024*1024,max_video_seconds:60}});
          }else if(role==='fan' && request.method()==='GET' && apiPath==='/api/mobile/fan-reels'){
            await route.fulfill({json:{items:[],next_offset:null}});
          }else if(role==='fan' && request.method()==='GET' && emptySocialRead(apiPath)){
            await route.fulfill({json:emptySocialRead(apiPath)});
          }else if(role==='coach' && request.method()==='GET' && apiPath==='/api/mobile/calendar'){
            const month=new URL(request.url()).searchParams.get('month');
            const session={id:'session-a',kind:'training',event_type:'training',organization_id:'lefteria_fc_academy',
              title:'Προπόνηση δοκιμής',date:month+'-01',end_date:month+'-01',is_cancelled:false,responses:[]};
            const items=[session,{...session,id:'session-b',organization_id:'lefteria_fc'},
              {...session,kind:'match',event_type:'match'},{...session,id:'cancelled',is_cancelled:true}];
            await route.fulfill({json:{identity_id:identity.id,role,organization_id:null,month,time_zone:'Asia/Nicosia',
              players:[],selected_player_id:null,items:partialCoachMonth?[]:items,next_offset:partialCoachMonth?200:null}});
          }else if(role==='coach' && request.method()==='GET' && apiPath==='/api/mobile/coach/feedback/targets'){
            await route.fulfill({...response,status:200,body:JSON.stringify({items:coachDirectory})});
          }else if(role==='coach' && request.method()==='GET' && apiPath==='/api/mobile/coach/players/directory-10/development-goals'){
            goalReads.push(new URL(request.url()).searchParams.get('organization_id'));
            await route.fulfill({...response,status:200,body:JSON.stringify({
              player_id:'directory-10',organization_id:'lefteria_fc_academy',total:0,goals:[]
            })});
          }else if(role==='management' && request.method()==='GET' && apiPath==='/api/mobile/management/workspace'){
            await route.fulfill({json:{scope_mode:'super_admin',organization_id:null,organization_name:null,
              available_organizations:[{id:'lefteria_fc',name:'Lefteria FC'},{id:'lefteria_fc_academy',name:'Lefteria FC Academy'}],
              requires_organization_selection:false,locations:[]}});
          }else if(role==='management' && request.method()==='GET' && apiPath==='/api/mobile/chat/groups'){
            await route.fulfill({json:{ready:true,groups:[
              {id:'club-team',kind:'team',name:'Πρώτη ομάδα δοκιμής',organization_id:'lefteria_fc'},
              {id:'academy-group',kind:'academy_group',name:'Τμήμα υποδομής δοκιμής',organization_id:'lefteria_fc_academy'}]}});
          }else if(role==='management' && request.method()==='GET' && apiPath==='/api/mobile/calendar'){
            const month=new URL(request.url()).searchParams.get('month');
            const activity={date:month+'-01',end_date:month+'-01',start_time:'10:00',is_cancelled:false,responses:[]};
            await route.fulfill({json:{identity_id:identity.id,role,organization_id:null,month,time_zone:'Asia/Nicosia',
              players:[],selected_player_id:null,items:[
                {...activity,id:'club-fixture',kind:'match',event_type:'match',title:'Αγώνας συλλόγου',organization_id:'lefteria_fc'},
                {...activity,id:'academy-session',kind:'training',event_type:'training',title:'Προπόνηση Ακαδημίας',organization_id:'lefteria_fc_academy'}
              ],next_offset:null}});
          }else{
            unexpected++;
            await route.fulfill(response);
          }
        });
        if(role==='fan'){
          await context.route('**/app/fan-feed.json',async route=>{
            assert.equal(route.request().headers().authorization,undefined);
            await route.fulfill({json:{partial:false,mix:fanMix,items:[
              {kind:'story',owner:'lefteria_fc',id:'club-story',title:'Είδηση δοκιμής',summary:'',date:'2026-03-04',image:null,website:null},
              {kind:'sponsor',owner:'lefteria_fc_academy',id:'academy-partner',title:'Χορηγός δοκιμής',summary:'Επιβεβαιωμένη δημοσίευση.',date:null,image:null,website:'https://example.test/partner'}
            ]}});
          });
        }
        const page=await context.newPage();
        const forbidden=[];
        page.on('request',req=>{
          const path=new URL(req.url()).pathname;
          if(path==='/api/mobile/auth/switch-role'||path.startsWith('/api/mobile/fan-community/social/'))forbidden.push(path);
        });
        const response=await page.goto(origin+'/app?tab=home',{
          waitUntil:'domcontentloaded',timeout:60000
        });
        assert.equal(response?.status(),200);
        const shell=page.getByTestId('mobile-app');
        await shell.waitFor({state:'visible',timeout:60000});
        const home=role==='fan'
          ? page.getByRole('heading',{name:'Καλώς ήρθες, '+identity.name,exact:true})
          : page.getByTestId(role+'-dashboard-home');
        await home.waitFor({state:'visible',timeout:25000});
        if(role==='fan'){
          assert.equal(await page.getByTestId('fan-social-home').count(),0);
          assert.equal(await page.getByTestId('bottom-tab-gamehub').count(),0);
          assert.equal(await page.getByTestId('mobile-create-post').count(),0);
        }
        const homeTypefaces = {
          '.brand-role': 'FiraSansExtraCondensed',
          '[data-testid="mobile-club-brand-name"]': 'FiraSansExtraCondensed',
          '[data-testid="bottom-tab-home"] .nav-label': 'FiraSansExtraCondensed'
        };
        if (['parent', 'coach', 'management'].includes(role)) {
          const greeting = role === 'parent' ? '.parent-greeting p' : '.role-greeting p';
          assert.equal(await page.locator(greeting).innerText(), 'Καλώς ήρθες,');
          homeTypefaces[greeting] = 'FiraSans';
        }
        if (role === 'parent') {
          homeTypefaces['[data-testid="parent-upcoming-schedule"] h2'] = 'FiraSansExtraCondensed';
        }
        await assertClubTypefaces(page, homeTypefaces);
        const desktop=viewport.width>=1024;
        const monthSummary=page.getByTestId('coach-home-month-summary');
        if(role==='coach' && !desktop){
          await monthSummary.waitFor();
          assert.deepEqual(await monthSummary.locator('dt').allTextContents(),['Προπονήσεις','Αγώνες','Εκδηλώσεις']);
          assert.deepEqual(await monthSummary.locator('dd').allTextContents(),['2','1','0']);
          assert.equal(await monthSummary.locator('a,button').count(),0);
        }else{
          assert.equal(await monthSummary.count(),0);
        }
        if (!desktop) {
          const primary=clubPrimaryTabs(role);
          assert.equal(primary.includes('more'),false);
          const duplicateLinks=await page.getByRole('main').getByRole('link').evaluateAll((links,{tabs,role})=>{
            return links.filter(link=>{
              const url=new URL(link.href,location.href);
              if(url.origin!==location.origin||url.pathname!=='/app'||url.hash)return false;
              const tab=url.searchParams.get('tab') ?? 'home';
              if(!tabs.includes(tab))return false;
              url.searchParams.delete('tab');
              if(role==='coach'&&tab==='squad'){
                if(url.searchParams.get('view')!=='roster')return false;
                url.searchParams.delete('view');
              }
              return url.searchParams.size===0;
            }).map(link=>({label:link.textContent.trim(),href:link.getAttribute('href')}));
          },{tabs:primary,role});
          assert.deepEqual(duplicateLinks,[],role+' Home repeats bottom navigation');
        }
        if(role==='fan'){
          // Keep the club page intact. A separate component page exercises ADR 0008's
          // retained fan references with the same isolated controller responses.
          const page=await context.newPage();
          expectedMeChecks++;
          const community=await openFanComponentHome(page,origin);
          const communityTabs=community.getByRole('navigation',{name:'Ροή κοινότητας'});
          assert.deepEqual(await communityTabs.getByRole('link').allTextContents(),['Για εσένα','Ακολουθείς','Θέματα','Δραστηριότητα','Προφίλ','Παίκτες','Φίλοι','Οι στιγμές μου','Αποθηκευμένα','Αναφορές','Αναδημοσιεύσεις']);
          assert.equal(await communityTabs.getByRole('link',{name:'Για εσένα',exact:true}).getAttribute('aria-current'),'page');
          await community.getByRole('link',{name:/Είδηση δοκιμής/}).waitFor();
          assert.match(await community.getByRole('link',{name:/Είδηση δοκιμής/}).getAttribute('href'),/tab=news.*article=club-story.*organization_id=lefteria_fc/);
          assert.equal(await community.locator('.feed-warning').count(),0,'Canonical empty community responses must not show a load failure');
          // Explicit publication channels retain the club feed and its detail
          // history; the default Home now presents the community feed.
          expectedMeChecks++;
          await page.goto(origin+'/app?tab=home&channel=story');
          const feed=page.getByTestId('mobile-club-preview');
          await feed.getByRole('link',{name:/Είδηση δοκιμής/}).waitFor();
          assert.match(await feed.getByRole('link',{name:/Είδηση δοκιμής/}).getAttribute('href'),/tab=news.*article=club-story.*organization_id=lefteria_fc/);
          const channels=feed.locator('details.feed-sections');
          if (!await channels.evaluate(el=>el.open)) await channels.locator('summary').click();
          await feed.getByRole('link',{name:'Χορηγοί',exact:true}).click();
          await page.waitForURL(url=>url.searchParams.get('channel')==='sponsor' && !url.searchParams.has('publication'));
          await feed.getByRole('heading',{name:'Χορηγοί',exact:true}).waitFor();
          await feed.getByRole('link',{name:/Είδηση δοκιμής/}).waitFor({state:'detached'});
          const sponsorLink=feed.getByRole('link',{name:'Χορηγός δοκιμής'});
          assert.equal(new URL(await sponsorLink.getAttribute('href'),page.url()).searchParams.get('channel'),'sponsor');
          await sponsorLink.click();
          const detail=feed.getByTestId('fan-publication-detail');
          await detail.getByRole('heading',{name:'Χορηγός δοκιμής'}).waitFor();
          const websiteInfo=detail.getByTestId('fan-sponsor-website-in-app');
          await websiteInfo.getByText('example.test',{exact:true}).waitFor();
          assert.equal(await websiteInfo.locator('a').count(),0,'Sponsor domain is informational, not an external link');
          assert.equal(new URL(page.url()).origin,origin);
          assert.equal(new URL(page.url()).pathname,'/app');
          await page.goBack();
          await page.waitForURL(url=>url.searchParams.get('channel')==='sponsor' && !url.searchParams.has('publication'));
          await feed.getByRole('heading',{name:'Χορηγοί',exact:true}).waitFor();
          await feed.getByRole('link',{name:'Χορηγός δοκιμής'}).waitFor();
          await feed.getByRole('link',{name:/Είδηση δοκιμής/}).waitFor({state:'detached'});
          assert.equal(await feed.getByRole('link',{name:/Είδηση δοκιμής/}).count(),0);
          await sponsorLink.click();
          await detail.getByRole('heading',{name:'Χορηγός δοκιμής'}).waitFor();
          assert.equal(await page.getByTestId('bottom-tab-home').getAttribute('aria-current'),'location');
          const publicationUrl=page.url();
          const publicationBack=page.getByTestId('mobile-header-back');
          await publicationBack.click();
          await page.waitForURL(url=>url.searchParams.get('channel')==='sponsor' && !url.searchParams.has('publication'));
          await feed.getByRole('heading',{name:'Χορηγοί',exact:true}).waitFor();
          assert.equal(meChecks,expectedMeChecks,'Publication navigation must reuse the verified session');
          expectedMeChecks++;
          await page.goto(publicationUrl);
          await detail.getByRole('heading',{name:'Χορηγός δοκιμής'}).waitFor();
          await publicationBack.click();
          await page.waitForURL(url=>url.searchParams.get('channel')==='sponsor' && !url.searchParams.has('publication'));
          await feed.getByRole('heading',{name:'Χορηγοί',exact:true}).waitFor();
          assert.equal(await page.getByTestId('bottom-tab-home').getAttribute('aria-current'),'page');
          if (!await channels.evaluate(el=>el.open)) await channels.locator('summary').click();
          await feed.getByRole('link',{name:'Όλα',exact:true}).click();
          await community.getByRole('link',{name:/Είδηση δοκιμής/}).waitFor();
          assert.equal(await page.getByTestId('mobile-club-preview').count(),0,'All publications must return to the community Home');
          assert.equal(await page.getByTestId('mobile-more-workspace').count(),0,'Fan Home must present club content rather than navigation directory');
          const beforeComposer=privateWrites;
          await communityTabs.getByRole('link',{name:'Οι στιγμές μου',exact:true}).click();
          await community.locator('.mine-intro').getByRole('link',{name:'Νέα στιγμή',exact:true}).click();
          const socialEditor=page.getByRole('dialog',{name:'Μοιράσου τη στιγμή',exact:true});
          await socialEditor.waitFor();
          assert.equal(new URL(page.url()).searchParams.get('channel'),'community');
          assert.equal(new URL(page.url()).searchParams.get('view'),'mine');
          const caption=socialEditor.getByRole('textbox',{name:'Η λεζάντα σου',exact:true});
          assert.equal(await socialEditor.getByRole('combobox',{name:'Ποιος θα το βλέπει;',exact:true}).inputValue(),'private');
          await caption.fill('Ιδιωτική δοκιμή κοινότητας #Λευτεριά');
          await socialEditor.getByRole('button',{name:'Κλείσιμο δημιουργίας',exact:true}).click();
          await socialEditor.getByRole('button',{name:'Συνέχεια επεξεργασίας',exact:true}).click();
          assert.equal(await caption.inputValue(),'Ιδιωτική δοκιμή κοινότητας #Λευτεριά');
          await page.keyboard.press('Escape');
          await socialEditor.getByRole('button',{name:'Κλείσιμο',exact:true}).click();
          await socialEditor.waitFor({state:'hidden'});
          await page.waitForURL(url=>url.searchParams.get('channel')==='community' && url.searchParams.get('view')==='mine' && !url.searchParams.has('write'));
          assert.equal(privateWrites,beforeComposer,'Discarding a community draft must not publish or save it');
          assert.equal(meChecks,expectedMeChecks,'Community composer navigation must reuse the verified session');
          // Existing private drafts remain reachable by their explicit legacy
          // route, including preview and unsaved-change cancellation.
          expectedMeChecks++;
          await page.goto(origin+'/app?tab=home&channel=mine&write=1&from=home');
          const editor=page.getByRole('dialog',{name:'Δημιουργία ανάρτησης',exact:true});
          await editor.waitFor();
          assert.equal(new URL(page.url()).searchParams.get('channel'),'mine');
          const postText=editor.getByRole('textbox',{name:'Γράψε μια ενημέρωση για τον αγώνα ή την ομάδα',exact:true});
          await postText.fill('Ιδιωτική δοκιμή');
          await editor.getByRole('button',{name:'Προεπισκόπηση',exact:true}).click();
          const preview=page.getByRole('dialog',{name:'Προεπισκόπηση ανάρτησης'});
          await preview.getByText('Ιδιωτική δοκιμή',{exact:true}).waitFor();
          await page.keyboard.press('Escape');
          await preview.waitFor({state:'hidden'});
          await editor.getByRole('button',{name:'Κλείσιμο δημιουργίας ανάρτησης'}).click();
          await editor.getByRole('button',{name:'Συνέχεια επεξεργασίας'}).click();
          assert.equal(await postText.inputValue(),'Ιδιωτική δοκιμή');
          await page.keyboard.press('Escape');
          await editor.getByRole('button',{name:'Απόρριψη',exact:true}).click();
          assert.equal(privateWrites,beforeComposer,'Opening a composer must not publish a post');
          await community.waitFor();
          assert.equal(meChecks,expectedMeChecks,'Closing a composer must reuse the verified session');
          results.push({kind:'synthetic-fan-component-navigation',viewport:viewport.name,checks:['community','publication-back','discard','legacy-preview']});
          await page.close();
        }
        if(role==='coach'){
          const coachHome=page.getByTestId('coach-dashboard-home');
          const homeRoster=page.getByTestId('coach-roster-shortcut');
          const primaryRoster=page.getByTestId('bottom-tab-squad');
          if (desktop) {
            await homeRoster.getByText('10 παίκτες',{exact:true}).waitFor();
            assert.equal(await homeRoster.getAttribute('href'),'/app?tab=squad&view=roster');
          } else {
            assert.equal(await homeRoster.isVisible(),false);
            assert.equal(await page.getByTestId('coach-roster-tab').isVisible(),false);
            const homeUrl=page.url();
            const feedback=coachHome.getByRole('link',{name:'Ιδιωτική ανατροφοδότηση παίκτη',exact:true});
            const writesBeforeOpening=privateWrites;
            await feedback.focus();
            await page.keyboard.press('Enter');
            await page.waitForURL(url=>url.search==='?tab=squad');
            assert.equal(meChecks,expectedMeChecks,'Client-side navigation must reuse the verified session');
            expectedMeChecks++;
            await page.reload();
            const recipient=page.getByLabel('Παίκτης',{exact:true});
            await recipient.waitFor();
            assert.equal(await recipient.inputValue(),'');
            assert.equal(await primaryRoster.getAttribute('aria-current'),'location');
            partialCoachMonth=true;
            await page.getByTestId('mobile-header-back').click();
            await coachHome.waitFor();
            await coachHome.getByText('Υπάρχουν επιπλέον καταχωρίσεις στο πλήρες πρόγραμμα.',{exact:true}).waitFor();
            assert.equal(await monthSummary.count(),0,'An incomplete calendar must not show monthly totals');
            partialCoachMonth=false;
            assert.equal(page.url(),homeUrl);
            assert.equal(privateWrites,writesBeforeOpening);
          }
          await (desktop ? homeRoster : primaryRoster).focus();
          await page.keyboard.press('Enter');
          await page.waitForURL(url=>url.searchParams.get('view')==='roster');
          const panel=page.getByTestId('coach-home-feedback-targets');
          const search=panel.getByRole('searchbox',{name:'Αναζήτηση παικτών'});
          const rows=panel.getByTestId('coach-player-goals-toggle');
          await search.waitFor();
          assert.equal(await rows.count(),10);
          const organizations=panel.getByRole('group',{name:'Οργανισμός παικτών'});
          const academy=organizations.getByRole('button',{name:'Ακαδημία (1)',exact:true});
          await academy.focus();
          await page.keyboard.press('Enter');
          await panel.getByRole('button',{name:/Ανδρέας Δοκιμή/}).waitFor();
          assert.equal(await academy.getAttribute('aria-pressed'),'true');
          assert.equal(await rows.count(),1);
          assert.deepEqual(goalReads,[]);
          await organizations.getByRole('button',{name:'Όλοι (10)',exact:true}).click();
          assert.equal(await rows.count(),10);
          await search.fill('ακαδημια ΑΝΔΡΕΑΣ');
          const lastPlayer=rows.filter({hasText:'Ανδρέας Δοκιμή'});
          await lastPlayer.waitFor();
          assert.equal(await rows.count(),1);
          assert.deepEqual(goalReads,[]);
          await lastPlayer.focus();
          await page.keyboard.press('Enter');
          await panel.getByText('Δεν υπάρχουν διαθέσιμοι στόχοι για προβολή.').waitFor();
          assert.deepEqual(goalReads,['lefteria_fc_academy']);
          assert.equal(await lastPlayer.getAttribute('aria-expanded'),'true');
          await search.fill('ανύπαρκτος');
          await panel.getByText('Δεν βρέθηκαν παίκτες για αυτή την αναζήτηση.').waitFor();
          assert.equal(await rows.count(),0);
          await search.fill('');
          await rows.last().waitFor();
          assert.equal(await rows.count(),10);
          assert.equal(await lastPlayer.getAttribute('aria-expanded'),'false');
          assert.equal(await panel.getByTestId('coach-player-goal-summary').count(),0);
          assert.deepEqual(goalReads,['lefteria_fc_academy']);
          await lastPlayer.click();
          const beforeFeedback=privateWrites;
          await clickRecordAction(panel.getByRole('button',{name:'Ιδιωτική ανατροφοδότηση · Ανδρέας Δοκιμή',includeHidden:true}));
          const recipient='lefteria_fc_academy:directory-10';
          await page.waitForURL(url=>url.searchParams.get('recipient')===recipient);
          const recipientSelect=page.getByLabel('Παίκτης',{exact:true});
          await recipientSelect.waitFor();
          assert.equal(await recipientSelect.inputValue(),recipient);
          assert.equal(privateWrites,beforeFeedback);
          await page.goBack();
          await search.waitFor();
          await panel.getByTestId('coach-player-directory-feedback').click();
          await page.waitForURL(url=>url.searchParams.get('from')==='roster');
          await recipientSelect.waitFor();
          assert.equal(await recipientSelect.inputValue(),'');
          await page.goBack();
          await panel.getByRole('searchbox').waitFor();
          await page.getByTestId('mobile-header-back').click();
          await coachHome.waitFor();
          assert.equal((await primaryRoster.textContent()).trim(),'Ρόστερ');
          await page.getByTestId('bottom-tab-calendar').click();
          await page.waitForURL(url=>url.searchParams.get('tab')==='calendar');
          await primaryRoster.focus();
          await page.keyboard.press('Enter');
          await panel.getByRole('heading',{level:1,name:'Ρόστερ'}).waitFor();
          assert.equal(await page.getByTestId('mobile-club-brand-name').innerText(),'Ρόστερ');
          await page.getByTestId('mobile-header-back').click();
          await page.waitForURL(url=>url.searchParams.get('tab')==='calendar');
          await page.getByTestId('bottom-tab-home').click();
          await coachHome.waitFor();
        }
        const snapshot=await page.evaluate(()=>({
          pathname:location.pathname,
          tab:new URLSearchParams(location.search).get('tab'),
          role:document.querySelector('[data-testid="mobile-app"]')?.getAttribute('data-mobile-role'),
          userName:document.querySelector('[data-testid="mobile-app"]')?.textContent?.slice(0,1200) ?? '',
          scrollWidth:document.documentElement.scrollWidth,
          clientWidth:document.documentElement.clientWidth,
          tabs:[...document.querySelectorAll('[data-testid^="bottom-tab-"]')]
            .map(el=>el.getAttribute('data-testid')?.slice('bottom-tab-'.length)),
          mainLandmarks:document.querySelectorAll('main').length,
          privateChildren:document.querySelectorAll('[data-testid="parent-home-child"]').length,
          cachedRoles:localStorage.getItem('mobile_available_roles')
        }));
        assert.equal(snapshot.pathname,'/app','Real protected route must stay at /app');
        assert.equal(snapshot.role,role,'Signed-in role must come from /me');
        assert.equal(meChecks,expectedMeChecks,'Each full page load must validate the synthetic identity exactly once');
        assert.deepEqual(snapshot.tabs,clubPrimaryTabs(role),
          'Actual /app bottom tabs must reflect only verified role');
        assert.equal(snapshot.mainLandmarks,1);
        assert.equal(await page.getByTestId('mobile-create-post').count(),0,'The club shell never offers the FootVers composer');
        const extra=page.getByTestId('desktop-extra-nav');
        assert.equal(await extra.isVisible(),desktop,'Desktop-only role navigation must be responsive');
        const secondaryTabs=await extra.locator('[data-testid^="desktop-tab-"]').evaluateAll(
          buttons=>buttons.map(button=>button.getAttribute('data-testid').slice('desktop-tab-'.length)));
        // The sidebar groups tasks for discovery; membership and exact-once
        // coverage still come exclusively from the active role's allowlist.
        assert.deepEqual([...secondaryTabs].sort(),menuTabs(role)
          .filter(tab=>clubTab(tab)&&!clubPrimaryTabs(role).includes(tab)&&tab!=='profile'&&tab!=='notifications').sort());
        if(desktop){
          const rect=await shell.evaluate(el=>{
            const nav=el.querySelector('[data-testid="bottom-nav"]').getBoundingClientRect();
            const main=el.querySelector('main').getBoundingClientRect();
            return {navRight:nav.right,mainLeft:main.left,mainRight:main.right,clientWidth:document.documentElement.clientWidth};
          });
          assert.ok(Math.abs(rect.navRight-rect.mainLeft)<=2&&Math.abs(rect.mainRight-rect.clientWidth)<=2,'Desktop app must fill viewport beside sidebar');
        }
        assert.ok(snapshot.scrollWidth<=snapshot.clientWidth+2,
          viewport.name+'/'+role+' : authenticated mobile screen overflows horizontally');
        assert.equal(snapshot.cachedRoles,JSON.stringify([role]),
          'Forged cached role hints were not replaced with verified role');
        assert.equal(snapshot.privateChildren,0,
          'No synthetic parent/guardian relationships may appear without family data');
        assert.ok(!snapshot.userName.includes('Verification private sibling sentinel'),
          'Unprovided personal data must not render');
        const roleLabel=shell.locator('.brand-role');
        assert.equal((await roleLabel.textContent()).trim(),ROLE_NAMES[role]);
        assert.equal(await roleLabel.locator('xpath=ancestor::button').count(),0);
        await assertNoRoleSwitch(page);
        // Keep keyboard coverage on the actual role-scoped menu.
        if(!desktop){
          const toggle=page.getByTestId('mobile-menu-toggle');
          await toggle.focus();
          await page.keyboard.press('Enter');
          const menu=page.getByRole('dialog',{name:'Κύρια πλοήγηση'});
          await menu.waitFor();
          await assertNoRoleSwitch(page);
          const visibleTabs=await menu.locator('[data-testid^="drawer-tab-"]').evaluateAll(
            buttons=>buttons.map(button=>button.getAttribute('data-testid').slice('drawer-tab-'.length)));
          assert.deepEqual(visibleTabs.sort(),[...snapshot.tabs,...secondaryTabs].sort());
          await page.keyboard.press('Escape');
          await menu.waitFor({state:'hidden'});
          assert.equal(await toggle.getAttribute('aria-expanded'),'false');
        }
        const back=page.getByTestId('mobile-header-back');
        assert.equal(await back.count(),0,'Primary screens should not show a back action');
        await openClubDirectory(page);
        await page.waitForURL(url=>url.searchParams.get('tab')==='more');
        await page.getByTestId('mobile-profile').click();
        await page.waitForURL(url=>url.searchParams.get('tab')==='profile');
        await page.getByTestId('mobile-profile').click();
        await page.getByTestId('mobile-notifications').click();
        await page.waitForURL(url=>url.searchParams.get('tab')==='notifications');
        await back.focus();
        await page.keyboard.press('Enter');
        await page.waitForURL(url=>url.searchParams.get('tab')==='profile');
        if(role==='player'||role==='fan')await page.locator('[data-mobile-directory]').click();
        else await back.click();
        await page.waitForURL(url=>url.pathname==='/app'&&url.searchParams.get('tab')==='more');
        await page.getByTestId('bottom-tab-home').click();
        await page.waitForURL(url=>url.searchParams.get('tab')==='home');
        if(role==='fan'){
          // Exercise actual menu interactions rather than only asserting URL strings.
          // Public data may be unavailable in the isolated preview; the screen
          // and navigation must still render inside the authenticated app.
          await openClubDirectory(page);
          await page.waitForURL(url=>url.pathname==='/app'&&url.searchParams.get('tab')==='more');
          await page.getByTestId('mobile-more-workspace').getByRole('button',{name:'Νέα',exact:true}).click();
          await page.getByTestId('mobile-public-screen').waitFor({state:'visible',timeout:20000});
          assert.equal(new URL(page.url()).pathname,'/app');
          assert.equal(await page.getByTestId('mobile-public-screen').getAttribute('data-public-tab'),'news');
          assert.equal(await page.getByTestId('mobile-app').getAttribute('data-mobile-role'),'fan');
          await back.click();
          await page.waitForURL(url=>url.pathname==='/app'&&url.searchParams.get('tab')==='more');
          await page.getByTestId('bottom-tab-shop').click();
          await page.getByTestId('mobile-public-screen').waitFor({state:'visible',timeout:20000});
          await page.waitForURL(url=>url.pathname==='/app'&&url.searchParams.get('tab')==='shop');
          assert.equal(await page.getByTestId('mobile-public-screen').getAttribute('data-public-tab'),'shop');
          await page.getByTestId('bottom-tab-home').click();
          await home.waitFor({state:'visible',timeout:20000});
        }
        const screenshot='authenticated-app-'+role+'-'+viewport.name+'.png';
        await page.screenshot({path:path.join(artifacts,screenshot),
          fullPage:true,animations:'disabled',timeout:30000});
        const secondary=roleTab[role];
        assert.ok(allowedTabs(role).includes(secondary));
        // On wide screens, exercise the visible role sidebar directly. This
        // avoids racing Svelte hydration with a second full-document request.
        if(viewport.width>=1024){
          const extra=page.getByTestId('desktop-tab-'+secondary);
          if(role==='player'&&secondary==='hub'){
            assert.equal(await extra.count(),0,'The classroom is inside the single School destination');
            await page.getByTestId('bottom-tab-traininghub').click();
            const school=page.getByTestId('mobile-school-navigation');
            await school.getByTestId('school-view-hub').click();
            await school.locator('[data-testid="school-view-hub"][aria-current="page"]').waitFor();
          }else if(await extra.count())await extra.click();
          else await page.getByTestId('bottom-tab-'+secondary).click();
          await page.waitForURL(url=>url.pathname==='/app'&&url.searchParams.get('tab')===secondary);
        }else{
          await page.goto(origin+'/app?tab='+secondary,
            {waitUntil:'domcontentloaded',timeout:30000});
        }
        await page.getByTestId('mobile-app').waitFor({state:'visible',timeout:25000});
        assert.equal(await page.getByTestId('mobile-app').getAttribute('data-mobile-role'),role,
          'Role was changed by tab navigation');
        assert.equal(await page.locator('[data-testid^="switch-role-"]').count(),0,
          'A role-choice dialog must not remain open on deep links');
        if(role==='management'){
          for(const [name,owner,group] of [
            ['Πρώτη ομάδα δοκιμής','lefteria_fc','club-team'],
            ['Τμήμα υποδομής δοκιμής','lefteria_fc_academy','academy-group']
          ]){
            const link=page.getByRole('link',{name:name+' Άνοιγμα συζήτησης',exact:true});
            await link.waitFor({state:'visible'});
            const target=new URL(await link.getAttribute('href'),origin);
            assert.equal(target.origin,origin);
            assert.equal(target.pathname,'/app');
            assert.deepEqual([...target.searchParams],[['tab','chat'],['organization_id',owner],['group',group]]);
          }
          assert.equal(await page.getByTestId('organization-switcher').count(),0);
        }
        const workspace=shell.getByTestId('mobile-club-brand-name');
        await workspace.waitFor({state:'visible'});
        const workspaceLabel=(await workspace.innerText()).trim();
        // A squad deep link opens feedback. The desktop sidebar explicitly selects the roster.
        const roster=new URL(page.url()).searchParams.get('view')==='roster';
        // The classroom has its own heading inside the shared Training Hub workspace.
        const workspaceTab=role==='player'&&secondary==='hub'?'traininghub':secondary;
        assert.equal(workspaceLabel,role==='coach'?(roster?'Ρόστερ':'Ιδιωτική ανατροφοδότηση'):tabNameFor(workspaceTab,role));
        assert.equal((await roleLabel.textContent()).trim(),ROLE_NAMES[role]);
        await assertNoRoleSwitch(page);
        if(role==='player'||role==='management'){
          const heading=page.getByRole('main').getByRole('heading',{level:1,
            name:role==='player'?tabNameFor(secondary,role):'Ομάδες & Τμήματα',exact:true});
          await heading.waitFor({state:'attached'});
          // The player workspace keeps a heading for screen readers and
          // displays its title once in the sticky app header.
          const title=role==='player'?workspace:heading;
          await title.waitFor({state:'visible'});
          const layout=await title.evaluate(el=>{
            const style=getComputedStyle(el);
            return {size:parseFloat(style.fontSize),line:parseFloat(style.lineHeight),
              fits:el.scrollWidth<=el.clientWidth+1&&el.scrollHeight<=el.clientHeight+1};
          });
          // Computed CSS rounds fractional line heights to hundredths of a pixel.
          const minimumLine=Math.round(layout.size*(role==='player'?1.1:1.15)*100)/100;
          assert.ok(layout.size>=16 && layout.size<=24 && layout.line>=minimumLine && layout.fits,JSON.stringify(layout));
        }
        if(role==='player'){
          const action=page.getByTestId('hub-individual-learning').getByRole('button').first();
          await action.waitFor();
          for(const block of ['start','end']){
            const visible=await action.evaluate((el,block)=>{
              el.focus({preventScroll:true});
              el.scrollIntoView({block,behavior:'instant'});
              const rect=el.getBoundingClientRect();
              const top=document.querySelector('.mobile-header').getBoundingClientRect().bottom;
              const nav=document.querySelector('[data-testid="bottom-nav"]').getBoundingClientRect();
              const bottom=nav.right<=rect.left ? innerHeight : nav.top;
              return document.activeElement===el && rect.top>=top && rect.bottom<=bottom;
            },block);
            assert.ok(visible,'Training buttons must clear sticky navigation when aligned at '+block);
          }
          await page.evaluate(()=>window.scrollTo({top:0,behavior:'instant'}));
        }
        const secondaryScreenshot='authenticated-app-'+role+'-'+viewport.name+'-'+secondary+'.png';
        await page.screenshot({path:path.join(artifacts,secondaryScreenshot),
          fullPage:true,animations:'disabled',timeout:30000});
        if(role==='parent'){

          const childA={id:'fixture-child',name:'Synthetic sibling',organization_id:'lefteria_fc_academy',team_type:'Academy',team_id:null,academy_group_ids:[]};
          const childB={...childA,id:'fixture-sibling'};
          const childC={...childA,id:'fixture-no-fees',name:'Synthetic child without fees'};
          let familyChildren=[childA,childB,childC],familyUnavailable=false;
          const fixtureFee={id:'10000000-1000-4000-8000-000000000001',player_id:childA.id,
            child_name:childA.name,fee_month:'2020-12-01',due_date:'2020-12-10',amount_cents:6000,
            currency:'EUR',status:'issued',payment_status:'ready',checkout_url:'https://sandbox.payabl.com/synthetic-fee'};
          const fees=[fixtureFee,
            {...fixtureFee,id:'10000000-1000-4000-8000-000000000002',player_id:childB.id,amount_cents:4000,status:'paid',payment_status:'paid',checkout_url:null},
            {...fixtureFee,id:'10000000-1000-4000-8000-000000000003',payment_status:'awaiting_settlement',checkout_url:null},
            {...fixtureFee,id:'10000000-1000-4000-8000-000000000004',player_id:childB.id,amount_cents:4000,payment_status:'not_created',checkout_url:null}];
          const freshReceipt={...fees[1],id:'10000000-1000-4000-8000-000000000005',player_id:childA.id,amount_cents:5000};
          let returnedFees=fees,expectedInvoiceIds=fees.map(row=>row.id);
          const formatEuro=cents=>new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'}).format(cents/100);
          const paymentRequests=[],paymentPopups=[],departures=[];
          const deferred=Promise.withResolvers();
          let invoiceReads=0,receiptReads=0,receiptPause=null;
          await context.route('**/api/mobile/family',route=>{
            assert.equal(route.request().headers().authorization,bearer);
            assert.equal(route.request().method(),'GET');
            if(familyUnavailable)return route.fulfill({status:503,json:{code:'synthetic_family_unavailable'}});
            return route.fulfill({json:{children:familyChildren}});
          });
          await context.route('**/api/mobile/finance/training-fees',route=>{
            assert.equal(route.request().headers().authorization,bearer);
            assert.equal(route.request().method(),'GET');
            return route.fulfill({json:{preferred_day:5,save_card_requested:false,automatic_collection_requested:false,
              automatic_collection_active:false,saved_card_available:false,fees:returnedFees}});
          });
          await context.route(/\/api\/mobile\/finance\/invoices\/multi\.pdf(?:\?|$)/,async route=>{
            assert.equal(route.request().headers().authorization,bearer);
            assert.equal(route.request().method(),'GET');
            assert.equal(new URL(route.request().url()).searchParams.get('ids'),expectedInvoiceIds.join(','));
            invoiceReads++;
            await deferred.promise;
            return route.fulfill({status:503,json:{code:'synthetic_invoice_unavailable'}}).catch(()=>{});
          });
          const serveReceipt=async route=>{
            assert.equal(route.request().headers().authorization,bearer);
            assert.equal(route.request().method(),'GET');
            receiptReads++;
            const hold=receiptPause;
            if(hold)await hold.promise;
            // A small generated PDF fixture, never a real person's receipt.
            const objects=['<< /Type /Catalog /Pages 2 0 R >>','<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
              '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> >>'];
            let pdf='%PDF-1.4\n%'+'.'.repeat(512)+'\n';
            const offsets=[0];
            for(let i=0;i<objects.length;i++){offsets.push(Buffer.byteLength(pdf));pdf+=(i+1)+' 0 obj\n'+objects[i]+'\nendobj\n';}
            const xref=Buffer.byteLength(pdf);
            pdf+='xref\n0 '+offsets.length+'\n0000000000 65535 f \n'+offsets.slice(1).map(offset=>String(offset).padStart(10,'0')+' 00000 n \n').join('')+
              'trailer\n<< /Size '+offsets.length+' /Root 1 0 R >>\nstartxref\n'+xref+'\n%%EOF\n';
            return route.fulfill({contentType:'application/pdf',body:Buffer.from(pdf)});
          };
          await context.route('**/api/mobile/finance/invoices/'+fees[1].id+'.pdf',serveReceipt);
          await context.route('**/api/mobile/finance/invoices/'+freshReceipt.id+'.pdf',serveReceipt);
          await context.route(/^https:\/\/(?:pay4\.)?sandbox\.payabl\.com(?:\/|$)/,route=>{
            paymentRequests.push(route.request().url());return route.abort();
          });
          context.on('page',extra=>paymentPopups.push(extra));
          page.on('framenavigated',frame=>{
            if(frame===page.mainFrame()){
              const url=new URL(frame.url());
              if(url.origin!==origin||url.pathname!=='/app')departures.push(frame.url());
            }
          });
          const writesBefore=privateWrites;
          try{
            await page.goto(origin+'/app?tab=financials');
            const finance=page.getByTestId('parent-training-fees');
            await finance.getByRole('heading',{name:'Δίδακτρα Ακαδημίας',exact:true}).waitFor();
            assert.equal(await page.getByTestId('bottom-tab-financials').locator('.nav-label').innerText(),'Οικονομικά');
            const filter=finance.getByTestId('parent-finance-child-filter');
            await filter.locator('option[value="'+childC.id+'"]').waitFor({state:'attached'});
            assert.deepEqual(await filter.locator('option').allTextContents(),['Όλα τα παιδιά','Synthetic sibling (1)','Synthetic sibling (2)','Synthetic child without fees']);
            const ready=finance.locator('[data-fee-id="'+fixtureFee.id+'"]');
            const paid=finance.getByTestId('parent-finance-history').locator('[data-fee-id="'+fees[1].id+'"]');
            await paid.waitFor();
            assert.equal(await finance.getByTestId('parent-finance-due-total').innerText(),formatEuro(10000));
            assert.equal(await finance.getByTestId('parent-finance-open-total').innerText(),formatEuro(16000));
            assert.equal(await finance.getByTestId('parent-finance-paid-total').innerText(),formatEuro(4000));
            const warning=ready.getByTestId('parent-fee-in-app-payment-unavailable');
            await warning.waitFor({state:'visible'});
            assert.equal(await finance.getByTestId('parent-fee-in-app-payment-unavailable').count(),1);
            assert.equal(await warning.locator('xpath=ancestor::*[@data-record-actions-more]').count(),0);
            assert.equal(await finance.locator('a[href*="payabl"]').count(),0);
            await finance.getByText('Εξοφλήθηκε · επιβεβαιωμένη συναλλαγή',{exact:true}).waitFor();
            await finance.getByText('Σε αναμονή εκκαθάρισης · δεν έχει εξοφληθεί',{exact:true}).waitFor();
            await finance.getByText('Ο ασφαλής σύνδεσμος πληρωμής δεν έχει εκδοθεί ακόμη.',{exact:true}).waitFor();
            const family=finance.getByTestId('parent-download-family-invoice');
            const requested=page.waitForRequest(req=>new URL(req.url()).pathname==='/api/mobile/finance/invoices/multi.pdf');
            await family.click();
            await requested;
            assert.equal(await family.isDisabled(),true);
            assert.equal(await warning.isVisible(),true,'Payment status remains visible while invoice controls are disabled');
            const response=page.waitForResponse(res=>new URL(res.url()).pathname==='/api/mobile/finance/invoices/multi.pdf'&&res.status()===503);
            deferred.resolve();
            await response;
            await page.waitForFunction(()=>!document.querySelector('[data-testid="parent-download-family-invoice"]')?.disabled);
            assert.equal(invoiceReads,1);
            assert.equal(await warning.isVisible(),true);
            assert.equal(await finance.locator('a[href*="payabl"]').count(),0);

            assert.equal(await ready.getByText('Οφειλή σε εκκρεμότητα',{exact:true}).count(),1);
            await finance.getByTestId('parent-finance-download-error').waitFor();

            // Filtering applies to exact child identity, totals and PDF IDs.
            await filter.selectOption(childA.id);
            await paid.waitFor({state:'detached'});
            assert.equal(await finance.getByTestId('parent-finance-due-total').innerText(),formatEuro(6000));
            assert.equal(await finance.getByTestId('parent-finance-paid-total').innerText(),formatEuro(0));
            expectedInvoiceIds=fees.filter(row=>row.player_id===childA.id).map(row=>row.id);
            const filteredResponse=page.waitForResponse(res=>new URL(res.url()).pathname==='/api/mobile/finance/invoices/multi.pdf'&&res.status()===503);
            await family.click();
            await filteredResponse;
            await page.waitForFunction(()=>!document.querySelector('[data-testid="parent-download-family-invoice"]')?.disabled);
            assert.equal(invoiceReads,2);
            assert.equal(await warning.isVisible(),true);
            await filter.selectOption(childB.id);
            await paid.waitFor();
            await ready.waitFor({state:'detached'});
            assert.equal(await finance.getByTestId('parent-finance-due-total').innerText(),formatEuro(4000));
            assert.equal(await finance.getByTestId('parent-finance-paid-total').innerText(),formatEuro(4000));
            const receipt=paid.getByRole('button',{name:'Λήψη απόδειξης PDF',exact:true});
            const downloadingReceipt=page.waitForEvent('download');
            await receipt.click();
            const file=await downloadingReceipt;
            assert.equal(file.suggestedFilename(),'receipt-'+fees[1].id+'.pdf');
            assert.equal(await file.failure(),null);
            assert.equal(receiptReads,1);
            await page.waitForFunction(()=>!document.querySelector('[data-fee-bucket="paid"] [data-testid="parent-download-invoice"]')?.disabled);
            await filter.selectOption(childC.id);
            await finance.getByText('Δεν υπάρχουν διαθέσιμες χρεώσεις διδάκτρων στο όνομά σου για αυτή την επιλογή.',{exact:true}).waitFor();
            assert.equal(await finance.locator('[data-fee-id]').count(),0);
            assert.equal(await finance.getByTestId('parent-download-family-invoice').count(),0);

            // Hold a previously authorized receipt response across a narrower
            // family reply and then a failed verification. The fee endpoint
            // deliberately still returns stale B rows; neither they nor the
            // old receipt may regain authority. Observe actual Blob validation
            // and anchor clicks in this isolated browser, not a sleep alone.
            await filter.selectOption(childB.id);
            await paid.waitFor();
            await page.evaluate(()=>{
              window.__financePdfValidations=0;
              window.__financeDownloadClicks=[];
              const text=Blob.prototype.text;
              Blob.prototype.text=async function(){
                const value=await text.call(this);
                if(value==='%PDF-')window.__financePdfValidations++;
                return value;
              };
              const click=HTMLAnchorElement.prototype.click;
              HTMLAnchorElement.prototype.click=function(){
                if(this.href.startsWith('blob:')&&this.download)window.__financeDownloadClicks.push(this.download);
                return click.call(this);
              };
            });
            receiptPause=Promise.withResolvers();
            const staleRequest=page.waitForRequest(req=>new URL(req.url()).pathname.endsWith('/'+fees[1].id+'.pdf'));
            await receipt.click();
            await staleRequest;
            await page.waitForFunction(()=>document.querySelector('[data-fee-bucket="paid"] [data-testid="parent-download-invoice"]')?.disabled===true);
            familyChildren=[childA];returnedFees=fees;
            await finance.getByTestId('parent-finance-refresh').click();
            await finance.getByText('Η πρόσβαση στο επιλεγμένο παιδί δεν είναι πλέον διαθέσιμη. Επίλεξε άλλο παιδί ή όλα τα παιδιά.',{exact:true}).waitFor();
            assert.equal(await finance.locator('[data-fee-id]').count(),0);
            await finance.getByTestId('parent-finance-child-filter').selectOption('');
            await finance.getByTestId('parent-finance-single-child').waitFor();
            assert.equal(await finance.getByTestId('parent-finance-child-filter').count(),0);
            assert.equal(await finance.getByTestId('parent-finance-single-child').locator('strong').innerText(),childA.name);
            await warning.waitFor();
            assert.equal(await finance.getByTestId('parent-finance-due-total').innerText(),formatEuro(6000));
            assert.equal(await finance.locator('[data-player-id="'+childB.id+'"]').count(),0);
            await finance.getByText('Ορισμένα στοιχεία δεν συμφωνούν με την τρέχουσα πρόσβαση στα παιδιά και δεν εμφανίζονται. Ανανέωσε τα οικονομικά.',{exact:true}).waitFor();
            familyUnavailable=true;
            await finance.getByTestId('parent-finance-refresh').click();
            await finance.getByTestId('parent-finance-retry').waitFor();
            assert.equal(await finance.locator('[data-fee-id]').count(),0);
            assert.equal(await finance.getByTestId('parent-finance-due-total').count(),0);
            assert.equal(await finance.getByTestId('parent-finance-paid-total').count(),0);
            receiptPause.resolve();
            receiptPause=null;
            await page.waitForFunction(()=>window.__financePdfValidations===1);
            await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
            assert.deepEqual(await page.evaluate(()=>window.__financeDownloadClicks),[],'Delayed old receipt cannot download after scope loss, even on family error');
            assert.equal(receiptReads,2);

            // A new, independently verified family and fee read can still
            // retrieve an authorized A receipt through the real PDF controller.
            familyUnavailable=false;
            returnedFees=[...fees.filter(row=>row.player_id===childA.id),freshReceipt];
            await finance.getByTestId('parent-finance-retry').click();
            await finance.getByTestId('parent-finance-single-child').waitFor();
            await warning.waitFor();
            assert.equal(await finance.getByTestId('parent-finance-due-total').innerText(),formatEuro(6000));
            assert.equal(await finance.getByTestId('parent-finance-paid-total').innerText(),formatEuro(5000));
            assert.equal(await finance.locator('[data-player-id="'+childB.id+'"]').count(),0);
            const recoveredReceipt=finance.getByTestId('parent-finance-history').locator('[data-fee-id="'+freshReceipt.id+'"]').getByRole('button',{name:'Λήψη απόδειξης PDF',exact:true});
            const recoveredDownload=page.waitForEvent('download');
            await recoveredReceipt.click();
            const recovered=await recoveredDownload;
            assert.equal(recovered.suggestedFilename(),'receipt-'+freshReceipt.id+'.pdf');
            assert.equal(await recovered.failure(),null);
            assert.deepEqual(await page.evaluate(()=>window.__financeDownloadClicks),['receipt-'+freshReceipt.id+'.pdf']);
            assert.equal(receiptReads,3);
            assert.equal(new URL(page.url()).origin,origin);
            assert.equal(new URL(page.url()).pathname,'/app');
            assert.equal(new URL(page.url()).searchParams.get('tab'),'financials');
            assert.equal(privateWrites,writesBefore,'Reading fees and a failed invoice read cannot initiate a payment');
            assert.deepEqual(paymentRequests,[]);
            assert.deepEqual(paymentPopups,[]);
            assert.deepEqual(departures,[]);
            assert.equal(context.pages().length,1);
            await page.screenshot({path:path.join(artifacts,'parent-in-app-payment-unavailable-'+viewport.name+'.png')});
          }finally{deferred.resolve();receiptPause?.resolve();}
        }
        if(role==='coach' && !desktop)await verifyChatHistory(page,origin,bearer);
        if(role==='coach'){
          // Cold event links must expose the app header Back even if the scoped
          // event API is unavailable. Neither a URL nor Back grants access.
          for(const [suffix,tab,returnTab,date] of [
            ['match/session-a','matches','matches',null],
            ['training/session-a?date=2026-12-07','calendar','calendar','2026-12-07']
          ]){
            await page.goto(origin+'/app/'+suffix,{waitUntil:'domcontentloaded',timeout:30000});
            await page.getByTestId('mobile-app').waitFor({state:'visible',timeout:25000});
            await back.waitFor({state:'visible'});
            assert.equal(await page.getByTestId('bottom-tab-'+tab).getAttribute('aria-current'),'location');
            await back.click();
            await page.waitForURL(url=>url.pathname==='/app'&&url.searchParams.get('tab')===returnTab&&url.searchParams.get('date')===date);
          }
        }
        assert.deepEqual(forbidden,[],'Club routes may not switch identity or request FootVers social records');
        results.push({role,viewport:viewport.name,status:200,
          screenshot,secondaryScreenshot,secondary,kind:'synthetic-me-real-protected-route',
          meChecks,unavailablePrivateRequests:unexpected,
          width:snapshot.clientWidth,scrollWidth:snapshot.scrollWidth});
        await page.close();
      }catch(error){
        failures.push(role+'/'+viewport.name+': '+(error.stack||error.message));
      }finally{await context.close();}
    }
  }
  // Distinct synthetic sign-ins sharing one phone. Even a verified second grant
  // or an overbroad cached role list must not expose a browser switch.
  const phone='+35799123456', grants=['parent','fan'];
  const profiles={
    parent:{id:'11111111-1111-4111-8111-111111111111',role:'parent',name:'Synthetic Parent Profile',email:'parent@example.test',favorite_team:null},
    fan:{id:'22222222-2222-4222-8222-222222222222',role:'fan',name:'Synthetic Fan Profile',email:'fan@example.test',favorite_team:'academy'}
  };
  for(const profile of Object.values(profiles)) Object.assign(profile,{phone,available_roles:grants,current_role_available:true,
    platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-11-28T00:00:00Z',avatar_url:null,linked_player_ids:[],academy_group_ids:[]});
  for(const active of grants){
    const profileContext=await browser.newContext({viewport:{width:390,height:844},locale:'el-GR'});
    try{
      let otpRequests=0,switches=0,checks=0;
      await profileContext.addInitScript(role=>{
        localStorage.setItem('mobile_token','synthetic-'+role+'-token');
        localStorage.setItem('mobile_available_roles','["parent","fan","management"]');
      },active);
      await profileContext.route('**/api/mobile/**',async route=>{
        const req=route.request(),endpoint=new URL(req.url()).pathname;
        const send=(status,json)=>route.fulfill({status,json,headers:{'Cache-Control':'no-store'}});
        if(endpoint.includes('/auth/request-otp')||endpoint.includes('/auth/verify-otp')){otpRequests++;return send(403,{});}
        if(endpoint==='/api/mobile/auth/switch-role'){switches++;return send(403,{});}
        if(req.headers().authorization!=='Bearer synthetic-'+active+'-token')return send(401,{code:'invalid_bearer'});
        if(endpoint==='/api/mobile/auth/me'&&req.method()==='GET'){checks++;return send(200,profiles[active]);}
        return send(503,{detail:'No private fixture supplied'});
      });
      const page=await profileContext.newPage();
      await page.goto(origin+'/app?tab=profile',{waitUntil:'domcontentloaded'});
      const profile=page.getByTestId('mobile-own-profile');
      const heading=profile.getByRole('heading',{name:profiles[active].name,exact:true});
      await heading.waitFor();
      await assertNoRoleSwitch(page);
      if(active==='parent'){
        const coldHistoryLength=await page.evaluate(()=>window.history.length);
        await page.getByTestId('mobile-header-back').click();
        await page.waitForURL(origin+'/app');
        assert.equal(await page.evaluate(()=>window.history.length),coldHistoryLength,
          'A cold profile link should replace itself with app home');
      }else{
        assert.equal(await page.getByTestId('mobile-header-back').count(),0);
        await page.getByTestId('bottom-tab-home').click();
        await page.getByRole('heading',{name:'Καλώς ήρθες, '+profiles.fan.name,exact:true}).waitFor();
      }
      await page.getByTestId('mobile-profile').click();
      await heading.waitFor();
      await assertNoRoleSwitch(page);
      const other=profiles[active==='parent'?'fan':'parent'];
      assert.equal(await profile.getByText(other.name,{exact:true}).count(),0);
      assert.equal(await profile.getByText(other.email,{exact:true}).count(),0);
      assert.equal(await page.getByTestId('favorite-team-select').count(),0);
      assert.equal(await page.getByTestId('fan-community-owner').count(),0);
      assert.equal(await page.getByTestId('mobile-app').getAttribute('data-mobile-role'),active);
      assert.equal(new URL(page.url()).searchParams.get('tab'),'profile');
      assert.equal(checks,1);
      await page.getByTestId('profile-logout').click();
      await page.getByTestId('mobile-guest-app').waitFor();
      assert.equal(await page.getByTestId('mobile-own-profile').count(),0);
      assert.equal(await page.evaluate(()=>localStorage.getItem('mobile_token')),null);
      assert.equal(switches,0);assert.equal(otpRequests,0);
      results.push({kind:'synthetic-profile-isolation',active,switches,otpRequests,logout:'guest'});
    }catch(error){failures.push('Profile isolation '+active+': '+(error.stack||error.message));}
    finally{await profileContext.close();}
  }
  // Real Svelte route/controller with synthetic ballot service responses.
  // This is a browser UX check, not real native voting activation.
  const ballotContext=await browser.newContext({viewport:{width:390,height:844},locale:'el-GR',serviceWorkers:'block'});
  try {
    const month='2026-11';
    let ballot={month_key:month,voting_open:false,my_vote_player_id:null,revision:0};
    let writes=0,publicReads=0,pickerReads=0,conflictNext=false;
    const candidate=(id,name,extra={})=>({id,name,number:9,position:'Forward',image_url:null,
      organization_id:'lefteria_fc',team_type:'First Team',...extra});
    const publicRoster={organization_id:'lefteria_fc',time_zone:'Asia/Nicosia',
      generated_at:'2026-11-28T11:00:00Z',snapshot_at:'2026-11-27T10:00:00Z',
      players:[candidate('a','Published A'),candidate('b','Published B'),
        candidate('inactive','Inactive Candidate'),candidate('youth','PRIVATE YOUTH SENTINEL',{organization_id:'lefteria_fc_academy',team_type:'Academy'})],
      modules:[{id:'potm',organization_id:'lefteria_fc',status:'empty',quarantined_count:0}],
      potm:{organization_id:'lefteria_fc',month_key:month,total_votes:0,results:[]}};
    const fan={id:'11111111-1111-4111-8111-111111111111',phone:'+35799123456',role:'fan',
      name:'Synthetic Ballot Fan',platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',
      last_login:'2026-11-28T00:00:00Z',available_roles:['fan'],current_role_available:true,
      avatar_url:null,linked_player_ids:[],academy_group_ids:[]};
    await ballotContext.addInitScript(()=>{localStorage.setItem('mobile_token','synthetic-ballot-token');
      localStorage.setItem('mobile_available_roles','["fan","management"]');});
    await ballotContext.route('**/api/public/sections?*',async route=>{
      publicReads++;
      assert.equal(route.request().headers().authorization,undefined);
      assert.equal(new URL(route.request().url()).searchParams.get('organization_id'),'lefteria_fc');
      return route.fulfill({status:200,contentType:'application/json',body:JSON.stringify(publicRoster)});
    });
    await ballotContext.route('**/api/mobile/**',async route=>{
      const req=route.request(), endpoint=new URL(req.url()).pathname;
      const send=(status,body)=>route.fulfill({status,contentType:'application/json',headers:{'Cache-Control':'private, no-store'},body:JSON.stringify(body)});
      if(req.headers().authorization!=='Bearer synthetic-ballot-token')return send(401,{code:'invalid_bearer'});
      if(endpoint==='/api/mobile/auth/me'&&req.method()==='GET')return send(200,fan);
      if(endpoint==='/api/mobile/players-list'&&req.method()==='GET'){
        pickerReads++;
        return send(200,{players:[{id:'a',name:'PRIVATE CANONICAL SENTINEL'},{id:'b'},{id:'youth'}]});
      }
      if(endpoint==='/api/mobile/potm/ballot'){
        if(req.method()==='GET')return send(200,ballot);
        if(req.method()==='PUT'){
          writes++;
          const body=req.postDataJSON();
          assert.deepEqual(Object.keys(body).sort(),['expected_revision','month_key','player_id']);
          assert.equal(body.month_key,month);
          if(conflictNext){conflictNext=false;ballot={...ballot,my_vote_player_id:'b',revision:2};
            return send(409,{code:'potm_revision_conflict',detail:'Refresh required'});}
          assert.equal(body.expected_revision,ballot.revision);
          ballot={...ballot,my_vote_player_id:body.player_id,revision:ballot.revision+1};
          return send(200,ballot);
        }
      }
      return send(503,{detail:'No private fixture supplied'});
    });
    const page=await ballotContext.newPage();
    await useFanComponentFixture(page,origin);
    await page.goto(origin+'/app?tab=home',{waitUntil:'domcontentloaded'});
    await page.getByTestId('mobile-directory').click();
    await page.getByTestId('mobile-more-workspace').getByRole('button',{name:'Παίκτης του μήνα',exact:true}).click();
    const screen=page.getByTestId('mobile-potm-ballot');
    await screen.getByTestId('mobile-potm-closed').waitFor();
    assert.equal(writes,0);assert.equal(pickerReads,0);assert.equal(publicReads,0);
    assert.equal(await screen.getByTestId('mobile-potm-save').count(),0);
    ballot={...ballot,voting_open:true};
    await screen.getByTestId('mobile-potm-refresh').click();
    await screen.getByTestId('mobile-potm-candidate-a').waitFor();
    assert.equal(await screen.getByTestId('mobile-potm-candidate-inactive').count(),0);
    assert.equal(await screen.getByTestId('mobile-potm-candidate-youth').count(),0);
    assert.doesNotMatch(await screen.textContent(),/PRIVATE.*SENTINEL/);
    await screen.getByTestId('mobile-potm-candidate-a').check();
    await screen.getByTestId('mobile-potm-save').click();
    await screen.getByTestId('mobile-potm-confirmation').waitFor();
    assert.equal(writes,0,'Vote must require explicit confirmation');
    await screen.getByTestId('mobile-potm-confirm').click();
    await screen.getByTestId('mobile-potm-success').waitFor();
    assert.equal(writes,1);assert.equal(ballot.my_vote_player_id,'a');
    await screen.getByTestId('mobile-potm-candidate-b').check();
    await screen.getByTestId('mobile-potm-save').click();
    conflictNext=true;
    await screen.getByTestId('mobile-potm-confirm').click();
    await screen.getByTestId('mobile-potm-error').waitFor();
    assert.equal(writes,2);
    assert.equal(await screen.getByTestId('mobile-potm-save').count(),0,'Conflict must require explicit refresh');
    await screen.getByTestId('mobile-potm-refresh').click();
    await screen.getByTestId('mobile-potm-withdraw').waitFor();
    assert.match(await screen.getByTestId('mobile-potm-current').textContent(),/Published B/);
    await screen.getByTestId('mobile-potm-withdraw').click();
    assert.equal(writes,2);
    await screen.getByTestId('mobile-potm-confirm').click();
    await screen.getByTestId('mobile-potm-success').waitFor();
    assert.equal(ballot.my_vote_player_id,null);assert.equal(ballot.revision,3);assert.equal(writes,3);
    const dimensions=await page.evaluate(()=>[document.documentElement.scrollWidth,document.documentElement.clientWidth]);
    assert.ok(dimensions[0]<=dimensions[1]+2,'Ballot screen overflows phone viewport');
    await page.screenshot({path:path.join(artifacts,'authenticated-fan-potm-phone.png'),fullPage:true,animations:'disabled'});
    const savedWrites=writes;
    await screen.getByTestId('mobile-potm-results').click();
    await page.getByTestId('mobile-public-screen').waitFor();
    assert.equal(new URL(page.url()).pathname,'/app');
    assert.equal(new URL(page.url()).searchParams.get('view'),'results');
    assert.equal(await screen.count(),0);
    await page.getByTestId('mobile-potm-back').click();
    await screen.getByTestId('mobile-potm-refresh').waitFor();
    assert.equal(writes,savedWrites);
    results.push({kind:'synthetic-potm-ballot-lifecycle',writes,publicReads,pickerReads,revision:ballot.revision});
  }catch(error){failures.push('POTM ballot lifecycle: '+(error.stack||error.message));}
  finally{await ballotContext.close();}
  // Exercise the real Training Hub route and controls against a synthetic,
  // stateful server. Database/OTP authority is covered by separate HTTP CI.
  for(const [role,viewport] of [['player',viewports[0]],['player',viewports[1]],['fan',viewports[1]]]){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},
      locale:'el-GR',colorScheme:'dark',reducedMotion:'reduce'});
    try{
      const fixtureId=n=>'11111111-1111-4111-8111-'+String(n).padStart(12,'0');
      const token='synthetic-training-journey-'+role;
      const at='2026-12-03T08:00:00Z';
      const writes=[],errors=[],failuresSeen=[];
      let stage='not_released',revoked=false,classificationReady=false,replacement=false;
      let gameStarts=0,gameReads=0,gameSubmissions=0,gameRevoked=false,gameRun=null;
      let historyRevoked=false,historyReads=0;
      let recommendationReads=0,recommendationMismatch=true,cohortSignals=0;
      let recommendationFocus='passing_decisions',heldRecommendation=null;
      let materialReads=0,availabilityReads=0,materialMismatch=true,materialRevoked=false,materialRevision=78;
      let materialAckWrites=0,materialAckRevision=null,materialAckFail=true;
      let awardsRevoked=false,awardReads=0;
      let pendingCelebrations=['first_lesson'],celebrationReads=0,celebrationWrites=0,shareReads=0,shareRevoked=false,downloads=0;
      let heldShareAuthorization=null;

      const gameDefinition={rule_version:1,width:2400,height:1600,tick_limit:40,move_speed:50,
        pressure_speed:10,ball_speed:400,contact_radius:40,initial_carrier:1,
        actors:[{id:1,attacker:true,start:{x:300,y:800}},{id:2,attacker:true,start:{x:1500,y:800}},
          {id:3,attacker:true,start:{x:300,y:1400}},{id:4,attacker:false,start:{x:900,y:800}}]};
      const expectedCommands=[{tick:1,action:'move',x:1,y:0,target:0},
        {tick:2,action:'pass',x:0,y:0,target:2},{tick:3,action:'wait',x:0,y:0,target:0}];
      const identity={id:fixtureId(1),phone:'+35799123456',role,name:'Synthetic learning '+role,
        platform:'Web/PWA',created_at:at,last_login:at,available_roles:[role],current_role_available:true,
        avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]};
      const enrollment={status:'enrolled',created:false,learner_id:fixtureId(2),started_at:at,
        policy_version:1,age_band:role==='player'?'U10':'U12',verified_position:'all',
        classification_changed:false,classrooms:[{topic:'passing',locale:'el',reviewed_lessons:2}]};
      const answerSet=[1,2,3].map(n=>({id:fixtureId(10+n),sequence:n,prompt:'Fixture question '+n,
        choices:['First option','Second option','Third option','Fourth option']}));
      const grade={score:1,total:3,submitted_at:at};
      let reminderOptIn=false,reminderDue=false,autoOptIn=false,assessmentOpen=role==='fan',assessmentReads=0;
      const quizAt=role==='player'?'2026-12-15T08:00:00Z':'2026-12-07T08:00:00Z';
      const currentUnit=()=>{
        const next=stage==='next';
        return {status:'released',assignment_id:fixtureId(next?6:replacement?20:3),unit_version_id:fixtureId(next?7:replacement?21:4),
          unit_number:next?2:1,released_at:at,locale:'el',objective:'Fixture passing objective',
          estimated_minutes:10,lesson:{title:next?'Fixture follow-up lesson':replacement?'Fixture replacement lesson':'Fixture passing lesson',
            body:next?'Follow-up passing practice.':replacement?'Protect the ball before the pass.':'Look up before sending the pass.',revision_id:fixtureId(next?8:replacement?22:5)},
          lesson_completed_at:stage==='completed'||stage==='assessed'?at:null,
          lesson_ready_notice:stage==='next'||(stage==='released'&&!replacement),
          quiz_ready_notice:stage==='completed'&&assessmentOpen&&!replacement,
          quiz_reminders_enabled:reminderOptIn,
          quiz_reminder:reminderOptIn&&reminderDue&&!next&&!replacement&&stage!=='assessed',
          assessment:stage==='assessed'?grade:null,clock:{practice_at:at,quiz_at:quizAt,next_at:'2026-12-10T08:00:00Z',
            quiz_ready:stage==='completed'&&assessmentOpen,next_ready:stage==='assessed'}};
      };
      await context.addInitScript(({token,role})=>{
        localStorage.setItem('mobile_token',token);
        localStorage.setItem('mobile_available_roles',JSON.stringify([role]));
      },{token,role});
      await context.route('**/api/mobile/**',async route=>{
        const req=route.request(), endpoint=new URL(req.url()).pathname;
        const send=(status,body)=>route.fulfill({status,contentType:'application/json',
          headers:{'Cache-Control':'private, no-store'},body:JSON.stringify(body)});
        if(req.headers().authorization!=='Bearer '+token)return send(401,{code:'invalid_bearer'});
        if(endpoint==='/api/mobile/auth/me'&&req.method()==='GET')return send(200,identity);
        if(endpoint==='/api/mobile/hub/training-enrollment'&&req.method()==='GET'){
          if(stage==='reclassified')return send(200,{...enrollment,classification_changed:true,classrooms:null});
          return send(200,{...enrollment,age_band:role==='player'&&stage==='next'?'U12':enrollment.age_band});
        }
        if(endpoint==='/api/mobile/hub/training-achievements/celebrations'&&req.method()==='GET'){
          assert.equal(new URL(req.url()).search,'');assert.equal(req.postData(),null);celebrationReads++;
          return send(200,{status:'available',catalog_version:1,pending:pendingCelebrations});
        }
        if(endpoint==='/api/mobile/hub/training-achievements/celebrations/acknowledge'&&req.method()==='POST'){
          assert.deepEqual(req.postDataJSON(),{code:'first_lesson'});celebrationWrites++;
          pendingCelebrations=[];
          return send(200,{status:'available',catalog_version:1,pending:[]});
        }
        if(endpoint==='/api/mobile/hub/training-achievements/share'&&req.method()==='POST'){
          shareReads++;
          const body=req.postDataJSON();
          assert.deepEqual(Object.keys(body).sort(),['code','format']);
          assert.equal(body.code,'first_lesson');
          assert.ok(['story','square'].includes(body.format));
          if(role!=='fan'||shareRevoked)return send(403,{code:'role_unavailable'});
          const hold=heldShareAuthorization;
          heldShareAuthorization=null;
          if(hold)await hold;
          return send(200,{status:'authorized',catalog_version:1,...body});
        }
        if(endpoint==='/api/mobile/hub/training-achievements'&&req.method()==='GET'){
          assert.equal(new URL(req.url()).search,'');assert.equal(req.postData(),null);awardReads++;
          if(awardsRevoked)return send(403,{code:'role_unavailable'});
          return send(200,{status:'available',catalog_version:1,items:[
            {code:'first_lesson',target:1,progress:1,earned:true},{code:'first_assessment',target:1,progress:1,earned:true},
            {code:'learning_consistency',target:4,progress:1,earned:false},{code:'football_scholar',target:10,progress:1,earned:false},
            {code:'first_football_iq',target:1,progress:1,earned:true},{code:'football_iq_explorer',target:5,progress:1,earned:false},
            {code:'football_iq_scholar',target:10,progress:1,earned:false}]});
        }
        if(endpoint==='/api/mobile/hub/football-iq/passing/recommendation'&&req.method()==='GET'){
          assert.equal(new URL(req.url()).search,'');assert.equal(req.postData(),null);recommendationReads++;
          const hold=heldRecommendation;
          heldRecommendation=null;
          if(hold)await hold;
          if(stage!=='completed')return send(200,{status:'current_unit_first',policy_version:1});
          return send(200,{status:'optional_practice',policy_version:1,focus:recommendationFocus,
            assignment_id:fixtureId(recommendationMismatch?20:3),unit_version_id:fixtureId(4),scenario_version_id:fixtureId(99)});
        }
        if(endpoint==='/api/mobile/hub/football-iq/passing/cohort-demand'&&req.method()==='POST'){
          assert.equal(role,'player','Fans must not contribute Academy cohort signals');
          assert.equal(new URL(req.url()).search,'');assert.equal(req.postData(),null);
          cohortSignals++;
          // Simulate disabled rollout; approved learning must remain usable.
          return send(503,{code:'unavailable'});
        }
        if((endpoint==='/api/mobile/hub/football-iq/passing/material'||endpoint==='/api/mobile/hub/football-iq/passing/material/availability')&&req.method()==='GET'){
          assert.equal(new URL(req.url()).search,'');assert.equal(req.postData(),null);
          const availability=endpoint.endsWith('/availability');
          if(availability)availabilityReads++;else materialReads++;
          if(materialRevoked)return send(403,{code:'role_unavailable'});
          const metadata={status:'optional_material',policy_version:1,focus:'passing_decisions',
            assignment_id:fixtureId(3),unit_version_id:fixtureId(4),scenario_version_id:fixtureId(materialMismatch?98:99),
            content_id:fixtureId(77),revision_id:fixtureId(materialRevision),title:'Fixture approved passing article'};
          return send(200,availability?metadata:{...metadata,body:'Look up and check the passing lanes. '.repeat(5)});
        }
        if(endpoint==='/api/mobile/hub/football-iq/passing/material/acknowledgment'){
          assert.equal(new URL(req.url()).search,'');
          if(materialRevoked)return send(403,{code:'role_unavailable'});
          if(materialMismatch)return send(200,{status:'no_material'});
          const target={assignment_id:fixtureId(3),unit_version_id:fixtureId(4),revision_id:fixtureId(materialRevision)};
          if(req.method()==='POST'){
            assert.deepEqual(req.postDataJSON(),target);materialAckWrites++;
            if(materialAckFail)return send(503,{code:'unavailable'});
            materialAckRevision=materialRevision;
          }else{assert.equal(req.method(),'GET');assert.equal(req.postData(),null);}
          return send(200,{status:'available',...target,acknowledged:materialAckRevision===materialRevision});
        }
        if(endpoint==='/api/mobile/hub/football-iq/passing/history'&&req.method()==='GET'){
          assert.equal(new URL(req.url()).search,'');assert.equal(req.postData(),null);historyReads++;
          if(historyRevoked)return send(403,{code:'role_unavailable'});
          return send(200,{status:'available',window_days:30,sample_limit:100,samples:[
            {scenario_version_id:fixtureId(99),rule_version:1,completed_runs:1,substantial_runs:0,opportunities:1,
              received:0,intercepted:1,decision_points:0,execution_points:0,evidence_status:'insufficient',decision_percent:null,execution_percent:null},
            {scenario_version_id:fixtureId(98),rule_version:1,completed_runs:2,substantial_runs:0,opportunities:8,
              received:7,intercepted:1,decision_points:9,execution_points:14,evidence_status:'sufficient',decision_percent:56,execution_percent:88}
          ]});
        }
        if(endpoint==='/api/mobile/hub/football-iq/passing'&&req.method()==='POST'){
          const body=req.postDataJSON();
          const target={assignment_id:fixtureId(3),unit_version_id:fixtureId(4)};
          assert.equal(body.assignment_id,target.assignment_id);
          assert.equal(body.unit_version_id,target.unit_version_id);
          if(body.operation==='start'){
            assert.equal(stage,'completed');
            assert.deepEqual(Object.keys(body).sort(),['assignment_id','operation','request_id','unit_version_id']);
            assert.match(body.request_id,/^[0-9a-f-]{36}$/i);
            gameStarts++;
            const now=Date.now();
            gameRun={status:'issued',run_id:fixtureId(100+gameStarts),scenario_version_id:fixtureId(99),
              fingerprint:'a'.repeat(64),definition:gameDefinition,title:'Fixture Football IQ',
              objective:'Find the clear passing lane.',issued_at:new Date(now-1000).toISOString(),
              expires_at:new Date(now+600000).toISOString()};
            return send(200,gameRun);
          }
          assert.deepEqual(body,{operation:'read',...target,run_id:gameRun?.run_id});
          gameReads++;
          return gameRevoked?send(403,{code:'role_unavailable'}):send(200,gameRun);
        }
        if(endpoint==='/api/mobile/hub/football-iq/passing/submit'&&req.method()==='POST'){
          assert.deepEqual(req.postDataJSON(),{assignment_id:fixtureId(3),unit_version_id:fixtureId(4),
            run_id:gameRun?.run_id,commands:expectedCommands});
          gameSubmissions++;
          // First receipt is deliberately mismatched; it must not be shown
          // as successful. The identical retry receives a verified summary.
          return send(200,{status:'completed',run_id:gameRun.run_id,rule_version:1,ticks:3,
            opportunities:1,received:0,intercepted:1,decision_points:gameSubmissions===1?1:0,
            execution_points:0,completed_at:new Date().toISOString()});
        }
        if(endpoint!=='/api/mobile/hub/training-delivery'||req.method()!=='POST')
          return send(503,{code:'isolated_private_api_unavailable'});
        if(revoked)return send(403,{code:'role_unavailable'});
        const body=req.postDataJSON();
        const noticeCapability=req.headers()['x-lefteria-lesson-notice'];
        assert.equal(req.headers()['x-lefteria-assessment-feedback'],body.operation==='submit'?'1':undefined,
          'Reviewed feedback must be negotiated on quiz submission only');
        if(noticeCapability==='4'||noticeCapability==='5'){
          assert.equal(noticeCapability,role==='fan'?'4':'5','Automatic release preference used the wrong learner track');
          if(body.operation==='read_auto_release')assert.deepEqual(body,{operation:'read_auto_release'});
          else {
            assert.deepEqual(body,{operation:'set_auto_release',auto_release_enabled:!autoOptIn});
            autoOptIn=body.auto_release_enabled;
          }
          return send(200,{status:'auto_release_preferences',available:true,enabled:autoOptIn});
        }
        assert.equal(req.headers()['x-lefteria-lesson-notice'],'3','Notice projection must be explicitly negotiated');
        if(body.operation==='set_reminders'){
          assert.deepEqual(body,{operation:'set_reminders',reminders_enabled:!reminderOptIn});
          reminderOptIn=body.reminders_enabled;
          writes.push(body.operation);
          return send(200,currentUnit());
        }
        if(body.operation==='read'){
          assert.deepEqual(body,{operation:'read'});
          return send(200,stage==='not_released'?{status:'not_released'}:
            stage==='reclassified'?{status:'classification_review_required'}:
            stage==='withdrawn'||stage==='graded-withdrawn'?{status:'unit_review_required'}:currentUnit());
        }
        writes.push(body.operation);
        if(body.operation==='release'){
          assert.deepEqual(body,{operation:'release',locale:'el'});
          if(stage==='withdrawn'){replacement=true;stage='released';return send(200,currentUnit());}
          if(stage==='graded-withdrawn'){stage='next';return send(200,currentUnit());}
          if(stage==='reclassified'){
            if(!classificationReady)return send(200,{status:'no_approved_next_unit'});
            stage='next';return send(200,currentUnit());
          }
          assert.equal(stage,'not_released');
          stage='released';return send(200,currentUnit());
        }
        const target={assignment_id:fixtureId(replacement?20:3),unit_version_id:fixtureId(replacement?21:4)};
        assert.equal(body.assignment_id,target.assignment_id);
        assert.equal(body.unit_version_id,target.unit_version_id);
        if(body.operation==='complete'){
          assert.equal(stage,'released');
          stage='completed';return send(200,currentUnit());
        }
        if(body.operation==='assessment'){
          assert.equal(stage,'completed');
          assessmentReads++;
          if(!assessmentOpen)return send(200,{status:'locked'});
          return send(200,{status:'ready',...target,questions:answerSet});
        }
        if(body.operation==='submit'){
          assert.equal(stage,'completed');
          assert.deepEqual(body.answers,answerSet.map((q,i)=>({question_id:q.id,selected_index:i===0?0:1})));
          stage='assessed';return send(200,{status:'assessed',...target,...grade,
            feedback:answerSet.map((q,i)=>({question_id:q.id,sequence:i+1,correct:i===0,
              explanation:i===1?'Fixture reviewed passing explanation':''}))});
        }
        assert.equal(body.operation,'advance');
        assert.equal(stage,'assessed');
        stage='next';return send(200,currentUnit());
      });
      const page=await context.newPage();
      page.on('pageerror',error=>errors.push(error.message));
      page.on('response',response=>{
        if(new URL(response.url()).pathname==='/api/mobile/hub/training-delivery'&&response.status()>=400)
          failuresSeen.push(response.status());
      });
      const initial=await page.goto(origin+'/app?tab=traininghub',{waitUntil:'domcontentloaded'});
      assert.equal(initial?.status(),200);
      page.on('download',()=>downloads++);
      const celebration=page.getByTestId('educational-celebration');
      await celebration.waitFor({state:'visible'});
      assert.match(await celebration.getByRole('heading',{level:2}).innerText(),new RegExp(identity.name));
      assert.equal(celebrationWrites,0,'Displaying a celebration must not acknowledge it');
      await page.screenshot({path:path.join(artifacts,'authenticated-educational-celebration-'+role+'-'+viewport.name+'.png'),animations:'disabled'});
      await celebration.getByRole('button',{name:'Πώς θα κερδίσω το επόμενο;'}).click();
      const nextBadge=page.getByTestId('training-achievements');
      await nextBadge.getByTestId('educational-badge-detail').waitFor();
      assert.match(await nextBadge.getByTestId('educational-badge-detail').innerText(),/Συνέπεια στη μάθηση/);
      assert.equal(celebrationWrites,1);
      await celebration.waitFor({state:'hidden'});
      await page.reload({waitUntil:'domcontentloaded'});
      await page.getByTestId('training-hub-workspace').waitFor();
      await page.waitForFunction(()=>document.querySelector('[data-testid="training-achievements-open"]')!==null);
      for(let i=0;i<100&&celebrationReads<2;i++)await page.waitForTimeout(20);
      assert.ok(celebrationReads>=2);
      assert.equal(await celebration.isVisible(),false,'Acknowledged celebration reappeared on reload');
      assert.equal(celebrationWrites,1);
      const journey=page.getByTestId('training-weekly-learning');
      const autoPreference=page.getByTestId('training-auto-release');
      {
        await autoPreference.waitFor();
        assert.equal(await autoPreference.getAttribute('aria-pressed'),'false');
        await autoPreference.click();
        await page.locator('[data-testid="training-auto-release"][aria-pressed="true"]').waitFor();
        await autoPreference.click();
        await page.locator('[data-testid="training-auto-release"][aria-pressed="false"]').waitFor();
      }
      await journey.getByRole('button',{name:'Έναρξη πρώτης ενότητας'}).click();
      await journey.getByText('Look up before sending the pass.',{exact:true}).waitFor();
      const deliveryNotice=journey.getByTestId('training-lesson-ready');
      const quizNotice=journey.getByTestId('training-quiz-ready');
      const reminder=journey.getByTestId('training-quiz-reminder');
      const reminders=journey.getByTestId('training-reminder-preference');
      await reminders.waitFor();
      assert.equal(await reminders.getAttribute('aria-pressed'),'false');
      await reminders.click();
      await journey.locator('[data-testid="training-reminder-preference"][aria-pressed="true"]').waitFor();
      assert.equal(await reminder.count(),0,'The reminder appeared before its configured threshold');
      assert.equal(await quizNotice.count(),0);
      await deliveryNotice.waitFor();
      assert.equal(await deliveryNotice.innerText(),'Το μάθημά σου είναι διαθέσιμο.');
      assert.equal(await deliveryNotice.count(),1);
      await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
      await deliveryNotice.waitFor();
      assert.equal(await deliveryNotice.count(),1,'Refreshing duplicated the in-app notice');
      assert.equal(await journey.getByRole('button',{name:'Άνοιγμα αξιολόγησης'}).count(),0);
      await journey.getByRole('button',{name:'Ολοκλήρωσα το μάθημα'}).click();
      if(role==='player'){
        // The completed lesson still has a server-locked assessment. Its
        // pinned opening is later than the nominal next-unit interval.
        // Only a fresh server readiness flag may expose the question action.
        await journey.getByTestId('training-assessment-locked').waitFor();
        const opening=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',day:'numeric',month:'short',hour:'2-digit',minute:'2-digit'}).format(new Date(quizAt));
        assert.ok((await journey.getByTestId('training-assessment-opening').innerText()).includes(opening));
        assert.ok((await journey.getByTestId('training-assessment-locked').innerText()).includes(opening));
        assert.match(await journey.getByTestId('training-reminder-timing').innerText(),/48 ώρες μετά την παρακάτω ημερομηνία/);
        assert.doesNotMatch(await journey.innerText(),/Ημέρα [46]/);
        assert.equal(await journey.getByRole('button',{name:'Άνοιγμα αξιολόγησης',exact:true}).count(),0);
        assert.equal(await journey.getByRole('button',{name:'Επόμενη ενότητα',exact:true}).count(),0);
        assert.equal(await quizNotice.count(),0);assert.equal(await reminder.count(),0);assert.equal(assessmentReads,0);
        assert.equal(await journey.getByText('Fixture question 1',{exact:true}).count(),0);
        await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
        await journey.getByTestId('training-assessment-locked').waitFor();
        assert.equal(assessmentReads,0,'A locked refresh must not request questions');
        await page.screenshot({path:path.join(artifacts,'authenticated-delayed-assessment-'+viewport.name+'.png'),fullPage:true,animations:'disabled'});
        assessmentOpen=true;
        await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
      }
      await quizNotice.waitFor();
      assert.equal(await quizNotice.innerText(),'Η αξιολόγησή σου είναι διαθέσιμη.');
      const gameEntry=journey.getByTestId('training-football-iq-start');
      const pitch=journey.getByTestId('football-iq-pitch');
      const recommended=journey.getByTestId('football-iq-recommended-start');
      await page.waitForFunction(()=>document.querySelector('[data-testid="training-football-iq-start"]')!==null);
      // Wait until the mismatched recommendation was actually requested.
      for(let i=0;i<100&&recommendationReads===0;i++)await page.waitForTimeout(20);
      assert.ok(recommendationReads>=1);
      assert.equal(await recommended.count(),0,'Foreign assignment recommendation must not be shown');
      assert.equal(cohortSignals,0,'Mismatched recommendation triggered cohort demand');
      recommendationMismatch=false;
      await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
      await recommended.waitFor();
      const materialOpen=journey.getByTestId('football-iq-material-open');
      const materialArticle=journey.getByTestId('football-iq-material');
      const materialUnavailable=journey.getByTestId('football-iq-material-unavailable');
      if(role==='player'){
        for(let i=0;i<100&&cohortSignals===0;i++)await page.waitForTimeout(20);
        assert.equal(cohortSignals,1,'Exact recommendation must trigger one internal signal');
      }else assert.equal(cohortSignals,0,'Fan must not signal Academy demand');
      const materialNotice=journey.getByTestId('football-iq-material-notice');
      for(let i=0;i<100&&availabilityReads===0;i++)await page.waitForTimeout(20);
      assert.ok(availabilityReads>0,'Current recommendation must check private material availability');
      const hideSuggestion=journey.getByTestId('football-iq-recommendation-hide');
      const showSuggestion=journey.getByTestId('football-iq-recommendation-show');
      const refreshJourney=journey.getByRole('button',{name:'Ανανέωση διαδρομής'});
      const isSuggestionRequest=request=>new URL(request.url()).pathname.endsWith('/passing/recommendation');
      const suggestionIdle=()=>page.waitForFunction(()=>document.querySelector('[data-testid="football-iq-recommendation"]')?.getAttribute('aria-busy')==='false');
      const collateral=()=>[availabilityReads,materialReads,materialAckWrites,cohortSignals,gameStarts];
      await suggestionIdle();
      const quiet=collateral();
      await hideSuggestion.click();
      await showSuggestion.waitFor();
      await page.waitForFunction(()=>document.activeElement?.getAttribute('data-testid')==='football-iq-recommendation-show');
      assert.equal(await recommended.count(),0);
      assert.equal(await gameEntry.isVisible(),true,'Hiding personalized practice must not hide normal practice');
      assert.equal(await journey.getByRole('heading',{name:'Fixture passing lesson'}).isVisible(),true);
      const duringRefresh=page.waitForResponse(response=>isSuggestionRequest(response.request()));
      await refreshJourney.click();
      await duringRefresh;
      await showSuggestion.waitFor();
      await suggestionIdle();
      assert.equal(await materialOpen.count(),0);
      assert.deepEqual(collateral(),quiet,'Routine same-unit recheck accessed dismissed material, demand, acknowledgment or game');

      const gate=Promise.withResolvers();
      heldRecommendation=gate.promise;
      const startedReveal=page.waitForRequest(isSuggestionRequest);
      await showSuggestion.click();
      const staleRequest=await startedReveal;
      const replacementRead=page.waitForResponse(response=>isSuggestionRequest(response.request()));
      await refreshJourney.click();
      await replacementRead;
      await showSuggestion.waitFor();
      await suggestionIdle();
      const lateResponse=page.waitForResponse(response=>response.request()===staleRequest);
      gate.resolve();
      await (await lateResponse).finished();
      await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
      assert.equal(await recommended.count(),0,'Replaced reveal request repopulated dismissed practice');
      assert.deepEqual(collateral(),quiet,'Stale reveal caused side effects');

      recommendationMismatch=true;
      await showSuggestion.focus();
      await page.keyboard.press('Enter');
      await journey.getByTestId('football-iq-recommendation-unavailable').waitFor();
      await suggestionIdle();
      assert.equal(await showSuggestion.getAttribute('aria-disabled'),'false');
      await page.waitForFunction(()=>document.activeElement?.getAttribute('data-testid')==='football-iq-recommendation-show');
      assert.deepEqual(collateral(),quiet,'A failed reveal must not request material or start practice');
      recommendationMismatch=false;
      const freshReveal=page.waitForResponse(response=>isSuggestionRequest(response.request()));
      await page.keyboard.press('Enter');
      await freshReveal;
      await recommended.waitFor();
      await page.waitForFunction(()=>document.activeElement?.getAttribute('data-testid')==='football-iq-recommendation-hide');
      await suggestionIdle();
      assert.deepEqual([materialReads,materialAckWrites,gameStarts],[quiet[1],quiet[2],quiet[4]]);
      await hideSuggestion.click();
      recommendationFocus='passing_execution';
      await refreshJourney.click();
      await journey.getByRole('heading',{name:'Εξασκήσου στην αποφυγή ανακοπών'}).waitFor();
      assert.equal(await showSuggestion.count(),0,'A dismissal must not suppress a different recommendation');
      recommendationFocus='passing_decisions';
      await refreshJourney.click();
      await journey.getByRole('heading',{name:'Δοκίμασε διαφορετικές επιλογές πάσας'}).waitFor();
      await suggestionIdle();
      assert.equal(materialReads,0,'Full article must not be fetched before explicit request');
      assert.equal(await materialNotice.count(),0,'Mismatched material availability was exposed');
      await materialOpen.click();
      await materialUnavailable.waitFor();
      assert.equal(await materialArticle.count(),0,'Mismatched scenario material was exposed');
      materialMismatch=false;
      const beforeAvailability=materialReads;
      await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
      await materialNotice.waitFor();
      assert.equal(materialReads,beforeAvailability,'Availability refresh downloaded article body');
      assert.equal(await materialArticle.count(),0,'Availability opened article automatically');
      materialRevision=79;
      await materialOpen.click();
      await materialUnavailable.waitFor();
      assert.equal(await materialArticle.count(),0,'Changed revision opened without fresh consent');
      await materialNotice.waitFor();
      await materialOpen.click();
      await materialArticle.getByRole('heading',{name:'Fixture approved passing article'}).waitFor();
      const ackButton=materialArticle.getByTestId('football-iq-material-acknowledge');
      const ackConfirmed=materialArticle.getByTestId('football-iq-material-acknowledged');
      await ackButton.waitFor();
      assert.equal(materialAckWrites,0,'Opening material must not claim acknowledgment');
      await ackButton.click();
      await journey.getByTestId('football-iq-material-ack-error').waitFor();
      assert.equal(await ackConfirmed.count(),0,'Failed write appeared confirmed');
      materialAckFail=false;
      await materialOpen.click();
      await ackButton.click();
      await ackConfirmed.waitFor();
      assert.equal(materialAckWrites,2);
      await materialArticle.getByRole('button',{name:'Κλείσιμο ανάγνωσης'}).click();
      await journey.getByTestId('football-iq-material-reading-state').getByText('✓ Επιβεβαιωμένη ανάγνωση').waitFor();
      await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
      await journey.getByTestId('football-iq-material-reading-state').getByText('✓ Επιβεβαιωμένη ανάγνωση').waitFor();
      await materialOpen.click();
      await ackConfirmed.waitFor();
      assert.equal(materialAckWrites,2,'Refresh must not repeat acknowledgment');
      const materialWidth=await page.evaluate(()=>[document.documentElement.scrollWidth,document.documentElement.clientWidth]);
      assert.ok(materialWidth[0]<=materialWidth[1]+2,'Material overflows viewport');
      await page.screenshot({path:path.join(artifacts,'authenticated-football-iq-material-'+role+'-'+viewport.name+'.png'),fullPage:true,animations:'disabled'});
      materialRevoked=true;
      await materialArticle.getByTestId('football-iq-material-refresh').click();
      await materialUnavailable.waitFor();
      assert.equal(await materialArticle.count(),0,'Revoked material remained visible');
      assert.ok(materialReads>=3);
      assert.equal(cohortSignals,role==='player'?1:0,'Repeated recommendation refresh must not spam the signal endpoint');
      await recommended.waitFor();
      const readsBefore=recommendationReads;
      await recommended.click();
      await pitch.waitFor({state:'visible'});
      assert.ok(recommendationReads>=readsBefore+2,'Recommended practice must recheck before opening and issuance');
      await pitch.waitFor({state:'visible'});
      assert.equal(await pitch.getByRole('heading',{name:'Fixture Football IQ'}).count(),1);
      assert.equal(await journey.getByRole('button',{name:'Άνοιγμα αξιολόγησης'}).count(),0);
      assert.equal(await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).count(),0);
      const gameWidth=await page.evaluate(()=>[document.documentElement.scrollWidth,document.documentElement.clientWidth]);
      assert.ok(gameWidth[0]<=gameWidth[1]+2,'Football IQ pitch overflows viewport');
      const gameScreenshot='authenticated-football-iq-'+role+'-'+viewport.name+'.png';
      await page.screenshot({path:path.join(artifacts,gameScreenshot),fullPage:true,animations:'disabled'});
      const assistedControls=pitch.getByTestId('football-iq-assisted-controls');
      if(!(await assistedControls.evaluate(node=>node.open)))await assistedControls.locator('summary').click();
      const right=pitch.getByRole('button',{name:'Δεξιά',exact:true});
      await right.focus();
      await page.keyboard.press('ArrowRight');
      await pitch.getByText('0.1 / 4.0″',{exact:true}).waitFor();
      await pitch.getByRole('button',{name:'Πάσα στον παίκτη 2',exact:true}).click();
      const confirm=pitch.getByRole('button',{name:'Επιβεβαίωση αποτελέσματος'});
      await confirm.click();
      const retry=pitch.getByRole('button',{name:'Νέα προσπάθεια υποβολής'});
      await retry.waitFor();
      assert.equal(await pitch.getByText('ΕΠΙΒΕΒΑΙΩΜΕΝΗ ΠΡΟΣΠΑΘΕΙΑ').count(),0,'Mismatched receipt was accepted');
      await retry.click();
      await pitch.getByText('ΕΠΙΒΕΒΑΙΩΜΕΝΗ ΠΡΟΣΠΑΘΕΙΑ').waitFor();
      assert.equal(gameSubmissions,2);
      await pitch.getByTestId('football-iq-review-open').click();
      const review=pitch.getByTestId('football-iq-review');
      await review.waitFor();
      const directions=review.getByTestId('football-iq-review-directions');
      assert.equal(await directions.count(),0,'No direction disclosure without a selected verified moment');
      await review.getByTestId('football-iq-review-moment-0').click();
      await review.getByText('Η πάσα ανακόπηκε',{exact:true}).waitFor();
      await review.getByText('Ελεύθερες γραμμές εκείνη τη στιγμή: #3',{exact:true}).waitFor();
      assert.equal(await review.getByTestId('football-iq-review-tick').innerText(),'0.10 / 0.3″');
      const summary=directions.getByText('Κατευθύνσεις πάσας',{exact:true});
      const selectedDirection=directions.getByText('Επιλεγμένη πάσα προς #2: δεξιά',{exact:true});
      assert.equal(await selectedDirection.isVisible(),false,'Directions are optional');
      await summary.focus();
      await summary.press('Enter');
      await selectedDirection.waitFor();
      await directions.getByText('Εναλλακτική γραμμή προς #3: κάτω',{exact:true}).waitFor();
      assert.equal(await summary.evaluate(el=>document.activeElement===el),true);
      const timeline=review.getByRole('slider',{name:'Χρόνος επανάληψης'});
      assert.equal(await timeline.getAttribute('aria-valuetext'),'0,1 από 0,3 δευτερόλεπτα');
      await timeline.focus();
      await timeline.press('ArrowRight');
      assert.equal(await review.getByTestId('football-iq-review-tick').innerText(),'0.11 / 0.3″');
      for(let step=1;step<10;step++)await timeline.press('ArrowRight');
      assert.equal(await review.getByTestId('football-iq-review-tick').innerText(),'0.20 / 0.3″');
      assert.equal(await timeline.getAttribute('aria-valuetext'),'0,2 από 0,3 δευτερόλεπτα');
      for(let step=0;step<10;step++)await timeline.press('ArrowLeft');
      assert.equal(await review.getByTestId('football-iq-review-tick').innerText(),'0.10 / 0.3″');
      assert.equal(await timeline.getAttribute('aria-valuetext'),'0,1 από 0,3 δευτερόλεπτα');
      await review.getByRole('button',{name:'Αναπαραγωγή',exact:true}).click();
      await review.getByText('0.30 / 0.3″',{exact:true}).waitFor();
      await review.getByRole('button',{name:'Δες ξανά την απόφαση'}).click();
      assert.equal(await review.getByTestId('football-iq-review-tick').innerText(),'0.10 / 0.3″');
      const reviewWidth=await page.evaluate(()=>[document.documentElement.scrollWidth,document.documentElement.clientWidth]);
      assert.ok(reviewWidth[0]<=reviewWidth[1]+2,'Football IQ review overflows viewport');
      await page.screenshot({path:path.join(artifacts,'authenticated-football-iq-review-'+role+'-'+viewport.name+'.png'),fullPage:true,animations:'disabled'});
      await review.getByRole('button',{name:'Όλη η προσπάθεια'}).click();
      assert.equal(await directions.count(),0,'An unselected replay never exposes a direction list');
      assert.equal(gameSubmissions,2,'Review navigation never submits another result');
      await review.getByRole('button',{name:'Πίσω στο αποτέλεσμα'}).click();
      await pitch.getByRole('button',{name:'Επιστροφή στο μάθημα'}).click();
      await gameEntry.waitFor();
      await gameEntry.click();
      await pitch.waitFor({state:'visible'});
      gameRevoked=true;
      await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
      await journey.getByText('Η άσκηση δεν είναι διαθέσιμη για την τρέχουσα συνεδρία.').waitFor();
      assert.equal(await pitch.count(),0,'Revoked run left pitch visible');
      assert.ok(gameReads>=1,'Current game authority was not rechecked');
      await journey.getByRole('button',{name:'Επιστροφή στο μάθημα'}).click();
      await quizNotice.waitFor();
      assert.equal(gameStarts,2);
      reminderDue=true;
      await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
      await reminder.waitFor();
      assert.equal(await reminder.count(),1);
      await reminders.click();
      await journey.locator('[data-testid="training-reminder-preference"][aria-pressed="false"]').waitFor();
      assert.equal(await reminder.count(),0,'Opt-out left a reminder visible');
      await reminders.click();
      await reminder.waitFor();
      await journey.getByRole('button',{name:'Άνοιγμα αξιολόγησης'}).click();
      assert.equal(await deliveryNotice.count(),0,'Completed lesson still showed a lesson-ready notice');
      const submit=journey.getByRole('button',{name:'Υποβολή αξιολόγησης'});
      if(role==='fan'){
        await submit.waitFor();
        stage='withdrawn';
        await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
        const recover=journey.getByRole('group',{name:'Συνέχεια στη γλώσσα του προηγούμενου μαθήματος',exact:true}).getByRole('button',{name:'Ελληνικά',exact:true});
        await recover.waitFor();
        assert.equal(await submit.count(),0,'Withdrawn quiz still exposed submit controls');
        assert.equal(await reminder.count(),0,'Withdrawn quiz still showed a reminder');
        assert.equal(await journey.getByRole('heading',{name:'Fixture passing lesson'}).count(),0);
        await recover.click();
        await journey.getByRole('heading',{name:'Fixture replacement lesson'}).waitFor();
        assert.equal(await deliveryNotice.count(),0,'Same-week replacement created another lesson notice');
        assert.equal(await journey.getByRole('button',{name:'Άνοιγμα αξιολόγησης'}).count(),0,'Replacement reused a completion');
        await journey.getByRole('button',{name:'Ολοκλήρωσα το μάθημα'}).click();
        await journey.getByRole('button',{name:'Άνοιγμα αξιολόγησης'}).click();
      }

      await submit.waitFor();
      assert.ok(await submit.isDisabled(),'An incomplete assessment must not be submitted');
      const reviewedExplanation=journey.getByText('Fixture reviewed passing explanation',{exact:true});
      assert.equal(await reviewedExplanation.count(),0,'An open quiz must not show post-submit explanations');
      for(const [i,q] of answerSet.entries())
        await journey.getByRole('group',{name:i+1+'. '+q.prompt}).getByRole('radio',{name:q.choices[i===0?0:1]}).check();
      assert.equal(await page.getByTestId('mobile-school-navigation').count(),0);
      assert.equal(await page.getByTestId('training-progress-open').count(),0);
      const stay=page.waitForEvent('dialog',{timeout:5000}).then(async dialog=>{
        const type=dialog.type();
        await dialog.dismiss();
        assert.equal(type,'confirm');
      });
      await Promise.all([stay,page.getByTestId('mobile-notifications').click()]);
      assert.equal(new URL(page.url()).searchParams.get('tab'),'traininghub');
      assert.equal(await journey.locator('input[data-training-choice]:checked').count(),answerSet.length);
      await submit.click();
      await reminder.waitFor({state:'hidden'});
      await journey.getByRole('heading',{name:'Αποτέλεσμα: 1/3'}).waitFor();
      assert.equal(await quizNotice.count(),0,'An assessed quiz still showed a ready notice');
      await reviewedExplanation.waitFor();
      const feedbackWidth=await page.evaluate(()=>[document.documentElement.scrollWidth,document.documentElement.clientWidth]);
      assert.ok(feedbackWidth[0]<=feedbackWidth[1]+2,'Assessment feedback overflows viewport');
      if(role==='player'){
        stage='reclassified';
        await page.getByTestId('training-hub-workspace').getByRole('button',{name:'Ανανέωση',exact:true}).click();
        const transition=journey.getByRole('group',{name:'Συνέχεια στη γλώσσα του προηγούμενου μαθήματος',exact:true}).getByRole('button',{name:'Ελληνικά',exact:true});
        await transition.waitFor();
        assert.equal(await journey.getByRole('heading',{name:'Fixture passing lesson'}).count(),0);
        await transition.click();
        await journey.getByText('Η επόμενη ενότητα δεν έχει εγκριθεί ακόμη. Η πρόοδός σου παραμένει.').waitFor();
        classificationReady=true;
        await transition.click();
        await page.getByTestId('training-hub-workspace').getByText('U12',{exact:true}).waitFor();
      }else{
        stage='graded-withdrawn';
        await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
        const recover=journey.getByRole('group',{name:'Συνέχεια στη γλώσσα του προηγούμενου μαθήματος',exact:true}).getByRole('button',{name:'Ελληνικά',exact:true});
        await recover.waitFor();
        assert.equal(await journey.getByRole('heading',{name:'Fixture replacement lesson'}).count(),0);
        assert.equal(await submit.count(),0);
        await recover.click();
      }
      await journey.getByRole('heading',{name:'Fixture follow-up lesson'}).waitFor();
      await deliveryNotice.waitFor();
      assert.equal(await journey.getByRole('heading',{name:'Αποτέλεσμα: 1/3'}).count(),0);
      assert.equal(await reviewedExplanation.count(),0,'A successor must not show prior reviewed explanations');
      await page.getByTestId('training-achievements-open').click();
      const badges=page.getByTestId('training-achievements');
      await badges.getByTestId('training-achievements-count').waitFor();
      assert.equal(await journey.count(),0,'Educational badge collection must be separate');
      await badges.getByTestId('educational-badge-football_scholar').click();
      await badges.getByTestId('educational-badge-detail').waitFor();
      assert.equal(await badges.locator('meter').evaluate(node=>node.value),1);
      const badgeWidth=await page.evaluate(()=>[document.documentElement.scrollWidth,document.documentElement.clientWidth]);
      assert.ok(badgeWidth[0]<=badgeWidth[1]+2,'Educational badge collection overflows viewport');
      await page.screenshot({path:path.join(artifacts,'authenticated-training-achievements-'+role+'-'+viewport.name+'.png'),fullPage:true,animations:'disabled'});
      assert.equal(await badges.getByRole('button',{name:'Κοινοποίηση επιτεύγματος'}).count(),0,'Locked badge offered a share action');
      await badges.getByTestId('educational-badge-first_lesson').click();
      if(role==='fan'){
        await badges.getByRole('button',{name:'Κοινοποίηση επιτεύγματος'}).click();
        const panel=badges.getByTestId('educational-share-panel');
        const image=panel.locator('img');
        await image.waitFor();
        await image.evaluate(img=>img.decode());
        assert.deepEqual(await image.evaluate(img=>[img.naturalWidth,img.naturalHeight]),[1080,1920]);
        await panel.getByRole('button',{name:'Post · 1:1'}).click();
        await panel.getByRole('button',{name:'Αποθήκευση εικόνας'}).waitFor();
        await image.evaluate(img=>img.decode());
        assert.deepEqual(await image.evaluate(img=>[img.naturalWidth,img.naturalHeight]),[1080,1080]);
        const previewUrl=await image.getAttribute('src');
        await page.evaluate(()=>{
          // Isolated browser signals only: never invoke an OS share sheet,
          // clipboard permission prompt, real download, or external app.
          const probe={active:true,shares:0,copies:0,downloadClicks:0};
          globalThis.trainingShareGestureProbe=probe;
          Object.defineProperties(navigator,{
            userActivation:{configurable:true,value:{get isActive(){return probe.active;}}},
            canShare:{configurable:true,value:()=>true},
            share:{configurable:true,value:async()=>{probe.shares++;}},
            clipboard:{configurable:true,value:{writeText:async()=>{probe.copies++;}}}
          });
          const click=HTMLAnchorElement.prototype.click;
          HTMLAnchorElement.prototype.click=function(){
            if(this.hasAttribute('download')){probe.downloadClicks++;return;}
            return click.call(this);
          };
        });

        const beforeShare=shareReads;
        let releaseShareAuthorization;
        heldShareAuthorization=new Promise(resolve=>{releaseShareAuthorization=resolve;});
        const shareRequest=page.waitForRequest(request=>
          request.method()==='POST'&&new URL(request.url()).pathname==='/api/mobile/hub/training-achievements/share');
        try{
          await panel.getByRole('button',{name:'Κοινοποίηση',exact:true}).click();
          await shareRequest;
          await page.evaluate(()=>{globalThis.trainingShareGestureProbe.active=false;});
        }finally{releaseShareAuthorization();}
        await panel.getByText(
          'Η κοινοποίηση δεν πρόλαβε να ανοίξει. Πάτησε «Αποθήκευση εικόνας» για να κρατήσεις την εικόνα.',{exact:true}).waitFor();
        assert.equal(shareReads,beforeShare+1,'Share did not freshly reauthorize');
        assert.equal(await image.getAttribute('src'),previewUrl,'Lost activation discarded the approved preview');
        assert.ok(await panel.getByRole('button',{name:'Αποθήκευση εικόνας',exact:true}).isEnabled(),'Explicit save was unavailable after lost activation');
        const noShareSideEffects=()=>page.evaluate(()=>{
          const {shares,copies,downloadClicks}=globalThis.trainingShareGestureProbe;
          return {shares,copies,downloadClicks};
        });
        assert.deepEqual(await noShareSideEffects(),{shares:0,copies:0,downloadClicks:0});
        assert.equal(downloads,0,'Lost activation started an automatic download');
        await page.screenshot({path:path.join(artifacts,'authenticated-educational-share-'+viewport.name+'.png'),animations:'disabled'});
        shareRevoked=true;
        const before=shareReads;
        await panel.getByRole('button',{name:'Αποθήκευση εικόνας'}).click();
        await panel.getByText('Η άδεια κοινοποίησης δεν είναι πλέον διαθέσιμη.').waitFor();
        assert.equal(await image.count(),0,'Revocation left a private preview visible');
        assert.equal(shareReads,before+1,'Export did not reauthorize');
        assert.equal(downloads,0,'Revoked export initiated a download');
        assert.deepEqual(await noShareSideEffects(),{shares:0,copies:0,downloadClicks:0});
        await panel.getByRole('button',{name:'Κλείσιμο κοινοποίησης'}).click();
      }else{
        assert.equal(await badges.getByRole('button',{name:'Κοινοποίηση επιτεύγματος'}).count(),0,'Academy child received a self-share control');
        assert.equal(shareReads,0);
      }
      awardsRevoked=true;
      await badges.getByRole('button',{name:'Ανανέωση επιτευγμάτων'}).click();
      await badges.getByText('Τα εκπαιδευτικά επιτεύγματα δεν είναι διαθέσιμα για την τρέχουσα συνεδρία.').waitFor();
      assert.equal(await badges.getByTestId('training-achievements-count').count(),0);
      assert.ok(awardReads>=2);
      await badges.getByRole('button',{name:'Πίσω στο Training Hub'}).click();
      await page.getByTestId('training-progress-open').click();
      const progress=page.getByTestId('football-iq-progress');
      await progress.getByTestId('football-iq-progress-summary').waitFor();
      assert.equal(await journey.count(),0,'Progress must be a separate view');
      assert.equal(await progress.getByTestId('football-iq-progress-sample').count(),2);
      assert.equal(await progress.getByTestId('football-iq-progress-insufficient').count(),1);
      // Meter fallback text and the visible strong label can both match
      // getByText. Assert each accessible metric's value independently.
      const scored=progress.getByTestId('football-iq-progress-sample').nth(1);
      assert.deepEqual(await scored.locator('.metric strong').allTextContents(),['56%','88%']);
      assert.deepEqual(await scored.locator('meter').evaluateAll(nodes=>nodes.map(node=>node.value)),[56,88]);
      const progressWidth=await page.evaluate(()=>[document.documentElement.scrollWidth,document.documentElement.clientWidth]);
      assert.ok(progressWidth[0]<=progressWidth[1]+2,'Progress screen overflows viewport');
      await page.screenshot({path:path.join(artifacts,'authenticated-football-iq-progress-'+role+'-'+viewport.name+'.png'),fullPage:true,animations:'disabled'});
      historyRevoked=true;
      await progress.getByRole('button',{name:'Ανανέωση προόδου'}).click();
      await progress.getByText('Η προσωπική πρόοδος δεν είναι διαθέσιμη για την τρέχουσα συνεδρία.').waitFor();
      assert.equal(await progress.getByTestId('football-iq-progress-summary').count(),0);
      assert.ok(historyReads>=2);
      await progress.getByRole('button',{name:'Πίσω στο Training Hub'}).click();
      await deliveryNotice.waitFor();
      const dimensions=await page.evaluate(()=>[document.documentElement.scrollWidth,document.documentElement.clientWidth]);
      assert.ok(dimensions[0]<=dimensions[1]+2,'Training Hub screen overflows viewport');
      const screenshot='authenticated-training-journey-'+role+'-'+viewport.name+'.png';
      await page.screenshot({path:path.join(artifacts,screenshot),fullPage:true,animations:'disabled'});
      revoked=true;
      await journey.getByRole('button',{name:'Ανανέωση διαδρομής'}).click();
      await journey.getByText('Η νέα εβδομαδιαία παράδοση δεν είναι ακόμη διαθέσιμη.').waitFor();
      assert.equal(await journey.getByRole('heading',{name:'Fixture follow-up lesson'}).count(),0);
      assert.equal(await deliveryNotice.count(),0,'Revocation left a private notice visible');
      assert.equal(await reminder.count(),0,'Revocation left a private reminder visible');
      assert.equal(await reminders.count(),0,'Revocation left private preferences visible');
      assert.equal(await showSuggestion.count(),0,'Revocation left the recommendation dismissal visible');
      assert.deepEqual(writes,['release','set_reminders','complete','set_reminders','set_reminders','assessment',...(role==='fan'?['release','complete','assessment']:[]),'submit',...(role==='player'?['release','release']:['release'])]);
      assert.deepEqual(failuresSeen,[403],'Only the synthetic revoked delivery may fail');
      assert.deepEqual(errors,[],'The rendered journey must not raise browser errors');
      results.push({kind:'synthetic-training-journey',role,viewport:viewport.name,
        route:'/app?tab=traininghub',screenshot,writes,revokedStatus:403,
        educational:{celebrationReads,celebrationWrites,shareReads,downloads,kind:'synthetic-educational-api-real-browser'},
        footballIq:{gameScreenshot,gameStarts,gameReads,gameSubmissions,kind:'synthetic-game-api-real-browser'}});
    }catch(error){failures.push('Training Hub '+role+'/'+viewport.name+': '+(error.stack||error.message));}
    finally{await context.close();}
  }
  if(!process.argv.includes('--skip-player-school-3d'))await school3d();
  await playerTeam();
  await playerCommunication();
  await verifyMobilePushQuietHours(browser,origin,viewports,results,failures);
  await verifyMobileFanWorker(browser,origin,viewports,results,failures);
  await verifyGuardianLearningSummary(browser,origin,viewports,results,failures);
  await verifyCoachTrainingClock(browser,origin,viewports,results,failures);
  await verifyRotationClock(browser,origin,viewports,results,failures);
  await verifyPostmatchReport(browser,origin,viewports,results,failures);
  await verifyOfficialReels(browser,origin,viewports,results,failures);
  await verifyFanPredictions(browser,origin,viewports,results,failures);
  await verifyFanSubscriptions(browser,origin,viewports,results,failures);
  }
  await writeFile(path.join(artifacts,'authenticated-role-results.json'),
    JSON.stringify({kind:'real-app-controller-with-synthetic-identity-not-real-backend-auth',
      results,failures},null,2)+'\n');
  console.log(JSON.stringify({actualProtectedRoleRouteCases:results.length,failures}));
  assert.equal(failures.length,0,'Authenticated synthetic /app route parity check failed');
}finally{
  await browser?.close();
  if(server && server.exitCode===null){
    const stopped=once(server,'exit');server.kill('SIGTERM');
    await Promise.race([stopped,delay(3000).then(()=>server.kill('SIGKILL'))]);
  }
  await studioReference?.close();
}
