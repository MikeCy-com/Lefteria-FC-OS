// Exercise the real public route and isolated CMS canvas using only loopback fixtures.
import assert from 'node:assert/strict';
import { once } from 'node:events';
import { createServer } from 'node:http';
import { chromium } from 'playwright';
import { createServer as createVite } from 'vite';
import { defaultNativeSectionLayout } from '../src/lib/public/website-pages.ts';

const owner='lefteria_fc';
const snapshot={time_zone:'Asia/Nicosia',generated_at:'2026-12-27T13:00:00Z'};
const game={id:'fixture',public_slug:'fixture-game',home_team:'ΛΕΥΤΕΡΙΑ',away_team:'Fixture opponent',
  organization_id:owner,team_id:null,academy_group_id:null,match_date:'2026-12-27',match_time:'15:00',
  home_score:0,away_score:0,status:'Live'};
const news=Array.from({length:4},(_,i)=>({id:String(i),public_slug:'story-'+i,title:'Story '+i,
  organization_id:owner,category:i===3?'Άλλο':'Ομάδα',content:'',excerpt:'',image_url:null}));
const requests=[];
const api=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  const org=url.searchParams.get('organization_id')??owner;
  requests.push(req.url);
  const json=body=>{res.setHeader('content-type','application/json');res.end(JSON.stringify(body));};
  if(url.pathname==='/api/public/matches/lookup')return json({fixture:game,kickoff_at:'2026-12-27T13:00:00Z'});
  if(url.pathname==='/api/public/site')return json({organization_id:org,...snapshot,club:null,news:[],teams:[],
    fixtures:org===owner?[game]:[],fixture_clock:[{id:game.id,kickoff_at:'2026-12-27T13:00:00Z'}],academy_groups:[]});
  if(url.pathname==='/api/public/sections')return json({organization_id:org,...snapshot,players:[],staff:[],modules:[],
    reviews:[],sponsors:[],products:[],seasons:[],standings:[],fixtures:[]});
  if(url.pathname==='/api/public/academy/navigation')return json({organization_id:org,academy_groups:[]});
  if(url.pathname==='/api/public/news'){
    const category=url.searchParams.get('category');
    const rows=category?news.filter(item=>item.category===category):news;
    const offset=Number(url.searchParams.get('offset'));
    return json({items:rows.slice(offset,offset+3),categories:[{name:'Ομάδα',count:3},{name:'Άλλο',count:1}],
      total:rows.length,limit:3,offset});
  }
  if(url.pathname==='/api/public/birthdays'||url.pathname==='/api/public/website/pages')return json([]);
  res.statusCode=404;json({});
});
api.listen(0,'127.0.0.1');
await once(api,'listening');
process.env.INTERNAL_API_ORIGIN='http://127.0.0.1:'+api.address().port;
const layout=defaultNativeSectionLayout('canonical-home-sections');
layout.placements.find(row=>row.id==='news').enabled=false;
layout.placements.splice(1,0,...layout.placements.splice(layout.placements.findIndex(row=>row.id==='editorial'),1));
const draft={blocks:[{type:'heading',text:'PRIVATE-REHEARSAL',url:null}],native_sections:layout};
const entry='virtual:private-native-fixture';
let server,browser;
try {
  server=await createVite({server:{host:'127.0.0.1',port:0,hmr:false},plugins:[{
    name:'native-preview-test',
    resolveId(id){if(id===entry)return '\0'+id;},
    load(id){if(id==='\0'+entry)return [
      "import {mount} from 'svelte';",
      "import Preview from '/src/lib/admin/NativeRoutePreview.svelte';",
      "mount(Preview,{target:document.querySelector('main'),props:"+JSON.stringify({region:'canonical-home-sections',owner,draft})+"});"
    ].join('\n');},
    configureServer(vite){vite.middlewares.use((request,response,next)=>{
      if(request.url==='/') {
        response.setHeader('X-Frame-Options','DENY');
        response.setHeader('Content-Security-Policy',"frame-ancestors 'none'");
      }
      if(request.url!=='/__preview-test') return next();
      response.setHeader('content-type','text/html');
      response.end('<!doctype html><meta charset="utf-8"><main></main><script type="module">import "/@id/'+entry+'"</script>');
    });}
  }]});
  await server.listen();
  const origin=new URL(server.resolvedUrls.local[0]).origin;
  browser=await chromium.launch();
  for(const width of [390,1440,3840]){
    const page=await browser.newPage({viewport:{width,height:844},timezoneId:'Pacific/Honolulu'});
    const errors=[];
    page.on('pageerror',error=>errors.push(error.message));
    await page.route('**/*',route=>new URL(route.request().url()).origin===origin?route.continue():route.abort());
    page.setDefaultTimeout(20000);
    game.status='Live';
    game.home_score=0;
    await page.goto(origin+'/',{waitUntil:'networkidle'});
    const hero=page.getByTestId('public-hero-fixture');
    assert.match(await hero.textContent(),/Ζωντανά/i);
    assert.match(await hero.textContent(),/0\s*:\s*0/);
    if(width===390)assert.equal(await page.getByTestId('cookie-consent').evaluate(el=>getComputedStyle(el).position),'static');
    const titleSize=await page.locator('.club-hero-copy h1').evaluate(el=>parseFloat(getComputedStyle(el).fontSize));
    console.log("Hero size",width,titleSize);
    assert.ok(Math.abs(titleSize - Math.min(76, Math.max(30, 20 + .0225 * width))) < .2);
    assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth <= window.innerWidth));
    await page.getByTestId('consent-decline').click();
    await page.getByTestId('public-news-filter-2').click();
    await page.getByTestId('news-3').waitFor();
    game.status='Completed';
    game.home_score=2;
    await page.evaluate(()=>window.dispatchEvent(new Event('online')));
    await hero.getByText('Τελικό',{exact:false}).first().waitFor();
    await page.getByTestId('news-3').waitFor();
    assert.match(await hero.textContent(),/2\s*:\s*0/);
    await page.goto(origin+'/__preview-test',{waitUntil:'networkidle'});
    const frame=page.getByTestId('native-route-preview');
    await frame.waitFor();
    assert.equal(await frame.getAttribute('sandbox'),'allow-same-origin');
    const preview=frame.contentFrame();
    await preview.getByText('PRIVATE-REHEARSAL').waitFor();
    assert.equal(await preview.locator('body').evaluate(body=>body.inert),true);
    assert.equal(await preview.locator('[data-native-section="news"]').count(),0);
    assert.equal(await preview.locator('.club-home-inner > [data-native-section]').first().getAttribute('data-native-section'),'editorial');
    await page.getByRole('button',{name:'Δημοσιευμένη σελίδα'}).click();
    await preview.locator('[data-native-section="news"]').waitFor();
    assert.equal(await preview.getByText('PRIVATE-REHEARSAL').count(),0);
    assert.deepEqual(errors,[]);
    await page.close();
    console.log('PASS dynamic home, news, CMS preview and published comparison at '+width);
  }
  assert.ok(requests.some(req=>req.includes('summaries=true')&&req.includes('limit=3')));
  assert.ok(requests.every(req=>!req.includes('PRIVATE-REHEARSAL')));
} finally {
  await browser?.close();
  await server?.close();
  api.closeAllConnections();
  api.close();
}
