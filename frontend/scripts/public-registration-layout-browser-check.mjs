import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {mkdir} from 'node:fs/promises';
import {join} from 'node:path';
import {createServer} from 'node:http';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';
import { editorialClub, editorialFixture, editorialNews, editorialPublishedSections, verifyEditorialHeadings } from './public-editorial-heading-journey.mjs';

const club='lefteria_fc',academy='lefteria_fc_academy';
const screenshots = process.env.LEFTERIA_UI_ARTIFACTS;
if (screenshots) await mkdir(screenshots,{recursive:true});
async function screenshot(page,name,width) {
  if (screenshots) await page.screenshot({path:join(screenshots,name+'-'+width+'.png'),animations:'disabled'});
}

async function verifySiblingDocumentRemoval(page) {
  const add = page.getByTestId('add-player');
  const children = page.getByTestId('additional-player');
  const primary = page.getByTestId('child-document-picker').first();
  const firstName = row => row.locator('input[data-field$="player_first_name"]');
  const files = row => row.locator('input[type=file]');
  const selectedFiles = row => files(row).evaluateAll(inputs => Promise.all(
    inputs.map(async input => {
      const file = input.files[0];
      return file ? [file.name, await file.text()] : null;
    })
  ));
  const syntheticPdf = name => ({
    name, mimeType: 'application/pdf', buffer: Buffer.from('synthetic ' + name)
  });

  for (const name of ['First', 'Middle', 'Last']) {
    await add.click();
    const row = children.last();
    await firstName(row).fill(name);
    if (name === 'First') {
      await row.locator('input[value=identity]').check();
      await files(row).nth(0).setInputFiles(syntheticPdf('first-front.pdf'));
      await files(row).nth(1).setInputFiles(syntheticPdf('first-back.pdf'));
      await row.getByLabel('Ημερομηνία λήξης ταυτότητας').fill('2030-01-01');
    } else {
      await row.locator('input[value=birth]').check();
      await files(row).setInputFiles(syntheticPdf(name + '-birth.pdf'));
    }
  }
  const primaryFiles = await selectedFiles(primary);
  const identityFiles = await selectedFiles(children.first());
  const birthFiles = await selectedFiles(children.last());
  assert.equal(primaryFiles[0][0], 'synthetic-fixture.pdf');
  assert.deepEqual(identityFiles.map(file => file[0]), ['first-front.pdf', 'first-back.pdf']);
  assert.equal(birthFiles[0][0], 'Last-birth.pdf');

  await children.nth(1).getByRole('button', {name:'Αφαίρεση παίκτη 3'}).click();
  assert.equal(await children.count(), 2);
  assert.equal(await firstName(children.last()).inputValue(), 'Last');
  assert.deepEqual(await selectedFiles(children.last()), birthFiles);
  assert.equal(await children.last().locator('input[value=birth]').isChecked(), true);
  assert.deepEqual(await selectedFiles(children.first()), identityFiles);
  assert.equal(await children.first().getByLabel('Ημερομηνία λήξης ταυτότητας').inputValue(), '2030-01-01');
  assert.deepEqual(await selectedFiles(primary), primaryFiles);

  await add.click();
  const replacement = children.last();
  assert.equal(await firstName(replacement).inputValue(), '');
  assert.equal(await replacement.locator('input[value=birth]').isChecked(), false);
  assert.equal(await replacement.locator('input[value=identity]').isChecked(), false);
  await replacement.locator('input[value=birth]').check();
  assert.deepEqual(await selectedFiles(replacement), [null]);
  for (let number = 4; number >= 2; number--) {
    await children.last().getByRole('button', {name:'Αφαίρεση παίκτη ' + number}).click();
  }
}

let rateRevision=0;
let sportingPublished=true;
const sportingFixture={organization_id:academy,player_id:'fixture-academy-player',coverage:'verified_native_official_only',
  all_verified:{observed_matches:5,verified_matches:4,statistics_incomplete:true,appearances:3,minutes_played:100,
    goals:5,assists:2,average_minutes:33.3,hat_tricks:1,closed_award_matches:3,player_of_the_game:2},
  current_season:{id:'fixture-season',name:'2026/27',statistics:{observed_matches:2,verified_matches:2,
    statistics_incomplete:false,appearances:2,minutes_played:70,goals:3,assists:1,average_minutes:35,
    hat_tricks:1,closed_award_matches:2,player_of_the_game:1}}};
const fixture=createServer((req,res)=>{
  const url=new URL(req.url,'http://fixture.invalid');
  const owner=url.searchParams.get('organization_id')??club;
  const json=(body,status=200)=>{
    res.statusCode=status;res.setHeader('content-type','application/json');res.end(JSON.stringify(body));
  };
  if(req.method==='GET' && url.pathname==='/api/public/website/pages' && [club,academy].includes(owner)){
    assert.equal(req.headers.cookie,undefined);
    assert.equal(req.headers.authorization,undefined);
    return json([]);
  }
  if(url.pathname==='/api/public/academy/registration' && req.method==='GET'){
    assert.equal(req.headers.cookie,undefined);
    assert.equal(req.headers.authorization,undefined);
    return json([69,115,180,210,270].map((rate,index)=>({
      version:'fixture-'+rateRevision+'-'+index,players:index+1,monthly_eur:rate+rateRevision,
      registration_fee_eur:24,kit_fee_eur:120,printing_fee_eur:12,
      registration_total_eur:24*(index+1),kit_total_eur:120*(index+1),printing_total_eur:12*(index+1),
      initial_total_eur:rate+rateRevision+156*(index+1)
    })));
  }
  if(url.pathname==='/api/public/site')return json({organization_id:owner,
    club:{organization_id:owner,name:owner===club?'Fixture FC':'Fixture Academy',
      address:owner===club?'Fixture club venue':'Fixture academy venue',city:'Limassol',country:'Cyprus',
      phone:'22000000',email:owner===club?'club@example.test':'academy@example.test'},
    academy_groups:[],teams:owner===club?[editorialClub]:[],fixtures:owner===club?[editorialFixture]:[],news:[]});
  if(url.pathname==='/api/public/news')return json({items:editorialNews,total:editorialNews.length});
  if(url.pathname==='/api/public/sections'){
    const isClub=owner===club;
    return json({organization_id:owner,staff:[],gallery:[],seasons:[],modules:[],venues:[],
      standings:[],products:[],fixtures:[],events:[],partners:[],sponsors:[],reviews:[],
      academy_groups:[],archived_seasons:[],tickets:[],academy_stats:null,trial_settings:null,branding:null,
      ...(isClub ? editorialPublishedSections : {}),
      players:[{id:isClub?'fixture-player':'fixture-academy-player',organization_id:owner,
        public_slug:isClub?'paiktis-12':'akadimia-paiktis-12',name:isClub?'Ανδρέας Δοκιμής':'Νίκος Δ.',
        public_legacy_id_available:false,team_type:isClub?'First Team':'Academy',number:isClub?9:null,
        position:isClub?'Forward':null,image_url:null,bio:isClub?'Βιογραφικό δοκιμής':null,age:null,
        nationality:null,height:null,weight:null,preferred_foot:null,team_id:null,academy_group_name:null,
        academy_group_ids:[],previous_clubs:[],statistics:isClub?{appearances:2,goals:0}:null}]});
  }
  if(url.pathname==='/api/public/academy/player-statistics'){
    res.setHeader('cache-control','private, no-store');
    return sportingPublished&&url.searchParams.get('player_id')==='fixture-academy-player'
      ? json(sportingFixture) : json({code:'not_found'},404);
  }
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
    env:{...process.env,ACADEMY_PUBLIC_SPORTING_PROFILE_ENABLED:'true',INTERNAL_API_ORIGIN:'http://127.0.0.1:'+fixture.address().port},stdio:['ignore','pipe','pipe']
  });
  let output='';for(const stream of [runtime.stdout,runtime.stderr])stream.on('data',x=>output=(output+x).slice(-6000));
  const deadline=Date.now()+90000;let ready=false;
  while(Date.now()<deadline&&!ready){
    try{ready=(await fetch(origin+'/academy/registration',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
  browser=await chromium.launch();
  for(const width of [390,1440]){
    rateRevision=0;
    const page=await browser.newPage({viewport:{width,height:900}});
    let posts=0;
    await page.route('**/*',async route=>{
      const req=route.request();
      if(new URL(req.url()).origin!==origin)return route.abort();
      if(req.method()==='POST'){posts++;return route.abort();}
      return route.continue();
    });
    try {
      await page.goto(origin+'/academy/registration',{waitUntil:'networkidle'});
      const cookie=page.getByTestId('consent-decline');if(await cookie.isVisible())await cookie.click();
      const first=page.getByTestId('player-first-name');
      const family=page.getByTestId('player-last-name');
      const gender=page.getByTestId('player-gender');
      const address=page.getByTestId('player-address');
      await first.waitFor();
      const fees=page.getByTestId('registration-fee-summary');
      assert.match(await fees.innerText(),/€225/);
      const [a,b,c,street]=await Promise.all([first,family,gender,address].map(field=>field.boundingBox()));
      assert.ok(a&&b&&c&&street);
      if(width>=1024) assert.ok(Math.abs(a.y-c.y)<2 && a.x<b.x && b.x<c.x && street.width>a.width*1.9,'Four primary fields share a desktop row with wide address');
      else assert.ok(a.y<b.y && b.y<c.y && Math.abs(a.x-c.x)<2,'Phone fields remain one column');
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
      const next=page.getByTestId('next-step-btn');
      await next.click();
      assert.equal(await page.getByTestId('step-2').count(),0,'Blank required fields still block advancement');
      await page.waitForFunction(()=>document.activeElement?.getAttribute('data-testid')==='player-first-name');
      for(const [id,value] of [
        ['player-first-name','Synthetic'],['player-last-name','Player'],['player-dob','2016-01-02'],
        ['player-address','Fixture street'],['player-city','Limassol'],['player-preferred-number','10'],
        ['player-preferred-print-name','PLAYER']
      ]) await page.getByTestId(id).fill(value);
      await gender.selectOption('male');
      await page.getByTestId('koa-card-no').check();
      const documents=page.getByTestId('child-document-picker');
      await documents.locator('input[value=birth]').check();
      await next.click();
      await page.waitForFunction(()=>document.activeElement?.matches('input[type=file]'));
      await documents.locator('input[type=file]').setInputFiles({
        name:'synthetic-fixture.pdf',mimeType:'application/pdf',buffer:Buffer.from('%PDF-1.4 fixture')
      });
      const dob=page.getByTestId('player-dob');
      assert.equal(await dob.getAttribute('min'),'2000-01-01');
      await dob.fill('1999-12-31');
      await next.click();
      assert.equal(await dob.getAttribute('aria-invalid'),'true');
      assert.match(await dob.getAttribute('aria-describedby'),/^player-dob-error$/);
      assert.match(await page.locator('#player-dob-error').innerText(),/01\/01\/2000/);
      assert.equal(await dob.evaluate(el=>el===document.activeElement && el.validity.rangeUnderflow),true);
      await screenshot(page,'registration-birth-date',width);
      await dob.fill('2000-01-01');
      assert.equal(await dob.getAttribute('aria-invalid'),null);

      await page.getByTestId('add-player').click();
      assert.match(await fees.innerText(),/€427/);
      const siblingDob=page.locator('[data-field="child_0_player_dob"]');
      await siblingDob.fill('1999-12-31');
      await next.click();
      assert.equal(await siblingDob.getAttribute('aria-invalid'),'true');
      assert.equal(await siblingDob.getAttribute('aria-describedby'),'child-dob-error-0');
      assert.match(await page.locator('#child-dob-error-0').innerText(),/01\/01\/2000/);
      await siblingDob.fill(new Date().toISOString().slice(0,10));
      assert.equal(await siblingDob.evaluate(el=>el.validity.rangeOverflow),true);
      await siblingDob.fill('2004-02-29');
      assert.equal(await siblingDob.getAttribute('aria-invalid'),null);
      await page.getByRole('button',{name:'Αφαίρεση παίκτη 2'}).click();
      await verifySiblingDocumentRemoval(page);
      await next.click();
      await page.waitForFunction(()=>document.activeElement?.matches('[data-testid="step-2"] h2'));
      await page.getByTestId('step-btn-1').click();
      await page.waitForFunction(()=>document.activeElement?.matches('[data-testid="step-1"] h2'));
      assert.equal(await first.inputValue(),'Synthetic');
      assert.equal(posts,0,'Step navigation has no submission or upload');
      await verifyRegistrationRetry(page,width,origin);

      // The real public route uses only invented, already-projected identities.
      await page.addInitScript(()=>{
        Object.defineProperty(navigator,'share',{configurable:true,value:async payload=>{window.sharedProfile=payload;}});
        Object.defineProperty(navigator,'clipboard',{configurable:true,value:{writeText:async value=>{window.copiedProfile=value;}}});
      });
      const privateQuery='?unrelated=synthetic-only';
      const clubProfile=await page.goto(origin+'/player/paiktis-12'+privateQuery,{waitUntil:'networkidle'});
      assert.equal(clubProfile.status(),200,output);
      const name=page.getByTestId('player-name');
      assert.match(await name.textContent(),/Ανδρέας/);
      assert.match(await page.getByTestId('player-stat-bars').innerText(),/Γκολ\s+0/i);
      const share=page.getByTestId('player-share');
      await share.click();
      const canonical='https://lefteriafc.cy/player/paiktis-12';
      assert.equal(await page.evaluate(()=>window.sharedProfile.url),canonical);
      const link=page.getByRole('navigation',{name:'Ενότητες προφίλ'}).getByRole('link',{name:'Στατιστικά'});
      await link.click();
      await page.waitForFunction(()=>document.querySelector('a[href="#player-statistics"][aria-current="location"]'));
      assert.equal(await page.locator('#player-statistics').isVisible(),true);
      await share.click();
      assert.equal(await page.evaluate(()=>window.sharedProfile.url),canonical+'#player-statistics');
      // Deleting the mock can expose a native implementation on Navigator.prototype.
      await page.evaluate(()=>Object.defineProperty(navigator,'share',{configurable:true,value:undefined}));
      await share.click();
      assert.equal(await page.evaluate(()=>window.copiedProfile),canonical+'#player-statistics');
      await page.evaluate(()=>{
        Object.defineProperty(navigator,'clipboard',{configurable:true,value:{writeText:async()=>{throw new Error('unavailable');}}});
      });
      await share.click();
      assert.equal(await page.locator('.person-share-fallback').getAttribute('href'),canonical+'#player-statistics');
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
      await page.getByTestId('player-hero').scrollIntoViewIfNeeded();
      await screenshot(page,'public-player-share',width);
      await page.goto(origin+'/player/akadimia-paiktis-12'+privateQuery+'#player-gallery',{waitUntil:'networkidle'});
      assert.match(await name.textContent(),/Νίκος\s+Δ\./);
      assert.equal(await page.getByRole('navigation',{name:'Ενότητες προφίλ'}).getByRole('link',{name:'Φωτογραφίες'}).count(),0);
      await share.click();
      assert.equal(await page.evaluate(()=>window.sharedProfile.url),'https://lefteriafc.cy/player/akadimia-paiktis-12');
      assert.equal(await page.locator('.player-return').getAttribute('href'),'/academy/groups');
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
      await page.goto(origin+'/player/akadimia-paiktis-12#player-statistics',{waitUntil:'networkidle'});
      const seasonRecord=page.getByTestId('academy-record-season');
      const careerRecord=page.getByTestId('academy-record-verified');
      await seasonRecord.waitFor({state:'visible'});
      assert.match(await seasonRecord.innerText(),/Σεζόν 2026\/27/);
      assert.match(await careerRecord.innerText(),/Τα στοιχεία είναι μερικά/);
      assert.equal(await seasonRecord.getByTestId('academy-mvp-count').locator('dd').innerText(),'1');
      assert.equal(await careerRecord.getByTestId('academy-mvp-count').locator('dd').innerText(),'2');
      assert.equal(await careerRecord.getByTestId('academy-hat-tricks-count').locator('dd').innerText(),'1');
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
      await seasonRecord.scrollIntoViewIfNeeded();
      await screenshot(page,'academy-public-sporting-profile',width);
      sportingPublished=false;
      try{
        await page.reload({waitUntil:'networkidle'});
        assert.equal(await page.getByTestId('academy-sporting-profile').count(),0);
      }finally{sportingPublished=true;}
      await verifyEditorialHeadings(page,origin);
      assert.equal(posts,0);
    } finally { await page.close(); }
  }
  console.log('Phone and desktop registration validation, sibling document selection, public profile sharing and editorial heading hierarchy passed.');
} finally {
  await browser?.close();
  runtime?.kill();
  await new Promise(resolve=>fixture.close(resolve));
}

async function verifyRegistrationRetry(page,width,origin) {
  const test=id=>page.getByTestId(id);
  const endpoint=origin+'/api/public/academy/registration';
  const receipt='a'.repeat(32);
  let submissions=0, uploads=0;
  // Intercept both POSTs in Chromium. No application or document leaves the test.
  await page.route(endpoint,route=>{
    assert.equal(route.request().method(),'POST');
    const payload=route.request().postDataJSON();
    assert.equal(payload.quote_version,'fixture-'+rateRevision+'-0');
    assert.equal(Object.keys(payload).some(key=>key.endsWith('_eur')),false);
    if(++submissions===1){
      rateRevision++;
      return route.fulfill({status:409,json:{code:'quote_changed'}});
    }
    if(submissions===2)return route.fulfill({status:503,json:{code:'unavailable'}});
    return route.fulfill({status:202,json:{receipt,receipts:[receipt],upload_tokens:['b'.repeat(64)]}});
  });
  await page.route(endpoint+'/'+receipt+'/documents',route=>{
    assert.equal(route.request().method(),'POST');
    if(++uploads===1)return route.fulfill({status:503,json:{code:'unavailable'}});
    return route.fulfill({status:202,json:{status:'quarantined',slot:'birth_certificate'}});
  });
  const advance=async step=>{
    await test('next-step-btn').click();
    await test('step-'+step).locator('h2:focus').waitFor();
    await page.waitForFunction(()=>{
      const progress=document.getElementById('registration-progress');
      const {top,left,width,height}=progress.getBoundingClientRect();
      return top>=0 && progress.contains(document.elementFromPoint(left+width/2,top+height/2));
    });
    assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth),width);
  };
  await advance(2);
  assert.ok(await test('step-btn-1').isEnabled());
  assert.ok(await test('step-btn-4').isDisabled());
  await test('parent-name').fill('Synthetic Parent');
  await test('parent-relationship').selectOption({index:1});
  await test('parent-phone').fill('99111111');
  await test('parent-email').fill('parent@example.test');
  await test('emergency-name').fill('Synthetic Contact');
  await test('emergency-phone').fill('99222222');
  await test('emergency-relationship').selectOption({index:1});
  await advance(3);
  await advance(4);
  for(const id of ['consent-participation','consent-medical','consent-gdpr','consent-liability','consent-financial','media-no'])
    await test(id).check();
  // A rate change between reading the consent and signing requires a new decision.
  rateRevision++;
  await test('next-step-btn').click();
  await test('registration-quote-changed').waitFor();
  assert.match(await test('registration-fee-summary').innerText(),/€226/);
  assert.equal(await test('consent-financial').isChecked(),false);
  assert.equal(submissions,0);
  await test('consent-financial').check();
  await advance(5);
  await test('payment-cash').check();
  const sign=async()=>{
    const canvas=test('signature-canvas');
    await canvas.scrollIntoViewIfNeeded();
    const {x,y}=await canvas.boundingBox();
    await page.mouse.move(x+15,y+30);
    await page.mouse.down();
    await page.mouse.move(x+90,y+64,{steps:10});
    await page.mouse.move(x+140,y+22,{steps:10});
    await page.mouse.up();
  };
  await sign();
  await test('submit-btn').click();
  // A change during submission also requires a fresh signature and no upload.
  await test('registration-quote-changed').waitFor();
  assert.match(await test('registration-fee-summary').innerText(),/€227/);
  assert.equal(await test('consent-financial').isChecked(),false);
  assert.equal(uploads,0);
  await test('consent-financial').check();
  await advance(5);
  await test('submit-btn').click();
  assert.equal(submissions,1,'An old signature cannot be reused');
  await sign();
  await test('submit-btn').click();
  await page.locator('[data-testid="registration-submit-error"]:focus').waitFor();
  assert.equal(submissions,2);
  await test('submit-btn').click();
  await test('registration-success').locator('h1:focus').waitFor();
  await test('retry-child-uploads').click();
  await test('documents-uploaded').waitFor();
  assert.equal(submissions,3,'Retrying a document must never resubmit the application');
  assert.equal(uploads,2);
}
