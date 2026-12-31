import assert from 'node:assert/strict';
import path from 'node:path';

// Local fixtures exercise the routed Svelte screens. POST is limited to scoped reads.
export async function verifyOperations(browser,base,artifacts,{name,width,height}){
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(base).hostname));
  const context=await browser.newContext({viewport:{width,height},locale:'el-GR',reducedMotion:'reduce',serviceWorkers:'block'});
  const page=await context.newPage();
  page.setDefaultTimeout(20000);
  const errors=[],screenshots=[],checks=[];
  const id=n=>'11111111-1111-4111-8111-'+String(n).padStart(12,'0');
  const academy='lefteria_fc_academy',team='lefteria_fc';
  const user={role:'super_admin',id:id(90),name:'Δοκιμή',username:'demo',permissions:['*:*'],
    organizations:[{id:academy,name:'Ακαδημία'},{id:team,name:'Πρώτη ομάδα'}]};
  const stamp='2026-12-01T10:00:00Z';
  const learners=[1,4,8].map((n,i)=>({organization_id:academy,learner_id:id(i+1),display_name:'PX-'+String(i+1).padStart(12,'0'),
    kind:'academy_player',access:'active',revision:1,age_band:null,position:null,started_at:null,joined_at:stamp,
    assigned_units:2,completed_lessons:n,assessments:0}));
  const plans=[1,4].map((n,i)=>({name:i?'Ετήσιο':'Μηνιαίο',plan_id:id(31),revision:i+1,status:'published',
    changed_at:stamp,amount_cents:1000,duration_days:30,settled_count:n,reversed_count:i,net_cents:(n-i)*1000,pending_count:i}));
  let directoryReads=0,historyReads=0,caseReads=0,reportReads=0;
  let compactContact=false;
  const compactMessage='Ερώτηση για προπονήσεις. Ποιες ώρες είναι διαθέσιμες;';
  const reportedPost=n=>({
    first_at:stamp,batch:id(61+n),
    post:{id:id(71+n),body:'Δοκιμή '+n,revision:n,tags:[],images:[1],video:null,
      audience:'public',state:'published',created_at:stamp,changed_at:stamp,published_at:stamp,
      own:false,liked:false,likes_count:0,comments_count:0,
      author:{member_id:id(58),handle:null,display_name:'Ίδιος συντάκτης',avatar_url:null}},
    reasons:n===1?[{reason:'child_safety',count:1},{reason:'spam',count:4}]:[{reason:'spam',count:3}]
  });
  page.on('pageerror',err=>errors.push(err.message));
  await page.route('**/api/admin/**',route=>{
    const req=route.request(),url=new URL(req.url()),key=url.pathname.slice('/api/admin/'.length);
    const send=(json,status=200)=>route.fulfill({status,json});
    if(req.method()==='POST'&&key==='playerx/learners/search'&&user.role==='school_manager'&&
        req.postDataJSON().organization_id===academy){
      directoryReads++;
      return send({organization_id:academy,total:3,active:3,paused:0,items:learners});
    }
    if(user.role==='footvers_manager'&&url.searchParams.get('organization_id')===team){
      if(req.method()==='POST'&&key==='footvers/moderation/safety-cases/inbox'&&
         req.postDataJSON().view==='overview'&&req.postDataJSON().after===null){
        caseReads++;
        return send({view:'all',items:[],total:0,mine:0,urgent:0,unassigned:0,next_after:null});
      }
      if(req.method()==='GET'&&key==='footvers/moderation/reports'&&url.searchParams.get('offset')==='0'){
        reportReads++;
        return send({items:[reportedPost(1),reportedPost(2)],next_offset:null});
      }
    }
    if(req.method()!=='GET'){errors.push(req.method()+' '+key);return send({},405);}
    if(key==='auth/me')return send({user,expires_at:'2090-01-01T00:00:00Z'});
    if(key==='auth/setup')return send({available:false});
    if(key==='auth/profile/photo')return send({},404);
    const owner=url.searchParams.get('organization_id');
    if(key==='website/contact-inbox'&&user.role==='super_admin'){
      const offset=Number(url.searchParams.get('offset')),limit=Number(url.searchParams.get('limit'));
      const row={organization_id:owner,id:id(owner===academy?10:11),sender_name:owner===academy?'Δοκιμή':'Γραμματεία',
        sender_email:'visitor@example.test',subject:'general',message:owner===academy?(compactContact?compactMessage:'Ερώτηση για προπονήσεις. '+'Ποιες ώρες είναι διαθέσιμες για το τμήμα μας; '.repeat(24)):'Συνεργασία',
        archived:owner===team,received_at:stamp};
      return send({organization_id:owner,offset,limit,total:1,items:[row]});
    }
    if(key==='pos/sites')return send({organization_id:owner,sites:[]});
    if(key==='hub/playerx-progress')return send({organization_id:academy,learners:3,assigned_units:6,completed_lessons:13,assessments:0});
    if(key.startsWith('playerx/learners/')&&owner===academy){
      const learner=learners.find(r=>key==='playerx/learners/'+r.learner_id);
      if(learner)return send({organization_id:academy,learner,history:[],units:learner===learners[1]?[
        {unit_number:1,title:'Πρώτη επαφή',lesson_count:3,completed_lessons:3,assessed:false,released_at:stamp},
        {unit_number:2,title:'Πάσα',lesson_count:4,completed_lessons:1,assessed:false,released_at:stamp}
      ]:[]});
    }
    if(key==='footvers/finance/subscription-history'&&owner===team){
      historyReads++;
      return send({requests_enabled:false,bank_transfer:false,card:true,payment_status:'current',
        pending_count:1,settled_count:5,reversed_count:1,net_cents:4000,history:plans});
    }
    errors.push(key);return send({},404);
  });
  const go=route=>page.goto(new URL(route,base).href,{waitUntil:'domcontentloaded'});
  const button=(inside,name)=>inside.getByRole('button',{name,exact:true});
  async function check(label,area){
    await page.evaluate(()=>document.fonts.ready);
    assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+1),label);
    assert.ok(await area.evaluate(el=>el.scrollWidth<=el.clientWidth+1),label+' overflows');
    if(artifacts){
      const filename='ops-'+label+'-'+name+'.png';
      await page.screenshot({path:path.join(artifacts,filename),animations:'disabled'});
      screenshots.push(filename);
    }
    checks.push({name:label,viewport:name,status:'passed'});
  }
  try{
    await go('/admin/marketing/contact-inbox');
    const contacts=page.getByTestId('website-contact-inbox');
    await contacts.locator('article').nth(1).waitFor();
    const readMore=contacts.getByRole('button',{name:/^Διάβασε περισσότερα/});
    await readMore.waitFor();
    assert.equal(await readMore.count(),1,'Only a clipped message should have a disclosure');
    const copy=page.locator('[id="'+await readMore.getAttribute('aria-controls')+'"]');
    const collapsed=await copy.evaluate(el=>el.clientHeight);
    await readMore.click();
    const collapse=contacts.getByRole('button',{name:/^Λιγότερα/});
    assert.equal(await collapse.getAttribute('aria-expanded'),'true');
    assert.ok(await copy.evaluate(el=>el.clientHeight)>collapsed);
    await collapse.click();
    assert.equal(await readMore.getAttribute('aria-expanded'),'false');
    // Simulate a narrow layout followed by wider reflow while expanded.
    compactContact=true;
    await go('/admin/marketing/contact-inbox');
    const compactCopy=contacts.getByText(compactMessage,{exact:true});
    await compactCopy.waitFor();
    await compactCopy.evaluate(el=>el.style.maxWidth='72px');
    await readMore.waitFor();
    await readMore.focus();
    await page.keyboard.press('Enter');
    await collapse.waitFor();
    await compactCopy.evaluate(el=>el.style.removeProperty('max-width'));
    await collapse.focus();
    const beforeScroll=await page.evaluate(()=>window.scrollY);
    await page.keyboard.press('Enter');
    await readMore.waitFor({state:'detached'});
    assert.ok(await compactCopy.evaluate(el=>document.activeElement===el&&el.scrollHeight<=el.clientHeight+1),
      'Collapsing after reflow must retain meaningful focus and full text');
    assert.equal(await compactCopy.innerText(),compactMessage);
    assert.ok(await page.evaluate(()=>window.scrollY)<=beforeScroll+1,'Reflow must not scroll down to a removed disclosure');
    compactContact=false;
    await go('/admin/marketing/contact-inbox');
    await contacts.locator('article').nth(1).waitFor();
    const search=contacts.getByLabel('Αναζήτηση στη σελίδα');
    await search.fill('ΠΡΟΠΟΝΗΣΕΙΣ δοκιμη');await search.press('Enter');
    assert.equal(await contacts.locator('article').count(),1);
    await contacts.getByRole('button',{name:/Αρχείο/}).click();
    assert.equal(await contacts.locator('article').count(),0);
    await page.evaluate(hash=>location.hash=hash,'message-'+id(11));
    await contacts.locator('article:focus').waitFor();
    assert.equal(await contacts.locator('article:focus').getAttribute('id'),'message-'+id(11));
    assert.equal(await search.inputValue(),'');
    await search.fill('δοκιμη');
    await contacts.getByLabel('Παραλήπτης').selectOption(academy);
    await page.waitForURL(u=>u.searchParams.get('organization_id')===academy);
    await contacts.locator('article').waitFor();
    assert.equal(await search.inputValue(),'');
    await page.getByTestId('admin-inbox-bell').click();
    const popup=page.getByTestId('admin-inbox-popup');
    await popup.getByLabel('Προβολή ειδοποιήσεων').selectOption('pending');
    assert.equal(await popup.locator('a').count(),1);
    assert.equal(await popup.getByText('Ενεργά μηνύματα ιστοσελίδας').count(),1);
    await check('club-inbox',popup);
    await page.keyboard.press('Escape');
    await go('/admin/footvers?tab=subscription-history');
    const history=page.getByTestId('footvers-subscription-history');
    await history.locator('ol li').nth(1).waitFor();
    const totals=await history.locator('.metrics').innerText();
    await history.getByLabel('Ταξινόμηση').selectOption({label:'Μεγαλύτερο καθαρό ποσό'});
    assert.match(await history.locator('ol li').first().innerText(),/Ετήσιο/);
    await history.getByLabel('Όνομα πλάνου').fill('ετησιο');
    assert.equal(await history.locator('ol li').count(),1);
    assert.equal(await history.locator('.metrics').innerText(),totals);
    await button(history,'Καθαρισμός').click();
    assert.equal(await history.locator('ol li').count(),2);
    await history.getByRole('button',{name:/Αντιλογισμοί/}).click();
    assert.equal(await history.getByRole('combobox',{name:'Κίνηση',exact:true}).inputValue(),'reversed');
    assert.equal(await history.locator('ol li').count(),1);
    assert.equal(await history.getByRole('heading',{name:'Εκδόσεις πλάνων'}).evaluate(el=>el===document.activeElement),true);
    assert.equal(historyReads,1);
    await check('footvers-history',history);
    user.role='footvers_manager';user.permissions=['footvers:manage'];
    await go('/footvers-admin?section=reports');
    const queue=page.getByRole('region',{name:'Αναφορές φιλάθλων'});
    const reasons=queue.getByRole('navigation',{name:'Αναφορές ανά λόγο'});
    const spam=button(reasons,/Ανεπιθύμητο περιεχόμενο/);
    await spam.waitFor();
    await page.getByRole('navigation',{name:'Φίλτρα υποθέσεων'}).waitFor();
    assert.match(await spam.innerText(),/Αναφορές · 7/);
    assert.match(await spam.innerText(),/Αναρτήσεις · 2/);
    assert.match(await reasons.getByRole('button').first().innerText(),/Ασφάλεια παιδιού/);
    await reasons.scrollIntoViewIfNeeded();
    await check('footvers-report-summary',queue);
    const snapshot=()=>page.evaluate(()=>({
      url:location.href,length:history.length,local:{...localStorage},session:{...sessionStorage},
      titles:[...document.querySelectorAll('h3[id^="report-"]')].map(node=>node.id)
    }));
    const baseline=await snapshot();
    assert.deepEqual(baseline.titles,['report-'+id(62),'report-'+id(63)]);
    for(const [index,step] of [1,2,1].entries()){
      if(index===1)await button(queue,'Επόμενη σχετική ανάρτηση').press('Enter');
      else await spam.press('Enter');
      await queue.locator('h3:focus').waitFor();
      assert.equal(await queue.locator('h3:focus').getAttribute('id'),'report-'+id(61+step));
      assert.equal(await queue.getByRole('status').innerText(),'Ανεπιθύμητο περιεχόμενο · '+step+' από 2');
      assert.deepEqual(await snapshot(),baseline);
      if(index===1){
        await button(queue,'Πίσω στη σύνοψη').press('Enter');
        assert.equal(await spam.evaluate(el=>el===document.activeElement),true);
      }
    }
    assert.equal(await queue.locator('button[aria-expanded=true]').count(),0);
    assert.deepEqual([reportReads,caseReads],[1,1]);
    await button(queue,'Ανανέωση αναφορών').click();
    await spam.waitFor();
    assert.equal(await queue.getByRole('status').innerText(),'');
    await spam.click();
    assert.equal(await queue.locator('h3:focus').getAttribute('id'),'report-'+id(62));
    assert.deepEqual([reportReads,caseReads],[2,1]);
    user.role='school_manager';user.permissions=['playerx:read'];user.organizations=user.organizations.slice(0,1);
    await go('/admin/playerx?organization_id='+academy+'#px-learners');
    const school=page.getByRole('region',{name:'Διαχείριση μαθητών'});
    const cards=school.locator('button.member');
    await cards.nth(2).waitFor();
    await school.locator('details.report summary').click();
    const report=school.getByRole('group',{name:'Πρόοδος τρέχουσας σελίδας'});
    const empty=button(report,/Χωρίς ανάθεση/);
    await empty.click();
    assert.equal(await cards.count(),0);
    await empty.click();
    assert.equal(await cards.count(),3);
    await check('playerx-page-report',school);
    await school.getByLabel('Ταξινόμηση').selectOption({label:'Περισσότερα μαθήματα'});
    assert.match(await cards.first().innerText(),/PX-000000000003/);
    await cards.first().press('Enter');
    await button(school,'Επόμενος μαθητής').click();
    await school.getByRole('heading',{name:learners[1].display_name}).waitFor();
    await school.getByRole('searchbox',{name:'Αριθμός ή τίτλος'}).fill('πασα');
    assert.equal(await school.locator('article').count(),1);
    assert.match(await school.locator('article').innerText(),/Πάσα/);
    const lessons=school.getByRole('progressbar',{name:'Ολοκληρωμένα μαθήματα'});
    assert.equal(await lessons.getAttribute('value'),'4');
    assert.equal(await lessons.getAttribute('max'),'7');
    await check('playerx-learner-units',school);
    await button(school,'Μαθητές').click();
    await school.locator('button.member:focus').waitFor();
    assert.equal(await cards.nth(1).evaluate(el=>el===document.activeElement),true);
    assert.equal(directoryReads,1);
    await check('playerx-learners',school);
    user.role='accountant';user.permissions=['finance:read'];
    await go('/admin/footvers?tab=subscription-history');
    await page.getByText('Δεν έχεις πρόσβαση σε αυτή την ενότητα').waitFor();
    assert.equal(historyReads,1);
    assert.deepEqual(errors,[]);
    return {screenshots,checks};
  }catch(error){
    throw Error('Operations '+name+' '+page.url()+' '+JSON.stringify(errors)+' '+error.message,{cause:error});
  }finally{await context.close();}
}
