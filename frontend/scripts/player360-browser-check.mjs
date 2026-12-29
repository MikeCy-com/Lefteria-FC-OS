import assert from 'node:assert/strict';
import path from 'node:path';
import {verifyPlayerEvaluationDraft} from './player360-evaluation-browser-check.mjs';

export async function verifyPlayer360Navigation(browser,base,artifacts) {
  const owner='lefteria_fc_academy', club='lefteria_fc', id='qa-player';
  const group='11111111-1111-4111-8111-111111111119';
  const unrelated='11111111-1111-4111-8111-111111111129';
  const unlisted='11111111-1111-4111-8111-111111111139';
  const player={id,name:'Synthetic QA Player',team_id:null,academy_group_ids:[group,unlisted]};
  const directory='/admin/groups?organization_id='+owner+'&view=players';
  const direct='&player_id='+id;
  const results=[];
  for(const [width,height] of [[390,844],[1440,900]]) {
    const context=await browser.newContext({viewport:{width,height},reducedMotion:'reduce'});
    let finish;
    try {
      const page=await context.newPage();
      const session={user:{id:group,username:'qa',name:'Synthetic QA',role:'super_admin',permissions:['*:*'],
        organizations:[{id:owner,name:'Synthetic Academy'},{id:club,name:'Synthetic First Team'}]},expires_at:'2090-01-01T00:00:00Z'};
      const profile={organization_id:owner,player_id:id,official_name:player.name,academy_group_ids:player.academy_group_ids,
        official_number:12,official_position:'Forward',biography:'Fixture biography',preferred_position:'',
        preferred_number:null,has_portrait:false,revision:0,updated_at:null};
      const errors=[], prompts=[];
      const rosterSearchRequests=[];
      let accept=false, started, status=200, privateReads=0,historyReads=0;
      let recordedMark='present',attendanceVersion=4,attendanceWriteStatus=200,attendancePosts=0,registerReads=0;
      let attendanceScopeDenied=false,attendanceListReads=0,attendanceWriteGate=null;
      let historyReadGate=null,registerReadGate=null,historyLateDone=null,registerLateDone=null;
      let historyParked=null,registerParked=null;
      const visibility=hidden=>page.evaluate(value=>{
        Object.defineProperty(document,'hidden',{configurable:true,value});
        document.dispatchEvent(new Event('visibilitychange'));
      },hidden);
      const pageLifecycle=type=>page.evaluate(value=>window.dispatchEvent(new Event(value)),type);
      const trainingDay=end=>new Date(Date.parse(end+'T00:00:00Z')-86400000).toISOString().slice(0,10);
      let registerDay;
      page.setDefaultTimeout(12000);
      page.on('pageerror',error=>errors.push(error.stack??error.message));
      page.on('dialog',dialog=>{
        prompts.push(dialog.type());
        return accept?dialog.accept():dialog.dismiss();
      });
      await page.route('**/api/admin/**',async route=>{
        const request=route.request(), url=new URL(request.url());
        const scope=url.searchParams.get('organization_id');
        const send=(code,payload)=>route.fulfill({status:code,json:payload});
        switch(url.pathname) {
          case '/api/admin/auth/me':
            return status===401?send(401,{}):send(200,status===403?
              {...session,user:{...session.user,role:'editor',permissions:['news:read']}}:session);
          case '/api/admin/football/audiences':
            return send(200,{organization_id:scope,ready:true,unassigned_players:0,groups:scope===owner?[group,unrelated].map(
              (key,index)=>({id:key,name:'Synthetic Group '+index,kind:'academy_group',active_players:index?0:1})):[]});
          case '/api/admin/football/players':
          case '/api/admin/football/group-players':
            return send(200,{organization_id:scope,ready:true,offset:0,limit:20,total:scope===owner?1:0,players:scope===owner?[player]:[],
              ...(url.searchParams.has('group_id')?{group_id:url.searchParams.get('group_id')}: {})});
          case '/api/admin/football/players/search': {
            assert.equal(request.method(),'POST');
            const body=request.postDataJSON();rosterSearchRequests.push(body);
            assert.equal(body.organizationId,owner);assert.equal(body.search,'QA');assert.equal(body.filterGroupId,group);
            assert.equal(request.headers()['x-lefteria-admin'],'1');
            return send(200,{organization_id:owner,ready:true,offset:body.offset,limit:20,total:21,players:[player]});
          }
          case '/api/admin/academy/training/players/'+id+'/history': {
            assert.equal(request.method(),'GET');
            assert.equal(scope,owner);historyReads++;
            const from=url.searchParams.get('start'),to=url.searchParams.get('end');
            const payload={organization_id:owner,player_id:id,from,to,rows:[
              ...(attendanceScopeDenied?[]:[{event_id:'ci-history',day:trainingDay(to),title:'Synthetic training register',attendance:recordedMark,attendance_source:'os_manager',rsvp:'going'}]),
              {event_id:'ci-rsvp',day:trainingDay(to),title:'Synthetic RSVP only',attendance:null,attendance_source:'not_recorded',rsvp:'going'}
            ]};
            if(historyReadGate){
              const gate=historyReadGate;historyReadGate=null;
              historyParked?.();historyParked=null;
              try {await gate;return await send(200,payload);}
              catch {return;}
              finally {historyLateDone?.();historyLateDone=null;}
            }
            return send(200,payload);
          }
          case '/api/admin/academy/training': {
            assert.equal(request.method(),'GET');
            assert.equal(scope,owner);
            assert.equal(url.searchParams.get('group_id'),group);
            attendanceListReads++;
            if(attendanceScopeDenied)return send(403,{});
            registerDay=trainingDay(url.searchParams.get('end'));
            return send(200,{organization_id:owner,group_id:group,from:url.searchParams.get('start'),
              to:url.searchParams.get('end'),total:2,sessions:[{id:'ci-history',day:registerDay,
                title:'Synthetic training register',is_cancelled:false,is_archived:false},
                {id:'ci-history-secondary',day:registerDay,title:'Synthetic second training',
                  is_cancelled:false,is_archived:false}]});
          }
          case '/api/admin/academy/training/ci-history/attendance': {
            assert.equal(scope,owner);
            if(request.method()==='POST'){
              attendancePosts++;
              const mark=request.postDataJSON();
              assert.equal(mark.player_id,id);
              assert.equal(mark.expected_version,attendanceVersion);
              assert.ok(['present','absent'].includes(mark.status));
              if(attendanceWriteStatus===422)return send(422,{});
              if(attendanceWriteStatus===403){attendanceScopeDenied=true;return send(403,{});}
              if(attendanceWriteGate)await attendanceWriteGate;
              // A 409 represents another writer's committed mark. A 503 may
              // represent a committed write whose response could not be verified.
              recordedMark=mark.status;attendanceVersion++;
              if(attendanceWriteStatus!==200)return send(attendanceWriteStatus,{});
              return send(200,{event_id:'ci-history',player_id:id,status:recordedMark,
                version:attendanceVersion,changed:true});
            }
            assert.equal(request.method(),'GET');registerReads++;
            if(attendanceScopeDenied)return send(403,{});
            const payload={organization_id:owner,event_id:'ci-history',day:registerDay,
              title:'Synthetic training register',is_cancelled:false,is_archived:false,writable:true,total:1,
              players:[{player_id:id,name:player.name,rsvp:'going',historical_attendance:'present',
                attendance:recordedMark,attendance_source:'os_manager',version:attendanceVersion}]};
            if(registerReadGate){
              const gate=registerReadGate;registerReadGate=null;
              registerParked?.();registerParked=null;
              try {await gate;return await send(200,payload);}
              catch {return;}
              finally {registerLateDone?.();registerLateDone=null;}
            }
            return send(200,payload);
          }
          case '/api/admin/academy/training/ci-history-secondary/attendance': {
            assert.equal(request.method(),'GET');assert.equal(scope,owner);registerReads++;
            if(attendanceScopeDenied)return send(403,{});
            return send(200,{organization_id:owner,event_id:'ci-history-secondary',day:registerDay,
              title:'Synthetic second training',is_cancelled:false,is_archived:false,writable:true,total:1,
              players:[{player_id:id,name:player.name,rsvp:'going',historical_attendance:'absent',
                attendance:'absent',attendance_source:'os_manager',version:1}]});
          }
          case '/api/admin/football/players/'+id+'/private-profile':
            if(request.method()==='PUT'){
              const data=request.postDataJSON();
              await new Promise(resolve=>{finish=resolve;started();});
              if(status!==200)return send(status,{});
              profile.biography=data.biography;profile.revision++;
              return send(200,{organization_id:owner,player_id:id,revision:profile.revision,updated:true});
            }
            privateReads++;return send(200,profile);
          default:return send(503,{code:'isolated_backend_unavailable'});
        }
      });
      const back=page.getByTestId('admin-player360-return');
      const open=path=>page.goto(base+path,{waitUntil:'domcontentloaded'});
      const workspace=page.getByTestId('admin-player-360-workspace');
      const assertFocused=async label=>{
        await page.getByTestId('admin-unified-crm-tabs').waitFor({state:'hidden'});
        assert.equal(await page.locator('.admin-directory-header').count(),0,label+': no outer CRM heading');
        assert.equal(await page.getByTestId('admin-directory-teams').count(),0,label+': no directory switch');
        assert.equal(await page.getByTestId('admin-directory-players').count(),0,label+': no duplicate player directory tab');
        assert.equal(await page.getByTestId('admin-groups-organization').count(),0,label+': no organization picker');
        assert.equal(await page.getByText('Πίσω στους παίκτες',{exact:true}).count(),1,label+': exactly one return control');
        assert.equal(await back.isVisible(),true);
        const layout=await workspace.evaluate(element=>{
          const nav=element.querySelector('[data-testid="admin-player-context-navigation"]');
          const content=element.querySelector('[data-testid="admin-player360-section-content"]');
          const nr=nav.getBoundingClientRect(),cr=content.getBoundingClientRect();
          const tops=[...nav.querySelectorAll('button')].map(button=>button.getBoundingClientRect().top);
          const labelled=document.getElementById(element.closest('[data-testid="admin-private-player-directory"]').getAttribute('aria-labelledby'));
          return {rowSpread:Math.max(...tops)-Math.min(...tops),navBottom:nr.bottom,contentTop:cr.top,
            leftGap:Math.abs(nr.left-cr.left),rightGap:Math.abs(nr.right-cr.right),hasName:!!labelled?.textContent?.trim(),
            overflow:document.documentElement.scrollWidth>document.documentElement.clientWidth+2,
            scrollable:nav.scrollWidth>nav.clientWidth&&['auto','scroll'].includes(getComputedStyle(nav).overflowX)};
        });
        assert.ok(layout.hasName,label+': focused region has a valid accessible heading');
        assert.ok(layout.rowSpread<=1.5,label+': sections remain in a single horizontal row');
        assert.ok(layout.navBottom<=layout.contentTop+1,label+': player menu sits above content');
        assert.ok(layout.leftGap<=2&&layout.rightGap<=2,label+': content uses the full workspace width');
        assert.equal(layout.overflow,false,label+': no page overflow');
        if(width===390)assert.equal(layout.scrollable,true,label+': phone can scroll through player sections');
      };
      for(const groupId of [group,unrelated,unlisted,'malformed+group']){
        await open(directory+direct+'&group_id='+encodeURIComponent(groupId));
        try { await back.waitFor({state:'visible'}); }
        catch(error) {
          throw new Error(`Player 360 direct route ${width}px, group ${groupId}: ${page.url()}; ${(await page.locator('body').innerText()).slice(0,1200)}; ${errors.join(' | ')}`,{cause:error});
        }
        await assertFocused('direct Player 360');
        const destination=new URL(await back.getAttribute('href'),base);
        assert.equal(destination.searchParams.get('organization_id'),owner);
        assert.equal(destination.searchParams.get('player_id'),null);
        assert.equal(destination.searchParams.get('group_id'),groupId===group?group:null);
        assert.equal(destination.searchParams.get(groupId===group?'tab':'view'),'players');
        await back.click();
        if(groupId===group) {
          await page.getByTestId('admin-group-players-link').waitFor({state:'visible'});
        } else {
          await page.getByTestId('admin-players-list').waitFor({state:'visible'});
        }
        await workspace.waitFor({state:'hidden'});
      }

      await open(directory+direct);
      await workspace.waitFor({state:'visible'});
      await assertFocused('direct profile');
      const sectionMenu=workspace.getByTestId('admin-player-context-navigation');
      const sectionButtons=sectionMenu.getByRole('button');
      await page.evaluate(()=>document.fonts.ready);
      await sectionButtons.first().focus();
      for(let index=1;index<await sectionButtons.count();index++)await page.keyboard.press('Tab');
      assert.equal(await sectionButtons.last().evaluate(button=>button===document.activeElement),true,
        'Keyboard can reach the last player section');
      try { await page.waitForFunction(()=>{
        const nav=document.querySelector('[data-testid="admin-player-context-navigation"]');
        const button=nav?.querySelector('button:last-child');
        if(!button||button!==document.activeElement)return false;
        const bounds=button.getBoundingClientRect(),menu=nav.getBoundingClientRect();
        return bounds.left>=menu.left-1&&bounds.right<=menu.right+1;
      },null,{timeout:5000,polling:'raf'}); }
      catch(error) {
        const detail=await sectionButtons.last().evaluate(button=>{
          const nav=button.parentElement;
          return {button:button.getBoundingClientRect().toJSON(),menu:nav.getBoundingClientRect().toJSON(),
            active:document.activeElement?.textContent,lastChild:nav.querySelector('button:last-child')?.textContent,
            scrollLeft:nav.scrollLeft,scrollWidth:nav.scrollWidth,clientWidth:nav.clientWidth,
            scrollBehavior:getComputedStyle(nav).scrollBehavior};
        });
        if(artifacts)await page.screenshot({path:path.join(artifacts,`keyboard-failure-${width}.png`),fullPage:true});
        throw new Error('Keyboard section visibility failed: '+JSON.stringify(detail),{cause:error});
      }
      const focusedSectionBounds=await sectionButtons.last().evaluate(button=>{
        const bounds=button.getBoundingClientRect(),menu=button.parentElement.getBoundingClientRect();
        return {buttonLeft:bounds.left,buttonRight:bounds.right,menuLeft:menu.left,menuRight:menu.right,
          scrollLeft:button.parentElement.scrollLeft,scrollWidth:button.parentElement.scrollWidth,
          clientWidth:button.parentElement.clientWidth};
      });
      assert.ok(focusedSectionBounds.buttonLeft>=focusedSectionBounds.menuLeft-1&&
        focusedSectionBounds.buttonRight<=focusedSectionBounds.menuRight+1,
        'Keyboard focus scrolls the last player section fully into view: '+JSON.stringify(focusedSectionBounds));
      await sectionMenu.getByRole('button',{name:'Προφίλ',exact:true}).click();
      if(artifacts){
        await page.evaluate(()=>window.scrollTo(0,0));
        await page.screenshot({path:path.join(artifacts,`player360-organization-${width}.png`),fullPage:true,animations:'disabled'});
      }
      await workspace.getByRole('button',{name:'Παρουσίες',exact:true}).click();
      const attendance=page.getByTestId('player360-recorded-attendance');
      await attendance.getByTestId('player360-recorded-attendance-summary').waitFor();
      assert.equal(await attendance.getByTestId('player360-history-present').innerText(),'1');
      assert.equal(await attendance.getByTestId('player360-history-absent').innerText(),'0');
      assert.equal(await attendance.getByTestId('player360-history-unrecorded').innerText(),'1');
      assert.equal(await attendance.getByTestId('player360-recorded-attendance-rows').locator('li').count(),2);
      const beforeFilter=historyReads;
      const filters=attendance.getByRole('group',{name:'Φίλτρα ιστορικού'});
      const rows=attendance.getByTestId('player360-recorded-attendance-rows').locator('li');
      const rate=attendance.getByRole('progressbar');
      await filters.getByRole('combobox',{name:'Καταχώριση'}).selectOption('unrecorded');
      assert.equal(await rows.count(),1);
      assert.match(await rows.innerText(),/Synthetic RSVP only/);
      assert.equal(await attendance.getByTestId('player360-history-present').innerText(),'1');
      assert.equal(await rate.count(),0);
      await filters.getByRole('searchbox').fill('missing-session');
      assert.equal(await rows.count(),0);
      await filters.getByRole('button',{name:'Καθαρισμός'}).press('Enter');
      await filters.locator('input:focus').waitFor();
      assert.equal(await rate.getAttribute('value'),'1');
      assert.equal(await rate.getAttribute('max'),'1');
      assert.equal(historyReads,beforeFilter);
      if(artifacts)await attendance.screenshot({path:path.join(artifacts,`player360-history-${width}.png`),animations:'disabled'});
      const register=workspace.getByTestId('group-embedded-attendance');
      await register.getByRole('button',{name:/Synthetic training register/}).click();
      await register.getByText('Παρουσία: Παρόν',{exact:true}).waitFor();
      async function correct(code,label,present,absent){
        attendanceWriteStatus=code;
        const prior={historyReads,registerReads,attendancePosts};
        await register.getByRole('button',{name:label,exact:true}).click();
        const notice=code===200?'Η παρουσία καταχωρίστηκε με επιβεβαίωση του συστήματος.':
          code===409?'Η παρουσία άλλαξε. Γίνεται επανέλεγχος των στοιχείων.':
          'Δεν επιβεβαιώθηκε η αποθήκευση. Γίνεται επανέλεγχος.';
        await register.getByText(notice,{exact:true}).waitFor();
        await attendance.getByText(label,{exact:true}).waitFor();
        await register.getByText('Παρουσία: '+label,{exact:true}).waitFor();
        assert.equal(await attendance.getByTestId('player360-history-present').innerText(),present);
        assert.equal(await attendance.getByTestId('player360-history-absent').innerText(),absent);
        assert.equal(await attendance.getByTestId('player360-history-unrecorded').innerText(),'1');
        assert.ok(historyReads>prior.historyReads,'History must refresh automatically');
        assert.ok(registerReads>prior.registerReads,'Register must refresh automatically');
        assert.equal(attendancePosts,prior.attendancePosts+1,'Never automatically repeat the POST');
        if(code!==200)assert.equal(await register.getByText(
          'Η παρουσία καταχωρίστηκε με επιβεβαίωση του συστήματος.',{exact:true}).count(),0);
      }
      await correct(200,'Απών','0','1');
      await correct(409,'Παρόν','1','0');
      await correct(503,'Απών','0','1');
      attendanceWriteStatus=422;
      const rejected={historyReads,registerReads,attendancePosts};
      await register.getByRole('button',{name:'Παρόν',exact:true}).click();
      await register.getByText('Η παρουσία δεν αποθηκεύτηκε.',{exact:true}).waitFor();
      assert.equal(await attendance.getByTestId('player360-history-absent').innerText(),'1');
      assert.equal(await register.getByText('Παρουσία: Απών',{exact:true}).count(),1);
      assert.equal(attendancePosts,rejected.attendancePosts+1);
      assert.equal(historyReads,rejected.historyReads);
      assert.equal(registerReads,rejected.registerReads);
      // The session remains a super-admin; only exact group/event authority changes.
      // A generic auth/me recheck cannot establish that the old register is readable.
      attendanceWriteStatus=403;
      const denied={historyReads,attendanceListReads,attendancePosts};
      await register.getByRole('button',{name:'Παρόν',exact:true}).click();
      await register.getByText('Η πρόσβαση άλλαξε.',{exact:true}).waitFor();
      assert.equal(await register.locator('.attendance-register-list').count(),0);
      assert.equal(await register.getByRole('button',{name:/Synthetic training register/}).count(),0);
      await attendance.getByTestId('player360-history-absent').filter({hasText:/^0$/}).waitFor();
      assert.equal(await attendance.getByText('Synthetic training register',{exact:true}).count(),0);
      assert.ok(historyReads>denied.historyReads);
      assert.ok(attendanceListReads>denied.attendanceListReads);
      assert.equal(attendancePosts,denied.attendancePosts+1);
      assert.equal(await workspace.isVisible(),true);
      attendanceScopeDenied=false;attendanceWriteStatus=200;
      await register.getByRole('button',{name:'Ανανέωση προπονήσεων',exact:true}).click();
      await register.getByRole('button',{name:/Synthetic training register/}).click();
      await register.getByText('Παρουσία: Απών',{exact:true}).waitFor();
      await attendance.getByTestId('player360-attendance-history-refresh').click();
      await attendance.getByTestId('player360-history-absent').filter({hasText:/^1$/}).waitFor();
      assert.equal(attendancePosts,denied.attendancePosts+1,'Reauthorization must not replay a denied POST');
      // The old event write finishes after selecting a different event. The
      // history must reconcile without showing a stale success or replacing
      // the currently selected register. Hold the response until selection.
      let releaseAttendance;
      attendanceWriteGate=new Promise(resolve=>{releaseAttendance=resolve;});
      const switching={historyReads,attendancePosts};
      try {
        const started=page.waitForRequest(req=>req.method()==='POST'&&
          new URL(req.url()).pathname==='/api/admin/academy/training/ci-history/attendance');
        await Promise.all([register.getByRole('button',{name:'Παρόν',exact:true}).click(),started]);
        await register.getByRole('button',{name:/Synthetic second training/}).click();
        const currentHeading=register.getByRole('heading',{name:'Synthetic second training · '+registerDay,exact:true});
        await currentHeading.waitFor();
        const selectedReads=registerReads;
        const reconciledRegister=page.waitForResponse(res=>res.request().method()==='GET'&&
          new URL(res.url()).pathname==='/api/admin/academy/training/ci-history-secondary/attendance');
        releaseAttendance();attendanceWriteGate=null;
        await reconciledRegister;
        await attendance.getByTestId('player360-history-present').filter({hasText:/^1$/}).waitFor();
        await currentHeading.waitFor();
        await register.getByText('Παρουσία: Απών',{exact:true}).waitFor();
        assert.equal(await register.getByRole('button',{name:/Synthetic second training/}).getAttribute('aria-pressed'),'true');
        assert.equal(await register.getByText('Η παρουσία καταχωρίστηκε με επιβεβαίωση του συστήματος.',{exact:true}).count(),0);
        assert.ok(historyReads>switching.historyReads);
        assert.ok(registerReads>selectedReads);
        assert.equal(attendancePosts,switching.attendancePosts+1,'Selection change must not repeat the POST');
      }finally{releaseAttendance();attendanceWriteGate=null;}
      // A hidden Player 360 view must not accept late private history or register responses.
      await pageLifecycle('pageshow');await visibility(false);
      await attendance.getByTestId('player360-recorded-attendance-summary').waitFor();
      await register.getByRole('button',{name:'Ανανέωση προπονήσεων',exact:true}).click();
      await register.getByRole('button',{name:/Synthetic training register/}).waitFor();
      await register.getByRole('button',{name:/Synthetic second training/}).click();
      await register.getByText('Παρουσία: Απών',{exact:true}).waitFor();
      await page.waitForFunction(()=>{
        const button=document.querySelector('[data-testid="player360-attendance-history-refresh"]');
        return Boolean(button&&!button.disabled&&!document.hidden);
      });
      let releaseHistory,releaseRegister;
      const historyLateFinished=new Promise(resolve=>{historyLateDone=resolve;});
      const registerLateFinished=new Promise(resolve=>{registerLateDone=resolve;});
      const hiddenBefore={historyReads,registerReads};
      const pendingHistory=new Promise(resolve=>{historyParked=resolve;});
      const pendingRegister=new Promise(resolve=>{registerParked=resolve;});
      const historyRefresh=attendance.getByTestId('player360-attendance-history-refresh');
      const targetRegister=register.getByRole('button',{name:/Synthetic training register/});
      const awaitParked=async (name,signal,button)=>{
        let timer;
        try {
          await Promise.race([signal,new Promise((_,reject)=>{
            timer=setTimeout(()=>reject(new Error(name+' mock did not park a response')),10000);
          })]);
        }catch(error){
          const hidden=await page.evaluate(()=>document.hidden);
          throw new Error(name+' at width '+width+': '+error.message+'; hidden='+hidden+
            ', visible='+await button.isVisible()+', enabled='+await button.isEnabled()+
            ', history reads='+historyReads+', register reads='+registerReads);
        }finally{clearTimeout(timer);}
      };
      historyReadGate=new Promise(resolve=>{releaseHistory=resolve;});
      registerReadGate=new Promise(resolve=>{releaseRegister=resolve;});
      try{
        await historyRefresh.click();
        await awaitParked('Attendance history',pendingHistory,historyRefresh);
        await targetRegister.click();
        await awaitParked('Attendance register',pendingRegister,targetRegister);
        await visibility(true);
        assert.equal(await attendance.getByTestId('player360-recorded-attendance-summary').count(),0);
        assert.equal(await register.getByText('Παρουσία: Παρόν',{exact:true}).count(),0);
        assert.equal(await register.getByRole('button',{name:/Synthetic training register/}).count(),0);
      }finally{
        releaseHistory();releaseRegister();
        historyReadGate=null;registerReadGate=null;
        historyParked=null;registerParked=null;
      }
      await Promise.all([historyLateFinished,registerLateFinished]);
      assert.equal(await attendance.getByTestId('player360-recorded-attendance-summary').count(),0);
      assert.equal(await register.getByText('Παρουσία: Παρόν',{exact:true}).count(),0);
      const reopenedHistory=page.waitForResponse(res=>res.request().method()==='GET'&&
        new URL(res.url()).pathname==='/api/admin/academy/training/players/'+id+'/history');
      const reopenedList=page.waitForResponse(res=>res.request().method()==='GET'&&
        new URL(res.url()).pathname==='/api/admin/academy/training');
      await visibility(false);
      await Promise.all([reopenedHistory,reopenedList]);
      await attendance.getByTestId('player360-recorded-attendance-summary').waitFor();
      await register.getByRole('button',{name:/Synthetic training register/}).waitFor();
      assert.equal(await register.getByText('Παρουσία: Παρόν',{exact:true}).count(),0);
      assert.ok(historyReads>=hiddenBefore.historyReads+2);
      assert.equal(await attendance.getByTestId('player360-history-present').innerText(),'1');
      await register.getByRole('button',{name:/Synthetic training register/}).click();
      await register.getByText('Παρουσία: Παρόν',{exact:true}).waitFor();
      assert.ok(registerReads>=hiddenBefore.registerReads+2);
      // Also exercise the pagehide/pageshow path used by a browser back-forward cache restore.
      await pageLifecycle('pagehide');
      assert.equal(await attendance.getByTestId('player360-recorded-attendance-summary').count(),0);
      assert.equal(await register.getByRole('button',{name:/Synthetic training register/}).count(),0);
      const restoredHistory=page.waitForResponse(res=>res.request().method()==='GET'&&
        new URL(res.url()).pathname==='/api/admin/academy/training/players/'+id+'/history');
      const restoredList=page.waitForResponse(res=>res.request().method()==='GET'&&
        new URL(res.url()).pathname==='/api/admin/academy/training');
      await pageLifecycle('pageshow');
      await Promise.all([restoredHistory,restoredList]);
      await attendance.getByTestId('player360-recorded-attendance-summary').waitFor();
      await register.getByRole('button',{name:/Synthetic training register/}).waitFor();
      assert.equal(await register.getByText('Παρουσία: Παρόν',{exact:true}).count(),0);
      await register.getByRole('button',{name:/Synthetic training register/}).click();
      await register.getByText('Παρουσία: Παρόν',{exact:true}).waitFor();
      await back.click();
      await attendance.waitFor({state:'hidden'});
      await page.getByTestId('admin-unified-crm-tabs').waitFor({state:'visible'});
      await open(directory+'&player_id=missing-player');
      await page.getByTestId('admin-players-error').waitFor();
      assert.equal(await workspace.count(),0,'Failed direct lookup must not keep a previous player');
      assert.equal(await page.getByTestId('admin-unified-crm-tabs').isVisible(),true,'Failed lookup retains directory navigation');
      await page.getByRole('link',{name:'Επιστροφή στον κατάλογο',exact:true}).click();
      await page.getByTestId('admin-players-list').waitFor();
      const academyGroups='/admin/groups?organization_id='+owner;
      const summary=page.getByRole('group',{name:'Σύνοψη εξουσιοδοτημένων ομάδων'});
      const assertAcademyNavigation=async()=>{
        assert.equal(await page.getByTestId('admin-directory-teams').count(),0,'Academy has a dedicated groups route');
        assert.equal(await page.getByTestId('admin-directory-players').count(),0,'Academy has a dedicated player CRM route');
      };
      await open(academyGroups);
      await summary.waitFor();
      await assertAcademyNavigation();
      assert.equal(new URL(page.url()).searchParams.has('view'),false);
      assert.equal(new URL(page.url()).searchParams.has('player_id'),false);
      assert.equal(await summary.getByText('Τμήματα',{exact:true}).count(),1);
      assert.equal(await summary.getByText('Παίκτες',{exact:true}).count(),1);
      assert.equal(await summary.getByTestId('admin-audiences-unassigned').isVisible(),true);
      assert.equal(await summary.getByTestId('admin-audiences-scoped').count(),0);
      assert.equal(await summary.locator('.admin-stat-tile').count(),3);
      assert.equal(await summary.locator('.admin-stat-icon').count(),3);
      assert.equal(await summary.getByText('Κάθε παίκτης μετρά μία φορά ανά τμήμα.').isVisible(),true);
      if(artifacts)await page.screenshot({path:path.join(artifacts,`academy-groups-${width}.png`),animations:'disabled'});
      assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>document.documentElement.clientWidth+2),false);
      const fullUser=session.user;
      try{
        session.user={...fullUser,role:'manager',permissions:['academy:read','academy:write'],organizations:[fullUser.organizations[0]]};
        await open(academyGroups);
        await summary.getByTestId('admin-audiences-scoped').waitFor();
        await assertAcademyNavigation();
        if(artifacts)await page.screenshot({path:path.join(artifacts,`academy-manager-${width}.png`),animations:'disabled'});
        assert.equal(await summary.getByTestId('admin-audiences-unassigned').count(),0,'Manager must not see organization-wide totals');
      }finally{session.user=fullUser;}
      await open(directory);
      await page.getByTestId('admin-players-list').waitFor();
      await assertAcademyNavigation();
      assert.equal(await page.getByTestId('admin-unified-crm-tabs').isVisible(),true);
      assert.equal(new URL(page.url()).searchParams.get('view'),'players');
      assert.equal(await summary.count(),0,'Groups metrics do not appear in Player CRM');
      const priorHistoryReads=historyReads;
      const priorPrivateReads=privateReads;
      await open('/admin/groups?organization_id='+club+'&view=players'+direct+'&group_id='+group);
      await page.getByTestId('admin-players-empty').waitFor({state:'visible'});
      assert.equal(privateReads,priorPrivateReads,'First Team direct route must not request the Academy private profile');
      assert.equal(historyReads,priorHistoryReads,'First Team must not request Academy attendance history');
      assert.equal(await back.isVisible(),false);
      const teams=page.getByTestId('admin-directory-teams');
      assert.equal(await teams.isVisible(),true,'First Team retains its own directory switch');
      const choosePlayer=async()=>{
        await page.getByTestId('admin-open-player-360').click();
        await page.getByTestId('admin-open-player-private-profile').click();
        await biography.waitFor({state:'visible'});
        await assertFocused('inline Player 360');
      };
      const biography=page.getByLabel('Αθλητικό βιογραφικό');
      const save=page.getByTestId('admin-player-save-private-profile');
      const editStatus=page.getByTestId('player360-unsaved-status');
      const beginSave=async()=>{
        const request=page.waitForRequest(req=>req.method()==='PUT'&&req.url().includes('/private-profile'));
        let timer;
        const pending=new Promise((resolve,reject)=>{
          started=resolve;
          timer=setTimeout(()=>reject(new Error('Synthetic private profile write did not reach the fixture')),10000);
        });
        try { await Promise.all([save.click(),request,pending]); }
        finally { clearTimeout(timer); }
        await page.getByText('Αποθήκευση σε εξέλιξη…',{exact:true}).waitFor();
      };
      await open('/admin/groups?view=players');
      const organization=page.getByTestId('admin-groups-organization');
      assert.equal(await organization.inputValue(),owner);
      const rosterSearch=page.getByTestId('admin-player-search'),rosterGroup=page.getByTestId('admin-player-group-filter');
      const rosterPaging=page.getByRole('navigation',{name:'Σελίδες ρόστερ'});
      await rosterSearch.fill('QA');await rosterGroup.selectOption(group);
      await page.getByRole('search',{name:'Αναζήτηση αθλητών'}).getByRole('button',{name:'Αναζήτηση',exact:true}).click();
      await rosterPaging.getByText('1–20 / 21',{exact:true}).waitFor();
      await rosterPaging.getByRole('button',{name:'Επόμενη',exact:true}).click();
      await rosterPaging.getByText('21–21 / 21',{exact:true}).waitFor();
      const searchReadsBeforeFocus=rosterSearchRequests.length;
      await choosePlayer();
      await biography.fill('Unsaved QA biography');
      await editStatus.waitFor({state:'visible'});
      await back.click();
      assert.deepEqual(prompts,['confirm']);
      await workspace.getByRole('button',{name:'Έγγραφα',exact:true}).click();
      assert.deepEqual(prompts,['confirm','confirm']);
      assert.equal(await biography.inputValue(),'Unsaved QA biography');
      await assertFocused('cancelled dirty navigation');
      accept=true;
      await back.click();
      assert.deepEqual(prompts,['confirm','confirm','confirm']);
      await workspace.waitFor({state:'hidden'});
      await page.getByTestId('admin-unified-crm-tabs').waitFor({state:'visible'});
      assert.equal(await organization.inputValue(),owner);
      assert.equal(await rosterSearch.inputValue(),'QA','Inline return preserves search');
      assert.equal(await rosterGroup.inputValue(),group,'Inline return preserves the group filter');
      await rosterPaging.getByText('21–21 / 21',{exact:true}).waitFor();
      assert.equal(rosterSearchRequests.length,searchReadsBeforeFocus,'Opening/closing must not remount or refetch the roster');
      if(artifacts){await page.evaluate(()=>window.scrollTo(0,0));await page.screenshot({path:path.join(artifacts,`player360-directory-restored-${width}.png`),fullPage:true,animations:'disabled'});}
      await teams.click();
      assert.equal(await teams.getAttribute('aria-pressed'),'true');
      assert.equal(new URL(page.url()).searchParams.get('view'),'players','Expected a state-only transition');

      await page.getByTestId('admin-directory-players').click();
      await choosePlayer();
      assert.equal(await biography.inputValue(),'Fixture biography');
      await biography.fill('Saving QA biography');
      await beginSave();
      assert.equal(await back.isDisabled(),true);
      await back.dispatchEvent('click');
      assert.equal(await workspace.isVisible(),true);
      await assertFocused('pending save');
      assert.equal(prompts.length,3);
      finish();
      await page.getByText('Το ιδιωτικό προφίλ αποθηκεύτηκε.',{exact:true}).waitFor();
      await editStatus.waitFor({state:'hidden'});

      status=width===390?401:403;
      await biography.fill('Unsaved private data');
      await beginSave();
      finish();
      await workspace.waitFor({state:'hidden'});
      if(status===401)await page.waitForURL(url=>url.pathname==='/admin/login');
      else await page.getByTestId('admin-audiences-denied').waitFor({state:'visible'});
      assert.equal(await biography.isVisible(),false);
      assert.equal(prompts.length,3,'Authorization loss must not prompt to keep private state');
      assert.deepEqual(errors,[]);
      results.push({viewport:width,route:'academy-player360-return-and-edit-guard',authorizationLoss:status,
        focusedChrome:true,horizontalPlayerMenu:true,retainedRosterFiltersAndPage:true,status:'passed'});
    } finally {finish?.();await context.close();}
  }
  return [...results,...await verifyPlayerEvaluationDraft(browser,base,undefined,artifacts)];
}

/** Exercise the real group workspace under a scoped location-manager fixture. */
export async function verifyLocationPlayer360Progress(browser,base) {
  const owner='lefteria_fc_academy', club='lefteria_fc';
  const group='11111111-1111-4111-8111-111111111119';
  const actor='22222222-2222-4222-8222-222222222229';
  const alpha={id:'qa-progress-alpha',name:'Synthetic Progress Alpha',team_id:null,academy_group_ids:[group]};
  const beta={id:'qa-progress-beta',name:'Synthetic Progress Beta',team_id:null,academy_group_ids:[group]};
  const directory='/admin/groups?organization_id='+owner+'&group_id='+group+'&tab=players';
  const summaryPath='/api/admin/hub/groups/'+group+'/players/';
  const session={user:{id:actor,username:'qa-manager',name:'Synthetic Location Manager',role:'manager',
    permissions:['academy:read','academy:write','training:read'],organizations:[{id:owner,name:'Synthetic Academy'}]},
    expires_at:'2090-01-01T00:00:00Z'};
  const response=(id,counts)=>({organization_id:owner,player_id:id,group_id:group,status:'available',scope:'location',
    released_units:counts[0],completed_lessons:counts[1],assessed_units:counts[2],practice_units:counts[3]});
  const result=[];
  for(const [width,height] of [[390,844],[1440,900]]){
    const context=await browser.newContext({viewport:{width,height},reducedMotion:'reduce'});
    let allowAlpha, alphaAttempted;
    const alphaFinished=new Promise(resolve=>{alphaAttempted=resolve;});
    const alphaGate=new Promise(resolve=>{allowAlpha=resolve;});
    try{
      const page=await context.newPage();
      const forbidden=[],seen=[],errors=[];
      let mode='valid';
      page.setDefaultTimeout(12000);
      page.on('pageerror',error=>errors.push(error.stack??error.message));
      await context.route('**/*',route=>{
        const url=new URL(route.request().url());
        return url.origin===new URL(base).origin?route.continue():route.abort();
      });
      await page.route('**/api/admin/**',async route=>{
        const req=route.request(), url=new URL(req.url()), path=url.pathname;
        const send=(status,json)=>route.fulfill({status,json});
        if(req.method()!=='GET'||/\/players\/[^/]+\/(?:private-profile|training-progress)$/.test(path)&&!path.startsWith(summaryPath)){
          forbidden.push([req.method(),path]);return send(403,{});
        }
        if(path==='/api/admin/auth/me')return send(mode==='expired'?401:200,mode==='expired'?{}:session);
        if(path==='/api/admin/football/audiences')
          return send(200,{organization_id:owner,ready:true,unassigned_players:0,
            groups:[{id:group,name:'Synthetic Location Group',kind:'academy_group',active_players:2}]});
        if(path==='/api/admin/football/group-players'){
          assert.equal(url.searchParams.get('organization_id'),owner);
          assert.equal(url.searchParams.get('group_id'),group);
          return send(200,{organization_id:owner,group_id:group,ready:true,offset:0,
            limit:Number(url.searchParams.get('limit')),total:2,players:[alpha,beta]});
        }
        if(path===summaryPath+alpha.id+'/training-progress'){
          seen.push(alpha.id);
          await alphaGate;
          try { await send(200,response(alpha.id,[97,93,91,89])); }
          catch { /* The browser may have aborted the removed workspace. */ }
          finally {alphaAttempted();}
          return;
        }
        if(path===summaryPath+beta.id+'/training-progress'){
          seen.push(beta.id);
          if(mode==='expired')return send(401,{});
          if(mode==='denied')return send(403,{});
          const valid=response(beta.id,[7,5,3,2]);
          const payload=mode==='wrong-owner'?{...valid,organization_id:club,released_units:91}:
            mode==='wrong-scope'?{...valid,scope:'group',released_units:83}:
            mode==='wrong-group'?{...valid,group_id:'11111111-1111-4111-8111-111111111129',released_units:79}:
            mode==='wrong-subject'?{...valid,player_id:alpha.id,released_units:73}:
            mode==='private-shape'?{...valid,private_response:'blocked-synthetic-answer'}:valid;
          return send(200,payload);
        }
        return send(503,{code:'isolated_backend_unavailable'});
      });
      await page.goto(base+directory,{waitUntil:'domcontentloaded'});
      await page.getByTestId('admin-group-embedded-workspace').waitFor();
      const roster=page.getByTestId('admin-players-list');
      const workspace=page.getByTestId('admin-player-360-workspace');
      const progress=workspace.getByTestId('admin-scoped-training-progress');
      const metric=progress.locator('.metrics strong');
      const open=async player=>{
        await roster.getByRole('listitem').filter({hasText:player.name}).getByTestId('admin-open-player-360').click();
        await workspace.getByTestId('admin-player360-training-tab').click();
        await progress.getByRole('heading',{name:'Πρόοδος τοποθεσίας',exact:true}).waitFor();
      };
      const back=()=>workspace.getByRole('button',{name:'Πίσω στους παίκτες',exact:true}).click();
      const refresh=()=>progress.getByRole('button',{name:'Ανανέωση',exact:true}).click();
      const expectCounts=async()=>{
        await metric.first().waitFor();
        assert.deepEqual(await metric.allTextContents(),['7','5','3','2']);
      };
      const assertHidden=async()=>assert.equal(await metric.count(),0);
      const visibility=hidden=>page.evaluate(value=>{
        Object.defineProperty(document,'hidden',{configurable:true,value});
        document.dispatchEvent(new Event('visibilitychange'));
      },hidden);
      await page.evaluate(()=>{window.__lfLocationFixture='same-document';});
      await Promise.all([page.waitForRequest(req=>new URL(req.url()).pathname===summaryPath+alpha.id+'/training-progress'),open(alpha)]);
      await back();
      await progress.waitFor({state:'hidden'});
      await open(beta);
      await expectCounts();
      assert.equal(await page.evaluate(()=>window.__lfLocationFixture),'same-document');
      assert.deepEqual(seen.slice(0,2),[alpha.id,beta.id]);
      allowAlpha();
      await alphaFinished;
      await expectCounts();
      assert.doesNotMatch(await progress.innerText(),/97|93|91|89/);
      assert.ok(await progress.evaluate(el=>el.scrollWidth<=el.clientWidth+1),'location panel overflow '+width);
      for(const invalid of ['wrong-owner','wrong-scope','wrong-group','wrong-subject','private-shape']){
        mode=invalid;
        await refresh();
        await progress.getByText('Μη επαληθευμένη εκπαιδευτική πρόοδος.',{exact:true}).waitFor();
        await assertHidden();
        assert.doesNotMatch(await progress.innerText(),/blocked-synthetic-answer/);
        mode='valid';await refresh();await expectCounts();
      }
      await visibility(true);
      await assertHidden();
      await visibility(false);
      await expectCounts();
      mode='denied';await refresh();
      await progress.getByText('Δεν επιτρέπεται η προβολή της προόδου.',{exact:true}).waitFor();
      await assertHidden();
      mode='valid';await refresh();await expectCounts();
      await back();
      await progress.waitFor({state:'hidden'});
      await open(beta);await expectCounts();
      mode='expired';await refresh();
      await progress.waitFor({state:'hidden'});
      await page.waitForURL(url=>url.pathname==='/admin/login');
      assert.deepEqual(forbidden,[]);
      assert.deepEqual(errors,[]);
      result.push({viewport:width,route:'academy-location-manager-player360-progress',status:'passed'});
    }finally{allowAlpha();await context.close();}
  }
  return result;
}
