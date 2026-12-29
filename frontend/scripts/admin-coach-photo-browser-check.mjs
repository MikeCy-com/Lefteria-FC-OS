import assert from 'node:assert/strict';
import path from 'node:path';

// Synthetic manager, coach and image. No private API or real portraits are used.
export async function verifyCoachPhotoRefresh(browser,base,artifacts){
  assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
  const owner='lefteria_fc_academy';
  const group={id:'fixture-group',name:'U12',kind:'academy_group',active_players:0};
  const coach={id:'fixture-coach',name:'Δοκιμή',job_role:'Head Coach',group_ids:[group.id]};
  const sibling={...coach,id:'fixture-second',name:'Δεύτερος προπονητής'};
  const results=[];
  for(const viewport of [{width:1440,height:1000},{width:390,height:844}]){
    const context=await browser.newContext({viewport,locale:'el-GR',reducedMotion:'reduce',serviceWorkers:'block'});
    try{
      const page=await context.newPage();
      page.setDefaultTimeout(15000);
      const portrait=async color=>Buffer.from(await page.evaluate(fill=>{
        const canvas=document.createElement('canvas');
        canvas.width=80;canvas.height=100;
        const pen=canvas.getContext('2d');
        pen.fillStyle=fill;pen.fillRect(0,0,80,100);
        return canvas.toDataURL('image/jpeg').split(',')[1];
      },color),'base64');
      const jpeg=await portrait('#edbf42'),replacement=await portrait('#2565a4');
      const uploads=[];
      const errors=[],writes=[];
      let mode='saved',revision=1;
      page.on('pageerror',error=>errors.push(error.message));
      page.on('dialog',dialog=>dialog.accept());
      await page.route('**/*',async route=>{
        const req=route.request(),url=new URL(req.url());
        if(url.origin!==base){errors.push('external request');return route.abort();}
        if(!url.pathname.startsWith('/api/'))return route.continue();
        const send=(status,json)=>route.fulfill({status,json});
        if(url.pathname==='/api/admin/auth/setup')return send(200,{available:false});
        if(url.pathname==='/api/admin/auth/me'&&mode==='expired')return send(401,{});
        if(url.pathname==='/api/admin/auth/me')return send(200,{user:{
          id:'fixture-manager',username:'fixture',name:'Δοκιμή',role:'manager',permissions:['academy:write','academy:read'],
          organizations:[{id:owner,name:'Lefteria FC Academy'}]},expires_at:'2090-01-01T00:00:00Z'});
        if(url.pathname==='/api/admin/auth/profile/photo')return send(404,{});
        if(url.pathname==='/api/admin/football/audiences')return send(200,{organization_id:owner,ready:true,groups:[group]});
        if(url.pathname==='/api/admin/football/coaches')return send(200,{organization_id:owner,ready:true,
          offset:0,limit:20,total:2,coaches:[coach,sibling]});
        if(url.pathname==='/api/admin/football/coaches/'+sibling.id+'/photo'&&req.method()==='GET'&&url.searchParams.get('organization_id')===owner)
          return route.fulfill({status:200,headers:{'X-Photo-Revision':'1'},contentType:'image/jpeg',body:jpeg});
        if(url.pathname==='/api/admin/football/coaches/'+coach.id+'/photo'&&url.searchParams.get('organization_id')===owner){
          if(req.method()!=='GET'){
            writes.push([req.method(),req.headers()['if-match'],req.headers()['x-lefteria-admin']]);
            if(req.method()==='POST'){
              const form=await new Response(req.postDataBuffer(),{headers:req.headers()}).formData();
              uploads.push(Buffer.from(await form.get('file').arrayBuffer()));
            }
            if(mode==='conflict')return send(409,{});
            if(mode==='unavailable')return send(503,{});
            mode=req.method()==='POST'?'saved':'empty';
            return send(200,{organization_id:owner,staff_id:coach.id,revision:++revision,has_photo:mode==='saved'});
          }
          if(mode==='expired')return send(401,{});
          if(mode==='denied')return send(403,{});
          const headers={'X-Photo-Revision':String(revision)};
          if(mode==='empty')return route.fulfill({status:404,headers});
          if(mode==='missing-revision')return send(404,{});
          return route.fulfill({status:200,headers,contentType:mode==='wrong-type'?'text/plain':'image/jpeg',
            body:mode==='broken'?Buffer.from('bad jpeg'):jpeg});
        }
        errors.push(req.method()+' '+url.pathname);return send(503,{});
      });
      await page.goto(base+'/admin/staff',{waitUntil:'domcontentloaded',timeout:60000});
      const panels=page.getByTestId('admin-academy-coach-private-photo');
      const panel=panels.first();
      const button=name=>panel.getByRole('button',{name,exact:true});
      const refresh=button('Ανανέωση φωτογραφίας'),remove=button('Αφαίρεση φωτογραφίας');
      const input=panel.locator('input[type=file]');
      const photo=panel.getByAltText('Ιδιωτική φωτογραφία προπονητή');
      async function assertLocked(){
        await panel.getByRole('alert').waitFor();
        assert.equal(await photo.count(),0,'old private preview must be cleared');
        assert.equal(await remove.count(),0,'deletion must require a verified photo');
        assert.equal(await input.isEnabled(),false,'upload must require a verified revision');
      }
      await button('Φωτογραφία προπονητή').click();
      await photo.waitFor();
      mode='wrong-type';revision=2;
      await refresh.click();
      await assertLocked();
      mode='broken';await refresh.click();await assertLocked();
      mode='missing-revision';await refresh.click();await assertLocked();
      mode='saved';await refresh.click();await photo.waitFor();
      mode='conflict';await remove.click();await assertLocked();
      mode='empty';revision=3;await refresh.click();
      await panel.getByText('Δεν υπάρχει αποθηκευμένη φωτογραφία.').waitFor();
      mode='unavailable';
      await input.setInputFiles({name:'fixture.jpg',mimeType:'image/jpeg',buffer:jpeg});
      await button('Μεταφόρτωση εικόνας').click();
      await panel.getByRole('alert').waitFor();
      assert.equal(await input.isDisabled(),true);
      await button('Ακύρωση επιλογής').click();
      assert.equal(await input.isEnabled(),true);
      assert.equal(await button('Επανάληψη μεταφόρτωσης').count(),0);
      await input.setInputFiles({name:'replacement.jpg',mimeType:'image/jpeg',buffer:replacement});
      await button('Μεταφόρτωση εικόνας').click();
      await panel.getByRole('alert').waitFor();
      assert.equal(await input.isDisabled(),true);
      mode='empty';await refresh.click();
      await panel.getByText('Δεν υπάρχει αποθηκευμένη φωτογραφία.').waitFor();
      await button('Επανάληψη μεταφόρτωσης').click();
      await photo.waitFor();
      await panel.getByText('Η ιδιωτική φωτογραφία προπονητή αποθηκεύτηκε.').waitFor();
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+2));
      if(artifacts)await panel.screenshot({path:path.join(artifacts,'coach-portrait-'+viewport.width+'.png')});
      await remove.click();
      await panel.getByText('Η φωτογραφία αφαιρέθηκε.').waitFor();
      mode='saved';revision=6;await refresh.click();await photo.waitFor();
      const recheck=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/admin/auth/me'&&r.status()===200);
      mode='denied';await refresh.click();await recheck;await assertLocked();
      mode='saved';
      await refresh.click();await photo.waitFor();
      const other=panels.nth(1);
      await other.getByRole('button',{name:'Φωτογραφία προπονητή',exact:true}).click();
      await other.getByAltText('Ιδιωτική φωτογραφία προπονητή').waitFor();
      const portraits=page.getByAltText('Ιδιωτική φωτογραφία προπονητή');
      assert.equal(await portraits.count(),2);
      mode='expired';await refresh.click();
      await page.waitForURL(url=>url.pathname==='/admin/login');
      await page.getByTestId('admin-login-page').waitFor();
      assert.equal(await portraits.count(),0,'session expiry must remove every private image');
      assert.equal(await panels.count(),0,'session expiry must unmount all coach panels');
      assert.equal(await page.getByTestId('admin-coaches-list').count(),0);
      assert.deepEqual(uploads,[jpeg,replacement,replacement]);
      assert.deepEqual(writes,[['DELETE','"2"','1'],['POST','"3"','1'],['POST','"3"','1'],['POST','"3"','1'],['DELETE','"4"','1']]);
      assert.deepEqual(errors,[]);
      results.push({width:viewport.width,writes:writes.length});
    }finally{await context.close();}
  }
  return results;
}
