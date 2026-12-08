import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';

const club='lefteria_fc',academy='lefteria_fc_academy';
const fixture=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  const owner=url.searchParams.get('organization_id')??club;
  const json=(body,status=200)=>{
    res.statusCode=status;res.setHeader('content-type','application/json');res.end(JSON.stringify(body));
  };
  if(url.pathname==='/api/public/site')return json({organization_id:owner,
    club:{organization_id:owner,name:owner===club?'Fixture FC':'Fixture Academy',
      address:owner===club?'Fixture club venue':'Fixture academy venue',city:'Limassol',country:'Cyprus',
      phone:'22000000',email:owner===club?'club@example.test':'academy@example.test'},
    academy_groups:[],teams:[],fixtures:[],news:[]});
  if(url.pathname==='/api/public/academy/navigation')return json({organization_id:academy,academy_groups:[]});
  return json({code:'not_found'},404);
});
fixture.listen(0,'127.0.0.1');await once(fixture,'listening');
const available=createServer();available.listen(0,'127.0.0.1');await once(available,'listening');
const port=available.address().port;await new Promise(resolve=>available.close(resolve));
const origin='http://127.0.0.1:'+port;
let runtime,browser;
try{
  runtime=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
    cwd:fileURLToPath(new URL('../',import.meta.url)),
    env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:'+fixture.address().port},stdio:['ignore','pipe','pipe']
  });
  let output='';for(const stream of [runtime.stdout,runtime.stderr])stream.on('data',x=>output=(output+x).slice(-6000));
  const deadline=Date.now()+90000;let ready=false;
  while(Date.now()<deadline&&!ready){
    try{ready=(await fetch(origin+'/',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
  browser=await chromium.launch();
  for(const width of [390,1440]){
    const page=await browser.newPage({viewport:{width,height:900}});
    await page.route('**/*',route=>new URL(route.request().url()).origin===origin?route.continue():route.abort());
    try {
      await page.goto(origin+'/',{waitUntil:'networkidle'});
      const vote=page.getByTestId('home-potm-callout');
      const news=page.getByTestId('public-home-news');
      const native=page.getByTestId('home-match-showcase');
      await vote.getByRole('heading',{name:'ΠΑΙΚΤΗΣ ΤΟΥ ΜΗΝΑ'}).waitFor();
      const measure=section=>section.locator('h2').first().evaluate(h=>{
        const title=getComputedStyle(h);const eyebrow=getComputedStyle(h.parentElement.querySelector('.public-eyebrow'));
        return {size:title.fontSize,weight:title.fontWeight,family:title.fontFamily,color:title.color,
          eyebrowSize:eyebrow.fontSize,eyebrowColor:eyebrow.color};
      });
      const standard=await measure(vote);
      assert.equal(await page.locator('.club-wordmark-detail strong').innerText(),'ΛΕΥΤΕΡΙΑ FC');
      assert.equal(standard.size,width===390?'22px':'32px');
      assert.equal(standard.eyebrowSize,'11px');
      assert.deepEqual(await measure(news),standard);
      assert.deepEqual(await measure(native),standard);
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
      await page.getByTestId('public-site').evaluate(site=>{
        site.setAttribute('data-global-design','true');
        for(const [key,value] of [
          ['--lf-h2-desktop','35px'],['--lf-h2-mobile','29px'],['--lf-h2-family','Georgia,serif'],
          ['--lf-color-text','#eaeaea'],['--lf-color-accent','#dbb432']
        ])site.style.setProperty(key,value);
      });
      const themed=await measure(vote);
      assert.equal(themed.size,standard.size);
      assert.equal(themed.family,standard.family);
      assert.equal(themed.color,'rgb(234, 234, 234)');
      assert.equal(themed.eyebrowColor,'rgb(219, 180, 50)');
      assert.deepEqual(await measure(news),themed);
      assert.deepEqual(await measure(native),themed);

      for (const [route, selectors] of [
        ['/contact', ['.contact-info-column > h2', '.contact-form-column > h2']],
        ['/academy/philosophy',['#philosophy-values-heading','#philosophy-approach-heading']],
        ['/academy/groups',['#groups-heading','#academy-groups-philosophy-title']],
        ['/academy', ['#academy-groups-title', '#academy-program-title', '#academy-philosophy-title', '.academy-enquiry h2']]
      ]) {
        await page.goto(origin + route, {waitUntil:'networkidle'});
        assert.equal(await page.locator('.club-wordmark-detail strong').innerText(),'ΛΕΥΤΕΡΙΑ FC');
        for (const selector of selectors) {
          const title = await page.locator(selector).evaluate(heading=>{
            const style=getComputedStyle(heading);
            return {size:style.fontSize,weight:style.fontWeight,family:style.fontFamily,color:style.color};
          });
          const {size,weight,family,color}=standard;
          assert.deepEqual(title,{size,weight,family,color},route+' '+selector+' at '+width);
        }
      }
    } finally {await page.close();}
  }
  console.log('Home, contact and Academy section headings matched voting typography at 390 and 1440; voting hierarchy stayed consistent with a published theme.');
} finally {
  await browser?.close();
  runtime?.kill();
  await new Promise(resolve=>fixture.close(resolve));
}
