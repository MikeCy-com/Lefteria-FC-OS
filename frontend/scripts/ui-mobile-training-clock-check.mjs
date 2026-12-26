import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';

export async function verifyCoachTrainingClock(browser, origin, viewports, results, failures) {
  const videoBytes=await readFile(new URL('./fixtures/synthetic-reel-playback.webm',import.meta.url));
  for (const viewport of viewports) {
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR'});
    try {
      const token='synthetic-training-watch', id='os-training-42000000-0000-4000-8000-000000000001';
      const endpoint='/api/mobile/calendar/training/'+id, identity='11111111-1111-4111-8111-111111111111';
      const today=new Intl.DateTimeFormat('en-CA',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date());
      const steps=[{kind:'drill',title:'Πάσες',duration_seconds:1200},{kind:'recovery',title:'Αποκατάσταση',duration_seconds:600}];
      const state={status:'ready',step:0,version:10002,elapsed_seconds:0,steps};
      const actions=[],errors=[];
      let paired=false,cancelled=false;
      const writes=[];
      const finish = Promise.withResolvers();
      await context.addInitScript(t=>{
        localStorage.setItem('mobile_token',t);
        const revoke=URL.revokeObjectURL.bind(URL);
        window.analysisRevokedUrls=[];
        URL.revokeObjectURL=url=>{window.analysisRevokedUrls.push(url);revoke(url);};
      },token);
      await context.route('**/api/mobile/**',async route=>{
        const request=route.request(),path=new URL(request.url()).pathname;
        assert.equal(request.headers().authorization,'Bearer '+token);
        if(request.method()!=='GET')writes.push(path);
        if(path==='/api/mobile/auth/me')return route.fulfill({json:{id:identity,phone:'+35799123456',role:'coach',name:'Synthetic coach',
          platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-01-01T00:00:00Z',available_roles:['coach'],
          current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:['test-group'],linked_player_ids:[]}});
        if(path===endpoint)return route.fulfill({json:{identity_id:identity,role:'coach',time_zone:'Asia/Nicosia',
          organization_id:'lefteria_fc_academy',selected_player_id:null,players:[],item:{kind:'training',event_type:'training',id,title:'Προπόνηση δοκιμής',
          date:today,end_date:today,start_time:'16:00',status:'scheduled',is_cancelled:cancelled,responses:[],organization_id:'lefteria_fc_academy'}}});
        if(path===endpoint+'/training-watch'){
          const command=request.postDataJSON();
          if(command.action==='pair'){assert.equal(command.code,'abcdef'.repeat(4));paired=true;}
          if(command.action==='revoke')paired=false;
          return route.fulfill({json:{paired,expires_at:paired?'2099-01-01T00:00:00Z':null}});
        }
        if(path===endpoint+'/training-clock'){
          const command=request.postDataJSON();
          if(command.action!=='read'){
            assert.equal(command.version,state.version);
            actions.push(command.action);state.version++;
            if(command.action==='start'||command.action==='resume')state.status='running';
            else if(command.action==='pause')state.status='paused';
            else if(command.action==='next'&&state.status==='break'){state.step++;state.elapsed_seconds=0;state.status='running';}
            else if(command.action==='finish'){
              await finish.promise;
              state.status='finished';
            }
          }
          return route.fulfill({json:state});
        }
        return route.fulfill({status:503,json:{}});
      });
      const page=await context.newPage();
      page.setDefaultTimeout(12000);page.on('pageerror',e=>errors.push(e.message));
      await page.goto(origin+'/app/training/'+id);
      const component=page.getByTestId('coach-training-clock');
      await component.locator('summary').click();
      await component.getByText('1/2 · Πάσες').waitFor();
      const plan = component.getByRole('button',{name:/^Πλάνο/});
      await plan.click();
      const stepsList = component.getByRole('list',{name:'Πλάνο προπόνησης'});
      assert.equal(await stepsList.getByRole('listitem').count(),2);
      assert.match(await stepsList.locator('[aria-current="step"]').innerText(),/Πάσες/);
      await plan.click();
      await component.getByRole('button',{name:'Ρολόι προπονητή'}).click();
      await component.getByLabel('Κωδικός από το ρολόι').fill('abcd efab cdef abcd efab cdef');
      await component.getByRole('button',{name:'Σύνδεση με την προπόνηση',exact:true}).click();
      await component.getByRole('button',{name:'Αποσύνδεση ρολογιού'}).waitFor();
      assert.equal(paired,true);
      await component.getByRole('button',{name:'Έναρξη προπόνησης'}).click();
      await component.getByRole('button',{name:'Παύση',exact:true}).click();
      await component.getByText('Σε παύση',{exact:true}).waitFor();
      await component.getByRole('button',{name:'Συνέχεια',exact:true}).click();
      await component.getByRole('button',{name:'Παύση',exact:true}).waitFor();
      state.status='break';state.version++;state.elapsed_seconds=1200;
      await component.getByText('Ώρα για διάλειμμα',{exact:true}).waitFor();
      await component.getByRole('button',{name:'Έναρξη επόμενης άσκησης'}).click();
      await component.getByText('2/2 · Αποκατάσταση').waitFor();
      await component.getByRole('button',{name:'Λήξη προπόνησης',exact:true}).click();
      const cancel = component.getByRole('button',{name:'Ακύρωση'});
      await cancel.waitFor();
      assert.ok(await cancel.evaluate(button => button === document.activeElement));
      await cancel.click();
      assert.ok(!actions.includes('finish'));
      await component.getByRole('button',{name:'Λήξη προπόνησης',exact:true}).click();
      try {
        await component.getByRole('button',{name:'Επιβεβαίωση λήξης'}).click();
        await component.getByRole('button',{name:'Ολοκλήρωση…'}).waitFor();
        assert.ok(await cancel.isDisabled(), 'The finish command cannot be cancelled after submission');
      } finally { finish.resolve(); }
      await component.getByText('Η προπόνηση ολοκληρώθηκε.').waitFor();
      assert.deepEqual(actions,['start','pause','resume','next','finish']);
      const open=page.getByTestId('mobile-training-analysis-open');
      await open.click();
      const studio=page.getByTestId('match-analysis-studio');
      await studio.waitFor();assert.equal(await studio.getAttribute('data-context-kind'),'training');
      assert.match(await studio.getByTestId('analysis-training-context').textContent(),/Προπόνηση δοκιμής/);
      assert.equal(await studio.getByTestId('analysis-video-input').count(),0);
      // The clock may perform its existing read-only POST polling; no new
      // endpoint or training mutation may be caused by local analysis.
      const writesBefore=writes.filter(p=>p!==endpoint+'/training-clock').length;
      await studio.getByRole('checkbox',{name:/Επιβεβαιώνω/}).check();
      await studio.getByTestId('analysis-video-input').setInputFiles({name:'synthetic.webm',mimeType:'video/webm',buffer:videoBytes});
      await page.waitForFunction(()=>{const v=document.querySelector('[data-testid="analysis-video"]');return v?.readyState>=2&&Number.isFinite(v.duration)&&v.duration>0;});
      await studio.getByRole('button',{name:'3 Πάσα',exact:true}).click();
      assert.equal(await studio.getByTestId('analysis-event-list').getByRole('button').count(),1);
      await studio.getByRole('button',{name:'Κλείσιμο & εκκαθάριση',exact:true}).click();
      await studio.waitFor({state:'detached'});
      await open.click();await studio.waitFor();
      assert.equal(await studio.getByTestId('analysis-video').count(),0,'reopen starts with no prior file or tags');
      assert.equal(writes.filter(p=>p!==endpoint+'/training-clock').length,writesBefore);
      assert.deepEqual(actions,['start','pause','resume','next','finish']);
      assert.equal(await studio.getByRole('checkbox',{name:/Επιβεβαιώνω/}).isChecked(),false);
      await studio.getByRole('checkbox',{name:/Επιβεβαιώνω/}).check();
      await studio.getByTestId('analysis-video-input').setInputFiles({name:'synthetic.webm',mimeType:'video/webm',buffer:videoBytes});
      await page.waitForFunction(()=>{const v=document.querySelector('[data-testid="analysis-video"]');return v?.readyState>=2&&Number.isFinite(v.duration)&&v.duration>0;});
      await studio.getByRole('button',{name:'3 Πάσα',exact:true}).click();
      const previousUrl=await studio.getByTestId('analysis-video').evaluate(v=>v.currentSrc);
      assert.ok(previousUrl.startsWith('blob:'));
      cancelled=true;
      const refresh=page.getByTestId('mobile-training-analysis-refresh');
      await refresh.click();
      await page.getByText('Ακυρώθηκε',{exact:true}).waitFor();
      assert.equal(await open.count(),0,'cancelled training must not offer analysis');
      await studio.waitFor({state:'detached'});
      await page.waitForFunction(url=>window.analysisRevokedUrls.includes(url),previousUrl);
      cancelled=false;await refresh.click();await open.waitFor();
      await open.click();await studio.waitFor();
      assert.equal(await studio.getByRole('checkbox',{name:/Επιβεβαιώνω/}).isChecked(),false);
      assert.equal(await studio.getByTestId('analysis-video-input').count(),0);
      assert.equal(await studio.getByTestId('analysis-event-list').count(),0);
      assert.equal(writes.filter(p=>p!==endpoint+'/training-clock').length,writesBefore);
      assert.deepEqual(errors,[]);
      assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=window.innerWidth));
      results.push({name:'coach-training-clock',viewport:viewport.name,actions,trainingVideoContext:true,cancelledAnalysisDenied:true});
    } catch(error){failures.push('Training clock '+viewport.name+': '+(error.stack||error.message));}
    finally {await context.close();}
  }
}
