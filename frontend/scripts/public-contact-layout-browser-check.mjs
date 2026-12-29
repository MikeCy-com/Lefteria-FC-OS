import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';
import {defaultNativeSectionLayout} from '../src/lib/public/website-pages.ts';

const club='lefteria_fc',academy='lefteria_fc_academy';
const group={id:'training',name:'U11',organization_id:academy,public_slug:'blues',age_range:'10–11',
  city_id:'a',city_slug:'limassol',city:'Limassol',location_id:'n',location_slug:'north',location_name:'North',
  display_order:1,season:'2026/27'};
const groups=[group,{...group,id:'second',name:'U14',age_range:'2012–2013',public_slug:'older',season:'2025/26',city_id:null}];
const region='canonical-academy-sections';
const trialPage={organization_id:academy,slug:region,published_at:'2026-09-01T08:00:00Z',
  page:{title:'Academy',summary:'',seo_title:'',seo_description:'',menu_parent:'hidden',menu_order:0,blocks:[],
    native_sections:{...defaultNativeSectionLayout(region),trial_window:{starts_on:'2026-09-01',ends_on:'2026-09-30'}}}};
let unavailable=false,trialClosed=false;
const fixture=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  const owner=url.searchParams.get('organization_id')??club;
  const json=(body,status=200)=>{
    res.statusCode=status;res.setHeader('content-type','application/json');res.end(JSON.stringify(body));
  };
  if(url.pathname==='/api/public/site'&&unavailable&&owner===club)return json({code:'unavailable'},503);
  if(url.pathname==='/api/public/sections'&&owner===club)return json({organization_id:owner,
    products:[{organization_id:owner,id:'shirt/1',name:'Fixture Shirt',price:15,in_stock:true,sizes:[],description:null,image_url:null}],
    tickets:[{organization_id:owner,id:'game',name:'Home match',price:5,available:true,description:null}],
    gallery:[],sponsors:[],seasons:[],players:[],staff:[],standings:[],reviews:[]});
  if(url.pathname==='/api/public/website/pages')return json(owner===academy?[trialPage]:[]);
  if(url.pathname==='/api/public/site')return json({organization_id:owner,
    generated_at:trialClosed?'2026-10-01T08:00:00Z':'2026-09-15T08:00:00Z',time_zone:'Asia/Nicosia',
    club:{organization_id:owner,name:owner===club?'Fixture FC':'Fixture Academy',
      address:owner===club?'Fixture club venue':'Fixture academy venue',city:'Limassol',country:'Cyprus',
      phone:'22000000',email:owner===club?'club@example.test':'academy@example.test'},
    academy_groups:owner===academy?groups:[],teams:[],fixtures:[],news:[]});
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
    try{ready=(await fetch(origin+'/contact',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
  browser=await chromium.launch(process.env.LEFTERIA_UI_BROWSER_EXECUTABLE
    ? {executablePath:process.env.LEFTERIA_UI_BROWSER_EXECUTABLE} : {});
  for(const width of [390,1440]){
    const page=await browser.newPage({viewport:{width,height:900}});
    let accepted=false;
    const posts=[];
    await page.route('**/*',async route=>{
      const request=route.request(),url=new URL(request.url());
      if(url.origin!==origin)return route.abort();
      if(url.pathname==='/api/public/contact'&&request.method()==='POST'){
        posts.push(request.postDataJSON());
        return route.fulfill({status:accepted?202:429,json:{code:accepted?'received':'rate_limited'}});
      }
      return route.continue();
    });
    try {
      await page.goto(origin+'/',{waitUntil:'networkidle'});
      const cookie=page.getByTestId('consent-decline');if(await cookie.isVisible())await cookie.click();
      if(width<1024)await page.getByTestId('public-menu-open').click();
      await page.getByTestId(width<1024?'public-menu-contact':'public-rail-contact').click();
      await page.waitForURL(origin+'/contact');
      const organization=page.getByRole('navigation',{name:'Στοιχεία οργανισμού'});
      const main=page.getByTestId('public-main');
      const details=main.getByTestId('contact-details');
      assert.equal(await details.getByTestId('contact-subject').inputValue(),'');
      assert.equal(await organization.count(),0);
      assert.equal(await page.locator('.club-wordmark-detail strong').innerText(),'ΛΕΥΤΕΡΙΑ FC');
      assert.equal(await details.getByRole('link',{name:'club@example.test'}).getAttribute('href'),'mailto:club@example.test');
      assert.equal(await main.getByRole('heading',{level:1,name:/Επικοινωνία/i}).isVisible(),true);
      assert.equal(await main.getByText('Επικοινωνήστε μαζί μας',{exact:true}).count(),0);
      const info=await details.locator('.contact-info-column').boundingBox();
      const form=await details.locator('.contact-form-column').boundingBox();
      assert.ok(info&&form);
      if(width>=1024)assert.ok(info.x+info.width<form.x&&Math.abs(info.y-form.y)<2,'The directory sits to the left of the form');
      else assert.ok(info.y+info.height<form.y&&Math.abs(info.x-form.x)<2,'The form stacks below the directory on phones');
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
      await page.goto(origin+'/academy',{waitUntil:'networkidle'});
      await page.getByTestId('footer-nav-contact').click();
      await page.waitForURL(url=>url.pathname==='/contact' && url.searchParams.get('organization_id')===academy);
      await details.getByRole('link',{name:'academy@example.test'}).waitFor();
      assert.equal(await details.getByRole('link',{name:'club@example.test'}).count(),0);
      assert.equal(await organization.count(),0);
      assert.equal(await page.locator('.club-wordmark-detail strong').innerText(),'ΛΕΥΤΕΡΙΑ FC');
      const formElement=details.getByTestId('contact-form');
      assert.equal(await formElement.getByTestId('contact-subject').inputValue(),'');
      await formElement.getByTestId('contact-name').fill('Synthetic Tester');
      await formElement.getByTestId('contact-email').fill('tester@example.test');
      await formElement.getByTestId('contact-subject').selectOption('Γενική Ερώτηση');
      await formElement.getByTestId('contact-message').fill('Synthetic request, not sent externally.');
      const submit=formElement.getByTestId('contact-submit');
      assert.equal(await submit.isEnabled(),false);
      await formElement.getByRole('checkbox').check();
      await submit.click();
      await formElement.getByRole('alert').getByText('Προσπαθήστε ξανά αργότερα.').waitFor();
      assert.equal(await formElement.getByTestId('contact-received').count(),0);
      assert.equal(posts.length,1);
      assert.equal(posts[0].organization_id,academy);
      assert.equal(posts[0].privacy_acknowledged,true);
      accepted=true;
      await submit.click();
      await formElement.getByTestId('contact-received').waitFor();
      assert.equal(posts.length,2);
      await page.goto(origin+'/academy',{waitUntil:'networkidle'});
      const trial=page.getByTestId('academy-enquiry-section').getByTestId('contact-form');
      await trial.getByTestId('contact-name').fill('Synthetic Parent');
      await trial.getByTestId('contact-email').fill('parent@example.test');
      assert.equal(await trial.getByTestId('contact-subject').count(),0);
      await trial.getByTestId('contact-message').fill('Synthetic Academy trial enquiry.');
      await trial.getByRole('checkbox').check();
      await trial.getByTestId('contact-submit').click();
      await trial.getByTestId('contact-received').waitFor();
      assert.equal(posts[2].organization_id,academy);
      assert.equal(posts[2].subject,'academy');

      const entries=[
        {path:'/academy',label:'ΡΩΤΗΣΕ ΜΑΣ',subject:'academy'},
        {path:'/join?partner=fixture-partner',label:'ΕΠΙΚΟΙΝΩΝΙΑ ΜΕ ΑΚΑΔΗΜΙΑ',subject:'general'}
      ];
      for(const entry of entries){
        await page.goto(origin+entry.path,{waitUntil:'networkidle'});
        if(entry.subject==='general'){
          assert.match(await main.getByTestId('partner-referral-badge').innerText(),/fixture-partner/);
          assert.equal(await main.getByTestId('journey-primary').getAttribute('href'),'/academy/groups');
        }
        await main.getByRole('link',{name:new RegExp(entry.label)}).click();
        await page.waitForURL(url=>url.pathname==='/contact');
        const params=new URL(page.url()).searchParams;
        assert.deepEqual(Object.fromEntries(params),{organization_id:academy,topic:'academy'});
        await details.getByRole('link',{name:'academy@example.test'}).waitFor();
        assert.equal(await organization.count(),0);
        assert.equal(await page.locator('.club-wordmark-detail strong').innerText(),'ΛΕΥΤΕΡΙΑ FC');
        const subject=formElement.getByTestId('contact-subject');
        assert.equal(await subject.inputValue(),'Εγγραφή Ακαδημίας');
        if(entry.subject==='general')await subject.selectOption('Γενική Ερώτηση');
        await formElement.getByTestId('contact-name').fill('Synthetic Parent');
        await formElement.getByTestId('contact-email').fill('parent@example.test');
        await formElement.getByTestId('contact-message').fill('Synthetic enquiry about a trial session.');
        await formElement.getByRole('checkbox').check();
        const count=posts.length;
        await formElement.getByTestId('contact-submit').click();
        await formElement.getByTestId('contact-received').waitFor();
        assert.equal(posts.length,count+1);
        assert.equal(posts.at(-1).organization_id,academy);
        assert.equal(posts.at(-1).subject,entry.subject);
        assert.equal(JSON.stringify(posts.at(-1)).includes('fixture-partner'),false);
      }
      await page.goto(origin+'/academy/groups',{waitUntil:'networkidle'});
      const year=page.getByTestId('group-birth-year');
      const filters=page.locator('details.filter-options');
      assert.equal(await filters.evaluate(el=>el.open),width>=768);
      if(width<768){
        assert.equal(await year.isVisible(),false);
        await filters.locator('summary').filter({hasText:'Φίλτρα τμημάτων'}).click();
      }
      await year.waitFor();
      await year.selectOption('2013');
      assert.equal(await page.getByTestId('group-trial').count(),1);
      assert.match(await page.getByTestId('group-trial').getAttribute('href'),/group=older/);
      await year.selectOption('');
      await page.getByTestId('group-season').selectOption('2026/27');
      await page.getByTestId('group-age').selectOption('10–11');
      await page.getByTestId('group-location').selectOption('limassol/north');
      assert.equal(await page.getByTestId('group-trial').count(),1);
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
      const trialPath='/contact?organization_id='+academy+'&topic=academy&group=blues&intent=trial#contact-compose';
      assert.equal(await page.getByTestId('group-trial').getAttribute('href'),trialPath);
      await page.getByTestId('group-trial').click();
      await page.waitForURL(origin+trialPath);
      const groupReference=formElement.getByTestId('group-reference');
      await groupReference.waitFor();
      assert.match(await groupReference.innerText(),/Αίτημα για δοκιμαστικό/);
      assert.match(await groupReference.locator('strong').innerText(),/U11.*North/);
      assert.equal(await formElement.getByTestId('contact-subject').count(),0);
      const recipient=formElement.getByTestId('contact-recipient');
      assert.equal(await recipient.inputValue(),academy);
      await formElement.getByTestId('contact-name').fill('Synthetic Parent');
      await formElement.getByTestId('contact-email').fill('parent@example.test');
      await formElement.getByTestId('contact-message').fill('Trial question');
      await formElement.getByRole('checkbox').check();
      await submit.click();
      await formElement.getByTestId('contact-received').waitFor();
      assert.equal(posts.at(-1).subject,'academy');
      assert.equal(posts.at(-1).organization_id,academy);
      assert.equal(posts.at(-1).group_slug,group.public_slug);
      assert.equal(posts.at(-1).group_intent,'trial');
      assert.equal(posts.at(-1).message,'Trial question');
      await formElement.getByTestId('contact-name').fill('Synthetic Parent');
      await formElement.getByTestId('contact-email').fill('parent@example.test');
      await formElement.getByTestId('contact-message').fill('Keep this draft');
      await formElement.getByRole('checkbox').check();
      unavailable=true;
      await recipient.selectOption(club);
      await formElement.getByRole('alert').waitFor();
      assert.equal(await submit.isEnabled(),false);
      unavailable=false;
      await formElement.getByRole('button',{name:'Δοκιμάστε ξανά'}).click();
      await details.getByRole('link',{name:'club@example.test'}).waitFor();
      assert.equal(await recipient.inputValue(),club);
      assert.equal(await groupReference.count(),0);
      assert.equal(await formElement.getByTestId('contact-name').inputValue(),'Synthetic Parent');
      assert.equal(await formElement.getByTestId('contact-email').inputValue(),'parent@example.test');
      assert.equal(await formElement.getByTestId('contact-message').inputValue(),'Keep this draft');
      assert.equal(await formElement.getByRole('checkbox').isChecked(),false);
      assert.deepEqual(Object.fromEntries(new URL(page.url()).searchParams),{organization_id:club,topic:'academy'});
      await formElement.getByTestId('contact-subject').selectOption('Γενική Ερώτηση');
      await formElement.getByRole('checkbox').check();
      await submit.click();
      await formElement.getByTestId('contact-received').waitFor();
      assert.equal(posts.at(-1).organization_id,club);
      assert.equal(posts.at(-1).message,'Keep this draft');
      assert.equal(posts.at(-1).subject,'general');
      assert.equal(posts.at(-1).group_slug,undefined);
      assert.equal(posts.at(-1).group_intent,undefined);

      const sent=posts.length;
      await page.goto(origin+trialPath.replace('group=blues','group=withdrawn'),{waitUntil:'networkidle'});
      await formElement.getByRole('alert').filter({hasText:'επιβεβαιώσουμε το τμήμα'}).waitFor();
      assert.equal(await groupReference.count(),0);
      assert.equal(await submit.isEnabled(),false);
      trialClosed=true;
      await page.goto(origin+trialPath,{waitUntil:'networkidle'});
      await groupReference.getByRole('alert').filter({hasText:'ανοικτή περίοδος'}).waitFor();
      assert.equal(await submit.isEnabled(),false);
      assert.equal(posts.length,sent);
      trialClosed=false;

      const reference=formElement.getByTestId('contact-reference');
      for(const [query,name] of [['product_id=shirt%2F1','Fixture Shirt'],['topic=tickets&ticket_id=game','Home match']]){
        await page.goto(origin+'/contact?organization_id='+club+'&'+query,{waitUntil:'networkidle'});
        assert.ok((await reference.innerText()).includes(name));
        await reference.getByRole('button').click();
        await reference.waitFor({state:'detached'});
      }
    } finally {await page.close();}
  }
  console.log('Contact layout, recipient switching, draft recovery, shop references and Academy trials passed at 390px and 1440px.');
}finally{
  await browser?.close();runtime?.kill();
  await new Promise(resolve=>fixture.close(resolve));
}
