import assert from 'node:assert/strict';
import path from 'node:path';

/** Exercise the three actual admin entry points with local, synthetic data only. */
export async function verifyAdminDashboards(browser,base,artifacts,viewport){
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(base).hostname));
  const {name,width,height}=viewport;
  const context=await browser.newContext({viewport:{width,height},locale:'el-GR',reducedMotion:'reduce',serviceWorkers:'block'});
  const page=await context.newPage();
  page.setDefaultTimeout(15000);
  const errors=[],screenshots=[],checks=[],writes=[],queries=[];
  page.on('pageerror',error=>errors.push(error.message));
  const record=title=>checks.push({name:title,viewport:name,status:'passed'});
  const capture=async (label,section)=>{
    await page.evaluate(()=>document.fonts.ready);
    assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+1),label+' overflows');
    assert.ok(await section.evaluate(el=>el.scrollWidth<=el.clientWidth+1),label+' content overflows');
    if(label==='playerx'||label==='footvers'){
      const tiles=page.locator('.admin-stat-grid .admin-stat-tile');
      assert.equal(await tiles.evaluateAll(items=>items[0].offsetTop===items[1].offsetTop),true,label+' stacked on one column');
    }
    if(!artifacts)return;
    const filename='admin-dashboard-'+label+'-'+name+'.png';
    await page.screenshot({path:path.join(artifacts,filename),fullPage:true,animations:'disabled'});
    screenshots.push(filename);
  };
  const academy='lefteria_fc_academy',team='lefteria_fc';
  const day=new Intl.DateTimeFormat('sv-SE',{timeZone:'Asia/Nicosia'}).format(new Date());
  const group={id:'group10',name:'Κ10 · Lions',kind:'academy_group',active_players:4};
  const training={id:'sess1',day,title:'Πάσα και κίνηση',is_cancelled:false,is_archived:false};
  const players=['Δοκιμή Α','Δοκιμή Β','Δοκιμή Γ','Δοκιμή Δ'].map((name,i)=>({
    name,player_id:'p'+i,attendance:i<2?null:i===2?'present':'absent',rsvp:['going',null,'going','not_going'][i],
    historical_attendance:null,attendance_source:i<2?'not_recorded':'os_manager',version:i<2?0:1
  }));
  const settings={revision:1,registration:true,posts:true,stories:true,messages:true,ads:true,
    paid_listings:true,meetups:false,presence:false,alerts:false};
  let businesses=[{id:'p1',name:'Αθλητικό κέντρο',state:'pending',address:'Λεμεσός',campaigns:[]},
    {id:'p2',name:'Ακαδημία',state:'approved',address:'Λεμεσός',campaigns:[
      {id:'c1',kind:'ad',state:'pending',days:7},{id:'c2',kind:'listing',state:'pending',days:14}
    ]}];
  const user={id:'11111111-1111-4111-8111-111111111119',username:'demo',name:'Δοκιμή',role:'coach',
    permissions:['academy:read_assigned','fixtures:read','attendance:read_assigned','attendance:write_assigned','training:read_assigned'],
    organizations:[{id:academy,name:'Ακαδημία'}]};
  let calendars=0,progressReads=0;
  await page.route('**/api/admin/**',async route=>{
    const request=route.request(),url=new URL(request.url()),q=url.searchParams;
    const key=url.pathname.replace('/api/admin/','');
    const ok=json=>route.fulfill({status:200,json});
    if(request.method()==='POST'&&key==='playerx/catalog/search'){
      const body=request.postDataJSON();
      queries.push(body);
      const {organization_id,status,offset}=body;
      const count=status==='approved'?2:3;
      const items=Array.from({length:count},(_,i)=>({id:'5e5506a6-42bb-44f9-843d-bb7cd67811e'+i,
        organization_id,kind:'course',status,title:['Πρώτη επαφή','Αλλαγή πλευράς','Παιχνίδι ανάμεσα στις γραμμές'][i],
        version:1,provenance:'human',audience_player:true,audience_parent:false,age_min:null,age_max:null}));
      return ok({organization_id,offset,total:31,drafts:4,review:3,approved:2,published:21,rejected:1,items});
    }
    if(request.method()!=='GET'){
      if(request.method()==='POST'&&key==='academy/training/sess1/attendance'){
        const body=request.postDataJSON();
        writes.push(body);
        Object.assign(players[0],{attendance:body.status,attendance_source:'os_manager',version:1});
        return ok({event_id:training.id,player_id:body.player_id,status:body.status,version:1,changed:true,replay:false});
      }
      errors.push(request.method()+' '+key);
      return route.fulfill({status:405});
    }
    if(key==='auth/me')return ok({user,expires_at:'2090-01-01T00:00:00Z'});
    if(key==='auth/setup')return ok({available:false});
    if(key==='auth/profile/photo')return route.fulfill({status:404,json:{}});
    if(key==='football/calendar'){
      calendars++;
      const month=q.get('month'),organization_id=q.get('organization_id');
      const events=month===day.slice(0,7)&&organization_id===academy?[0,4,8,12,16,20,24,28].map((n,i)=>{
        const date=i?month+'-'+String(n).padStart(2,'0'):day;
        return {id:i?'event'+i:training.id,kind:i%2?'match':'training',day:date,end_day:date,
          title:i%2?'ΛΕΥΤΕΡΙΑ – Ακρωτήρι':training.title,time:'18:20',location:'Πάνω Πολεμίδια',is_cancelled:i===2,groups:[group]};
      }):[];
      return ok({month,organization_id,events});
    }
    if(key==='academy/training/plans/assigned-groups'||key==='football/audiences')
      return ok({organization_id:academy,ready:true,groups:[group]});
    if(key==='academy/training')return ok({organization_id:academy,group_id:group.id,from:q.get('start'),to:q.get('end'),sessions:[training],total:1});
    if(key==='academy/training/sess1/attendance')return ok({...training,organization_id:academy,event_id:training.id,total:4,players,writable:true});
    if(key==='hub/playerx-progress'){
      progressReads++;
      return ok({organization_id:academy,learners:23,assigned_units:46,completed_lessons:84,assessments:12});
    }
    if(key==='footvers/settings')return ok(settings);
    if(key==='footvers/world')return ok({businesses});
    errors.push('GET '+key);
    return route.fulfill({status:404,json:{}});
  });
  const button=(root,name)=>root.getByRole('button',{name});
  const go=route=>page.goto(new URL(route,base).href);
  const summary=page.locator('.admin-stat-grid');
  try{
    await go('/admin');
    const board=page.getByTestId('admin-role-workboard'),calendar=page.getByTestId('admin-dashboard-calendar');
    await button(board,/Έλεγχος ημέρας/).click();
    await button(board,/Εκκρεμούν/).press('Enter');
    const marks=board.locator('.review-task');
    const before=await marks.count();
    assert.ok(before>1);
    await marks.first().press('Enter');
    assert.equal(await marks.count(),before-1);
    assert.equal(await marks.first().evaluate(el=>el===document.activeElement),true);
    await button(board,/Ελέγχθηκαν/).click();
    assert.equal(await marks.count(),1);
    assert.equal(await marks.first().getAttribute('aria-pressed'),'true');
    assert.equal(await board.locator('progress').getAttribute('value'),'1');
    assert.deepEqual(writes,[]);
    await calendar.locator('a[href*="event_id=sess1"]').waitFor();
    const reads=calendars;
    await button(calendar,'Λίστα μήνα').press('Enter');
    assert.equal(await calendar.locator('article').count(),6);
    const cancelled=calendar.locator('article').filter({hasText:'Ακυρώθηκε'});
    assert.equal(await cancelled.count(),1);
    assert.equal(await cancelled.locator('a').count(),0);
    await button(calendar,'Επόμενες').click();
    assert.equal(await calendar.locator('article').count(),2);
    await button(calendar,'Προπόνηση').click();
    assert.equal(await calendar.locator('article').count(),4);
    assert.equal(calendars,reads);
    await capture('club',board);
    await calendar.locator('a[href*="event_id=sess1"]').click();
    const totals=page.getByTestId('attendance-rsvp-summary');
    await totals.waitFor();
    assert.equal(new URL(page.url()).searchParams.get('group_id'),group.id);
    assert.equal(await totals.locator('progress').getAttribute('value'),'2');
    await button(totals,/Εκκρεμούν/).click();
    const register=page.getByTestId('attendance-present');
    assert.equal(await register.count(),2);
    await page.getByTestId('attendance-rsvp-filter').selectOption('going');
    assert.equal(await register.count(),1);
    await capture('attendance',totals);
    await register.click();
    await totals.locator('progress[value="3"]').waitFor();
    assert.deepEqual(writes,[{player_id:'p0',status:'present',expected_version:0}]);
    assert.equal(await register.count(),0);
    await button(totals,/Παρόντες/).click();
    assert.equal(await register.count(),2);
    record('Private review focus, monthly list, cancellations, attendance and independent RSVP filters');

    user.role='school_manager';user.permissions=['playerx:read'];
    await go('/admin/playerx?organization_id='+academy);
    const material=page.getByRole('region',{name:'Κατάσταση περιεχομένου'});
    await material.locator('progress[value="21"][max="31"]').waitFor();
    assert.equal(await material.locator('button').count(),6);
    await capture('playerx',material);
    await Promise.all([
      page.waitForResponse(r=>r.url().includes('/playerx/catalog/search')&&r.request().postDataJSON().status==='approved'),
      button(material,/Εγκεκριμένα/).click()
    ]);
    await page.waitForURL(url=>url.hash==='#hub-library');
    await page.getByRole('combobox',{name:'Κατάσταση'}).waitFor();
    assert.equal(await page.getByRole('combobox',{name:'Κατάσταση'}).inputValue(),'approved');
    assert.equal(queries.at(-1).status,'approved');
    assert.equal(queries.at(-1).organization_id,academy);
    assert.ok(progressReads>0);
    const previous=progressReads;
    user.organizations=[{id:team,name:'ΛΕΥΤΕΡΙΑ FC'}];
    await go('/admin/playerx?organization_id='+team);
    await material.waitFor();
    assert.equal(queries.at(-1).organization_id,team);
    assert.equal(progressReads,previous);
    record('PlayerX catalog actions preserve school scope and isolate Academy progress');

    user.role='footvers_manager';user.permissions=['footvers:manage'];
    await go('/footvers-admin');
    await summary.waitFor();
    assert.deepEqual(await summary.locator('strong').allTextContents(),['1','2','0','6 / 9']);
    await capture('footvers',summary);
    const state=page.getByRole('combobox',{name:'Κατάσταση'});
    for(const [target,filter] of [['business&status=pending','pending'],['campaigns&status=pending','pending'],
      ['campaigns&status=funding','funding'],['campaigns&kind=ad&status=paused','paused']]){
      await page.locator('a[href="?section='+target+'"]').click();
      await state.waitFor();
      assert.equal(await state.inputValue(),filter);
      if(filter==='paused')assert.equal(await page.getByRole('combobox',{name:'Είδος προβολής'}).inputValue(),'ad');
      await page.goBack();
      await summary.waitFor();
    }
    businesses=[{id:'p1',state:'pending',campaigns:[null]}];
    await button(page,'Ανανέωση').click();
    const retry=button(page,'Νέα φόρτωση επιχειρήσεων');
    await retry.waitFor();
    assert.equal(await summary.getByText('Μη διαθέσιμο').count(),3);
    businesses=[];
    await retry.click();
    await summary.locator('strong').first().filter({hasText:/^0$/}).waitFor();
    assert.deepEqual(await summary.locator('strong').allTextContents(),['0','0','0','6 / 9']);
    assert.equal(writes.length,1);
    assert.deepEqual(errors,[]);
    record('FootVers page, campaign, funding and placement links, unavailable data, retry and genuine zero');
    return {checks,screenshots};
  }catch(error){
    throw new Error('Admin dashboards '+name+' '+page.url()+' '+JSON.stringify(errors)+' '+error.message,{cause:error});
  }finally{await context.close();}
}
