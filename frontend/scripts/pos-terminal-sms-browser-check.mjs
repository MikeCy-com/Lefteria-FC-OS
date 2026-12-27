import assert from 'node:assert/strict';
import path from 'node:path';

// Exercise the standalone terminal with synthetic responses only, including
// the opt-in login challenge. No SMS provider or register is contacted.
export async function verifyPosTerminalSms(browser,base,artifacts){
  assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
  const results=[];
  for(const viewport of [{width:1440,height:900},{width:390,height:844}]){
    const context=await browser.newContext({viewport,locale:'el-GR',serviceWorkers:'block',reducedMotion:'reduce'});
    try{
      const page=await context.newPage();
      page.setDefaultTimeout(10000);
      const errors=[],requests=[];
      let role='cashier',issued=0,registers=0;
      const owner='lefteria_fc';
      page.on('pageerror',error=>errors.push(error.message));
      page.on('requestfailed',request=>{
        // Chromium can report the body of an intercepted 204 as aborted.
        // Verify the exact logout status and returned login form below.
        if(request.url()===base+'/api/admin/auth/logout'&&request.failure()?.errorText==='net::ERR_ABORTED')return;
        errors.push([request.url(),request.failure()?.errorText]);
      });
      page.on('console',message=>{
        if(message.type()==='error'&&!/Failed to load resource.*(?:401|403)/.test(message.text()))errors.push(message.text());
      });
      await page.route('**/*',async route=>{
        const request=route.request(),url=new URL(request.url());
        if(url.origin!==base)return route.abort();
        if(!url.pathname.startsWith('/api/'))return route.continue();
        const send=(status,json)=>{
          requests.push([request.method(),url.pathname,status]);
          return route.fulfill(json?{status,json}:{status,body:'',headers:{'content-length':'0'}});
        };
        const auth='/api/admin/auth/';
        if(url.pathname===auth+'me')return send(401,{code:'not_authenticated'});
        if(url.pathname==='/api/admin/pos/cashier/registers'&&url.searchParams.get('organization_id')===owner){
          registers++;
          return send(200,{organization_id:owner,total:0,registers:[]});
        }
        if(request.method()==='POST'&&request.headers()['x-lefteria-admin']==='1'){
          if(url.pathname===auth+'login')return send(403,{code:'admin_sms_required'});
          if(url.pathname===auth+'sms/login')return send(202,{challenge_token:String(++issued).repeat(43)});
          if(url.pathname===auth+'sms/verify'){
            const body=request.postDataJSON();
            if(body.challenge_token!==String(issued).repeat(43))errors.push('stale challenge');
            if(body.code!=='012345')return send(401,{code:'admin_sms_invalid'});
            return send(200,{user:{id:'fixture',username:'fixture',name:'Δοκιμή',role,permissions:[],
              organizations:[{id:owner,name:'Λευτεριά'}]},expires_at:'2090-01-01T00:00:00Z'});
          }
          if(url.pathname===auth+'logout')return send(204);
        }
        errors.push(request.method()+' '+url.pathname);
        return send(500,{});
      });
      await page.goto(base+'/admin/pos/terminal',{waitUntil:'domcontentloaded',timeout:60000});
      const terminal=page.getByTestId('pos-standalone-terminal');
      const login=terminal.getByTestId('pos-cashier-login');
      const otp=terminal.locator('input[autocomplete=one-time-code]');
      const submit=terminal.locator('button[type=submit]');
      const shifts=terminal.getByTestId('admin-pos-cashier-shifts');
      async function begin(){
        await login.locator('input[name=username]').fill('fixture');
        await login.locator('input[name=password]').fill('fixture password');
        await submit.click();
        await otp.waitFor();
        assert.equal(await shifts.count(),0);
        assert.equal(await terminal.getByTestId('pos-install-controls').count(),1);
      }
      await begin();
      await otp.fill('01234');
      assert.equal(await submit.isEnabled(),false);
      await terminal.getByRole('button',{name:'Επιστροφή στη σύνδεση'}).click();
      assert.equal(await login.locator('input[name=password]').inputValue(),'');
      await begin();
      assert.equal(await otp.inputValue(),'');
      await otp.fill('000000');await submit.click();
      await terminal.getByRole('alert').filter({hasText:'λανθασμένος'}).waitFor();
      assert.equal(await otp.inputValue(),'');
      assert.equal(registers,0);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2));
      if(artifacts)await page.screenshot({path:path.join(artifacts,'pos-terminal-sms-'+viewport.width+'.png')});
      await otp.fill('012345');await submit.click();
      await shifts.getByText('Δεν υπάρχει ενεργό ταμείο',{exact:false}).waitFor();
      const logout=page.waitForResponse(base+'/api/admin/auth/logout');
      await terminal.getByRole('button',{name:'Αποσύνδεση'}).click();
      assert.equal((await logout).status(),204);
      await login.locator('input[name=password]').waitFor();
      assert.equal(registers,1);
      role='manager';
      await begin();
      await otp.fill('012345');await submit.click();
      await terminal.getByRole('alert').filter({hasText:'λογαριασμό ταμία'}).waitFor();
      assert.equal(await shifts.count(),0);
      assert.equal(registers,1);
      assert.deepEqual(errors,[]);
      results.push({width:viewport.width,requests});
    }finally{await context.close();}
  }
  return results;
}
