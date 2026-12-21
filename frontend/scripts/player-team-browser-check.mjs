/**
 * Actual /app route/controller with loopback-only synthetic API responses.
 * This verifies UI integration and session races, not backend authorization or
 * real credential sign-in. Imported by the existing authenticated audit.
 */
import assert from 'node:assert/strict';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import {achievementDefinitions} from '../src/lib/mobile/matchday.ts';

const now=new Date('2026-12-16T08:30:00Z'),day='2026-12-16';
const actor='55555555-5555-4555-8555-555555555551';
const player='player-alex',organization='lefteria_fc_academy';
const teams=[
  {id:'player-team-a',kind:'academy_group',name:'Λευτεριά Κ16',banner_url:null},
  {id:'player-team-b',kind:'academy_group',name:'Ομάδα ανάπτυξης',banner_url:null}
];
const viewports=[
  {name:'phone',width:390,height:844,touch:true},
  {name:'desktop',width:1440,height:1000,touch:false}
];
const primary=['home','calendar','traininghub','team','profile'];
const labels=['Αρχική','Πρόγραμμα','Training Hub','Ομάδα','Προφίλ'];

export async function verifyPlayerTeam(browser,base,artifacts) {
  const origin=new URL(base).origin;
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(origin).hostname),
    'Only an isolated loopback app is allowed');
  await mkdir(artifacts,{recursive:true});
  const report={kind:'actual-app-synthetic-player-team-api',route:'/app?tab=team',
    checks:[],screenshots:[],failures:[],contexts:[]};

  async function createApp(viewport,options={}) {
    const context=await browser.newContext({
      viewport:{width:viewport.width,height:viewport.height},isMobile:viewport.touch,
      hasTouch:viewport.touch,deviceScaleFactor:1,locale:'el-GR',timezoneId:'Asia/Nicosia',
      colorScheme:'dark',reducedMotion:'reduce'
    });
    const state={name:options.name??viewport.name,requests:[],errors:[],consoleErrors:[],
      unhandled:[],expectedFailures:[],resourceFailures:[],directoryReads:0,releaseDirectory:null};
    const ownTeams=options.empty?[]:options.multiple?teams:[teams[0]];
    const directory={identity_id:actor,player_id:player,organization_id:organization,teams:ownTeams};
    const detail=team=>({
      identity_id:actor,player_id:player,organization_id:organization,team,today:day,
      training_schedule:'Δευτέρα · Τετάρτη · Παρασκευή, 17:00',
      roster:[
        {id:player,name:'Alex',number:8,position:'Midfielder'},
        {id:team.id+'-n',name:team.id===teams[0].id?'Νίκος Ανδρέου':'Μάριος Γεωργίου',number:11,position:'Forward'},
        {id:team.id+'-g',name:'Ανδρέας Νικολάου',number:1,position:'Goalkeeper'}
      ],
      staff:[{name:'Ανδρέας Χρίστου',role:'Head Coach'},{name:'Γιώργος Πέτρου',role:'Assistant Coach'}],
      activities:[
        {id:'training-'+team.id,kind:'training',title:'Παιχνίδι κατοχής και τελειώματα',
          date:day,end_date:day,start_time:'17:00:00',location:'Γήπεδο Λευτερίας',is_cancelled:false},
        {id:'match-'+team.id,kind:'match',title:'Λευτεριά — Ακαδημία Ακτής',
          date:'2026-12-19',end_date:'2026-12-19',start_time:'10:00:00',location:'Δημοτικό γήπεδο',is_cancelled:false}
      ]
    });
    await context.addInitScript(()=>{
      localStorage.setItem('mobile_token','synthetic-player-team');
      localStorage.setItem('mobile_available_roles',JSON.stringify(['player']));
    });
    await context.route('**/*',async route=>{
      const request=route.request(),url=new URL(request.url()),endpoint=url.pathname;
      const send=(status,body)=>route.fulfill({status,contentType:'application/json',
        headers:{'Cache-Control':'private, no-store'},body:JSON.stringify(body)});
      if(url.origin!==origin)return route.abort();
      if(endpoint==='/api/public/site')return send(200,{organization_id:organization,
        club:{organization_id:organization,name:'ΛΕΥΤΕΡΙΑ FC ACADEMY',logo_url:'/mobile/club-logo.png'}});
      if(!endpoint.startsWith('/api/mobile/'))return route.continue();
      state.requests.push({method:request.method(),endpoint,query:Object.fromEntries(url.searchParams)});
      if(request.headers().authorization!=='Bearer synthetic-player-team')
        return send(401,{code:'invalid_bearer'});
      if(endpoint==='/api/mobile/auth/me')return send(200,{
        id:actor,role:'player',name:'Alex',phone:'+35700000000',platform:'Web/PWA',
        created_at:'2026-09-01T08:00:00Z',last_login:now.toISOString(),available_roles:['player'],
        current_role_available:true,avatar_url:null,linked_player_id:player,
        team_id:null,academy_group_ids:ownTeams.map(t=>t.id),linked_player_ids:[]
      });
      if(endpoint==='/api/mobile/app/notifications/unread-summary')return send(200,{
        unread_count:0,announcements:{enabled:true,unread_count:0},
        group_messages:{enabled:true,unread_count:0},private_messages:{enabled:ownTeams.length>0,unread_count:0}
      });
      if(endpoint==='/api/mobile/polls')return send(200,[]);
      if(endpoint==='/api/mobile/profile/matchday-awards')return send(200,{
        offset:0,has_more:false,items:[],attendance_achievements:[],celebrations:[],
        collection:Object.entries(achievementDefinitions).map(([code,item])=>({
          organization_id:organization,player_id:player,player_name:'Alex',code,
          target:item.target,progress:0,earned:false,match_evidence:null
        })),
        verified_statistics:[{organization_id:organization,player_id:player,player_name:'Alex',
          statistics:{verified_matches:0,appearances:0,minutes_played:0,goals:0,assists:0,
            first_match_date:null,last_match_date:null}}]
      });
      if(endpoint==='/api/mobile/player/teams'){
        state.directoryReads++;
        if(options.holdDirectory)await new Promise(resolve=>{state.releaseDirectory=resolve;});
        if(options.denied){
          state.expectedFailures.push({status:403,endpoint});
          return send(403,{error:{code:'player_team_denied',message:'Unavailable'}});
        }
        if(options.retry&&state.directoryReads===1){
          state.expectedFailures.push({status:503,endpoint});
          return send(503,{error:{code:'player_team_unavailable',message:'Unavailable'}});
        }
        return send(200,options.wrongIdentity?{...directory,identity_id:'55555555-5555-4555-8555-555555555599'}:directory);
      }
      const teamMatch=endpoint.match(/^\/api\/mobile\/player\/teams\/(academy_group|team)\/([^/]+)$/);
      if(teamMatch){
        const team=ownTeams.find(t=>t.kind===teamMatch[1]&&t.id===decodeURIComponent(teamMatch[2]));
        assert.ok(team,'Unlisted team must never be requested');
        return send(200,options.privateField?{...detail(team),guardian_contacts:[]}:detail(team));
      }
      if(endpoint==='/api/mobile/chat/groups')return send(200,{ready:true,
        groups:ownTeams.map(t=>({id:t.id,kind:t.kind,name:t.name,organization_id:organization}))});
      if(/^\/api\/mobile\/chat\/groups\/[^/]+\/[^/]+\/messages$/.test(endpoint)&&request.method()==='GET')
        return send(200,{channel:url.searchParams.get('channel')??'shared',messages:[],next_offset:null});
      if(endpoint==='/api/mobile/chat/unread-summary'||endpoint==='/api/mobile/private/unread-summary')
        return send(200,{unread_count:0,enabled:true});
      if(endpoint==='/api/mobile/private/conversations')return send(200,{conversations:[]});
      if(endpoint.startsWith('/api/mobile/app/announcements/')&&request.method()==='GET')
        return send(200,{announcements:[],next_offset:null});
      if(endpoint==='/api/mobile/auth/logout')return send(200,{});
      state.unhandled.push({method:request.method(),endpoint});
      return send(503,{code:'isolated_fixture_unavailable'});
    });
    const page=await context.newPage();
    page.setDefaultTimeout(15000);page.setDefaultNavigationTimeout(30000);
    await page.clock.install({time:now});
    page.on('pageerror',error=>state.errors.push(error.message));
    page.on('console',message=>{if(message.type()==='error')state.consoleErrors.push(message.text());});
    page.on('response',response=>{
      if(response.status()>=400)state.resourceFailures.push({status:response.status(),
        endpoint:new URL(response.url()).pathname,type:response.request().resourceType()});
    });
    await page.goto(origin+'/app?tab=team',{waitUntil:'domcontentloaded'});
    await page.getByTestId('mobile-app').waitFor();
    return {context,page,state,viewport};
  }
  async function capture(app,name) {
    await app.page.evaluate(()=>document.fonts.ready);
    const file=path.join(artifacts,'player-team-'+name+'.png');
    await app.page.screenshot({path:file,fullPage:true,animations:'disabled'});
    report.screenshots.push(file);
  }
  async function geometry(app) {
    const page=app.page;
    await page.evaluate(()=>document.fonts.ready);
    const size=await page.evaluate(()=>({width:document.documentElement.scrollWidth,viewport:innerWidth}));
    assert.ok(size.width<=size.viewport,'No horizontal overflow: '+JSON.stringify(size));
    const tabs=await page.locator('[data-testid^="bottom-tab-"]').evaluateAll(nodes=>nodes.map(node=>({
      id:node.dataset.testid,label:node.textContent.trim(),
      width:node.getBoundingClientRect().width,height:node.getBoundingClientRect().height
    })));
    assert.deepEqual(tabs.map(t=>t.id),primary.map(tab=>'bottom-tab-'+tab));
    assert.deepEqual(tabs.map(t=>t.label),labels);
    assert.ok(tabs.every(t=>t.width>=44&&t.height>=44),'Primary controls retain 44px targets');
    const clipped=await page.locator('.bottom-items .nav-label').evaluateAll(nodes=>
      nodes.filter(node=>node.scrollWidth>node.clientWidth+1).map(node=>node.textContent));
    assert.deepEqual(clipped,[],'Every requested primary label is readable in full');
    assert.equal(await page.getByTestId('bottom-tab-team').getAttribute('aria-current'),'page');
    assert.equal(await page.getByTestId('mobile-create-post').count(),0);
    const links=await page.getByTestId('player-team-communication').locator('a').evaluateAll(nodes=>
      nodes.map(node=>({width:node.getBoundingClientRect().width,height:node.getBoundingClientRect().height})));
    assert.ok(links.every(link=>link.width>=44&&link.height>=44),'Team actions retain 44px targets');
  }
  async function check(name,viewport,options,run) {
    let app;
    try {
      app=await createApp(viewport,{...options,name});
      await run(app);
      assert.deepEqual(app.state.errors,[],'No uncaught application errors');
      assert.deepEqual(app.state.unhandled,[],'Every requested API operation has an explicit isolated fixture');
      assert.deepEqual(app.state.resourceFailures.filter(failure=>!app.state.expectedFailures.some(expected=>
        expected.status===failure.status&&expected.endpoint===failure.endpoint)),[],
        'No unexpected API or asset response failures');
      report.checks.push(name);
      console.log('Player Team '+name+': passed');
    } catch(error) {
      report.failures.push({name,error:error.stack||String(error)});
      if(app)await capture(app,name+'-failure').catch(()=>{});
    } finally {
      if(app){
        app.state.releaseDirectory?.();
        report.contexts.push({...app.state,releaseDirectory:undefined});
        await app.context.close();
      }
    }
  }

  for(const viewport of viewports)await check(viewport.name+'-team-navigation',viewport,{},async app=>{
    const page=app.page;
    await page.getByTestId('player-team-banner').waitFor();
    assert.equal(await page.getByTestId('player-team-picker').count(),0,'Single membership has no decorative picker');
    assert.match(await page.getByTestId('player-team-roster').innerText(),/Alex/);
    assert.match(await page.getByTestId('player-team-staff').innerText(),/Ανδρέας Χρίστου/);
    await geometry(app);await capture(app,viewport.name);
    const groupRead=page.waitForRequest(request=>
      request.url().includes('/api/mobile/chat/groups/'+organization+'/'+teams[0].id+'/messages'));
    await page.getByTestId('player-team-group').click();
    const groupRequest=await groupRead;
    assert.equal(new URL(groupRequest.url()).searchParams.get('channel'),'players');
    await page.getByTestId('mobile-group-chat').waitFor();
    assert.equal(new URL(page.url()).searchParams.get('channel'),'players');
    assert.match(await page.getByTestId('mobile-group-channel-members').innerText(),/Παίκτες/);
    await page.getByTestId('bottom-tab-team').click();
    await page.getByTestId('player-team-banner').waitFor();
    const announcementRead=page.waitForRequest(request=>
      request.url().includes('/api/mobile/app/announcements/'+organization+'/'+teams[0].id));
    await page.getByTestId('player-team-announcements').click();await announcementRead;
    await page.getByTestId('mobile-app-announcements').waitFor();
    assert.equal(new URL(page.url()).searchParams.get('group'),teams[0].id);
    await page.getByTestId('bottom-tab-team').click();
    await page.getByTestId('player-team-banner').waitFor();
    const privateRead=page.waitForRequest(request=>new URL(request.url()).pathname==='/api/mobile/private/conversations');
    await page.getByTestId('player-team-private').click();await privateRead;
    await page.getByTestId('mobile-private-chat').waitFor();
    assert.equal(new URL(page.url()).searchParams.get('chat_mode'),'private');
    assert.equal(await page.getByRole('button',{name:'Νέα ιδιωτική συνομιλία',exact:true}).count(),0,
      'Player inbox cannot initiate an arbitrary private invitation');
    await page.getByTestId('mobile-player-directory').click();
    await page.getByRole('main').getByText('Κατάστημα',{exact:true}).waitFor();
    await page.getByRole('main').getByText('Αγώνες',{exact:true}).waitFor();
  });

  await check('multiple-memberships-and-explicit-scope',viewports[0],{multiple:true},async app=>{
    const page=app.page;
    await page.getByTestId('player-team-banner').waitFor();
    await page.getByTestId('player-team-picker').selectOption('academy_group:'+teams[1].id);
    await page.waitForURL(url=>url.searchParams.get('team_id')===teams[1].id);
    await page.getByTestId('player-team-banner').getByRole('heading',{name:teams[1].name}).waitFor();
    assert.match(await page.getByTestId('player-team-roster').innerText(),/Μάριος Γεωργίου/);
    assert.doesNotMatch(await page.getByTestId('player-team-roster').innerText(),/Νίκος Ανδρέου/);
    await geometry(app);await capture(app,'phone-multiple');
    await page.goto(origin+'/app?tab=team&kind=academy_group&team_id=unlisted',{waitUntil:'domcontentloaded'});
    await page.getByTestId('player-team-denied').waitFor();
    assert.equal(await page.getByTestId('player-team-banner').count(),0,'Unknown requested team never falls back to another team');
    assert.ok(!app.state.requests.some(r=>r.endpoint.endsWith('/unlisted')));
  });

  for(const [name,options,state] of [
    ['unassigned',{empty:true},'empty'],
    ['denied',{denied:true},'denied'],
    ['wrong-identity',{wrongIdentity:true},'denied'],
    ['unexpected-private-fields',{privateField:true},'denied']
  ])await check(name,viewports[0],options,async app=>{
    await app.page.getByTestId('player-team-'+state).waitFor();
    assert.equal(await app.page.getByTestId('player-team-roster').count(),0);
    assert.equal(await app.page.getByTestId('player-team-group').count(),0);
    assert.equal(await app.page.getByTestId('mobile-app').getAttribute('data-mobile-role'),'player');
  });

  await check('service-error-retry',viewports[0],{retry:true},async app=>{
    await app.page.getByTestId('player-team-error').waitFor();
    await app.page.getByRole('button',{name:'Δοκιμή ξανά',exact:true}).click();
    await app.page.getByTestId('player-team-banner').waitFor();
    assert.equal(app.state.directoryReads,2);
  });

  await check('late-response-after-navigation',viewports[0],{holdDirectory:true},async app=>{
    await app.page.getByTestId('player-team-loading').waitFor();
    const deadline=Date.now()+5000;
    while(!app.state.releaseDirectory&&Date.now()<deadline)await new Promise(resolve=>setTimeout(resolve,10));
    assert.ok(app.state.releaseDirectory,'Delayed request reached the real controller');
    await app.page.getByTestId('mobile-player-directory').click();
    await app.page.waitForURL(url=>url.searchParams.get('tab')==='more');
    app.state.releaseDirectory();
    await app.page.waitForTimeout(100);
    assert.equal(await app.page.getByTestId('player-team').count(),0);
    assert.equal(await app.page.getByTestId('player-team-roster').count(),0);
  });

  await writeFile(path.join(artifacts,'player-team-browser-report.json'),JSON.stringify(report,null,2));
  assert.deepEqual(report.failures,[],'Player Team browser cases must pass');
  return report;
}
