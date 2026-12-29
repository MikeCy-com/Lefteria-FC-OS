// Render the actual shared navigation against a synthetic loopback public API.
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';
import { verifyAdminMatchSeasons } from './admin-match-season-journey.mjs';
import { verifyPublicAccess } from './public-account-journey.mjs';
import { academyFixtures, publicSections, verifyAcademyJourney } from './public-academy-group-journey.mjs';

const club='lefteria_fc', academy='lefteria_fc_academy';
const teamOnly=process.argv.includes('--team-fixtures');
const group={id:'fixture-native-group',organization_id:academy,name:'Ομάδα πλοήγησης',display_order:2,
  public_slug:'fixture-current-group',public_slug_aliases:['fixture-former-group']};
const kickoff=new Date(Date.now()+4*86400000);
kickoff.setUTCHours(13,0,0,0);
const sample={id:'match-test',organization_id:club,team_id:null,status:'Scheduled',home_team:'ΛΕΥΤΕΡΙΑ FC',
  away_team:'Ομάδα δοκιμής',competition:'Δοκιμαστικός αγώνας',match_date:kickoff.toISOString().slice(0,10),match_time:'15:00'};
const later={...sample,id:'match-later',match_date:new Date(+kickoff+86400000).toISOString().slice(0,10),
  match_time:null,away_team:'Δεύτερη ομάδα',competition:'Κύπελλο',public_slug:'later-fixture'};
const other={...later,id:'match-academy',organization_id:academy,public_slug:'academy-fixture'};
function homeMatches() {
  const past={...later,id:'past',match_date:'2024-01-02',away_team:'Παλαιός αγώνας',competition:'Πρωτάθλημα',public_slug:'past-fixture'};
  const cancelled={...past,id:'cancelled',status:'Cancelled',match_date:sample.match_date,public_slug:'cancelled'};
  const completed={...later,id:'played',match_date:'2025-11-15',status:'Completed',home_score:2,away_score:1,public_slug:'played'};
  const previous={...completed,id:'previous',match_date:'2024-11-15',competition:'Πρωτάθλημα',public_slug:'previous'};
  return {generated_at:new Date().toISOString(),time_zone:'Asia/Nicosia',fixtures:[other,later,past,cancelled,sample,previous,completed],
    fixture_clock:[{id:sample.id,kickoff_at:kickoff.toISOString()}]};
}
async function verifyTeamMatches(page,width) {
  const test=id=>page.getByTestId(id);
  await page.goto(origin+'/team',{waitUntil:'networkidle',timeout:90_000});
  const next=test('team-next-match-details');
  assert.match(await next.innerText(),/Ομάδα δοκιμής/i);
  assert.equal(await next.getAttribute('href'),'/team?tab=schedule');
  if(width===390){
    const menu=test('team-sections-toggle');
    await menu.click();
    assert.equal(await test('team-view-navigation').locator('a:visible').count(),9);
    await page.keyboard.press('Escape');
    assert.equal(await menu.getAttribute('aria-expanded'),'false');
    assert.equal(await menu.evaluate(el=>document.activeElement===el),true);
  }
  await test('team-schedule-shortcut').click();
  await page.waitForURL(origin+'/team?tab=schedule');
  const rows=page.locator('.fixture-schedule-row');
  const cup=test('match-cup-filter');
  assert.equal(await test('team-featured-next-match').locator('a.match-detail').getAttribute('href'),'/team?tab=schedule#team-fixture-list');
  await page.setViewportSize({width:1024,height:900});
  assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
  await page.setViewportSize({width,height:900});
  await cup.click();
  await page.waitForURL(url=>url.searchParams.get('cup')==='1');
  assert.equal(await rows.count(),1);
  assert.match(await rows.innerText(),/Δεύτερη ομάδα/i);
  await test('team-switch-matches').click();
  await page.waitForURL(origin+'/team?tab=results');
  assert.equal(await cup.getAttribute('aria-pressed'),'false');
  assert.equal(await rows.count(),2);
  assert.equal(await rows.first().locator('time').getAttribute('datetime'),'2025-11-15');
  await test('fixture-competition').selectOption({label:'Κύπελλο'});
  await page.waitForURL(url=>url.searchParams.get('competition')==='Κύπελλο');
  await test('fixture-season').selectOption({label:'2024/25'});
  await page.waitForURL(url=>url.searchParams.get('season')==='2024/25');
  assert.equal(await rows.count(),0);
  await test('fixture-reset').click();
  await page.waitForURL(origin+'/team?tab=results');
  assert.equal(await rows.count(),2);
  await cup.click();
  await page.waitForURL(url=>url.searchParams.get('cup')==='1');
  assert.equal(await rows.count(),1);
  assert.equal(await rows.locator('time').getAttribute('datetime'),'2025-11-15');
}
function fixtureArchive() {
  const finals=Array.from({length:18},(_,index)=>({...sample,id:'final-'+index,public_slug:'final-'+index,
    team_id:'first',status:'Completed',home_score:2,away_score:0,match_time:null,season:'Spring tournament',
    away_team:index===17?'Νίκη':'Opponent '+index,match_date:index<16?'2025-03-16':'2025-01-19'}));
  return [...finals,{...finals[0],id:'women-result',team_id:'women',away_team:'Wrong team'}];
}

async function verifyFixtureArchive(page) {
  mode='history';
  const base=origin+'/team?tab=results&team=first-team';
  const test=id=>page.getByTestId(id);
  const rows=page.locator('.fixture-schedule-row');
  const response=await page.goto(base,{waitUntil:'networkidle'});
  assert.equal(response.status(),200);
  assert.doesNotMatch(await response.text(),/Wrong team|final-17|hidden-archive-only/);
  assert.equal(await rows.count(),12);
  assert.match(await test('fixture-counter').innerText(),/1–12 από 18/);
  await test('fixture-season').selectOption('Spring tournament');
  await page.waitForURL(url=>url.searchParams.get('season')==='Spring tournament');
  await test('fixture-pagination').locator('[rel=next]').click();
  await page.waitForURL(url=>url.searchParams.get('page')==='2');
  assert.equal(await rows.count(),6);
  assert.equal(new URL(page.url()).searchParams.get('team'),'first-team');
  assert.equal(await test('fixture-season').inputValue(),'Spring tournament');
  await test('fixture-search').fill('νικη');
  await page.waitForURL(url=>url.searchParams.get('q')==='νικη');
  assert.equal(await rows.count(),1);
  assert.equal(await rows.locator('.fixture-pair-col a').getAttribute('href'),'/match/final-17');
  assert.equal(new URL(page.url()).searchParams.has('page'),false);
  assert.equal(await test('fixture-search').evaluate(el=>el===document.activeElement),true);
  await test('fixture-reset').click();
  await page.waitForURL(base);
  await test('fixture-calendar-mode').click();
  const day=page.locator('[data-date="2025-03-16"]');
  assert.match(await day.getAttribute('aria-label'),/16 αγώνες/);
  await day.click();
  await page.waitForURL(url=>url.searchParams.get('day')==='2025-03-16');
  await test('fixture-pagination').locator('[rel=next]').click();
  await page.waitForURL(url=>url.searchParams.get('page')==='2');
  assert.equal(await rows.count(),4);
  assert.equal(await day.getAttribute('aria-pressed'),'true');
  await page.getByRole('button',{name:'Προηγούμενος μήνας με αγώνες'}).click();
  await page.waitForURL(url=>url.searchParams.get('month')==='2025-01');
  assert.equal(await rows.count(),2);
  assert.equal(new URL(page.url()).searchParams.has('day'),false);
  assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
  mode='home';
}

const site=owner=>({
  organization_id:owner,club:{organization_id:owner,name:'Λευτεριά FC',email:owner===academy?'academy@example.test':'club@example.test'},
  teams:mode==='history'&&owner===club?[
    {id:'women',organization_id:club,name:'Women',level:'Women',public_slug:'women-team'},
    {id:'first',organization_id:club,name:'First',level:'First Team',public_slug:'first-team'}
  ]:[],academy_groups:owner===academy?[group]:[],fixtures:owner===academy?academyFixtures(group):[],news:[],
  ...(mode==='home' && owner===club ? homeMatches() : {})
});
const navPath='/api/public/academy/navigation';
const navigationDesign = {
  organization_id:club,slug:'canonical-navigation-design',published_at:'2026-12-08T00:00:00Z',
  page:{title:'Πλοήγηση',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
    blocks:[{type:'paragraph',url:null,text:JSON.stringify({links:[
      {id:'custom-club-vote',label:'Ψηφοφορία συλλόγου',path:'/vote',parent:'club',order:0}
    ]})}]}
};
const requests=[];
let mode='current';
const service=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  requests.push({target:req.url,cookie:req.headers.cookie,authorization:req.headers.authorization});
  const owner=url.searchParams.get('organization_id')??club;
  const json=(body,status=200)=>{
    res.statusCode=status;res.setHeader('content-type','application/json');return res.end(JSON.stringify(body));
  };
  if(url.pathname==='/api/public/site')return json(site(owner));
  if(url.pathname==='/api/public/sections'){
    if(mode==='sections-unavailable' && owner===academy)return json({code:'unavailable'},503);
    const sections=publicSections(owner,group,mode);
    if(owner===club&&mode==='home'){
      const {generated_at,time_zone,fixtures}=homeMatches();
      return json({...sections,generated_at,time_zone,fixtures:fixtures.filter(row=>row.organization_id===owner)
        .map(row=>({...row,kickoff_at:row.id===sample.id?kickoff.toISOString():null}))});
    }
    if(owner===club&&mode==='history')return json({...sections,fixtures:fixtureArchive(),
      archived_seasons:[{fixtures:[{id:'hidden-archive-only'}]}]});
    return json(sections);
  }
  if(url.pathname==='/api/public/matches/lookup'){
    const fixture=publicSections(academy,group,mode).fixtures.find(row=>row.public_slug===url.searchParams.get('selector'));
    return fixture ? json({fixture,kickoff_at:null}) : json({code:'not_found'},404);
  }
  if(url.pathname==='/api/public/website/pages')return json(owner===club?[navigationDesign]:[]);
  if(url.pathname===navPath){
    if(mode==='legacy'){res.statusCode=404;return res.end();}
    if(mode==='unavailable')return json({code:'public_content_unavailable'},503);
    return json({organization_id:academy,academy_groups:[group]});
  }
  return json({code:'not_found'},404);
});
service.listen(0,'127.0.0.1');await once(service,'listening');
const available=createServer();available.listen(0,'127.0.0.1');await once(available,'listening');const port=available.address().port;
await new Promise(resolve=>available.close(resolve));
const origin='http://127.0.0.1:'+port;
let runtime,app;
try{
  runtime=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
    cwd:fileURLToPath(new URL('../',import.meta.url)),
    env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:'+service.address().port},stdio:['ignore','pipe','pipe']
  });
  let output='';for(const stream of [runtime.stdout,runtime.stderr])stream.on('data',x=>output=(output+x).slice(-6000));
  const deadline=Date.now()+90000;let ready=false;
  while(Date.now()<deadline&&!ready){
    try{ready=(await fetch(origin+'/login',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
  app=await chromium.launch();
  const fallbackIcon=await fetch(origin+'/favicon.ico');
  assert.equal(fallbackIcon.status,200);
  const icon=Buffer.from(await fallbackIcon.arrayBuffer());
  assert.equal(icon.readUInt16LE(2),1);
  assert.deepEqual(Array.from({length:icon.readUInt16LE(4)},(_,i)=>icon[6+16*i]),[16,32,48]);
  for(const width of [390,1440]){
    const page=await app.newPage({viewport:{width,height:900}});
    await page.route('**/*',r=>new URL(r.request().url()).hostname==='127.0.0.1'?r.continue():r.abort());
    mode='home';
    await page.emulateMedia({reducedMotion:'reduce'});
    if(teamOnly){
      await verifyTeamMatches(page,width);
      await verifyFixtureArchive(page);
      await page.close();
      continue;
    }
    await page.goto(origin+'/',{waitUntil:'networkidle'});
    assert.equal(await page.getByTestId('hero-carousel').getAttribute('data-rotating'),'false');
    if(width===390){
      const panel=page.locator('.club-hero-panel');
      const gesture=async (x,y)=>{
        await panel.dispatchEvent('touchstart',{touches:[{identifier:1,clientX:240,clientY:100}]});
        await panel.dispatchEvent('touchend',{changedTouches:[{identifier:1,clientX:x,clientY:y}]});
      };
      await gesture(120,310);
      assert.equal(await page.getByTestId('hero-carousel').getAttribute('data-slide'),'academy');
      await gesture(120,95);
      await page.getByTestId('hero-first-team-schedule').waitFor();
      await gesture(350,98);
      await page.getByTestId('hero-join-academy').waitFor();
    }
    const details=page.getByTestId('hero-fixture-details');
    const countdown=page.getByTestId('public-hero-countdown');
    assert.equal(await countdown.count(),1);
    await page.getByTestId('hero-fixture-next').click();
    assert.equal(await details.getAttribute('href'),'/match/later-fixture');
    assert.equal(await countdown.count(),0,'A match with no kickoff must not show a countdown.');
    await page.getByTestId('hero-fixture-next').click();
    assert.equal(await details.getAttribute('href'),'/team?tab=schedule');
    await page.getByTestId('hero-fixture-prev').click();
    assert.equal(await details.getAttribute('href'),'/match/later-fixture');
    await page.getByTestId('hero-fixture-prev').click();
    assert.equal(await countdown.count(),1);
    await verifyTeamMatches(page,width);
    await verifyFixtureArchive(page);
    await verifyPublicAccess(page,origin,width);
    await page.emulateMedia({reducedMotion:'no-preference'});
    for(const state of ['current','legacy','unavailable']){
      mode=state;
      await page.goto(origin+'/about',{waitUntil:'networkidle'});
      if(width===390){
        const drawer=page.getByTestId('public-menu-drawer');
        for(let attempt=0;attempt<5&&!(await drawer.isVisible());attempt++){
          await page.getByTestId('public-menu-open').click();
          if(!(await drawer.isVisible()))await delay(400);
        }
        await page.locator('#public-menu-category-academy').click();
      }else await page.getByTestId('public-rail-academy').click();
      const scope=width===390?page.getByTestId('public-menu-drawer'):page.locator('#rail-links-academy');
      await scope.getByRole('link',{name:'Ηλικιακά τμήματα',exact:true}).waitFor();
      const link=scope.getByRole('link',{name:group.name,exact:true});
      if(state==='unavailable')assert.equal(await link.count(),0);
      else assert.equal(await link.getAttribute('href'),'/academy/'+group.public_slug);

    }
    mode='current';
    await page.goto(origin+'/vote',{waitUntil:'networkidle'});
    const categoryPrefix=width===390?'public-menu-':'public-rail-';
    if(width===390)await page.getByTestId('public-menu-open').click();
    const currentCategory=page.getByTestId(categoryPrefix+'club');
    assert.ok(await currentCategory.evaluate(node=>node.classList.contains('is-current')),
      'Both menus must identify the category that actually contains the published voting link.');
    assert.equal(await page.getByTestId(categoryPrefix+'team').evaluate(node=>node.classList.contains('is-current')),false);
    await currentCategory.click();
    const scopedMenu=width===390?page.getByTestId('public-menu-drawer'):page.locator('#rail-links-club');
    assert.equal(await scopedMenu.getByRole('link',{name:'Ψηφοφορία συλλόγου'}).getAttribute('aria-current'),'page');
    if(width===1440){
      const sidebar=page.getByTestId('public-sidebar');
      const drawerTrigger=page.getByTestId('public-menu-open');
      await page.goto(origin+'/about',{waitUntil:'networkidle'});
      const frame=page.locator('.club-navigation-frame');
      const railAtDesktop=await frame.boundingBox();
      assert.deepEqual([railAtDesktop.x,railAtDesktop.y,railAtDesktop.height],[0,0,900]);
      await page.getByTestId('footer').scrollIntoViewIfNeeded();
      assert.equal(await frame.evaluate(node=>node.contains(document.elementFromPoint(2,innerHeight-2))),true);
      const consent=page.getByTestId('consent-decline');
      if(await consent.isVisible())await consent.click();
      const footer=page.getByTestId('footer');
      assert.equal(await footer.getByTestId('footer-nav-matches').getAttribute('href'),'/team?tab=schedule');
      assert.equal(await footer.getByTestId('footer-app-link').getAttribute('href'),'/app');
      assert.ok(await footer.getByTestId('footer-social-fallback').isVisible());
      await page.emulateMedia({reducedMotion:'reduce'});
      for(const size of [1440,1200,1199,768,767,561,560,390,320]){
        await page.setViewportSize({width:size,height:900});
        const compact=size<768;
        await footer.getByTestId('footer-shortcuts').waitFor({state:compact?'visible':'detached'});
        assert.equal(await footer.evaluate(node=>node.scrollWidth<=node.clientWidth&&
          node.getBoundingClientRect().right<=innerWidth+1),true,'Footer reflows at '+size);
        assert.equal(await footer.locator('.public-footer-grid').evaluate(node=>
          getComputedStyle(node).gridTemplateColumns.split(' ').length),size>=1200?4:compact?1:2,'Footer columns at '+size);
        assert.equal(await footer.locator('.footer-toggle').count(),compact?2:0);
        assert.equal(await page.getByTestId('public-header-logo').locator('img').isVisible(),size<1024);
        assert.equal(await page.getByTestId('public-rail-logo').isVisible(),size>=1024);
      }
      await footer.getByTestId('public-back-top').focus();
      await page.keyboard.press('Enter');
      await page.waitForFunction(()=>window.scrollY===0&&document.activeElement?.id==='public-main');
      await page.setViewportSize({width:1023,height:900});
      await sidebar.waitFor({state:'hidden'});
      await drawerTrigger.click();
      await page.getByTestId('public-menu-drawer').waitFor();
      const typography = node => {
        const style=getComputedStyle(node);
        return [style.fontFamily,style.fontSize,style.fontWeight,style.lineHeight];
      };
      const drawer=page.getByTestId('public-menu-drawer');
      await drawer.getByTestId('public-menu-academy').click();
      const drawerType=await drawer.locator('.public-submenu a').first().evaluate(typography);
      const drawerHeading=await drawer.getByRole('heading',{level:2}).evaluate(typography);
      await page.setViewportSize({width:1024,height:900});
      await page.getByTestId('public-menu-drawer').waitFor({state:'hidden'});
      await sidebar.waitFor();
      const category=sidebar.getByTestId('public-rail-academy');
      const rail=await sidebar.boundingBox();
      assert.equal(rail.y,0,'The permanent rail starts at the top-left corner.');
      assert.ok(await category.evaluate(node=>parseFloat(getComputedStyle(node).fontSize)>=15));
      const masthead=page.getByTestId('main-navigation');
      for(const landmark of [page.getByTestId('public-main'),footer]){
        const box=await landmark.boundingBox();
        assert.ok(box&&rail&&Math.abs(box.x-rail.width)<2&&Math.abs(box.x+box.width-1024)<2);
      }
      const logo=sidebar.getByTestId('public-rail-logo');
      assert.equal(await logo.getAttribute('href'),'/');
      const crest=await logo.locator('img').boundingBox();
      const first=await sidebar.locator('.public-menu-row').first().boundingBox();
      const name=await logo.locator('strong').boundingBox();
      assert.ok(crest&&first&&name&&rail&&name.x<rail.width&&crest.y+crest.height<=name.y&&name.y<first.y);
      assert.ok(Math.abs(crest.x+crest.width/2-rail.width/2)<2);
      assert.equal(await footer.getByTestId('footer-app-download').count(),0);
      const tabIcon=page.locator('link[rel=icon]');
      assert.equal(new URL(await tabIcon.getAttribute('href'),page.url()).href,origin+'/club/logo512.png');
      const image=Buffer.from(await (await fetch(origin+'/club/logo512.png')).arrayBuffer());
      assert.equal(await tabIcon.getAttribute('sizes'),image.readUInt32BE(16)+'x'+image.readUInt32BE(20));
      await category.focus();
      await page.keyboard.press('Enter');
      await page.keyboard.press('Tab');
      assert.equal(await page.evaluate(()=>document.activeElement?.closest('.club-rail-children')?.id),'rail-links-academy');
      const panel=sidebar.locator('#rail-links-academy');
      assert.deepEqual(await panel.locator('a').first().evaluate(typography),drawerType);
      assert.deepEqual(await panel.getByRole('heading').evaluate(typography),drawerHeading);
      const dismiss=panel.getByRole('button',{name:'Κλείσιμο υπομενού'});
      assert.equal(await dismiss.evaluate(node=>document.activeElement===node),true);
      await page.keyboard.press('Enter');
      assert.equal(await category.evaluate(node=>document.activeElement===node),true);
      await category.click();
      const submenu=await sidebar.locator('#rail-links-academy').boundingBox();
      assert.ok(submenu&&rail&&Math.abs(submenu.x-rail.width)<2);
      await page.keyboard.press('Escape');
      assert.equal(await category.getAttribute('aria-expanded'),'false');
      assert.equal(await category.evaluate(node=>document.activeElement===node),true);
      const chevron=category.locator('svg').last();
      assert.equal(await chevron.evaluate(node=>getComputedStyle(node).transform),'none');
      await category.click();
      assert.equal(await category.getAttribute('aria-expanded'),'true');
      assert.equal(await chevron.evaluate(node=>getComputedStyle(node).transform),'matrix(-1, 0, 0, -1, 0, 0)');
      await masthead.getByTestId('public-search-open').focus();
      assert.equal(await category.getAttribute('aria-expanded'),'false');
      await category.click();
      await sidebar.getByRole('link',{name:group.name,exact:true}).click();
      await page.waitForURL('**/academy/'+group.public_slug);
      assert.equal(await category.getAttribute('aria-expanded'),'false');
      await page.setViewportSize({width:1024,height:350});
      assert.equal((await frame.boundingBox()).height,350);
      const bottomCategory=sidebar.getByTestId('public-rail-contact');
      await bottomCategory.focus();
      assert.ok(await frame.evaluate(node=>node.scrollHeight>node.clientHeight&&node.scrollTop>0));
      await category.click();
      const lastLink=panel.getByRole('link').last();
      await lastLink.focus();
      assert.ok(await lastLink.evaluate(node=>{
        const r=node.getBoundingClientRect();
        return node.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2));
      }),'The last submenu item must remain reachable in short landscape viewports.');
      await page.keyboard.press('Escape');
      assert.equal(await category.evaluate(node=>node===document.activeElement),true);
      await page.setViewportSize({width:1024,height:900});
      // Reactivate the same published destination; no path change is needed to dismiss.
      await category.click();
      await sidebar.getByRole('link',{name:group.name,exact:true}).click();
      assert.equal(await category.getAttribute('aria-expanded'),'false');
    }
    const alias='/academy/'+group.public_slug_aliases[0];
    const canonical='/academy/'+group.public_slug;
    const aliasResponse=await fetch(origin+alias,{redirect:'manual'});
    assert.equal(aliasResponse.status,301);
    assert.equal(aliasResponse.headers.get('location'),canonical);
    assert.equal((await fetch(origin+canonical)).status,200);
    await page.goto(origin+alias,{waitUntil:'domcontentloaded'});
    await page.waitForURL('**'+canonical);
    await page.getByRole('heading',{name:group.name,exact:true}).first().waitFor();
    await page.setViewportSize({width,height:900});
    await verifyAcademyJourney({page,origin,width,group,setMode:value=>{mode=value;}});
    await verifyAdminMatchSeasons(page,origin);
    await page.close();
  }
  const before=requests.length;
  const edge=await fetch(origin+navPath);
  assert.equal(edge.status,404,'The internal SSR side-read is not a bare preview route.');
  assert.ok(!requests.slice(before).some(row=>row.target===navPath),'Bare preview must not proxy internal navigation.');
  assert.ok(requests.every(row=>!row.cookie&&!row.authorization),'SSR forwarded incoming identity.');
  if(teamOnly)console.log('Team schedules, filters, pagination and calendar passed at 390px and 1440px.');
  else console.log('Academy navigation and canonical aliases, section headings, six group tabs, the published season record, recent match drill-down, management season selection and contact routing passed at 390px and 1440px, including unavailable public data.');
}finally{
  await app?.close();runtime?.kill();
  await new Promise(resolve=>service.close(resolve));
}
