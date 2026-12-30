import assert from 'node:assert/strict';
import path from 'node:path';

// Never send a financial command. The only accepted requests are synthetic, local reads.
export async function verifyFinanceTables(browser,base,artifacts,{name,width,height}){
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(base).hostname));
  const context=await browser.newContext({viewport:{width,height},locale:'el-GR',reducedMotion:'reduce',serviceWorkers:'block'});
  const page=await context.newPage();
  page.setDefaultTimeout(20000);
  const errors=[],writes=[],screenshots=[],reads=[];
  const id=i=>'11111111-1111-4111-8111-'+String(i+1).padStart(12,'0');
  const academy='lefteria_fc_academy',team='lefteria_fc';
  const user={role:'super_admin',id:id(90),name:'Δοκιμή',username:'demo',permissions:['*:*'],
    organizations:[{id:academy,name:'Ακαδημία'},{id:team,name:'Πρώτη ομάδα'}]};
  const requests=Array.from({length:40},(_,i)=>({id:id(i),school_code:'PX-'+String(i).padStart(12,'0'),
    label:i%2?'Πρόγραμμα Β':'Πρόγραμμα Α',price_cents:(i+2)*100,state:i%2?'submitted':'reviewing',
    revision:i%2?1:2,created_at:'2026-12-01T08:00:00Z',current_offer:true}));
  const payments=Array.from({length:23},(_,i)=>({kind:i%2?'ad':'listing',reference:'FV-'+(100+i),
    amount_cents:(i+1)*100,method:i%2?'card':'bank_transfer',reversed:i===3,paid_at:'2026-12-01T10:00:00Z'}));
  const offers=[{id:id(70),label:'Σχολή',version:1,price_cents:1200,state:'published'},
    {id:id(71),label:'Θερινό 12',version:1,price_cents:650,state:'draft'},
    {id:id(72),label:'Θερινό 2',version:1,price_cents:2450,state:'draft'}];
  const catalogue=offers.map((offer,i)=>({plan_id:offer.id,name:offer.label,amount_cents:offer.price_cents,revision:1,
    duration_days:30+i,status:i===2?'paused':offer.state,interested_count:i===0?10:0,updated_at:'2026-12-01T10:00:00Z'}));
  const sales=Array.from({length:5},(_,i)=>({sale_id:id(i),register_id:'desk'+i,
    register_label:i===0?'Κυλικείο':'Κερκίδα '+i,created_at:'2026-12-0'+(i+1)+'T10:00:00Z',total_cents:[900,55,2080,670,780][i],
    status:['paid','partially_paid','awaiting_payment','voided','paid'][i],paid_at:i===0||i===4?'2026-12-06T11:00:00Z':null,
    receipt_number:i===0?301:null,receipt_id:i===0?id(50):null}));
  const posLink=i=>'/admin/pos?organization_id='+academy+'&pos_location_id=shop&sale_id='+id(i)+'#pos-sites';
  const site={pos_location_id:'shop',city_name:'Λεμεσός',name:'Γήπεδο',academy_city_id:id(87),academy_location_id:id(86)};
  let response='full';
  let endReport;
  const reportGate=new Promise(resolve=>{endReport=resolve;});
  const capture=async (label,section)=>{
    await page.evaluate(()=>document.fonts.ready);
    assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=document.documentElement.clientWidth+1),label+' overflows');
    assert.ok(await section.evaluate(el=>el.scrollWidth<=el.clientWidth+1),label+' content overflows');
    if(artifacts){
      const filename='finance-'+label+'-'+name+'.png';
      await section.screenshot({path:path.join(artifacts,filename),animations:'disabled'});
      screenshots.push(filename);
    }
  };
  page.on('pageerror',err=>errors.push(err.message));
  await page.route('**/api/admin/**',route=>{
      const request=route.request(),url=new URL(request.url()),{pathname}=url;
      const send=(status,json)=>route.fulfill({status,json});
      if(request.method()!=='GET'){writes.push(pathname);return send(405,{});}
      reads.push(pathname);
      if(pathname==='/api/admin/auth/me')return send(200,{user,expires_at:'2090-01-01T00:00:00Z'});
      if(pathname==='/api/admin/auth/setup')return send(200,{available:false});
      if(pathname==='/api/admin/auth/profile/photo')return send(404,{});
      if(pathname==='/api/admin/settings/providers/twilio')return send(200,{provider:'twilio',credential_source:'operator_configuration',
        account_sid_configured:false,auth_token_configured:false,from_number_configured:false,role_senders_configured:0,
        ready:false,editing_available:false,test_send_available:false});
      if(pathname==='/api/admin/settings/providers/playerx')return send(200,{payabl_enabled:false,sandbox_ready:false,revision:1});
      if(pathname==='/api/admin/settings/providers/playerx/plans')return send(200,{revision:1,queue_size:46,requests,
        offers});
      if(pathname==='/api/admin/footvers/finance/subscription-plans')return send(200,{plans:catalogue});
      if(pathname==='/api/admin/pos/catalog')return send(200,{organization_id:academy,categories:[],products:[]});
      if(pathname==='/api/admin/pos/sites')return send(200,{organization_id:academy,sites:[site,{...site,pos_location_id:'kiosk',name:'Γραμματεία'}]});
      if(pathname==='/api/admin/pos/sites/shop/sales')return send(200,{organization_id:academy,pos_location_id:'shop',limit:50,sales});
      if(pathname==='/api/admin/pos/sites/kiosk/finance')return reportGate.then(()=>send(503,{}));
      if(pathname==='/api/admin/pos/sites/kiosk/sales')return send(200,{organization_id:academy,pos_location_id:'kiosk',limit:50,sales:[]});
      if(pathname==='/api/admin/footvers/finance'){
        if(response==='unavailable')return send(503,{});
        return send(200,{revision:1,card:false,bank_transfer:false,members:38,businesses:2,shared_matches:6,
          paid_profiles:4,payments:response==='empty'?[]:payments});
      }
      if(pathname==='/api/admin/finance/payabl/status')return send(200,{configured:false,environment:'sandbox',payment_links:false,subscriptions:false,employee_card_payouts:false,refunds:false,live_transactions:false});
      if(pathname==='/api/admin/finance/payabl/payment-requests')return send(200,{organization_id:url.searchParams.get('organization_id'),payments:[]});
      if(pathname==='/api/admin/football/players')return send(200,{organization_id:url.searchParams.get('organization_id'),ready:true,offset:0,limit:50,total:0,players:[]});
      if(pathname==='/api/admin/finance/payabl/training-fees')return send(200,{organization_id:url.searchParams.get('organization_id'),fees:[]});
      if(pathname==='/api/admin/finance/overview')return send(200,{organization_id:url.searchParams.get('organization_id'),month:url.searchParams.get('month')+'-01',currency:'EUR',scope:'organization',is_statutory_statement:false,
        academy_training_fees:{issued_count:5,issued_cents:30000,paid_cents:18000,open_cents:6000,review_cents:6000,cancelled_count:0,cancelled_cents:0},
        general_charges:{issued_count:4,issued_cents:11000,collected_cents:9500,outstanding_cents:1500,overdue_count:1},payabl_sandbox:{request_count:0,confirmed_count:0,review_count:0}});
      if(pathname==='/api/admin/finance/supplier-bills')return send(200,{organization_id:url.searchParams.get('organization_id'),month:url.searchParams.get('month')+'-01',currency:'EUR',is_cash_payment:false,is_general_ledger:false,
        summary:{bill_count:12,gross_amount_cents:54000},bills:Array.from({length:12},(_,i)=>({id:id(i),supplier_name:'Προμηθευτής',invoice_reference:'ΣΕΙΡΑ-'+(i+1),description:'Δοκιμαστικός εξοπλισμός',category:'equipment',bill_date:url.searchParams.get('month')+'-01',gross_amount_cents:4500,city_id:null,location_id:null,recorded_at:'2026-01-01T00:00:00Z'})),sites:[]});
      if(pathname==='/api/admin/finance/supplier-payments')return send(200,{organization_id:url.searchParams.get('organization_id'),month:url.searchParams.get('month')+'-01',currency:'EUR',bank_verified:false,bank_refund_recorded:false,is_general_ledger:false,
        summary:{bill_count:1,obligations_cents:4500,approved_manual_cents:0,approved_credit_cents:0,pending_credit_cents:0,net_payables_cents:4500,remaining_cents:4500,pending_evidence_cents:0},
        bills:[{id:'11111111-1111-4111-8111-111111111140',supplier_name:'Δοκιμαστικός προμηθευτής',invoice_reference:'SYNTHETIC-01',bill_date:url.searchParams.get('month')+'-01',gross_amount_cents:4500,approved_manual_cents:0,approved_credit_cents:0,net_payable_cents:4500,remaining_cents:4500,pending_evidence_cents:0,city_id:null,location_id:null}],requests:[],credit_notes:[],reversals:[]});
      errors.push(pathname);return send(503,{});
  });
  const button=(inside,name)=>inside.getByRole('button',{name});
  const go=route=>page.goto(new URL(route,base).href,{waitUntil:'domcontentloaded'});
  try{
    await go('/admin/finance?organization_id='+academy+'#finance-overview');
    const overview=page.getByTestId('accounting-overview');
    await button(overview,'Δίδακτρα').click();
    assert.equal(await overview.locator('.accounting-cards').count(),1);
    assert.equal(await overview.getByText('Ληξιπρόθεσμες χρεώσεις').count(),0);
    await button(overview,'Όλα').click();
    await capture('club-overview',overview);
    await page.getByTestId('finance-workspace-navigation').locator('a[href="#finance-supplier-bills"]').click();
    const bills=page.getByTestId('supplier-bill-register');
    await bills.getByRole('table').waitFor();
    await button(bills,'Επόμενη σελίδα').click();
    assert.equal(await bills.locator('tbody tr').count(),2);
    const lookup=bills.getByRole('searchbox');
    await lookup.fill('προμηθευτης σειρα-12');
    await lookup.press('Enter');
    assert.equal(await bills.locator('tbody tr').count(),1);
    await button(bills,'Επαναφορά').click();
    assert.equal(await lookup.evaluate(el=>el===document.activeElement),true);
    await button(bills,'Νέο τιμολόγιο').click();
    assert.equal(await page.locator('#supplier-name').evaluate(el=>el===document.activeElement),true);
    await page.locator('#supplier-cents').fill('12,555');
    assert.equal(await page.locator('#supplier-cents').getAttribute('aria-invalid'),'true');
    await page.locator('#supplier-cents').fill('12,50');
    await bills.getByText(/Προς καταχώριση/).waitFor();
    await capture('club-invoices',bills);
    await page.locator('#supplier-name').fill('Ιδιωτική δοκιμή');
    await page.getByRole('navigation',{name:'Οικονομικά ανά οργανισμό'}).getByText('Πρώτη Ομάδα').click();
    await page.waitForURL(u=>u.searchParams.get('organization_id')===team);
    await page.getByTestId('finance-workspace-navigation').locator('a[href="#finance-supplier-bills"]').click();
    await bills.getByRole('table').waitFor();
    assert.equal(await page.locator('#supplier-name').inputValue(),'');
    assert.equal(await page.locator('#supplier-cents').inputValue(),'');

    await go('/admin/settings/providers');
    const plans=page.getByRole('region',{name:'Συνδρομές PlayerX'});
    await plans.getByRole('table').waitFor();
    await plans.getByLabel('Όνομα προγράμματος').fill('Δοκιμή');
    await plans.getByLabel(/Τιμή 30/).fill('12,50');
    await plans.getByText(/Αποθήκευση ως προσχέδιο/).waitFor();
    const offersList=plans.getByRole('list',{name:'Προγράμματα PlayerX'});
    const filter=plans.getByRole('group',{name:'Φίλτρα προγραμμάτων'});
    await filter.getByRole('searchbox').fill('θερινο');
    await filter.getByLabel('Ταξινόμηση').selectOption({label:'Υψηλότερη τιμή'});
    assert.equal(await offersList.locator('li').count(),2);
    assert.match(await offersList.locator('li').first().innerText(),/Θερινό 2/);
    const publish=button(offersList.locator('li').first(),'Δημοσίευση');
    await publish.press('Enter');
    const offerConfirmation=plans.getByRole('group',{name:'Επιβεβαίωση αλλαγής'});
    await offerConfirmation.getByText(/Αντικαθιστά το «Σχολή»/).waitFor();
    assert.ok(await filter.getByRole('searchbox').isDisabled());
    await button(offerConfirmation,'Ακύρωση').click();
    assert.ok(await publish.evaluate(el=>el===document.activeElement));
    assert.equal(await plans.getByLabel('Όνομα προγράμματος').inputValue(),'Δοκιμή');
    await button(plans,/Νέα στη λίστα/).click();
    assert.equal(await plans.getByLabel('Κατάσταση').inputValue(),'submitted');
    const search=plans.getByRole('searchbox',{name:'Κωδικός μαθητή ή πρόγραμμα'});
    await search.fill('PX-000000000003');await search.press('Enter');
    assert.equal(await plans.locator('tbody tr').count(),1);
    const review=button(plans,'Έναρξη ελέγχου');
    await review.press('Enter');
    const confirmation=plans.getByRole('group',{name:'Επιβεβαίωση αλλαγής'});
    await confirmation.waitFor();
    assert.ok(await search.isDisabled());
    assert.ok(await button(plans,'Επαναφορά').isDisabled());
    assert.ok(await confirmation.evaluate(el=>el===document.activeElement));
    await capture('playerx',plans);
    await button(confirmation,'Ακύρωση').click();
    assert.ok(await review.evaluate(el=>el===document.activeElement));
    assert.equal(await plans.getByLabel('Όνομα προγράμματος').inputValue(),'Δοκιμή');
    await button(plans,/Υπό έλεγχο στη λίστα/).click();
    assert.equal(await plans.getByLabel('Κατάσταση').inputValue(),'reviewing');

    await go('/admin/footvers');
    const finance=page.getByTestId('footvers-finance');
    await finance.getByRole('table').waitFor();
    if(width>900)await button(finance,/Ποσό/).click();
    else await finance.getByLabel('Ταξινόμηση').selectOption({label:'Ποσό'});
    if(width>900)await button(finance,/Ποσό/).click();
    else await button(finance,/Αύξουσα/).click();
    assert.match(await finance.locator('tbody tr').first().innerText(),/FV-122/);
    await finance.getByLabel('Ανά σελίδα').selectOption('20');
    assert.equal(await finance.locator('tbody tr').count(),20);
    await finance.getByLabel('Κατάσταση').selectOption('reversed');
    assert.equal(await finance.locator('tbody tr').count(),1);
    await finance.getByLabel('Κάρτα',{exact:true}).check();
    await capture('footvers',finance);
    const saveMethods=button(finance,'Αποθήκευση τρόπων πληρωμής');
    await saveMethods.click();
    const decision=page.getByRole('dialog',{name:'Τρόποι πληρωμής FootVers'});
    await decision.getByText(/Κάρτα · Ενεργή/).waitFor();
    assert.ok(await button(decision,'Ακύρωση').evaluate(el=>el===document.activeElement));
    assert.equal(await button(decision,'Αποθήκευση τρόπων πληρωμής').count(),1);
    await page.keyboard.press('Escape');
    await decision.waitFor({state:'hidden'});
    assert.ok(await saveMethods.evaluate(el=>el===document.activeElement));
    assert.ok(await finance.getByLabel('Κάρτα',{exact:true}).isChecked());
    await button(finance,'Αναίρεση').click();
    assert.ok(await saveMethods.isDisabled());
    response='unavailable';await button(finance,'Ανανέωση').click();
    await finance.getByRole('alert').waitFor();
    assert.equal(await finance.getByRole('table').count(),0);
    response='empty';await button(finance,'Ανανέωση').click();
    await finance.getByText(/Δεν υπάρχουν καταχωρισμένες/).waitFor();
    await go('/admin/footvers?tab=subscriptions');
    const fv=page.getByTestId('footvers-subscription-plans');
    const catalogFilter=fv.getByRole('group',{name:'Φίλτρα πλάνων'});
    await catalogFilter.getByLabel('Προβολή πλάνων').selectOption({label:'Σε παύση (1)'});
    const edit=button(fv,'Επεξεργασία Θερινό 2');
    assert.equal(await fv.locator('ul li').count(),1);
    await edit.press('Enter');
    const field=fv.getByLabel('Όνομα πλάνου');
    await field.fill('Θερινό 3');
    await button(fv,'Αποθήκευση αλλαγών').click();
    const planReview=page.getByRole('dialog',{name:/Θερινό 3.*24[,.]50.*32/});
    await button(planReview,'Ακύρωση').click();
    assert.equal(await field.inputValue(),'Θερινό 3');
    await field.fill('Σχολή');
    assert.ok(await catalogFilter.getByLabel('Ταξινόμηση').isDisabled());
    await button(fv,'Αποθήκευση αλλαγών').click();
    await fv.getByText('Υπάρχει ήδη πλάνο με αυτό το όνομα.').waitFor();
    assert.ok(await field.evaluate(el=>el===document.activeElement));
    page.once('dialog',dialog=>dialog.dismiss());
    await button(fv,'Ακύρωση').click();
    assert.equal(await field.inputValue(),'Σχολή');
    page.once('dialog',dialog=>dialog.accept());
    await button(fv,'Ακύρωση').click();
    await fv.locator('form').waitFor({state:'detached'});
    assert.ok(await edit.evaluate(el=>el===document.activeElement));
    await button(catalogFilter,'Καθαρισμός').click();
    await catalogFilter.getByLabel('Ταξινόμηση').selectOption({label:'Μεγαλύτερη διάρκεια'});
    assert.match(await fv.locator('ul li').first().innerText(),/Θερινό 2/);
    await capture('footvers-catalogue',fv.locator('.admin-panel').last());
    user.role='manager';user.permissions=['shop:read','finance:read'];user.organizations=user.organizations.slice(0,1);
    await go(posLink(1));
    const pos=page.getByTestId('admin-pos-site-sales-history');
    const posQuery=pos.getByRole('searchbox');
    const selected=pos.locator('tr.reviewed:focus');
    await selected.waitFor();
    assert.match(await selected.innerText(),/Κερκίδα 1/);
    await posQuery.fill('301 κυλικειο');
    assert.equal(await pos.locator('tbody tr').count(),1);
    assert.ok(await posQuery.evaluate(el=>el===document.activeElement));
    await posQuery.fill('άγνωστο');
    await pos.getByText(/Δεν βρέθηκαν αποτελέσματα/).waitFor();
    // Same-site client navigation must reveal a different order behind the previous filter.
    const follow=target=>page.evaluate(href=>{
      const link=document.createElement('a');link.href=href;document.body.append(link);link.click();link.remove();
    },target);
    await follow(posLink(2));
    await pos.locator('tr.reviewed:focus').filter({hasText:'Κερκίδα 2'}).waitFor();
    assert.equal(await posQuery.inputValue(),'');
    await pos.getByLabel('Προβολή πωλήσεων').selectOption({label:'Εκκρεμείς (2)'});
    await pos.getByLabel('Ταξινόμηση').selectOption({label:'Μεγαλύτερο ποσό'});
    assert.equal(await pos.locator('tbody tr').count(),2);
    assert.match(await pos.locator('tbody tr').first().innerText(),/Κερκίδα 2/);
    await capture('pos-history',pos);
    await pos.getByLabel('Προβολή πωλήσεων').selectOption({label:'Εξοφλημένες χωρίς απόδειξη (1)'});
    assert.match(await pos.locator('tbody tr').first().innerText(),/Κερκίδα 4/);
    assert.equal(await pos.getByText(/δεν βρίσκεται στις πρόσφατες/).count(),0);
    await follow(posLink(28));
    await pos.getByText(/δεν βρίσκεται στις πρόσφατες/).waitFor();
    const sites=page.getByTestId('admin-pos-site-finances');
    await sites.getByLabel('Πόλη και τοποθεσία').selectOption('kiosk');
    await pos.waitFor({state:'detached'});
    await button(sites,'Πωλήσεις & παραγγελίες').click();
    await pos.getByText(/Δεν υπάρχουν πραγματικές συναλλαγές/).waitFor();
    assert.equal(await pos.locator('tbody tr').count(),0);
    // A manual switch changes the selector, not the previous inbox URL.
    // The next link for the original site must restore both its site and row.
    const isKioskReport=request=>new URL(request.url()).pathname==='/api/admin/pos/sites/kiosk/finance';
    const cancelled=page.waitForEvent('requestfailed',{predicate:isKioskReport});
    await Promise.all([page.waitForRequest(isKioskReport),button(sites,'Προβολή οικονομικών').click()]);
    await follow(posLink(1));
    await cancelled;
    endReport();
    await pos.locator('tr.reviewed:focus').filter({hasText:'Κερκίδα 1'}).waitFor();
    assert.equal(await sites.getByLabel('Πόλη και τοποθεσία').inputValue(),'shop');
    assert.equal(await sites.getByRole('alert').count(),0);
    assert.ok(await button(sites,'Προβολή οικονομικών').isEnabled());
    assert.equal(await pos.locator('tbody tr').count(),5);
    user.permissions=['shop:read'];
    const siteReads=reads.filter(r=>r.includes('/pos/sites')).length;
    await go(posLink(2));
    await page.getByText(/Δεν έχετε πρόσβαση στα σημεία πώλησης/).waitFor();
    assert.equal(reads.filter(r=>r.includes('/pos/sites')).length,siteReads);
    assert.equal(await pos.count(),0);
    user.role='accountant';user.permissions=['finance:read'];
    const before=reads.filter(r=>r.endsWith('footvers/finance')).length;
    await go('/admin/footvers');
    await page.getByText('Δεν έχεις πρόσβαση σε αυτή την ενότητα').waitFor();
    assert.equal(reads.filter(r=>r.endsWith('footvers/finance')).length,before);
    assert.deepEqual(writes,[]);assert.deepEqual(errors,[]);
    return {screenshots,checks:[{name:'Ledger separation, safe table controls, form feedback, scoped denial and recovery',viewport:name,status:'passed'}]};
  }catch(error){
    throw Error('Finance '+name+' '+page.url()+' '+JSON.stringify({writes,errors})+' '+error.message,{cause:error});
  }finally{endReport();await context.close();}
}
