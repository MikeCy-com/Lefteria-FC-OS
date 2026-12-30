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
  const coachSaves=[],draftWrites=[],storedDrafts=[];
  const seriesDate=days=>new Date(Date.parse(day+'T12:00:00Z')+days*86400000).toISOString().slice(0,10);
  let onSchedule=false,overlap=false,holdWrite=null;
  const draft=(input,i)=>({...input,organization_id:academy,status:'draft',version:1,
    id:'00000000-0000-4000-8000-'+String(i).padStart(12,'0')});
  let calendars=0,progressReads=0,coachReads=0;
  let staffGroups=['squad-a','squad-b'],coachReply=null;
  const holdCoach=()=>{
    const opened=Promise.withResolvers(),reply=Promise.withResolvers();
    coachReply={opened,reply};
    return {sent:opened.promise,respond:reply.resolve};
  };
  await page.route('**/api/admin/**',async route=>{
    const request=route.request(),url=new URL(request.url()),q=url.searchParams;
    const key=url.pathname.replace('/api/admin/','');
    const ok=json=>route.fulfill({status:200,json});
    if(request.method()==='POST'&&key==='playerx/catalog/search'){
      const body=request.postDataJSON();
      queries.push(body);
      const {organization_id,status,offset}=body;
      if(body.q)return ok({organization_id,offset,total:0,drafts:0,review:0,approved:0,published:0,rejected:0,items:[]});
      const count=status==='approved'?2:3;
      const items=Array.from({length:count},(_,i)=>({id:'5e5506a6-42bb-44f9-843d-bb7cd67811e'+i,
        organization_id,kind:'course',status,title:['Πρώτη επαφή','Αλλαγή πλευράς','Παιχνίδι ανάμεσα στις γραμμές'][i],
        version:1,provenance:'human',audience_player:true,audience_parent:false,age_min:null,age_max:null}));
      return ok({organization_id,offset,total:31,drafts:4,review:3,approved:2,published:21,rejected:1,items});
    }
    if(onSchedule&&key==='academy/training/plans'&&request.method()==='POST'&&user.role==='manager'&&q.get('organization_id')===academy){
      const body=request.postDataJSON();
      draftWrites.push(body);
      if(holdWrite)await holdWrite;
      if(draftWrites.length===2)return route.fulfill({status:409,json:{}});
      const saved=draft(body,draftWrites.length);
      storedDrafts.push(saved);
      return ok(saved);
    }
    if(request.method()==='PUT'&&key==='football/coach-assignments'&&user.role==='manager'&&q.get('organization_id')===team){
      const data=request.postDataJSON();
      coachSaves.push(data);
      const pending=coachReply;coachReply=null;
      if(pending){
        pending.opened.resolve();
        const status=await pending.reply.promise;
        if(status!==200)return route.fulfill({status,json:{}});
        staffGroups=[...data.group_ids];
        return ok({organization_id:team,staff_id:data.staff_id,group_ids:staffGroups});
      }
      if(coachSaves.length===2)staffGroups=[];
      if(coachSaves.length===3)return ok({organization_id:team,staff_id:data.staff_id,group_ids:['squad-a','squad-a']});
      return route.fulfill({status:409,json:{}});
    }
    if(request.method()==='PUT'&&key==='footvers/pages'&&user.role==='footvers_manager'&&q.get('organization_id')===team){
      writes.push(request.postDataJSON());
      return route.fulfill({status:409,json:{}});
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
    if(key==='football/audiences'&&q.get('organization_id')===team)
      return ok({organization_id:team,ready:true,groups:[{...group,id:'squad-a',kind:'team',name:'Ανδρών'},{...group,id:'squad-b',kind:'team',name:'Νέων'}]});
    if(key==='football/coaches')coachReads++;
    if(key==='football/coaches'&&user.role==='manager'&&q.get('organization_id')===academy)
      return ok({organization_id:academy,ready:true,limit:20,offset:0,total:0,coaches:[]});
    if(key==='football/coaches'&&user.role==='manager'&&q.get('organization_id')===team){
      const offset=Number(q.get('offset'));
      const coaches=['Μάριος Ιωάννου','Άρης Νικολάου','Πέτρος Νικολάου'].map((name,i)=>({
        id:'staff-'+i,name,job_role:i?'Assistant Coach':'Head Coach',group_ids:i===1?[]:i===2?['squad-b']:staffGroups}));
      assert.equal(q.get('limit'),'20');
      for(let i=3;i<21;i++)coaches.push({...coaches[2],id:'staff-'+i,name:'Προπονητής '+i});
      return ok({organization_id:team,ready:true,limit:20,offset,total:coaches.length,coaches:coaches.slice(offset,offset+20)});
    }
    if(key==='footvers/pages'&&user.role==='footvers_manager'&&q.get('organization_id')===team){
      const matches=['Πάφος','ΑΕΛ','Άρης'].map((away,i)=>({id:'m'+i,home:'ΛΕΥΤΕΡΙΑ',away,shared:i===1,
        status:['Scheduled','Completed','Live'][i],date:'2026-12-0'+(3-i),time:'15:00',home_score:null,away_score:null}));
      return ok({pages:[{id:team,name:'ΛΕΥΤΕΡΙΑ',revision:4,description:'Πρώτη ομάδα',followers:12,matches},
        {id:academy,name:'Ακαδημία',revision:1,description:'Ομάδες υποδομής',followers:4,matches:[]}]});
    }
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
    if(onSchedule&&q.get('organization_id')===academy&&q.get('group_id')===group.id){
      const period={organization_id:academy,group_id:group.id,from:q.get('start'),to:q.get('end')};
      if(key==='academy/training')return ok({...period,total:2,sessions:[training,
        {...training,id:'other',title:'Σουτ με το δεξί',is_cancelled:true}]});
      if(key==='academy/training/plans/approvals')return ok({...period,approvals:[],published:false});
      if(key==='academy/training/plans/publications')return ok({...period,publications:[]});
      if(key==='academy/training/plans'){
        const plans=storedDrafts.filter(row=>row.day>=period.from&&row.day<=period.to);
        if(overlap)plans.push(draft({group_id:group.id,day:seriesDate(7),title:'Άλλη προπόνηση',location:'',
          notes:'',start_time:'17:15',duration_minutes:60},99));
        return ok({...period,total:plans.length,plans});
      }
    }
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

    onSchedule=true;
    await go('/admin/schedule?group_id='+group.id+'&view=calendar');
    const schedule=page.getByTestId('admin-academy-schedule'),sessions=schedule.locator('.schedule-list li');
    await sessions.first().waitFor();
    assert.equal(await sessions.count(),2);
    const filters=schedule.getByRole('group',{name:'Φίλτρα προγράμματος'});
    await filters.getByRole('searchbox').fill('κινηση πασα');
    assert.equal(await sessions.count(),1);
    assert.equal(await schedule.getByTestId('admin-training-analysis-open').count(),1);
    await button(schedule,/Ακυρωμένες ή στο αρχείο/).click();
    assert.equal(await sessions.count(),0);
    await filters.getByRole('searchbox').fill('');
    assert.match(await sessions.first().innerText(),/Ακυρωμένη/);
    assert.equal(await schedule.getByTestId('admin-training-analysis-open').count(),0);
    await button(filters,'Καθαρισμός').press('Enter');
    assert.equal(await sessions.count(),2);
    await capture('schedule',schedule);
    await go('/admin/schedule?group_id='+group.id+'&view=plans');
    await page.getByTestId('academy-private-training-plans').waitFor();
    assert.equal(await page.getByTestId('admin-new-training-series').count(),0);
    record('Coach schedule search combines with status and preserves active session actions');
    user.role='manager';user.permissions=['academy:read','training:read','training:write'];
    await go('/admin/schedule?group_id='+group.id+'&view=plans');
    await page.getByTestId('admin-new-training-series').click();
    const series=page.getByTestId('admin-training-series');
    await series.getByLabel('Έναρξη σεζόν').fill(seriesDate(7));
    await series.getByLabel('Λήξη σεζόν').fill(seriesDate(28));
    const weekday=(new Date(seriesDate(7)+'T12:00:00Z').getUTCDay()+6)%7;
    await series.locator('.series-slots input[type=checkbox]').nth(weekday).check();
    const preview=button(series,/Έλεγχος & προεπισκόπηση 4/);
    const confirm=series.getByRole('checkbox',{name:/Επιβεβαιώνω τη δημιουργία/});
    overlap=true;
    await preview.click();
    await button(series,'Συγκρούσεις · 1').click();
    assert.equal(await series.locator('.series-preview li').count(),1);
    await button(series,'Νέες · 3').click();
    assert.equal(await confirm.count(),0);
    await capture('season-conflict',series);
    overlap=false;
    await preview.click();
    await confirm.check();
    await series.getByLabel('Τίτλος',{exact:true}).fill('Έλεγχος πάσας');
    assert.equal(await confirm.count(),0);
    assert.equal(draftWrites.length,0);
    await preview.click();
    await confirm.check();
    let release;
    holdWrite=new Promise(resolve=>{release=resolve;});
    try{
      await button(series,/Δημιουργία 4 προπονήσεων/).click();
      await button(series,/Διακοπή μετά/).waitFor();
      await page.getByRole('link',{name:'Προπονητική μεθοδολογία',exact:true}).last().click();
      assert.equal(new URL(page.url()).pathname,'/admin/schedule');
    }finally{release();holdWrite=null;}
    await series.getByRole('alert').filter({hasText:'Σύγκρουση προγράμματος'}).waitFor();
    assert.deepEqual(draftWrites.map(row=>row.day),[seriesDate(7),seriesDate(14)]);
    assert.ok(draftWrites.every(row=>row.group_id===group.id&&row.archive===false&&row.expected_version===0));
    const result=series.getByTestId('series-result');
    assert.equal(await result.locator('progress').getAttribute('value'),'1');
    assert.match(await result.innerText(),/Χωρίς προσπάθεια · 2/);
    assert.equal(await confirm.count(),0);
    await preview.click();
    await button(series,'Υπάρχουν ήδη · 1').click();
    assert.equal(await confirm.count(),0);
    await button(series,'Νέες · 3').click();
    assert.equal(await confirm.isChecked(),false);
    assert.equal(draftWrites.length,2);
    await confirm.check();
    holdWrite=new Promise(resolve=>{release=resolve;});
    try{
      await button(series,/Δημιουργία 3 προπονήσεων/).click();
      await button(series,/Διακοπή μετά/).click();
    }finally{release();holdWrite=null;}
    await series.getByRole('alert').filter({hasText:'σταμάτησε'}).waitFor();
    assert.equal(draftWrites.length,3);
    assert.equal(draftWrites[2].day,seriesDate(14));
    assert.equal(await result.locator('progress').getAttribute('value'),'1');
    assert.match(await result.innerText(),/Χωρίς προσπάθεια · 2/);
    await button(series,'‹ Προπονήσεις').click();
    record('Season drafts block overlaps and departure, invalidate review, stop on conflict or request and skip exact matches');
    onSchedule=false;
    user.role='manager';user.permissions=['teams:write','teams:read'];user.organizations=[{id:team,name:'ΛΕΥΤΕΡΙΑ FC'}];
    await go('/admin/staff');
    const coaches=page.getByTestId('admin-coach-directory'),list=coaches.getByTestId('admin-coaches-list');
    const coachSearch=coaches.getByRole('searchbox'),assignment=coaches.getByRole('combobox',{name:'Ανάθεση'});
    await assignment.waitFor();
    const directoryReads=coachReads;
    await assignment.selectOption('no');
    assert.deepEqual(await list.locator('strong').allTextContents(),['Άρης Νικολάου']);
    await button(coaches,'Καθαρισμός').click();
    assert.ok(await coachSearch.evaluate(el=>el===document.activeElement));
    await coachSearch.fill('νεων μαριος');
    await coaches.getByRole('combobox',{name:'Ταξινόμηση'}).selectOption({label:'Περισσότερα τμήματα'});
    const assign=button(list,'Αλλαγή ανάθεσης');
    await assign.press('Enter');
    const choices=coaches.getByRole('checkbox');
    await choices.first().waitFor();
    assert.equal(await choices.count(),2);
    assert.ok(await choices.first().evaluate(el=>{
      const bounds=el.getBoundingClientRect();
      return el===document.activeElement&&bounds.top>=0&&bounds.bottom<=innerHeight;
    }));
    assert.ok(await button(coaches,'Αποθήκευση').isDisabled());
    await choices.first().press('Space');
    assert.match(await coaches.getByTestId('coach-assignment-changes').innerText(),/Αφαίρεση · Ανδρών/);
    assert.ok(await choices.last().isChecked());
    assert.ok(await assignment.isDisabled()&&await coachSearch.isDisabled()&&await button(coaches,'Επόμενη').isDisabled());
    await capture('coaches',coaches);
    await button(coaches,'Ακύρωση').press('Enter');
    await assign.waitFor();
    assert.ok(await assign.evaluate(el=>el===document.activeElement));
    await assign.click();
    assert.ok(await choices.first().isChecked());
    assert.deepEqual(coachSaves,[]);
    await choices.first().uncheck();
    await Promise.all([
      page.waitForResponse(r=>new URL(r.url()).pathname==='/api/admin/football/coaches'&&r.ok()),
      button(coaches,'Αποθήκευση').click()
    ]);
    await assign.waitFor();
    assert.deepEqual(coachSaves,[{staff_id:'staff-0',expected_group_ids:['squad-a','squad-b'],group_ids:['squad-b']}]);
    const conflict=coaches.getByTestId('admin-coach-assignment-error');
    assert.ok(await conflict.isVisible(),'An assignment conflict must remain visible after the reload');
    assert.match(await conflict.innerText(),/δεν αποθηκεύτηκε/);
    assert.ok(await conflict.evaluate(el=>el===document.activeElement));
    assert.equal(await coaches.getByTestId('admin-coach-assignment-editor').count(),0);
    assert.equal(await coachSearch.inputValue(),'νεων μαριος');
    assert.equal(await coaches.getByTestId('admin-coach-assignment-success').count(),0);
    await coachSearch.fill('Προπονητής 20');
    await coaches.getByText('Δεν βρέθηκαν προπονητές σε αυτή τη σελίδα.').waitFor();
    await button(coaches,'Επόμενη').click();
    await list.getByText('Προπονητής 20').waitFor();
    assert.equal(await conflict.count(),0);
    assert.equal(coachReads,directoryReads+2);

    user.permissions.push('academy:write','academy:read');
    user.organizations.push({id:academy,name:'Ακαδημία'});
    await go('/admin/staff');
    const organization=page.getByTestId('admin-staff-organization');
    await organization.selectOption(team);
    await coachSearch.fill('νεων μαριος');
    await assign.click();
    await choices.first().uncheck();
    await button(coaches,'Αποθήκευση').click();
    await coaches.getByText('Δεν βρέθηκαν προπονητές σε αυτή τη σελίδα.').waitFor();
    assert.equal(coachSaves.length,2);
    assert.ok(await conflict.evaluate(el=>el===document.activeElement));
    await button(coaches,/Εμφάνιση προπονητή · Μάριος Ιωάννου/).press('Enter');
    await list.locator('[data-edit-coach]:focus').waitFor();
    assert.equal(await coachSearch.inputValue(),'Μάριος Ιωάννου');
    await assign.click();
    assert.deepEqual(await choices.evaluateAll(items=>items.map(input=>input.checked)),[false,false]);
    await choices.first().check();await choices.last().check();
    assert.match(await coaches.getByTestId('coach-assignment-changes').innerText(),/Προσθήκη · Ανδρών, Νέων/);
    await button(coaches,'Αποθήκευση').click();
    await page.locator('[data-testid="admin-coach-assignment-error"],[data-testid="admin-coach-assignment-success"]').first().waitFor();
    assert.deepEqual(coachSaves[2],{staff_id:'staff-0',expected_group_ids:[],group_ids:['squad-a','squad-b']});
    assert.equal(await coaches.getByTestId('admin-coach-assignment-success').count(),0,'Duplicate groups cannot prove success');
    await conflict.waitFor();
    await assign.waitFor();
    assert.equal(coachSaves.length,3);
    await capture('coaches-recovery',coaches);
    record('Coach conflict reloads changed assignments, requires explicit retry and rejects duplicate receipts');

    const old=holdCoach();
    await assign.click();await choices.first().check();
    await button(coaches,'Αποθήκευση').click();await old.sent;
    await organization.selectOption(academy);
    await assignment.waitFor();
    assert.equal(await conflict.count(),0);
    await organization.selectOption(team);
    await coachSearch.fill('μαριος');
    await assign.click();await choices.last().check();
    const latest=holdCoach();
    await button(coaches,'Αποθήκευση').click();await latest.sent;
    const beforeLateReply=coachReads;
    const expired=page.waitForResponse(r=>r.url().includes('coach-assignments')&&r.status()===401);
    old.respond(401);
    await (await expired).finished();
    await page.evaluate(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))));
    assert.equal(await organization.inputValue(),team);
    assert.ok(await choices.last().isChecked()&&await choices.last().isDisabled());
    assert.equal(await conflict.count(),0);
    assert.equal(coachReads,beforeLateReply);
    latest.respond(200);
    await coaches.getByTestId('admin-coach-assignment-success').waitFor();
    await assign.waitFor();
    assert.deepEqual(coachSaves.slice(3).map(s=>s.group_ids),[['squad-a'],['squad-b']]);
    assert.equal(coachReads,beforeLateReply+1);
    record('An obsolete coach write cannot expire the replacement scope or unlock its pending save');
    // A valid manager may still lack access to this specific assignment.
    const denied=holdCoach();
    await assign.click();await choices.first().check();
    await button(coaches,'Αποθήκευση').click();await denied.sent;
    const refreshed=page.waitForResponse(r=>new URL(r.url()).pathname==='/api/admin/auth/me'&&r.ok());
    denied.respond(403);
    await (await refreshed).finished();
    await conflict.filter({hasText:'Δεν επιτρέπεται η αλλαγή αυτής της ανάθεσης'}).waitFor();
    await page.locator('[data-testid="admin-coach-assignment-error"]:focus').waitFor();
    assert.equal(await organization.inputValue(),team);
    assert.equal(await coaches.getByTestId('admin-coach-assignment-editor').count(),0);
    assert.equal(await coaches.getByTestId('admin-coach-assignment-success').count(),0);
    assert.equal(coachSaves.length,6);
    await assign.click();
    assert.deepEqual(await choices.evaluateAll(items=>items.map(input=>input.checked)),[false,true]);
    await button(coaches,'Ακύρωση').click();
    record('A denied assignment closes the editor, preserves saved groups and explains the denial after revalidation');
    const beforeDenied=coachReads;
    user.role='school_manager';user.permissions=['playerx:read'];user.organizations=[{id:academy,name:'Ακαδημία'}];
    await go('/admin/staff');
    await page.waitForURL(url=>url.pathname==='/admin/playerx');
    assert.equal(await coaches.count(),0);
    assert.equal(coachReads,beforeDenied);
    record('Coach directory preserves focus, assignments on cancel, conflict alerts after reload, pagination and role gates');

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
    const library=page.getByRole('region',{name:'Βιβλιοθήκη σχολής'}),title=library.getByRole('searchbox');
    await library.locator('li').first().waitFor();
    const searchReads=queries.length;
    await library.getByRole('combobox',{name:'Σειρά στη σελίδα'}).selectOption({label:'Τίτλος Α–Ω'});
    assert.deepEqual(await library.locator('li strong').allTextContents(),['Αλλαγή πλευράς','Πρώτη επαφή']);
    await title.fill('Προσχέδιο');
    await capture('school-library',library);
    await button(library,'Αναίρεση αλλαγής').click();
    assert.equal(await title.inputValue(),'');
    assert.equal(queries.length,searchReads);
    await title.fill('Δοκιμή');
    await title.press('Enter');
    await library.getByText('Δεν βρέθηκε υλικό με αυτά τα φίλτρα.').waitFor();
    assert.equal(queries.at(-1).q,'Δοκιμή');
    assert.equal(queries.at(-1).status,'approved');
    await title.fill('Άλλο');
    await button(library,'Αναίρεση αλλαγής').click();
    assert.equal(await title.inputValue(),'Δοκιμή');
    assert.equal(queries.length,searchReads+1);
    record('School library orders the current page locally and keeps draft and submitted title distinct');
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
    await go('/footvers-admin?section=pages');
    const official=page.getByTestId('footvers-official-pages'),fixtures=official.locator('li');
    const matchSearch=official.getByRole('searchbox');
    await official.getByRole('combobox',{name:'Ταξινόμηση'}).selectOption({label:'Χρονολογικά'});
    assert.match(await fixtures.first().innerText(),/Άρης/);
    await official.getByRole('combobox',{name:'Κατάσταση αγώνα'}).selectOption('Live');
    await matchSearch.fill('αρης λευτερια');
    assert.equal(await fixtures.count(),1);
    await capture('official-matches',official);
    let confirmation='';
    page.once('dialog',async dialog=>{confirmation=dialog.message();await dialog.dismiss();});
    await button(official,/Κοινοποίηση ·/).press('Enter');
    assert.match(confirmation,/ΛΕΥΤΕΡΙΑ – Άρης/);
    await official.getByRole('combobox',{name:'Προβολή'}).selectOption('shared');
    await official.getByText('Δεν βρέθηκαν αγώνες με αυτά τα φίλτρα.').waitFor();
    assert.equal(await fixtures.locator('button').count(),0);
    await button(official,/Ακαδημία/).click();
    await button(official,/ΛΕΥΤΕΡΙΑ/).click();
    assert.equal(await matchSearch.inputValue(),'');
    assert.equal(await fixtures.count(),3);
    assert.match(await fixtures.first().innerText(),/Πάφος/);
    assert.equal(writes.length,1);
    await official.getByRole('combobox',{name:'Ταξινόμηση'}).selectOption({label:'Χρονολογικά'});
    page.once('dialog',dialog=>dialog.accept());
    await button(fixtures.first(),/Κοινοποίηση ·/).click();
    await official.getByText(/Η σελίδα ή ο αγώνας άλλαξε/).waitFor();
    assert.equal(await fixtures.count(),0);
    assert.deepEqual(writes.slice(1),[{page_id:team,fixture_id:'m2',revision:4,shared:true}]);
    record('Official page filters preserve fixture identity, cancel sharing, clear stale results and reset between sources');
    assert.deepEqual(errors,[]);
    record('FootVers page, campaign, funding and placement links, unavailable data, retry and genuine zero');
    return {checks,screenshots};
  }catch(error){
    throw new Error('Admin dashboards '+name+' '+page.url()+' '+JSON.stringify(errors)+' '+error.message,{cause:error});
  }finally{await context.close();}
}
