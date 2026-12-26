import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';

function readTitle(element) {
  const style=getComputedStyle(element);
  return {
    size:style.fontSize,weight:style.fontWeight,family:style.fontFamily,color:style.color,
    lineHeight:style.lineHeight,display:style.display,textWrap:style.textWrap,
    before:getComputedStyle(element,'::before').content,after:getComputedStyle(element,'::after').content
  };
}

const club='lefteria_fc',academy='lefteria_fc_academy';
const fixture=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  const owner=url.searchParams.get('organization_id')??club;
  const json=(body,status=200)=>{
    res.statusCode=status;res.setHeader('content-type','application/json');res.end(JSON.stringify(body));
  };
  if(url.pathname==='/api/public/website/pages')return json(owner===club ? [
    ['editorial-proof',2],['canonical-home-sections',3]
  ].map(([slug,level])=>({organization_id:owner,slug,published_at:'2026-12-01T12:00:00Z',
    page:{title:'Δημοσιευμένη σελίδα',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
      blocks:[{type:'heading',text:'Ενότητα εκδότη',url:null,level},
        {type:'heading',text:'Λεπτομέρειες',url:null,level:4},{type:'paragraph',text:'Κείμενο',url:null}]}})) : []);
  if(url.pathname==='/api/public/site')return json({organization_id:owner,
    club:{organization_id:owner,name:owner===club?'Fixture FC':'Fixture Academy',
      logo_url:owner===club?'/club/logo512.png?first-team':'/club/academy-training.webp',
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
      const measure=async section=>{
        const title=await section.locator('h2').first().evaluate(readTitle);
        const eyebrow=await section.locator('[data-section-eyebrow]').first().evaluate(element=>{
          const style=getComputedStyle(element);
          return {size:style.fontSize,color:style.color};
        });
        return {title,eyebrow};
      };
      const standard=await measure(vote);
      const assertTitle=async (heading,reference)=>assert.deepEqual(await heading.evaluate(readTitle),reference.title);
      const editorial=page.getByTestId('native-home-editorial');
      await assertTitle(editorial.getByRole('heading',{level:3}),standard);
      assert.equal(await editorial.locator('h4, p').evaluateAll(elements=>elements.some(element=>element.hasAttribute('data-section-title'))),false);
      assert.equal(await page.locator('.club-wordmark-detail strong').innerText(),'ΛΕΥΤΕΡΙΑ FC');
      assert.equal(await page.getByTestId('public-header-logo').locator('img').getAttribute('src'),'/club/logo512.png?first-team');
      assert.equal(standard.title.size,width===390?'17px':'19px');
      assert.equal(standard.eyebrow.size,'11px');
      assert.equal(standard.title.display,'block');
      assert.equal(standard.title.before,'none');
      assert.equal(standard.title.after,'none');
      assert.deepEqual(await measure(news),standard);
      assert.deepEqual(await measure(native),standard);
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
      await page.getByTestId('public-site').evaluate(site=>{
        site.setAttribute('data-global-design','true');
        for(const [key,value] of [
          ['--lf-h1-desktop','44px'],['--lf-h1-mobile','30px'],['--lf-h1-family','Georgia,serif'],
          ['--lf-h2-desktop','35px'],['--lf-h2-mobile','29px'],['--lf-h2-family','Georgia,serif'],
          ['--lf-color-text','#eaeaea'],['--lf-color-accent','#31cde0']
        ])site.style.setProperty(key,value);
      });
      for (const [selector, size] of [
        ['.club-hero-copy h1',width===390?'30px':'44px'],
        ['#home-next-fixture',width===390?'29px':'35px']
      ]) {
        const title=await page.locator(selector).evaluate(readTitle);
        assert.equal(title.size,size,'Published size for '+selector);
        assert.match(title.family,/Georgia/);
      }
      const themed=await measure(vote);
      assert.equal(themed.title.size,standard.title.size);
      assert.equal(themed.title.family,standard.title.family);
      assert.equal(themed.title.color,'rgb(234, 234, 234)');
      assert.equal(themed.eyebrow.color,'rgb(49, 205, 224)');
      assert.deepEqual(await measure(news),themed);
      assert.deepEqual(await measure(native),themed);
      await assertTitle(editorial.getByRole('heading',{level:3}),themed);
      const accent=await news.locator('#club-news-heading').evaluate(heading=>{
        heading.style.maxWidth='7em';
        const emphasis=heading.querySelector('.title-accent');
        const style=getComputedStyle(emphasis);
        const result={color:style.color,display:style.display,lines:emphasis.getClientRects().length};
        heading.style.removeProperty('max-width');
        return result;
      });
      assert.equal(accent.color,themed.eyebrow.color);
      assert.equal(accent.display,'inline');
      assert.ok(accent.lines>1,'the Greek highlight should continue across line breaks');

      for (const [route, selectors] of [
        ['/pages/editorial-proof',['.website-blocks h2']],
        ['/contact', ['.contact-info-column > h2', '.contact-form-column > h2']],
        ['/team?tab=schedule',['#public-fixture-schedule-title']],
        ['/academy/philosophy',['#philosophy-values-heading','#philosophy-approach-heading']],
        ['/academy/groups',['#groups-heading','#academy-groups-philosophy-title']],
        ['/academy', ['#explore-title', '#academy-figures-heading', '#academy-groups-title', '#academy-program-title',
          '#academy-philosophy-title', '#academy-fixtures-title', '.academy-enquiry h2']]
      ]) {
        await page.goto(origin + route, {waitUntil:'networkidle'});
        assert.equal(await page.locator('.club-wordmark-detail strong').innerText(),'ΛΕΥΤΕΡΙΑ FC');
        assert.equal(await page.getByTestId('public-header-logo').locator('img').getAttribute('src'),'/club/logo512.png?first-team');
        for (const selector of selectors) {
          await assertTitle(page.locator(selector),standard);
        }
        if (route === '/academy/philosophy') {
          assert.equal(await page.locator('#philosophy-values-heading + .philosophy-values').count(), 1);
          assert.equal(await page.locator('#philosophy-approach-heading + .philosophy-approaches').count(), 1);
        }
        if(route==='/team?tab=schedule'){
          const schedule = page.getByTestId('reference-fixture-schedule');
          assert.equal(await schedule.locator('[data-section-eyebrow] + #public-fixture-schedule-title').count(), 1);
          assert.equal(await schedule.locator('[data-section-eyebrow]').textContent(), 'Fixture FC');
          const iconSharesLine=await schedule.locator('#public-fixture-schedule-title').evaluate(heading=>{
            const icon=heading.querySelector('svg').getBoundingClientRect();
            const text=document.createRange();
            text.selectNodeContents(heading.querySelector('span').firstChild);
            const firstLine=text.getClientRects()[0];
            return icon.right<firstLine.left && icon.bottom>firstLine.top && icon.top<firstLine.bottom;
          });
          assert.ok(iconSharesLine,'the calendar and first line of the fixture title should stay together');
        }
      }
      if(width===390){
        await page.getByTestId('public-menu-open').click();
        assert.equal(await page.getByTestId('public-menu-heading').innerText(),'ΛΕΥΤΕΡΙΑ FC');
        assert.equal(await page.getByTestId('public-menu-heading').locator('img').getAttribute('src'),'/club/logo512.png?first-team');
        const category=page.getByTestId('public-menu-academy');
        const categoryLabel=(await category.innerText()).trim();
        await category.click();
        assert.equal(await page.getByTestId('public-menu-heading').innerText(),'ΛΕΥΤΕΡΙΑ FC');
        assert.equal(await page.getByTestId('public-menu-heading').locator('img').getAttribute('src'),'/club/logo512.png?first-team');
        await page.getByTestId('public-menu-navigation').getByRole('heading',{name:categoryLabel}).waitFor();
      }
    } finally {await page.close();}
  }
  console.log('Public and CMS headings matched voting typography and text flow at 390 and 1440, including wrapped Greek emphasis and the schedule icon. The Academy wordmark stayed fixed.');
} finally {
  await browser?.close();
  runtime?.kill();
  await new Promise(resolve=>fixture.close(resolve));
}
