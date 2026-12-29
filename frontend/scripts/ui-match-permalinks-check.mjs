// Actual web/admin/mobile pages against loopback-only synthetic public fixtures.
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {mkdtemp,writeFile,rm} from 'node:fs/promises';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
import {setTimeout as delay} from 'node:timers/promises';
const frontend=fileURLToPath(new URL('../',import.meta.url));
import {chromium} from 'playwright';
import {mountGuestReference,useFanComponentFixture} from './ui-fan-component-fixture.mjs';
import {verifyGuestMatchEngagement} from './ui-guest-match-engagement-check.mjs';
const club='lefteria_fc',academy='lefteria_fc_academy';
const team={id:'fixture-team',name:'Fixture First Team',organization_id:club,level:'First Team',public_slug:'fixture-team-route',public_legacy_id_available:true,description:null,banner_url:null};
const group={id:'fixture-group',name:'Fixture Group',organization_id:academy,public_slug:'fixture-group-route'};
const clock='2095-10-12';
function match(owner,id,slug,venue,score,time){return {id,organization_id:owner,public_slug:slug,home_team:'Λευτεριά',away_team:'Αετός',team_id:owner===club?team.id:null,academy_group_id:owner===academy?group.id:null,match_date:clock,match_time:time,status:'Completed',home_score:score,away_score:0,venue,competition:'Πρωτάθλημα',home_team_logo:null,away_team_logo:null};}
const visible=match(club,'match-z-visible','club-confirmed-2','Δημοτικό γήπεδο',2,'06:00');
const hidden=match(club,'match-a-beyond','club-confirmed','Different fixture ground',3,'23:00');
const groupVisible=match(academy,'academy-z-visible','academy-confirmed-2','Exact group fixture ground',1,'08:00');
const groupHidden=match(academy,'academy-a-beyond','academy-confirmed','Different group fixture ground',4,'22:00');
const fillers=Array.from({length:49},(_,i)=>({...match(club,'fill-'+i,'fill-link-'+i,'Fixture Ground',0,'12:00'),away_team:'Fill '+i}));
const groupFillers=fillers.map((row,i)=>({...row,organization_id:academy,id:'academy-fill-'+i,public_slug:'academy-fill-link-'+i,team_id:null,academy_group_id:group.id}));
const clubNext={...match(club,'club-next','club-next-recorded','Club next recorded ground',null,'14:00'),status:'Scheduled',away_score:null};
const academyNext={...match(academy,'academy-next','academy-next-recorded','Academy next recorded ground',null,'15:00'),status:'Scheduled',away_score:null};
const kickoffAt=row=>row===clubNext?clock+'T11:00:00Z':row===academyNext?clock+'T12:00:00Z':null;
let snapshot=clock+'T10:00:00Z';
const site=owner=>({organization_id:owner,club:null,teams:owner===club?[team]:[],academy_groups:owner===academy?[group]:[],fixtures:owner===club?[visible,clubNext,...fillers.slice(0,48)]:[groupVisible,academyNext,...groupFillers.slice(0,48)],news:[],generated_at:snapshot,fixture_clock:[owner===club?clubNext:academyNext].map(row=>({id:row.id,kickoff_at:kickoffAt(row)})),time_zone:'Asia/Nicosia'});
const full=owner=>owner===club?[hidden,visible,clubNext,...fillers.slice(0,48)]:[groupHidden,groupVisible,academyNext,...groupFillers.slice(0,48)];
const sections=owner=>({...site(owner),players:[],staff:[],gallery:[],venues:[],standings:[],modules:[{id:'fixture',organization_id:owner,status:'ready',quarantined_count:0}],
  fixtures:full(owner).map(row=>({...row,team_type:owner===academy?'Academy':'First Team',kickoff_at:kickoffAt(row)})),seasons:[],sponsors:[],partners:[],events:[],products:[],tickets:[],archived_seasons:[],reviews:[],academy_stats:null,trial_settings:null,branding:null});
const bySelector=new Map([visible,hidden,groupVisible,groupHidden,clubNext,academyNext].flatMap(row=>[[row.id,row],[row.public_slug,row]]));
bySelector.set('historic-match-alias',visible);
const requests=[];
let academySiteUnavailable=false;
const respond=(res,s,d)=>{res.statusCode=s;res.setHeader('content-type','application/json');res.end(JSON.stringify(d));};
const service=createServer((req,res)=>{
 const url=new URL(req.url,'http://fixture.invalid');const owner=url.searchParams.get('organization_id')??club;
 requests.push({path:url.pathname,selector:url.searchParams.get('selector'),owner,cookie:req.headers.cookie,authorization:req.headers.authorization});
 if(url.pathname==='/api/public/site')return owner===academy&&academySiteUnavailable?respond(res,503,{}):respond(res,200,site(owner));
 if(url.pathname==='/api/public/sections')return owner===academy&&academySiteUnavailable?respond(res,503,{}):respond(res,200,sections(owner));
 if(url.pathname==='/api/public/matches/lookup'){
   const selector=url.searchParams.get('selector');
   if(selector==='unavailable')return respond(res,503,{});
   const fixture=bySelector.get(selector);
   return fixture?respond(res,200,{fixture,kickoff_at:kickoffAt(fixture)}):respond(res,404,{});
 }
 return respond(res,404,{});
});
// The capped site window includes the early results, which sort onto page two of the full archive.
async function nextResultsPage(page,owner){
  const pagination=page.getByRole('navigation',{name:'Σελίδες αγώνων',exact:true});
  await pagination.locator('a[rel="next"]').click();
  await page.waitForURL(url=>url.searchParams.get('tab')==='matches' && url.searchParams.get('page')==='2' &&
    url.searchParams.get('organization_id')===(owner===academy?academy:null));
  await pagination.getByText('Σελίδα 2 από 2',{exact:true}).waitFor();
}
const session={user:{id:'11111111-1111-4111-8111-111111111111',username:'fixture-admin',name:'Fixture Audit',role:'super_admin',permissions:['*:*'],organizations:[{id:club,name:'Fixture FC'},{id:academy,name:'Fixture Academy'}]},expires_at:'2099-01-01T00:00:00Z'};

async function verifyGuestKickoff(browser,origin,width){
 // Check the guest invitation clock only in the retained component. The
 // production club route must show kickoff information without offering a vote.
 const reference=await browser.newPage({viewport:{width,height:900},timezoneId:'America/New_York',serviceWorkers:'block'});
 try {
  await reference.clock.install({time:new Date('2025-01-02T00:00:00Z')});
  snapshot=clock+'T10:59:30Z';
  await reference.goto(origin+guestReference.path+'?tab=matches&match='+clubNext.public_slug);
  const invite=reference.getByTestId('guest-match-sign-in');
  await invite.waitFor({timeout:90_000});
  assert.equal(await invite.getAttribute('href'),'/app/login?return_tab=matches&return_match='+clubNext.public_slug);
  await reference.getByTestId('guest-reference-ready').waitFor({state:'attached'});
  await reference.clock.fastForward(32_000);
  await reference.getByTestId('public-match-detail').getByText('Αναμένεται ενημέρωση').waitFor();
  assert.equal(await invite.count(),0);
 }finally{await reference.close();}

 const page=await browser.newPage({viewport:{width,height:900},timezoneId:'America/New_York'});
 try {
  await page.route('**/*',route=>{
   const url=new URL(route.request().url());
   if(url.origin!==origin)return route.abort();
   return url.pathname.startsWith('/api/')?route.fulfill({status:401,json:{}}):route.continue();
  });
  await page.clock.install({time:new Date('2025-01-02T00:00:00Z')});
  snapshot=clock+'T10:59:30Z';
  await page.goto(origin+'/app?tab=matches&match='+clubNext.public_slug,{waitUntil:'domcontentloaded',timeout:120_000});
  const detail=page.getByTestId('public-match-detail');
  await page.getByTestId('mobile-guest-app').waitFor({timeout:90_000});
  await detail.waitFor({timeout:90_000});
  assert.equal(await page.getByTestId('guest-match-sign-in').count(),0);
  assert.equal(await page.getByTestId('fan-score-guess').count(),0);
  assert.match(await detail.innerText(),/14:00/);
  await page.clock.fastForward(32_000);
  await detail.getByText('Αναμένεται ενημέρωση').waitFor();
  assert.equal(await page.getByTestId('guest-match-sign-in').count(),0);
  snapshot=clock+'T11:00:02Z';
  await Promise.all([
   page.waitForResponse(response=>response.url().includes('__data.json'),{timeout:15000}),
   page.clock.fastForward(65_000)
  ]);
  await detail.getByText('Αναμένεται ενημέρωση').waitFor();
  await page.goto(origin+'/app?tab=matches&match=unavailable&organization_id='+academy);
  const retry=page.getByTestId('public-match-retry');
  assert.equal(await retry.getAttribute('href'),'/app?tab=matches&match=unavailable&organization_id='+academy);
  await page.getByTestId('public-match-back').click();
  await page.waitForURL(url=>url.search==='?tab=fixtures&organization_id='+academy);
  if(process.env.LEFTERIA_UI_ARTIFACTS){
   await page.getByTestId('public-match-link').first().waitFor();
   await page.screenshot({path:path.join(process.env.LEFTERIA_UI_ARTIFACTS,'guest-academy-schedule-'+width+'.png')});
  }
  await page.goto(origin+'/app?tab=news&article=removed&organization_id='+academy+'&page=4&list_scope=all');
  await page.getByTestId('news-return').click();
  await page.waitForURL(url=>url.search==='?tab=news&page=4');
 } finally {snapshot=clock+'T10:00:00Z';await page.close();}
}

async function verifyBallotClosing(context, origin) {
  const page=await context.newPage();
  await useFanComponentFixture(page,origin);
  const url=origin+'/app?tab=matches&match='+visible.public_slug;
  const endpoint='/api/mobile/fixtures/'+visible.id+'/mvp';
  const players=[{id:'candidate-1',name:'Δοκιμή Α'},{id:'candidate-2',name:'Δοκιμή Β'}];
  let holdVote,holdFirstResult,holdFinalResult;
  let firstIncludesVote=false,resultReads=0,reads=0,votes=0;
  let mode='open',closes='2095-10-14T12:00:00Z';
  const isRequest=method=>req=>req.method()===method&&new URL(req.url()).pathname===endpoint;
  const mvp=page.getByTestId('fan-match-mvp');
  const choice=mvp.getByRole('button',{name:players[0].name});
  const retry=mvp.getByRole('button',{name:/ξανά|ανανέωση/i});
  try {
    await page.clock.install({time:new Date('2095-10-14T11:59:00Z')});
    await page.clock.pauseAt(new Date('2095-10-14T11:59:30Z'));
    await page.route('**'+endpoint,async route=>{
      const request=route.request();
      assert.equal(request.headers().authorization,'Bearer isolated-match-fan');
      const open={fixture_id:visible.id,players,voting_open:true,closes_at:closes,
        my_vote_player_id:null,total_votes:0,winner:null};
      if(request.method()==='POST'){
        votes++; assert.equal(request.postDataJSON().player_id,players[0].id);
        await holdVote.promise;
        return route.fulfill({json:{...open,my_vote_player_id:players[0].id,total_votes:1}});
      }
      assert.equal(request.method(),'GET');
      reads++;
      if(mode==='error')return route.fulfill({status:503,json:{}});
      if(mode==='closing'){
        const first=++resultReads===1;
        await (first?holdFirstResult:holdFinalResult).promise;
        if(first)return route.fulfill({json:{...open,voting_open:false,total_votes:2,
          my_vote_player_id:firstIncludesVote?players[0].id:null}});
        return route.fulfill({json:{...open,voting_open:false,total_votes:5,
          my_vote_player_id:players[0].id,winner:{...players[1],votes:3}}});
      }
      if(mode==='tie')return route.fulfill({json:{...open,voting_open:false,total_votes:2}});
      return route.fulfill({json:open});
    });
    const winner=mvp.getByText(/Δοκιμή Β.*3 ψήφοι/);
    const tie=mvp.getByText(/ισοψηφία/);
    const cases=[
      {firstResultPending:false,included:false},
      {firstResultPending:true,included:false},
      {firstResultPending:true,included:true}
    ];
    for(const [index,{firstResultPending,included}] of cases.entries()){
      const before=reads;
      const cutoff=Date.parse('2095-10-14T12:00:00Z')+index*60_000;
      closes=new Date(cutoff).toISOString();
      await page.clock.setSystemTime(new Date(cutoff-30_000));
      mode='open';firstIncludesVote=included;resultReads=0;
      holdVote=Promise.withResolvers();
      holdFirstResult=Promise.withResolvers();
      holdFinalResult=Promise.withResolvers();
      await page.goto(url);await choice.waitFor();
      const post=page.waitForRequest(isRequest('POST'));
      await choice.press('Enter');await post;
      mode='closing';
      const refresh=page.waitForRequest(isRequest('GET'));
      await page.clock.fastForward(31_000);
      const firstResponse=(await refresh).response();
      await choice.waitFor({state:'hidden'});
      await page.evaluate(()=>document.dispatchEvent(new Event('visibilitychange')));
      assert.equal(reads,before+2,'Timer and foreground recheck share the first result read');

      if(!firstResultPending){
        holdFirstResult.resolve();await (await firstResponse).finished();
        await tie.waitFor();
      }
      const staleVote=page.waitForResponse(res=>isRequest('POST')(res.request()));
      const finalRequest=page.waitForRequest(isRequest('GET'));
      holdVote.resolve();await (await staleVote).finished();
      await finalRequest;
      assert.equal(await choice.count(),0,'The late POST must never reopen voting');
      holdFinalResult.resolve();
      await winner.waitFor();
      if(firstResultPending){
        // The earlier tally can still be stale even when it carries the accepted personal choice.
        holdFirstResult.resolve();await (await firstResponse).finished();
      }
      await page.clock.runFor(200);
      assert.equal(await choice.count(),0);
      assert.equal(await winner.count(),1,'An older closed response cannot replace the final winner');
      assert.equal(await tie.count(),0,'A provisional tie must give way to the confirmed winner');
      assert.equal(reads,before+3,'Exactly one result read must start after the overlapping vote is acknowledged');
      assert.equal(votes,index+1,'The browser must never replay the vote');
    }

    const beforeUncontested=reads;
    closes='2095-10-14T12:04:00Z';mode='open';
    await page.reload();await choice.waitFor();
    mode='tie';
    await page.clock.fastForward(120_000);
    await tie.waitFor();
    await page.evaluate(()=>document.dispatchEvent(new Event('visibilitychange')));
    await page.clock.runFor(200);
    assert.equal(reads,beforeUncontested+2,'Without an overlapping vote only the normal closing read is needed');
    assert.equal(votes,cases.length);

    // Time may advance while the app is suspended and before its timer executes.
    closes='2095-10-14T12:05:00Z';mode='open';
    await page.reload();await choice.waitFor();
    mode='error';
    await page.clock.setSystemTime(new Date('2095-10-14T12:05:01Z'));
    await choice.press('Enter');
    await retry.waitFor();
    assert.equal(votes,cases.length,'A resumed client cannot submit a late vote');
    assert.equal(await choice.count(),0);
    assert.equal(await winner.count(),0,'An outage cannot produce a result');
    // An inconsistent still-open server snapshot at the elapsed deadline is retryable.
    mode='open';
    const delayed=page.waitForResponse(res=>isRequest('GET')(res.request()));
    await retry.press('Enter');await delayed;await retry.waitFor();
    const before=reads;
    await page.clock.fastForward(5_000);
    assert.equal(reads,before,'A past deadline must not cause a request loop');
    assert.equal(await choice.count(),0);
    mode='tie';
    await retry.press('Enter');
    await mvp.getByText(/ισοψηφία/).waitFor();
    await mvp.getByText('Σύνολο ψήφων · 2').waitFor();
  } finally {holdFirstResult?.resolve();holdFinalResult?.resolve();holdVote?.resolve();await page.close();}
}

service.listen(0,'127.0.0.1');await once(service,'listening');
const available=createServer();available.listen(0,'127.0.0.1');await once(available,'listening');const port=available.address().port;await new Promise(r=>available.close(r));
const origin='http://127.0.0.1:'+port;
let runtime,app,groupRoute,guestReference;
try{
 guestReference=await mountGuestReference();
 // Mount the actual reusable group panel with a fake, already selected group.
 // This fixture route exists only while the isolated Vite process runs.
 groupRoute=await mkdtemp(path.join(frontend,'src/routes/lf810-fixture-'));
 await writeFile(path.join(groupRoute,'+page.svelte'),"<script>import GroupFixtures from '../../lib/admin/AdminGroupPublishedFixtures.svelte';</script>\n<GroupFixtures groupId='fixture-group' organization='lefteria_fc_academy' actorId='fixture-admin'/>");
 runtime=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{cwd:frontend,env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:'+service.address().port},stdio:['ignore','pipe','pipe']});
 let output='';for(const stream of [runtime.stdout,runtime.stderr])stream.on('data',x=>output=(output+x).slice(-6000));
 const deadline=Date.now()+90000;let ready=false;
 while(Date.now()<deadline&&!ready){try{ready=(await fetch(origin+'/login',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
  if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}}
 assert.ok(ready,output);
 app=await chromium.launch();
 for(const width of [390,1440]){
   await verifyGuestKickoff(app,origin,width);
   await verifyGuestMatchEngagement(app,origin,width,{
     scheduled:clubNext,completed:visible,academy:groupVisible,referencePath:guestReference.path,
     setScheduledPublished:published=>published?bySelector.set(clubNext.public_slug,clubNext):bySelector.delete(clubNext.public_slug)
   });
   const page=await app.newPage({viewport:{width,height:900}});
   await page.route('**/*',r=>{
     const u=new URL(r.request().url());
     if(u.hostname!=='127.0.0.1')return r.abort();
     if(u.pathname==='/api/admin/auth/me')return r.fulfill({status:200,json:session});
     if(u.pathname==='/api/public/site')return r.fulfill({status:200,json:site(u.searchParams.get('organization_id')??club)});
     if(u.pathname.startsWith('/api/'))return r.fulfill({status:401,json:{}});
     return r.continue();
   });
   await page.goto(origin+'/admin/matches',{waitUntil:'domcontentloaded'});
   const results=page.getByRole('group',{name:'Κατηγορία αγώνων',exact:true})
     .getByRole('button',{name:/^Αποτελέσματα\s*\d+$/iu});
   await results.click();
   assert.equal(await results.getAttribute('aria-pressed'),'true');
   await page.locator('a[href="/match/club-confirmed-2"]').click();
   await page.waitForURL('**/match/club-confirmed-2');
   await page.getByText(visible.venue,{exact:true}).first().waitFor();
   assert.doesNotMatch(await page.getByTestId('public-match-detail').innerText(),/Different fixture ground/);
   assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=window.innerWidth+1),'website overflow '+width);
   await page.goto(origin+'/'+path.basename(groupRoute),{waitUntil:'domcontentloaded'});
   await page.getByTestId('admin-group-published-fixtures').locator('a[href="/match/academy-confirmed-2"]').click();
   await page.waitForURL('**/match/academy-confirmed-2');
   await page.getByText('Exact group fixture ground',{exact:true}).first().waitFor();
   assert.doesNotMatch(await page.getByTestId('public-match-detail').innerText(),/Different group fixture ground/);
   await page.goto(origin+'/app?tab=matches',{waitUntil:'domcontentloaded'});
   await nextResultsPage(page,club);
   const matchHref='/app?tab=matches&match=club-confirmed-2&page=2&list_tab=matches';
   await page.locator('a[href="'+matchHref+'"]').first().click();
   await page.waitForURL(u=>u.pathname==='/app'&&u.searchParams.get('match')==='club-confirmed-2');
   await page.getByTestId('public-match-detail').getByText(visible.venue,{exact:false}).waitFor();
   await page.goto(origin+'/app/match/match-z-visible',{waitUntil:'domcontentloaded'});
   await page.waitForURL(u=>u.pathname==='/app'&&u.searchParams.get('match')==='club-confirmed-2');
   await page.getByTestId('public-match-detail').getByText(visible.venue,{exact:false}).waitFor();
   await page.close();
   for(const role of ['guest','fan']){
     const context=await app.newContext({viewport:{width,height:900},locale:'el-GR',...(role==='fan'?{serviceWorkers:'block'}:{})});
     try{
       await context.route('**/*',r=>new URL(r.request().url()).hostname==='127.0.0.1'?r.continue():r.abort());
       let receiptMode='saved',closedBallot=false;
       if(role==='fan'){
         await context.addInitScript(()=>localStorage.setItem('mobile_token','isolated-match-fan'));
         const ballot={fixture_id:visible.id,players:[{id:'candidate-1',name:'Δοκιμή Α'},{id:'candidate-2',name:'Δοκιμή Β'}],
           voting_open:true,closes_at:'2095-10-14T12:00:00Z',my_vote_player_id:null,total_votes:0,winner:null};
         await context.route('**/api/mobile/fixtures/*/mvp',r=>{
           assert.equal(r.request().headers().authorization,'Bearer isolated-match-fan');
           assert.ok(r.request().url().endsWith('/'+visible.id+'/mvp'),'Only the published First Team fixture is eligible');
           if(r.request().method()==='POST'){
             const candidate=r.request().postDataJSON().player_id;
             assert.ok(ballot.players.some(p=>p.id===candidate));
             ballot.my_vote_player_id=candidate;ballot.total_votes=1;
           }
           return r.fulfill({json:closedBallot ? {...ballot,voting_open:false,total_votes:5,winner:{...ballot.players[1],votes:3}} : ballot});
         });
         await context.route('**/api/mobile/predictions/upcoming*',r=>{
           const id=new URL(r.request().url()).searchParams.get('fixture_id');
           assert.ok([clubNext.id,visible.id].includes(id),'Only eligible exact fixtures can request a fan prediction');
           const fixture=id===clubNext.id?clubNext:visible;
           if(fixture===visible && receiptMode==='error')return r.fulfill({status:503,json:{}});
           return r.fulfill({json:[{
             fixture_id:fixture===visible && receiptMode==='wrong'?'another-match':id,
             organization_id:club,home_team:fixture.home_team,away_team:fixture.away_team,
             match_date:fixture.match_date,match_time:fixture.match_time,venue:fixture.venue,competition:fixture.competition,
             locked:fixture===visible && receiptMode!=='unlocked',
             my_prediction:fixture===visible && receiptMode!=='empty'?{home_score:0,away_score:0}:null
           }]});
         });
         await context.route('**/api/mobile/auth/me',r=>r.fulfill({json:{
           id:'11111111-1111-4111-8111-111111111111',phone:'+35799123456',role:'fan',name:'Isolated match fan',
           platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',available_roles:['fan'],current_role_available:true,
           avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]
         }}));
       }
       const mobile=await context.newPage();
       if(role==='fan')await useFanComponentFixture(mobile,origin);
       for(const fixture of [groupVisible,visible,clubNext,academyNext]){
         const tab=fixture.status==='Completed'?'matches':'fixtures';
         const scope=fixture.organization_id===academy?academy:null;
         if(fixture===groupVisible){
           // A cold bookmarked Academy match still returns to the right edition.
           await mobile.goto(origin+'/app?tab=matches&match='+fixture.public_slug);
         }else{
           await mobile.goto(origin+'/app?tab='+tab+(scope?'&organization_id='+scope:''));
           if(role==='fan')await mobile.locator('[data-mobile-role="fan"]').waitFor();
           if(fixture===visible)await nextResultsPage(mobile,club);
           await mobile.getByTestId('mobile-public-screen').getByTestId('public-match-link').filter({hasText:fixture.venue}).click();
           await mobile.waitForURL(u=>u.searchParams.get('match')===fixture.public_slug);
         }
         if(role==='fan')await mobile.locator('[data-mobile-role="fan"]').waitFor();
         if(role==='fan' && fixture===visible){
           const mvp=mobile.getByTestId('fan-match-mvp');
           const recap=mobile.getByTestId('fan-match-saved-prediction');
           const retry=mobile.getByTestId('fan-match-prediction-error').getByRole('button');
           await recap.waitFor();
           assert.match(await recap.innerText(),/0\s*[–−-]\s*0/);
           assert.equal(await recap.getByRole('spinbutton').count(),0);
           const first=mvp.getByRole('button',{name:'Δοκιμή Α'});
           const second=mvp.getByRole('button',{name:'Δοκιμή Β'});
           await first.click();await mvp.getByRole('status').waitFor();
           assert.equal(await first.getAttribute('aria-pressed'),'true');
           await second.click();await second.filter({hasText:'✓'}).waitFor();
           assert.equal(await first.getAttribute('aria-pressed'),'false');
           assert.equal(await mvp.getByText('Σύνολο ψήφων · 1').count(),1);
           if(process.env.LEFTERIA_UI_ARTIFACTS){
             await recap.evaluate(element=>element.scrollIntoView({block:'center',behavior:'instant'}));
             await mobile.screenshot({path:path.join(process.env.LEFTERIA_UI_ARTIFACTS,'fan-completed-match-'+width+'.png')});
           }
           receiptMode='error';
           await mobile.reload();
           await retry.waitFor();
           await first.click();
           await mvp.getByRole('status').waitFor();
           assert.equal(await first.getAttribute('aria-pressed'),'true','A prediction outage cannot block voting');
           receiptMode='saved';
           await retry.click();
           await recap.waitFor();
           closedBallot=true;
           for(const mode of ['empty','unlocked','wrong']){
             receiptMode=mode;
             const read=mobile.waitForResponse(res=>res.url().includes('/api/mobile/predictions/upcoming'));
             await mobile.reload();
             await read;
             await mvp.getByText(/Δοκιμή Β.*3 ψήφοι/).waitFor();
             await mvp.getByText('Σύνολο ψήφων · 5').waitFor();
             if(mode==='wrong')await retry.waitFor();
             assert.equal(await recap.count(),0,'No receipt for '+mode+' prediction response');
           }
         }else{assert.equal(await mobile.getByTestId('fan-match-mvp').count(),0);assert.equal(await mobile.getByTestId('fan-match-saved-prediction').count(),0);}
         if(role==='fan' && fixture===clubNext){
           await mobile.getByTestId('fan-score-guess').getByRole('button',{name:'Υποβολή πρόβλεψης'}).waitFor();
         }else{assert.equal(await mobile.getByTestId('fan-score-guess').count(),0);}
         const detail=mobile.getByTestId('public-match-detail');
         await detail.getByText(fixture.venue,{exact:false}).waitFor();
         await detail.getByTestId('public-match-back').click();
         await mobile.waitForURL(u=>u.pathname==='/app'&&u.searchParams.get('tab')===tab&&u.searchParams.get('organization_id')===scope&&!u.searchParams.has('match'));
         const section=mobile.getByTestId('mobile-public-screen');
         assert.equal(new URL(mobile.url()).searchParams.get('page'),fixture===visible?'2':null);
         if(fixture===groupVisible)await nextResultsPage(mobile,academy);
         await section.getByTestId('public-match-link').filter({hasText:fixture.venue}).waitFor();
         if(scope){
           await section.getByRole('navigation',{name:'Ποδόσφαιρο',exact:true}).locator('a[href="/app?tab='+(tab==='matches'?'fixtures':'matches')+'&organization_id='+academy+'"]').click();
           await mobile.waitForURL(u=>u.searchParams.get('organization_id')===academy&&u.searchParams.get('tab')!==tab);
         }
         assert.ok(await mobile.evaluate(()=>document.documentElement.scrollWidth<=window.innerWidth+1),role+' match overflow '+width);
       }
       academySiteUnavailable=true;
       try{
         await mobile.goto(origin+'/app?tab=fixtures&organization_id='+academy);
         if(role==='fan')await mobile.locator('[data-mobile-role="fan"]').waitFor();
         const retry=mobile.getByTestId('mobile-public-screen').getByRole('link',{name:'Δοκίμασε ξανά'});
         assert.equal(await retry.getAttribute('href'),'/app?tab=fixtures&organization_id='+academy);
       }finally{academySiteUnavailable=false;}
       // A crossed detail must not reveal the match or retry the selector.
       // Its only recovery action is the requested owner's public schedule.
       await mobile.goto(origin+'/app?tab=matches&match='+groupVisible.public_slug+'&organization_id='+club);
       if(role==='fan')await mobile.locator('[data-mobile-role="fan"]').waitFor();
       const unavailable=mobile.getByTestId('public-match-unavailable');
       await unavailable.waitFor();
       assert.equal(await unavailable.getByRole('link').count(),1);
       assert.equal(await unavailable.getByTestId('public-match-back').getAttribute('href'),'/app?tab=fixtures');
       const screen=mobile.getByTestId('mobile-public-screen');
       assert.ok(!(await screen.innerText()).includes(groupVisible.venue));
       for(const id of ['public-match-detail','public-match-link','public-match-retry','guest-match-sign-in',
         'fan-score-guess','fan-match-mvp','fan-match-saved-prediction']){
         assert.equal(await screen.getByTestId(id).count(),0,id);
       }
       for(const bad of [
         '/app?tab=matches&organization_id='+club+'&organization_id='+academy,
         '/app?tab=fixtures&organization_id=unknown'
       ]){
         await mobile.goto(origin+bad);
         if(role==='fan')await mobile.locator('[data-mobile-role="fan"]').waitFor();
         await mobile.getByTestId('mobile-public-screen').getByRole('status').first().waitFor();
         assert.equal(await mobile.getByTestId('public-match-back').count(),0);
         assert.equal(await mobile.getByTestId('public-match-link').count(),0);
       }
       if(role==='fan')await verifyBallotClosing(context,origin);
     }finally{await context.close();}
   }
 }
 for(const [selector,status,location] of [['historic-match-alias',301,'/match/club-confirmed-2'],['arbitrary--match-z-visible',404,null],['unavailable',503,null]]){
   const response=await fetch(origin+'/match/'+selector,{redirect:'manual'});
   assert.equal(response.status,status,selector);assert.equal(response.headers.get('location'),location,selector);
 }
 assert.ok(requests.filter(r=>r.path==='/api/public/matches/lookup'||r.path==='/api/public/site'||r.path==='/api/public/sections').every(r=>!r.cookie&&!r.authorization),'public server reads cannot forward identity');
 console.log('Match links: 51 synthetic fixtures per scope; actual capped Admin and group links, website, Guest/Fan schedule and results return, legacy and unavailable controls at phone and desktop widths.');
}finally{
 await app?.close();runtime?.kill();
 await new Promise(r=>service.close(r));
 if(groupRoute)await rm(groupRoute,{recursive:true});
 await guestReference?.close();
}
