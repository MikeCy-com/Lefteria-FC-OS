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
    try{ready=(await fetch(origin+'/contact',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
  browser=await chromium.launch();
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
    } finally {await page.close();}
  }
  console.log('Contact layout, generic contact links and both Academy trial enquiry submissions passed at 390px and 1440px.');
}finally{
  await browser?.close();runtime?.kill();
  await new Promise(resolve=>fixture.close(resolve));
}
