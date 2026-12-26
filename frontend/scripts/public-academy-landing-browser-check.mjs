import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {mkdir} from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';

const club='lefteria_fc',academy='lefteria_fc_academy';
const group={id:'fixture-academy-group',name:'Fixture Academy Group',display_order:2,
  organization_id:academy,banner_url:'/club/fixture-academy-art.svg',age_range:'U12',season:'2026/27',training_schedule:'Τρίτη 18:00'};
const foreign={...group,id:'fixture-foreign-group',organization_id:club,
  banner_url:'/club/fixture-foreign-art.svg',name:'Wrong Owner Group'};
const referenceHero='/club/academy-hero.webp';
const reviews=[
  ['01','Ανδρέας','supporter',' 4.00 ','Στήριξη σε κάθε παιχνίδι','Η ομάδα χειροκροτεί και την προσπάθεια.'],
  ['06','Μαρία','parent',5,'Περιμένει την επόμενη προπόνηση','Η κόρη μου γυρίζει από το γήπεδο και μου δείχνει τι έμαθε.'],
  ['03','Σοφία','parent',5,'Πρώτες προπονήσεις','Ο γιος μου βρήκε αμέσως παρέα.'],
  ['04','Πέτρος','supporter',3,'Χρόνος για όλα τα παιδιά','Χάρηκα που είδα όλα τα παιδιά να παίρνουν χρόνο στον αγώνα.'],
  ['02','Ειρήνη','parent',4,'Σταθερό πρόγραμμα','Ξέρουμε έγκαιρα πότε και πού παίζει η ομάδα.'],
  ['05','Λουκάς','player',5,'Μαθαίνουμε μαζί','Μου αρέσει όταν δοκιμάζουμε την ίδια άσκηση και με τα δύο πόδια.']
].map(([day,author_name,author_role,rating,title,body])=>({id:'review-'+day,organization_id:academy,author_name,
  author_role,rating,title,body,response:day==='06'?'Ευχαριστούμε, Μαρία!':null,published_at:'2026-12-'+day+'T10:00:00Z'}));
const clubReview={...reviews[0],id:'club-review',organization_id:club,title:'Μόνο για την πρώτη ομάδα'};
let academyReviews=[];
let published=true;
let editorial=false;
const editorialText='Δοκιμαστικό δημοσιευμένο κείμενο: Lefteria FC.';
const editorialLead={organization_id:academy,slug:'canonical-academy-intro',published_at:'2026-11-15T08:00:00Z',
  page:{title:'Approved',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,
    blocks:[{type:'paragraph',text:editorialText,url:null}]}};
const publicBrandRoutes=[
  ['/', 'ΛΕΥΤΕΡΙΑ FC | Ποδοσφαιρική ομάδα & ακαδημία στην Κύπρο'],
  ['/about', 'Η ιστορία και οι αξίες μας | ΛΕΥΤΕΡΙΑ FC'],
  ['/contact', 'Επικοινωνία | ΛΕΥΤΕΡΙΑ FC & Academy'],
  ['/academy', 'Ακαδημία ποδοσφαίρου | ΛΕΥΤΕΡΙΑ FC Academy']
];
const siteRoot='https://lefteriafc.cy';

async function verifyPublicBranding(browser,origin,width){
  const page=await browser.newPage({viewport:{width,height:900}});
  await page.route('**/*',route=>new URL(route.request().url()).origin===origin?route.continue():route.abort());
  const meta=(attribute,key)=>page.locator(`head meta[${attribute}="${key}"]`).getAttribute('content');
  try{
    for(const [pathname,title] of publicBrandRoutes){
      const response=await page.goto(origin+pathname,{waitUntil:'domcontentloaded'});
      assert.equal(response?.status(),200);
      assert.equal(await page.title(),title);
      assert.equal(await meta('property','og:title'),title);
      assert.equal(await meta('name','twitter:title'),title);
      assert.equal(await meta('property','og:site_name'),'ΛΕΥΤΕΡΙΑ FC');
      const description=await meta('name','description');
      assert.match(description,/ΛΕΥΤΕΡΙΑ FC/);
      assert.doesNotMatch(description,/Λευτεριά|Lefteria/);
      assert.equal(await meta('property','og:description'),description);
      assert.equal(await meta('name','twitter:description'),description);
      assert.equal(await page.locator('head link[rel="canonical"]').getAttribute('href'),siteRoot+pathname);
      assert.equal(await meta('property','og:url'),siteRoot+pathname);
      // The loopback preview must not become indexable when visible metadata changes.
      assert.equal(response.headers()['x-robots-tag'],'noindex, nofollow, noarchive');
      if(pathname==='/'){
        assert.deepEqual(JSON.parse(await page.locator('head script[type="application/ld+json"]').textContent()),
          {'@context':'https://schema.org','@graph':[
            {'@type':'WebSite','@id':siteRoot+'/#website',url:siteRoot+'/',name:'ΛΕΥΤΕΡΙΑ FC',
              alternateName:'Lefteria FC',inLanguage:'el-CY',publisher:{'@id':siteRoot+'/#club'}},
            {'@type':'SportsOrganization','@id':siteRoot+'/#club',name:'ΛΕΥΤΕΡΙΑ FC',alternateName:'Lefteria FC',
              url:siteRoot+'/',logo:siteRoot+'/club/logo512.png',sport:'Football'}]});
        assert.equal(await page.getByTestId('official-app-install').count(),0);
      }
    }
  }finally{await page.close();}
}
const fixture=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  const owner=url.searchParams.get('organization_id')??club;
  const json=(body,status=200)=>{
    res.statusCode=status;res.setHeader('content-type','application/json');res.end(JSON.stringify(body));
  };
  if(url.pathname==='/api/public/website/pages')return json(owner===academy&&editorial?[editorialLead]:[]);
  if(url.pathname==='/api/public/site')return json({organization_id:owner,club:null,teams:[],fixtures:[],news:[],
    academy_groups:owner===academy&&published?[foreign,group]:[]});
  if(url.pathname==='/api/public/academy/navigation')return json({organization_id:academy,academy_groups:published?[group]:[]});
  if(url.pathname==='/api/public/sections')return json({organization_id:owner,academy_groups:[],academy_stats:null,
    players:[],staff:[],standings:[],gallery:[],sponsors:[],partners:[],events:[],products:[],fixtures:[],tickets:[],
    venues:[],modules:[],seasons:[],archived_seasons:[],trial_settings:null,branding:null,potm:null,
    reviews:owner===academy?[...academyReviews,clubReview]:[clubReview]});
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
    try{ready=(await fetch(origin+'/academy',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
  browser=await chromium.launch();
  for(const width of [390,1440])await verifyPublicBranding(browser,origin,width);
  for(const width of [390,1440])for(const state of ['published','absent','broken']){
    const hasPhoto=state!=='absent';
    published=hasPhoto;
    editorial=state==='published';
    academyReviews=state==='published'?reviews:state==='broken'?[reviews[0]]:[];
    const page=await browser.newPage({viewport:{width,height:900}});
    let loadImage;
    const imageReady=new Promise(resolve=>{loadImage=resolve;});
    const expected=origin+(state==='published'?group.banner_url:referenceHero);
    await page.route('**/*',async route=>{
      const url=route.request().url();
      if(url===origin+group.banner_url){
        await imageReady;
        if(state==='broken')return route.abort();
        return route.fulfill({contentType:'image/svg+xml',body:'<svg xmlns="http://www.w3.org/2000/svg" width="1600" height="900"><rect width="100%" height="100%" fill="#556751"/></svg>'});
      }
      if(url===origin+referenceHero)await imageReady;
      return new URL(url).origin===origin?route.continue():route.abort();
    });
    try {
      await page.goto(origin+'/academy',{waitUntil:'domcontentloaded'});
      const hero=page.getByTestId('academy-landing-page'),image=hero.locator('.academy-hero-image');
      const heading=hero.getByRole('heading',{level:1});
      await heading.waitFor();
      await page.evaluate(()=>document.fonts.ready);
      assert.equal(await image.getAttribute('src'),hasPhoto?group.banner_url:referenceHero);
      assert.equal(await image.getAttribute('loading'),'eager');
      assert.equal(await heading.isVisible(),true);
      assert.equal(await hero.getByText('Ακαδημία ΛΕΥΤΕΡΙΑ FC',{exact:true}).count(),0);
      assert.match(await heading.textContent(),/^ΛΕΥΤΕΡΙΑ FC\s+Ακαδημία$/);
      const lead=hero.locator('.academy-description');
      if(editorial)assert.equal(await lead.textContent(),editorialText);
      else assert.match(await lead.innerText(),/^Η Ακαδημία της ομάδας ΛΕΥΤΕΡΙΑ FC /);
      assert.equal(await hero.getByTestId('academy-hero-register').getAttribute('href'),'/academy/registration');
      assert.equal(await hero.getByTestId('academy-hero-groups').getAttribute('href'),'/academy/groups');
      const links=page.locator('main nav[aria-label="Ακαδημία"] a');
      assert.deepEqual(await links.evaluateAll(items=>items.map(a=>a.getAttribute('href'))),[
        '#explore','/academy/groups','#academy-fixtures','/news?organization_id=lefteria_fc_academy',
        '/partners?scope=academy','/contact?organization_id=lefteria_fc_academy'
      ]);
      assert.ok(await links.evaluateAll(items=>items.every(a=>{
        const box=a.getBoundingClientRect();
        return box.left>=0 && box.right<=innerWidth+1 && box.height>=44;
      })));
      const main=page.getByTestId('public-main');
      const reviewStrip=main.getByTestId('academy-public-reviews');
      if(state==='absent'){
        assert.equal(await reviewStrip.count(),0,'A club-only review must not show an Academy strip');
      }else{
        const summary=reviewStrip.getByTestId('academy-published-rating-summary');
        await summary.waitFor();
        assert.equal(await reviewStrip.getByText(clubReview.title,{exact:true}).count(),0);
        if(state==='published'){
          assert.match(await summary.innerText(),/4,33\s*\/\s*5/);
          assert.match(await summary.innerText(),/6 δημοσιευμένες αξιολογήσεις/);
          assert.equal(await summary.getByText('★★★★☆',{exact:true}).getAttribute('aria-hidden'),'true');
          assert.match(await summary.ariaSnapshot(),/Μέση βαθμολογία 4,33 από 5/);
          const cards=reviewStrip.locator('blockquote');
          assert.deepEqual(await cards.locator('h3').allTextContents(),[reviews[1].title,reviews[5].title,reviews[3].title]);
          for(const [index,label] of ['Γονέας','Παίκτης','Οπαδός'].entries())
            assert.match(await cards.nth(index).locator('footer').innerText(),new RegExp(label));
          assert.equal(await reviewStrip.getByText('Ευχαριστούμε, Μαρία!',{exact:true}).count(),1);
          const artifactDirectory=process.env.LEFTERIA_UI_ARTIFACTS;
          if(artifactDirectory){
            await mkdir(artifactDirectory,{recursive:true});
            const bounds=await reviewStrip.evaluate(el=>{
              const rect=el.getBoundingClientRect();
              return {x:Math.floor(rect.x+scrollX),y:Math.floor(rect.y+scrollY),width:Math.floor(rect.width),height:Math.ceil(rect.height)};
            });
            // Capture the whole strip in document coordinates so the fixed
            // navigation cannot cover the heading on a long phone section.
            await page.screenshot({path:path.join(artifactDirectory,'academy-reviews-'+width+'.png'),fullPage:true,clip:bounds});
          }
        }else{
          assert.match(await summary.innerText(),/1 δημοσιευμένη αξιολόγηση/);
          assert.equal(await reviewStrip.locator('blockquote').count(),1);
        }
      }
      const cards=main.getByRole('region',{name:'ΕΞΕΡΕΥΝΗΣΕ ΤΗΝ ΑΚΑΔΗΜΙΑ'}).getByRole('link');
      assert.deepEqual(await cards.evaluateAll(links=>links.map(a=>a.getAttribute('href'))),
        ['/academy/philosophy','/academy/groups','/academy/registration','/team']);
      const academyMenu=main.getByRole('navigation',{name:'Ακαδημία',exact:true});
      assert.equal(await academyMenu.getByRole('link',{name:'Συνεργάτες',exact:true}).getAttribute('href'),'/partners?scope=academy');
      assert.equal(await main.getByText('Wrong Owner Group',{exact:true}).count(),0);
      assert.equal(await main.getByTestId('academy-age-groups').getByRole('link',{name:/^Fixture Academy Group/}).count(),hasPhoto?1:0);
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
      const before=await hero.boundingBox();
      loadImage();
      await page.waitForFunction(url=>{
        const photo=document.querySelector('.academy-hero-image');
        return photo?.currentSrc===url&&photo.complete&&photo.naturalWidth>0;
      },expected);
      await image.evaluate(el=>el.decode());
      assert.equal(await image.evaluate(el=>el.naturalWidth),state==='published'?1600:1264);
      assert.deepEqual(await hero.boundingBox(),before,'Decoding hero media must not move page layout');
      const action=await hero.getByTestId('academy-hero-groups').boundingBox();
      assert.ok(before&&action&&action.y+action.height<=before.y+before.height);
      assert.equal(await page.getByTestId('academy-stats').count(),1);
      assert.equal(await page.getByTestId('academy-enquiry-section').count(),1);
      if(state==='published'){
        await page.getByTestId('academy-age-groups').getByRole('link',{name:/^Fixture Academy Group/}).click();
        const tabs=page.getByTestId('group-page-navigation');
        await tabs.waitFor();
        const paths=await tabs.getByRole('link').evaluateAll(links=>links.map(link=>link.getAttribute('href')));
        assert.equal(paths.length,6);
        for(const path of paths){
          await page.goto(origin+path,{waitUntil:'networkidle'});
          const identity=page.locator('.group-workspace-hero');
          await identity.getByRole('heading',{name:group.name,exact:true}).waitFor();
          assert.equal(await identity.locator('img').getAttribute('src'),group.banner_url);
          assert.equal(await identity.getByText(group.training_schedule,{exact:true}).count(),1);
          assert.equal(await tabs.locator('[aria-current="page"]').getAttribute('href'),path);
          assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
        }
      }
    } finally {loadImage();await page.close();}
  }
  console.log('Public branding: exact titles, social descriptions, canonical URLs, unchanged search graph identifiers and CMS override at 390px/1440px passed.');
  console.log('Academy landing: approved and fallback imagery, stable layout, scoped destinations at 390px/1440px passed.');
}finally{
  await browser?.close();runtime?.kill();
  await new Promise(resolve=>fixture.close(resolve));
}
