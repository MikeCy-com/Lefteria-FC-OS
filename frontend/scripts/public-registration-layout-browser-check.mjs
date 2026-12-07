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
    try{ready=(await fetch(origin+'/academy/registration',{signal:AbortSignal.timeout(7000)})).ok;}catch{}
    if(!ready){assert.equal(runtime.exitCode,null,output);await delay(400);}
  }
  assert.ok(ready,output);
  browser=await chromium.launch();
  for(const width of [390,1440]){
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
      await next.click();
      await page.waitForFunction(()=>document.activeElement?.matches('[data-testid="step-2"] h2'));
      await page.getByTestId('step-btn-1').click();
      await page.waitForFunction(()=>document.activeElement?.matches('[data-testid="step-1"] h2'));
      assert.equal(await first.inputValue(),'Synthetic');
      assert.equal(posts,0,'Step navigation has no submission or upload');
    } finally { await page.close(); }
  }
  console.log('Registration layout: four desktop fields per row, phone stacking, validation, focus and retained values passed.');
} finally {
  await browser?.close();
  runtime?.kill();
  await new Promise(resolve=>fixture.close(resolve));
}
