// Run after the adapter build, against isolated fixtures only.
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';
const club='lefteria_fc',academy='lefteria_fc_academy';
const stories=Array.from({length:12},(_,i)=>({id:'story-'+i,public_slug:'story-'+i,organization_id:academy,
 title:'Δοκιμή είδησης '+i,excerpt:'Ακαδημία',category:'Νέα',content:'Κείμενο',created_at:'2026-10-25T10:00:00Z'}));
const fixtures=Array.from({length:36},(_,i)=>({id:'game-'+i,public_slug:'game-'+i,organization_id:academy,
 match_date:'2026-10-25',match_time:'16:00',home_team:'ΛΕΥΤΕΡΙΑ',away_team:'Αντίπαλος '+i,status:'Scheduled',
 academy_group_id:'u12',competition:'Πρωτάθλημα',venue:'Γήπεδο'}));
const api=createServer((req,res)=>{
 const url=new URL(req.url,'http://127.0.0.1'),owner=url.searchParams.get('organization_id')??club;
 assert.equal(req.method,'GET');assert.ok(!req.headers.cookie&&!req.headers.authorization);
 const send=(body,status=200)=>{res.writeHead(status,{'content-type':'application/json'});res.end(JSON.stringify(body));};
 if(url.pathname==='/api/public/site')return send({organization_id:owner,club:null,teams:[],academy_groups:[],news:[],
   fixtures:owner===academy?fixtures:[],fixture_clock:[],time_zone:'Asia/Nicosia',generated_at:'2026-10-25T10:00:00Z'});
 if(url.pathname==='/api/public/news')return send({items:stories,offset:12,total:24,limit:12});
 const story=stories.find(item=>url.pathname==='/api/public/news/'+item.id);
 if(story)return send(story);
 if(url.pathname==='/api/public/matches/lookup'){
   const fixture=fixtures.find(item=>item.public_slug===url.searchParams.get('selector'));
   if(fixture)return send({fixture,kickoff_at:'2026-10-25T14:00:00Z'});
 }
 return send({},404);
});
const port=async server=>{server.listen(0,'127.0.0.1');await once(server,'listening');return server.address().port;};
const reserve=createServer(),web=await port(reserve),backend=await port(api);
await new Promise(resolve=>reserve.close(resolve));
const origin='http://127.0.0.1:'+web;
const app=spawn(process.execPath,['build/index.js'],{env:{...process.env,PORT:String(web),HOST:'127.0.0.1',ORIGIN:origin,
 INTERNAL_API_ORIGIN:'http://127.0.0.1:'+backend},stdio:'inherit'});
const notice='ann_'+'1'.repeat(32);
const message={kind:'group_message',entity_id:'11111111-1111-4111-8111-111111111111',channel:'shared',
 organization_id:academy,group_id:'u12',group_name:'U12',conversation_id:null,title:null,occurred_at:'2026-10-25T10:00:00Z'};
let browser;
try{
 for(let i=0;i<60;i++){try{if((await fetch(origin+'/app/login')).ok)break;}catch{}await delay(200);}
 browser=await chromium.launch();
 for(const width of [390,1440]){
   const page=await browser.newPage({viewport:{width,height:844},reducedMotion:'reduce'});
   const errors=[];page.on('pageerror',e=>errors.push(e.message));
   await page.route('**/*',route=>{
     const req=route.request(),url=new URL(req.url()),path=url.pathname;
     if(url.origin!==origin)return route.abort();
     const send=json=>route.fulfill({json});
     if(path==='/api/public/site')return send({organization_id:club,club:null});
     if(!path.startsWith('/api/'))return route.continue();
     if(!req.headers().authorization)return route.fulfill({status:401,json:{}});
     assert.equal(req.method(),'GET');
     if(path==='/api/mobile/auth/me')return send({id:'44444444-4444-4444-8444-000000000002',role:'parent',name:'Δοκιμή',
       phone:'+35700000000',available_roles:['parent'],current_role_available:true,academy_group_ids:[],linked_player_ids:[]});
     if(path==='/api/mobile/app/notifications/activity')return send({items:[message],next_offset:null});
     if(path==='/api/mobile/app/notifications')return send({notifications:[{announcement_id:notice,organization_id:academy,
       group_id:'u12',group_name:'U12',title:'Αλλαγή προπόνησης',published_at:message.occurred_at,seen:false,audience:'parents'}],
       enabled:true,unread_count:1,next_offset:null});
     return route.fulfill({status:503,json:{}});
   });
   for(const [list,index] of [['fixtures&organization_id='+academy,23],['news&page=2',9]]){
     const href=origin+'/app?tab='+list;
     await page.goto(href);
     const card=page.locator('[data-mobile-public-card]').nth(index);
     await card.waitFor();
     if(list.startsWith('fixtures'))assert.equal(await page.getByTestId('bottom-tab-matches').getAttribute('aria-current'),'location');
     assert.ok((await page.locator('.in-app-public .app-workspace-heading').boundingBox()).height<=1);
     await page.evaluate(async()=>{await document.fonts.ready;});
     await card.evaluate(link=>link.scrollIntoView({block:'center',behavior:'instant'}));
     await card.evaluate(link=>link.addEventListener('click',()=>window.anchorTop=link.getBoundingClientRect().top,{once:true}));
     await card.click();
     await page.locator('.in-app-public .back').first().click();
     await page.waitForURL(href);
     await page.waitForFunction(()=>document.activeElement?.hasAttribute('data-mobile-public-card'));
     const top=await page.evaluate(()=>window.anchorTop);
     assert.ok(Math.abs((await card.boundingBox()).y-top)<3,'restore card at previous viewport offset');
     await card.click();
     await page.locator('.in-app-public .back').first().waitFor();
     await page.goBack();
     await page.waitForURL(href);
     await page.waitForFunction(()=>document.activeElement?.hasAttribute('data-mobile-public-card'));
   }
   await page.goto(origin+'/app?tab=standings');
   await page.getByTestId('bottom-tab-matches').waitFor();
   assert.equal(await page.getByTestId('bottom-tab-matches').getAttribute('aria-current'),'location');
   await page.addInitScript(()=>localStorage.setItem('mobile_token','isolated-navigation'));
   const inbox=origin+'/app?tab=notifications';
   await page.goto(inbox);
   for(const [entry,tab] of [['.entry','chat'],['.notification','announcements']]){
     await page.locator('button'+entry).first().click();
     await page.waitForURL(url=>url.searchParams.get('tab')===tab&&url.searchParams.get('group')==='u12');
     assert.equal(new URL(page.url()).searchParams.get('organization_id'),academy);
     if(tab==='announcements')assert.equal(new URL(page.url()).searchParams.get('notice'),notice);
     await page.getByTestId('mobile-header-back').click();
     await page.waitForURL(inbox);
     await page.waitForFunction(()=>document.activeElement?.id==='activity-title');
   }
   assert.deepEqual(errors,[]);
   assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
   await page.close();
   console.log(width+' verified guest football, titles, news and fixture card restoration, scoped chat and announcement returns');
 }
} finally {await browser?.close();app.kill();api.closeAllConnections();api.close();}
