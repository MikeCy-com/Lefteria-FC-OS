import assert from 'node:assert/strict';
import path from 'node:path';

/** Actual /admin routes with isolated API fixtures; no credentials or real providers. */
export async function verifyAdminNavigation(browser,base,artifacts) {
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(base).hostname),'Admin audit must be isolated');
  const checks=[],screenshots=[];
  const academy='lefteria_fc_academy',club='lefteria_fc';
  const actor='11111111-1111-4111-8111-111111111119';
  const organizations=[{id:academy,name:'Lefteria FC Academy'},{id:club,name:'Lefteria FC'}];
  const makeUser=(role='super_admin',permissions=['*:*'],id=actor)=>({id,username:'synthetic-admin',name:'Alex · Δοκιμή',role,permissions,organizations});
  const titles=['Πάσα και κίνηση σε τρίγωνο','Παιχνίδι κατοχής 4 εναντίον 4'];
  const drills=titles.map((title,index)=>({id:`11111111-1111-4111-8111-11111111113${index}`,
    organization_id:academy,title,category:index?'game':'technical',age_band:'u9-u11',duration_minutes:20,
    objective:'Πρώτη επαφή, συνεργασία και κίνηση στον ελεύθερο χώρο.',
    instructions:'Οι παίκτες συνεργάζονται με πάσες και αλλάζουν θέση μετά την επαφή.',
    status:'approved',version:4,difficulty:'intermediate',coaching_content:{summary:'Συνδυασμοί με την μπάλα και σωστές αποφάσεις.',
      topic_tags:'Πάσα, Συνεργασία, Κίνηση',min_players:6,max_players:10,recommended_players:8,intensity:'medium',
      setup:'Οργανώστε δύο ομάδες στον διαθέσιμο χώρο.',equipment:'Μπάλες, κώνοι και διακριτικά.',
      animation:{version:1,objects:['player','player','player','opponent','ball','cone','cone'],frames:[
        {seconds:3,positions:[{x:20,y:50},{x:50,y:25},{x:75,y:70},{x:48,y:52},{x:24,y:50},{x:30,y:20},{x:70,y:80}]},
        {seconds:3,positions:[{x:45,y:35},{x:70,y:40},{x:55,y:75},{x:60,y:50},{x:68,y:40},{x:30,y:20},{x:70,y:80}]}
      ]}}}));

  for(const viewport of [{name:'desktop',width:1440,height:1000},{name:'phone',width:390,height:844},{name:'small-phone',width:320,height:740}]) {
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},locale:'el-GR',reducedMotion:'reduce'});
    const page=await context.newPage();page.setDefaultTimeout(15000);
    let user=makeUser(),anonymous=false,catalogueState='ok';
    const errors=[],unexpected=[],writes=[],reads=[];
    page.on('pageerror',error=>errors.push(error.message));
    const capture=async name=>{
      if(!artifacts)return;
      const filename=`admin-navigation-${name}-${viewport.name}.png`;
      await page.evaluate(async()=>{await document.fonts.ready;await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)));});
      await page.screenshot({path:path.join(artifacts,filename),fullPage:!['drawer','directory','search','empty-search','restricted-search'].includes(name),animations:'disabled'});
      screenshots.push(filename);
    };
    const fit=async label=>{
      const overflow=await page.evaluate(()=>document.documentElement.scrollWidth>document.documentElement.clientWidth+2);
      assert.equal(overflow,false,label+' overflows at '+viewport.name);
    };
    const record=name=>checks.push({name,viewport:viewport.name,status:'passed'});
    await page.route('**/api/admin/**',async route=>{
      const request=route.request(),url=new URL(request.url()),pathname=url.pathname.replace(/\/$/,'');
      const send=(status,json)=>route.fulfill({status,json});
      if(request.method()==='GET')reads.push(pathname);else writes.push(request.method()+' '+pathname);
      if(pathname==='/api/admin/auth/me')return anonymous?send(401,{}):send(200,{user,expires_at:'2090-01-01T00:00:00Z'});
      if(pathname==='/api/admin/auth/setup'&&request.method()==='GET')return send(200,{available:false});
      if(pathname==='/api/admin/auth/profile/photo')return send(404,{code:'synthetic_no_profile_photo'});
      if(pathname==='/api/admin/website/contact-inbox')return send(200,{organization_id:url.searchParams.get('organization_id'),offset:0,limit:25,total:0,items:[]});
      if(pathname==='/api/admin/communications/announcement-drafts')return send(200,{organization_id:url.searchParams.get('organization_id'),drafts:[]});
      if(pathname==='/api/admin/communications/app-announcements')return send(200,{organization_id:url.searchParams.get('organization_id'),announcements:[]});
      if(pathname==='/api/admin/hub/editorial')return send(200,{organization_id:url.searchParams.get('organization_id'),items:[]});
      // Navigation remains usable when the existing School service is unavailable.
      // These fixtures exercise entry and scope, not calendar business operations.
      if(['/api/admin/hub/school-calendar','/api/admin/hub/school-cadence','/api/admin/hub/school-assessment'].includes(pathname))
        return send(503,{code:'synthetic_school_service_unavailable'});
      if(pathname==='/api/admin/academy/drills')return catalogueState==='error'?send(503,{code:'synthetic_unavailable'}):
        send(200,{organization_id:academy,drills:catalogueState==='empty'?[]:drills,next_offset:null});
      if(pathname==='/api/admin/finance/payabl/status')return send(200,{configured:false,environment:'sandbox',payment_links:false,subscriptions:false,employee_card_payouts:false,refunds:false,live_transactions:false});
      if(pathname==='/api/admin/finance/payabl/payment-requests')return send(200,{organization_id:url.searchParams.get('organization_id'),payments:[]});
      if(pathname==='/api/admin/football/players')return send(200,{organization_id:url.searchParams.get('organization_id'),ready:true,offset:0,limit:50,total:0,players:[]});
      if(pathname==='/api/admin/finance/payabl/training-fees')return send(200,{organization_id:url.searchParams.get('organization_id'),fees:[]});
      if(pathname==='/api/admin/finance/overview')return send(200,{organization_id:url.searchParams.get('organization_id'),month:url.searchParams.get('month')+'-01',currency:'EUR',scope:'organization',is_statutory_statement:false,
        academy_training_fees:{issued_count:0,issued_cents:0,paid_cents:0,open_cents:0,review_cents:0,cancelled_count:0,cancelled_cents:0},
        general_charges:{issued_count:0,issued_cents:0,collected_cents:0,outstanding_cents:0,overdue_count:0},payabl_sandbox:{request_count:0,confirmed_count:0,review_count:0}});
      if(pathname==='/api/admin/finance/supplier-bills')return send(200,{organization_id:url.searchParams.get('organization_id'),month:url.searchParams.get('month')+'-01',currency:'EUR',is_cash_payment:false,is_general_ledger:false,
        summary:{bill_count:1,gross_amount_cents:4500},bills:[{id:'11111111-1111-4111-8111-111111111140',supplier_name:'Δοκιμαστικός προμηθευτής',invoice_reference:'SYNTHETIC-01',description:'Δοκιμαστικός εξοπλισμός',category:'equipment',bill_date:url.searchParams.get('month')+'-01',gross_amount_cents:4500,city_id:null,location_id:null,recorded_at:'2026-01-01T00:00:00Z'}],sites:[]});
      if(pathname==='/api/admin/finance/supplier-payments')return send(200,{organization_id:url.searchParams.get('organization_id'),month:url.searchParams.get('month')+'-01',currency:'EUR',bank_verified:false,bank_refund_recorded:false,is_general_ledger:false,
        summary:{bill_count:1,obligations_cents:4500,approved_manual_cents:0,approved_credit_cents:0,pending_credit_cents:0,net_payables_cents:4500,remaining_cents:4500,pending_evidence_cents:0},
        bills:[{id:'11111111-1111-4111-8111-111111111140',supplier_name:'Δοκιμαστικός προμηθευτής',invoice_reference:'SYNTHETIC-01',bill_date:url.searchParams.get('month')+'-01',gross_amount_cents:4500,approved_manual_cents:0,approved_credit_cents:0,net_payable_cents:4500,remaining_cents:4500,pending_evidence_cents:0,city_id:null,location_id:null}],requests:[],credit_notes:[],reversals:[]});
      unexpected.push(request.method()+' '+pathname);return send(503,{code:'unexpected_fixture_request'});
    });
    const trigger=page.getByTestId('admin-tool-search-trigger');
    const dialog=page.getByTestId('admin-tool-search-dialog');
    const input=page.getByTestId('admin-tool-search-input');
    const resultLinks=page.getByTestId('admin-tool-search-results').locator('[data-tool-result]');
    const open=async()=>{await trigger.click();await input.waitFor();assert.equal(await input.evaluate(el=>el===document.activeElement),true);};
    const close=async()=>{await page.keyboard.press('Escape');await dialog.waitFor({state:'hidden'});};
    const refreshIdentity=async()=>{
      const response=page.waitForResponse(response=>new URL(response.url()).pathname==='/api/admin/auth/me');
      await page.evaluate(()=>window.dispatchEvent(new Event('focus')));
      await (await response).finished();
      await page.waitForFunction(()=>{const trigger=document.querySelector('[data-testid="admin-tool-search-trigger"]');return trigger&&!trigger.hasAttribute('disabled');});
    };
    try {
      await page.goto(base+'/admin/drills',{waitUntil:'domcontentloaded'});
      await page.getByTestId('drill-library-card').nth(1).waitFor();await page.evaluate(()=>document.fonts.ready);
      assert.equal(await page.getByTestId('admin-current-location').innerText(),'Βιβλιοθήκη ασκήσεων');
      await fit('populated drill library');await capture('workspace');
      if(viewport.width<1024){await page.getByRole('button',{name:'Μενού',exact:true}).click();await page.locator('#admin-navigation[open]').waitFor();await fit('phone drawer');await capture('drawer');}
      const hierarchy=await page.getByTestId('admin-structured-navigation').evaluate(nav=>[...nav.querySelectorAll('details')].map(element=>element.getAttribute('data-testid')));
      assert.ok(hierarchy.indexOf('admin-crm-navigation')<hierarchy.indexOf('admin-pos-navigation'));
      assert.ok(hierarchy.indexOf('admin-academy-navigation')<hierarchy.indexOf('admin-pos-navigation'));
      const domains=await page.getByTestId('admin-structured-navigation').locator('[data-workspace-domain]').evaluateAll(elements=>
        elements.map(element=>({id:element.getAttribute('data-workspace-domain'),name:element.querySelector('summary > span')?.textContent,
          links:[...element.querySelectorAll('a')].map(link=>link.getAttribute('href'))})));
      assert.deepEqual(domains.map(domain=>[domain.id,domain.name]),[
        ['marketing','Marketing'],['education','Σχολή Ποδοσφαίρου'],['app','Εφαρμογή & Επικοινωνία']]);
      assert.ok(domains.find(domain=>domain.id==='marketing').links.includes('/admin/campaigns'));
      assert.ok(domains.find(domain=>domain.id==='marketing').links.includes('/admin/marketing/contact-inbox'));
      assert.ok(domains.find(domain=>domain.id==='education').links.every(href=>href.startsWith('/admin/hub')));
      assert.ok(domains.find(domain=>domain.id==='app').links.every(href=>!href.startsWith('/admin/hub')));
      assert.ok(domains.find(domain=>domain.id==='app').links.includes('/admin/social'));
      await page.getByTestId('admin-marketing-category').click();
      await page.getByTestId('admin-marketing-campaigns-link').waitFor({state:'visible'});
      await fit('separate workspace domains');await capture('domains');
      if(viewport.width<1024)await page.keyboard.press('Escape');
      record('populated workspace, separate Marketing/School/App hierarchy and current location');

      await open();const all=await resultLinks.count();assert.ok(all>20);await fit('grouped tool directory');await capture('directory');
      await input.fill('τιμολογια');assert.equal(await resultLinks.count(),1);
      assert.equal(await resultLinks.first().getAttribute('href'),'/admin/finance#finance-supplier-bills');
      await input.fill('ΤΙΜΟΛΌΓΙΑ');assert.equal(await resultLinks.count(),1);
      await input.fill('CRM');assert.ok(await page.getByTestId('admin-tool-result-academy-players').isVisible());
      assert.equal(await page.getByTestId('admin-tool-result-academy-players').getAttribute('href'),'/admin/groups?organization_id=lefteria_fc_academy&view=players');
      await input.fill('Training Hub');assert.ok(await resultLinks.count()>=3);
      assert.ok((await resultLinks.evaluateAll(links=>links.map(link=>link.getAttribute('href')))).every(href=>href.startsWith('/admin/hub')));
      await input.fill('App');assert.ok(await resultLinks.count()>=3);
      assert.ok((await resultLinks.evaluateAll(links=>links.map(link=>link.getAttribute('href')))).every(href=>!href.startsWith('/admin/hub')));
      await input.fill('ανύπαρκτο-εργαλείο');await page.getByTestId('admin-tool-search-empty').waitFor();
      await fit('empty tool search');await capture('empty-search');
      await dialog.getByRole('button',{name:'Όλα τα εργαλεία',exact:true}).click();assert.equal(await input.inputValue(),'');assert.equal(await resultLinks.count(),all);
      assert.equal(await input.evaluate(el=>el===document.activeElement),true);
      await input.fill('ασκησεις');assert.equal(await resultLinks.count(),1);await fit('filtered tool search');await capture('search');
      await close();assert.equal(await trigger.evaluate(el=>el===document.activeElement),true,'Escape returns focus to trigger');
      await page.keyboard.press('Control+k');await input.waitFor();assert.equal(await input.inputValue(),'');
      await input.fill('ασκησεις');await page.keyboard.press('ArrowDown');assert.equal(await resultLinks.first().evaluate(el=>el===document.activeElement),true);
      await page.keyboard.press('Enter');await dialog.waitFor({state:'hidden'});await page.getByTestId('drill-library-card').nth(1).waitFor();
      record('Greek search, aliases, no-result/reset, shortcut, result keyboard and focus return');

      await page.goto(base+'/admin/settings',{waitUntil:'domcontentloaded'});await page.getByTestId('admin-settings-home').waitFor();
      await open();await input.fill('βιβλιοθηκη');await page.getByTestId('admin-tool-result-drills').click();
      await page.waitForURL(url=>url.pathname==='/admin/drills');await page.getByTestId('drill-library-card').nth(1).waitFor();
      record('tool discovery works across existing workspaces');

      const contactReads=()=>reads.filter(path=>path==='/api/admin/website/contact-inbox').length;
      const hubReads=()=>reads.filter(path=>path==='/api/admin/hub/editorial').length;
      await page.goto(base+'/admin/communications',{waitUntil:'domcontentloaded'});
      await page.getByTestId('app-communications-centre').waitFor();
      await page.getByTestId('website-contact-relocation').waitFor();
      assert.equal(await page.getByTestId('website-contact-inbox').count(),0);
      assert.equal(contactReads(),0,'member communications must not load public-site enquiries');
      await page.getByTestId('website-contact-relocation').getByRole('link').click();
      await page.waitForURL(url=>url.pathname==='/admin/marketing/contact-inbox');
      await page.getByText('Δεν υπάρχουν μηνύματα στη σελίδα.',{exact:true}).waitFor();
      assert.equal(await page.getByTestId('admin-current-location').innerText(),'Μηνύματα ιστοσελίδας');
      assert.ok(contactReads()>0);await fit('Marketing website inbox');await capture('marketing-inbox');
      const loadedContactReads=contactReads();
      user=makeUser('marketing',['news:read','marketing:read']);await refreshIdentity();
      await page.getByTestId('website-contact-access-denied').waitFor();
      assert.equal(await page.getByTestId('website-contact-inbox').count(),0);
      assert.equal(contactReads(),loadedContactReads,'a Marketing role does not inherit Super Admin enquiries');
      assert.deepEqual(await page.locator('[data-workspace-domain]').evaluateAll(elements=>elements.map(el=>el.getAttribute('data-workspace-domain'))),['marketing']);
      await open();await input.fill('Training Hub');assert.equal(await resultLinks.count(),0);await close();
      const deniedHubReads=hubReads();
      await page.goto(base+'/admin/hub',{waitUntil:'domcontentloaded'});
      await page.getByText('Δεν έχετε δικαιώματα διαχείρισης Σχολής Ποδοσφαίρου ή εκπαιδευτικού υλικού σε κάποιον οργανισμό.',{exact:true}).waitFor();
      assert.equal(hubReads(),deniedHubReads,'Marketing cannot fetch educational editorial through a direct URL');
      record('website enquiries move to Marketing while member communications and Super Admin access remain separate');

      user=makeUser('editor',['news:read']);await refreshIdentity();
      await page.getByTestId('admin-hub-workspace-navigation').waitFor();
      assert.deepEqual(await page.locator('[data-workspace-domain]').evaluateAll(elements=>elements.map(el=>el.getAttribute('data-workspace-domain'))),['marketing','education']);
      assert.equal(await page.getByTestId('workspace-link-school-settings').count(),0);
      assert.equal(await page.getByTestId('training-school-settings').count(),0);
      user={...makeUser('manager',['academy:read','news:read']),organizations:[organizations[1],organizations[0]]};
      await page.goto(base+'/admin/hub?organization_id='+academy+'#hub-settings',{waitUntil:'domcontentloaded'});
      await page.getByTestId('training-school-settings').waitFor();
      const ownerSelect=page.getByTestId('admin-hub-organization-select');
      assert.equal(await ownerSelect.inputValue(),academy,'the School link selects Academy for an FC-first user');
      assert.equal(await page.getByTestId('workspace-link-school-settings').getAttribute('aria-current'),'page');
      assert.equal(await page.getByTestId('admin-hub-link').getAttribute('aria-current'),'location');
      page.once('dialog',dialog=>dialog.accept());await ownerSelect.selectOption(club);
      await page.waitForURL(url=>url.searchParams.get('organization_id')===club);
      await page.getByTestId('training-school-settings').waitFor({state:'hidden'});
      await page.goBack();await page.getByTestId('training-school-settings').waitFor();
      assert.equal(await ownerSelect.inputValue(),academy);
      user={...user,permissions:['academy:read']};await refreshIdentity();
      await page.getByTestId('training-school-settings').waitFor();
      await page.getByTestId('admin-hub-organization-select').waitFor({state:'hidden'});
      const schoolOnlyReads=hubReads();
      assert.deepEqual(await page.getByTestId('admin-hub-workspace-navigation').locator('a').evaluateAll(links=>links.map(link=>link.getAttribute('href'))),['#hub-settings']);
      assert.equal(await page.getByTestId('workspace-link-hub-quizzes').count(),0);
      assert.equal(await page.locator('#hub-library').count(),0);
      assert.equal(await page.getByTestId('training-school-settings').locator('a[href="#hub-library"],a[href="#hub-fans"],a[href="/admin/hub/player-quizzes"]').count(),0);
      await page.reload({waitUntil:'domcontentloaded'});await page.getByTestId('training-school-settings').waitFor();
      assert.equal(hubReads(),schoolOnlyReads,'School-only entry never fetches editorial content');
      await fit('School-only management');await capture('school-only');
      record('editorial and School-only management keep distinct grants, organization hints and back navigation');

      for(const [role,permissions] of [['accountant',['finance:read']],['matchday_editor',['fixtures:read']]]){
        user=makeUser(role,permissions);await refreshIdentity();
        await page.getByTestId('training-school-settings').waitFor({state:'hidden'});
        assert.equal(await page.locator('[data-workspace-domain]').count(),0,role+' has no unrelated domain');
      }
      user=makeUser();await page.goto(base+'/admin/settings',{waitUntil:'domcontentloaded'});
      await page.getByTestId('admin-settings-home').waitFor();
      record('accountant and matchday roles do not inherit Marketing, School or communication controls');

      await page.goto(base+'/admin/finance#finance-supplier-bills',{waitUntil:'domcontentloaded'});
      await page.getByText('Δοκιμαστικός προμηθευτής · SYNTHETIC-01',{exact:true}).waitFor();
      const nav=page.getByTestId('admin-structured-navigation');
      assert.equal(await nav.locator('a[aria-current="page"]').count(),1);
      assert.equal(await nav.locator('a[aria-current="page"]').getAttribute('href'),'/admin/finance#finance-supplier-bills');
      assert.equal(await page.getByTestId('admin-payabl-link').getAttribute('aria-current'),'location');
      assert.equal(await page.getByTestId('admin-current-location').innerText(),'Τιμολόγια προμηθευτών');
      await page.getByTestId('finance-workspace-navigation').locator('a[href="#finance-overview"]').click();
      await page.getByTestId('accounting-overview').locator('.accounting-cards').first().waitFor();
      await page.waitForFunction(()=>document.querySelector('[data-testid="admin-payabl-link"]')?.getAttribute('aria-current')==='page');
      assert.equal(await nav.locator('a[aria-current="page"]').count(),1);
      assert.equal(await page.getByTestId('workspace-link-supplier-bills').getAttribute('aria-current'),null);
      await page.evaluate(()=>{window.location.hash='finance-supplier-bills';});
      await page.waitForFunction(()=>document.querySelector('[data-testid="workspace-link-supplier-bills"]')?.getAttribute('aria-current')==='page');
      if(viewport.width===1440){await page.evaluate(()=>window.scrollTo(0,0));await capture('finance-location');}
      record('finance native hash history has one exact current destination');

      await page.goto(base+'/admin/settings',{waitUntil:'domcontentloaded'});await page.getByTestId('admin-settings-home').waitFor();
      await open();await input.fill('τιμολογια');
      user=makeUser('coach',['training:read_assigned','messages:write_assigned']);await refreshIdentity();
      await dialog.waitFor({state:'hidden'});await open();assert.equal(await input.inputValue(),'');
      assert.deepEqual((await resultLinks.evaluateAll(links=>links.map(link=>link.getAttribute('data-testid')))).sort(),
        ['admin-tool-result-assigned_groups','admin-tool-result-attendance','admin-tool-result-drills','admin-tool-result-family-reports'].sort());
      await input.fill('τιμολογια');assert.equal(await resultLinks.count(),0);await close();
      await open();await input.fill('οικογενειες');
      user=makeUser('coach',['training:read_assigned']);await refreshIdentity();await dialog.waitFor({state:'hidden'});
      await open();assert.equal(await input.inputValue(),'');assert.equal(await page.getByTestId('admin-tool-result-family-reports').count(),0);
      await input.fill('ασκησεις');user=makeUser('coach',['training:read_assigned'],'11111111-1111-4111-8111-111111111120');
      await refreshIdentity();await dialog.waitFor({state:'hidden'});await open();assert.equal(await input.inputValue(),'');await close();
      record('role, grant and same-role actor changes clear the tool dialog and query');

      user=makeUser('cashier',['shop:operate','shop:read']);await refreshIdentity();await open();
      assert.deepEqual(await resultLinks.evaluateAll(links=>links.map(link=>link.getAttribute('href'))),['/admin/pos','/admin/pos/terminal']);
      await input.fill('παικτες');assert.equal(await resultLinks.count(),0);await close();
      const before=reads.filter(p=>p==='/api/admin/academy/drills').length;
      await page.goto(base+'/admin/drills',{waitUntil:'domcontentloaded'});
      await page.getByRole('alert').filter({hasText:'Δεν έχετε δικαίωμα πρόσβασης'}).waitFor();
      assert.equal(reads.filter(p=>p==='/api/admin/academy/drills').length,before,'denied role must not query private drills');
      await open();assert.equal(await resultLinks.count(),2);await fit('denied role tool search');await capture('restricted-search');await close();
      record('cashier discovery stays restricted and direct private route stays denied');

      user=makeUser();catalogueState='empty';await page.reload({waitUntil:'domcontentloaded'});
      await page.getByRole('heading',{name:'Δεν βρέθηκαν ασκήσεις.'}).waitFor();await open();await input.fill('ασκησεις');assert.equal(await resultLinks.count(),1);await close();
      catalogueState='error';await page.reload({waitUntil:'domcontentloaded'});
      await page.getByRole('alert').filter({hasText:'Η βιβλιοθήκη δεν είναι διαθέσιμη.'}).waitFor();await open();await input.fill('ασκησεις');assert.equal(await resultLinks.count(),1);await close();
      record('tool discovery remains available from empty and failed workspaces');
      anonymous=true;await page.evaluate(()=>window.dispatchEvent(new Event('focus')));await page.waitForURL(url=>url.pathname==='/admin/login');
      assert.equal(await trigger.count(),0);assert.equal(await resultLinks.count(),0);
      assert.deepEqual(writes,[],'navigation must not create private writes');assert.deepEqual(unexpected,[]);assert.deepEqual(errors,[]);
      record('session expiry clears admin navigation without writes or unexpected requests');
    }catch(error){await capture('failure');throw new Error('Admin navigation '+viewport.name+': '+error.stack+'; '+JSON.stringify({errors,unexpected,url:page.url()}),{cause:error});}
    finally{await context.close();}
  }
  return {checks,screenshots};
}
