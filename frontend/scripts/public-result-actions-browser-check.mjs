// Run after the adapter build, against isolated fixtures only.
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';
const club='lefteria_fc',academy='lefteria_fc_academy';
import {defaultNativeSectionLayout} from '../src/lib/public/website-pages.ts';
import {publishedChoices} from '../src/lib/public/website-campaigns.ts';

const clock={generated_at:'2026-12-27T15:00:00Z',time_zone:'Asia/Nicosia'};
const team={id:'first',organization_id:club,level:'First Team',name:'ΛΕΥΤΕΡΙΑ',public_slug:'first'};
const final={id:'match',team_id:'first',public_slug:'club-final',organization_id:club,
 match_date:'2026-12-27',match_time:'13:00',home_team:'ΛΕΥΤΕΡΙΑ',away_team:'Αντίπαλος',status:'Completed',
 home_score:2,away_score:1,academy_group_id:null,competition:'Πρωτάθλημα',venue:'Γήπεδο',mvp_closes_at:'2026-12-29T14:00:00Z'};
const product={id:'shirt',name:'Δοκιμή προϊόντος',in_stock:true,organization_id:club,image_url:'/api/uploads/products/test.webp'};
const sponsor={id:'s',name:'Δοκιμή χορηγού',public_slug:'first-supporter',organization_id:club,logo_url:'/api/uploads/sponsors/test.webp'};
const feed={...clock,organization_id:club,standings:[],products:[product],sponsors:[sponsor],reviews:[],seasons:[],
 snapshot_at:clock.generated_at,players:[{id:'p',organization_id:club,number:9,name:'Δοκιμή',team_type:'First Team',image_url:null}],
 modules:[{id:'potm',organization_id:club,status:'empty',published_count:0,quarantined_count:0}],
 potm:{id:'native-pending:2026-12',month_key:'2026-12',organization_id:club,voting_open:true,total_votes:0,results:[]}};
const approved=async kind=>({key:(await publishedChoices(feed,club,kind))[0].key,audience:'all_ages'});
const dates={starts_on:'2026-12-27',ends_on:'2026-12-27'};
const media='/api/media/bbbbbbbb-2222-4222-8222-222222222222/large';
const published={title:'Δοκιμή',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,blocks:[]};
const pages=[{organization_id:club,slug:'canonical-home-sections',published_at:clock.generated_at,page:{...published,native_sections:{
 ...defaultNativeSectionLayout('canonical-home-sections'),match_report:{fixture_slug:'club-final',article_slug:'match-story'},
 shop_window:{...dates,artwork:'product',product:await approved('product')},sponsor_window:{...dates,sponsor:await approved('sponsor')}}}}];
const hero={organization_id:academy,slug:'homepage-hero-academy',published_at:clock.generated_at,page:{...published,
 blocks:[{type:'heading',text:'Δοκιμή',url:null},{type:'paragraph',text:'Ακαδημία',url:null},{type:'image',url:media,text:'Γήπεδο'}],
 hero_window:{...dates,phone_x:24,phone_y:50}}};
let active=true;
const api=createServer((req,res)=>{
 const url=new URL(req.url,'http://127.0.0.1'),owner=url.searchParams.get('organization_id')??club;
 assert.equal(req.method,'GET');assert.ok(!req.headers.cookie&&!req.headers.authorization);
 const send=(body,status=200)=>{res.writeHead(status,{'content-type':'application/json'});res.end(JSON.stringify(body));};

 const result=active?final:{...final,mvp_closes_at:null};
 const snapshot=active?clock:{...clock,generated_at:'2026-12-28T15:00:00Z'};
 if(url.pathname==='/api/public/website/pages')return send(owner===club?pages:[hero]);
 if(url.pathname==='/api/public/site')return send({organization_id:owner,club:null,teams:owner===club?[team]:[],academy_groups:[],news:[],
   fixtures:owner===club?[result]:[],fixture_clock:[],...snapshot});
 if(url.pathname==='/api/public/sections')return send(owner===club?active?feed:{...feed,...snapshot,potm:{...feed.potm,voting_open:false}}:
   {...feed,organization_id:academy,products:[],sponsors:[],players:[],potm:null});
 if(url.pathname==='/api/public/news')return send({items:[],total:0,offset:0,limit:3,categories:[]});
 if(url.pathname==='/api/public/news/match-story' && active)return send({organization_id:club,public_slug:'match-story',title:'Ρεπορτάζ'});
 if(url.pathname==='/api/public/birthdays')return send([]);
 if(url.pathname==='/api/public/matches/lookup')return send({fixture:result,kickoff_at:'2026-12-27T11:00:00Z'});
 return send({},404);
});
const port=async server=>{server.listen(0,'127.0.0.1');await once(server,'listening');return server.address().port;};
const reserve=createServer(),web=await port(reserve),backend=await port(api);
await new Promise(resolve=>reserve.close(resolve));
const origin='http://127.0.0.1:'+web;
const app=spawn(process.execPath,['build/index.js'],{env:{...process.env,PORT:String(web),HOST:'127.0.0.1',ORIGIN:origin,
 INTERNAL_API_ORIGIN:'http://127.0.0.1:'+backend},stdio:'inherit'});
let browser;
try{
 for(let i=0;i<60;i++){try{if((await fetch(origin+'/app/login')).ok)break;}catch{}await delay(200);}
 browser=await chromium.launch();
 for(const width of [390,430,768,1024,1280,1440,1920,2560]){
   const page=await browser.newPage({viewport:{width,height:844},reducedMotion:'reduce'});
   const errors=[];page.on('pageerror',e=>errors.push(e.message));

   page.setDefaultTimeout(8000);
   await page.route('**/*',route=>{
     const url=new URL(route.request().url());
     if(url.origin!==origin)return route.abort();
     if(url.pathname.startsWith('/api/media/')||url.pathname.startsWith('/api/uploads/'))
       return route.fulfill({contentType:'image/svg+xml',body:'<svg xmlns="http://www.w3.org/2000/svg" width="160" height="90"/>'});
     return route.continue();
   });
   const id=name=>page.getByTestId(name);
   const visit=async path=>{
     const response=await page.goto(origin+path,{waitUntil:'domcontentloaded',timeout:45000});
     assert.equal(response.status(),200);
     await page.waitForLoadState('networkidle',{timeout:15000});
     assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),'overflow '+width+path);
   };
   active=true;
   await visit('/');
   assert.equal(await id('hero-match-report').getAttribute('href'),'/news/match-story?organization_id=lefteria_fc');
   assert.equal(new URL(await id('hero-match-vote').getAttribute('href'),origin).searchParams.get('match'),'club-final');
   assert.equal(await id('hero-slide-background-0').locator('img').getAttribute('src'),media);
   assert.equal(await page.locator('.home-catalog-promo').count(),1);
   assert.equal(await page.locator('.home-sponsor-bands [data-testid="organization-sponsor-logo"]').count(),1);
   assert.match(await id('home-potm-callout').innerText(),/ΨΗΦΙΣΕ/);
   await visit('/match/club-final');
   assert.equal(await id('match-report').count(),1);
   assert.match(await id('public-match-fan-entry').textContent(),/Ψήφισε/);
   active=false;
   await visit('/match/club-final');
   assert.equal(await id('match-report').count(),0);
   assert.doesNotMatch(await id('public-match-fan-entry').textContent(),/Ψήφισε/);
   await visit('/');
   assert.equal(await id('hero-match-vote').count(),0);
   assert.notEqual(await id('hero-slide-background-0').locator('img').getAttribute('src'),media);
   assert.equal(await page.locator('.home-catalog-promo,.home-sponsor-bands').count(),0);
   assert.doesNotMatch(await id('home-potm-callout').innerText(),/ΨΗΦΙΣΕ/);
   assert.deepEqual(errors,[]);
   console.log(width+' verified scheduled creative, expiry, published report, withdrawal and open vs neutral ballots');
   await page.close();
 }
} finally {await browser?.close();app.kill();api.closeAllConnections();api.close();}
