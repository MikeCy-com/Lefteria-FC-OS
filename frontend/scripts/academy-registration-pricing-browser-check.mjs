import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {once} from 'node:events';
import {createServer} from 'node:http';
import {fileURLToPath} from 'node:url';
import {setTimeout as delay} from 'node:timers/promises';
import {chromium} from 'playwright';

// Synthetic identities and fee data. All browser API calls terminate in Chromium.
const reserve=createServer();
reserve.listen(0,'127.0.0.1');
await once(reserve,'listening');
const port=reserve.address().port;
await new Promise(resolve=>reserve.close(resolve));
const origin='http://127.0.0.1:'+port;
const app=spawn(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',String(port),'--strictPort'],{
  cwd:fileURLToPath(new URL('../',import.meta.url)),
  env:{...process.env,INTERNAL_API_ORIGIN:'http://127.0.0.1:1'},stdio:'ignore'
});
let browser;
const academy='lefteria_fc_academy';
function prices(version,fee) {
  return {version,quotes:[60,100,150,200,250].map((monthly_eur,index)=>({
    players:index+1,version:version+'-'+index,monthly_eur,registration_fee_eur:fee,
    kit_fee_eur:140,printing_fee_eur:10,initial_total_eur:monthly_eur+(fee+150)*(index+1)
  }))};
}
try {
  const started=Date.now();
  while(true){
    try{if((await fetch(origin+'/admin/academy-office',{signal:AbortSignal.timeout(6000)})).ok)break;}catch{}
    assert.ok(Date.now()-started<90000&&app.exitCode===null,'Local admin route did not start');
    await delay(350);
  }
  browser=await chromium.launch();
  for(const [role,owner,width] of [['manager',academy,390],['super_admin','lefteria_fc',1440],['super_admin',academy,390],['super_admin',academy,1440]]){
    const page=await browser.newPage({viewport:{width,height:900}});
    const enabled=role==='super_admin'&&owner===academy;
    let reads=0;
    const writes=[];
    await page.route('**/*',route=>{
      const req=route.request(),url=new URL(req.url());
      if(url.origin!==origin)return route.abort();
      if(!url.pathname.startsWith('/api/'))return route.continue();
      if(url.pathname==='/api/admin/auth/me')return route.fulfill({json:{
        expires_at:new Date(Date.now()+3600000).toISOString(),user:{id:'fixture',username:'fixture',name:'Fixture',role,
          permissions:role==='manager'?['academy:*']:['*:*'],organizations:[{id:owner,name:'Fixture'}]}
      }});
      if(url.pathname==='/api/admin/football/territories')return route.fulfill({json:{organization_id:academy,cities:[],locations:[],groups:[]}});
      if(url.pathname==='/api/admin/academy/office/registrations')return route.fulfill({json:[]});
      if(url.pathname!=='/api/admin/academy/registration-pricing')return route.fulfill({status:403,json:{}});
      if(req.method()==='GET')return route.fulfill({json:++reads===1?prices('db-1',20):prices('db-3',22)});
      assert.equal(req.method(),'POST');
      assert.equal(req.headers()['x-lefteria-admin'],'1');
      writes.push(req.postDataJSON());
      if(writes.length===1)return route.fulfill({status:503,json:{}});
      if(writes.length===2)return route.fulfill({json:prices('db-2',0)});
      return route.fulfill({status:409,json:{}});
    });
    try {
      await page.goto(origin+'/admin/academy-office',{waitUntil:'networkidle'});
      const panel=page.getByTestId('academy-registration-pricing');
      if(!enabled){
        await page.locator('.admin-repeat-title, [role=alert]').first().waitFor({state:'attached'});
        assert.equal(await panel.count(),0);assert.equal(reads,0);assert.equal(writes.length,0);
        continue;
      }
      await panel.getByRole('button').click();
      const fees=panel.getByRole('spinbutton');
      await fees.first().waitFor();
      assert.equal(await fees.count(),8);
      assert.equal(await fees.nth(5).inputValue(),'20');
      assert.equal(await panel.evaluate(el=>el.scrollWidth<=el.clientWidth),true);
      const publish=panel.getByRole('button',{name:'Δημοσίευση τιμών'});
      await fees.nth(5).fill('0');
      assert.ok(await publish.isDisabled());
      await panel.getByRole('checkbox').check();
      await publish.click();
      await panel.getByRole('alert').waitFor();
      await publish.click();
      await panel.getByText(/Η δημοσίευση επιβεβαιώθηκε/).waitFor();
      assert.deepEqual(writes[1],writes[0]);
      assert.equal(writes[0].expected_version,'db-1');
      assert.equal(writes[0].confirm_exception,true);
      assert.equal(writes[0].registration,0);
      await fees.nth(5).fill('21');
      await panel.getByRole('checkbox').check();
      await publish.click();
      await panel.getByText(/Οι τιμές άλλαξαν/).waitFor();
      assert.equal(writes[2].expected_version,'db-2');
      assert.notEqual(writes[2].request_id,writes[1].request_id);
      assert.ok(await publish.isDisabled());
      await panel.getByRole('button',{name:'Φόρτωση τρεχουσών τιμών'}).click();
      await page.waitForFunction(()=>document.querySelectorAll('[data-testid=academy-registration-pricing] input[type=number]')[5].value==='22');
    } finally {await page.close();}
  }
  console.log('PASS Academy-only pricing controls, confirmation, identical retry and conflict recovery on mobile and desktop.');
} finally {await browser?.close();app.kill();}
