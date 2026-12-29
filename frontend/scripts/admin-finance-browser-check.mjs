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
  let response='full';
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
        offers:[{id:id(70),label:'Σχολή',version:1,price_cents:1200,state:'published'}]});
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
    await button(plans,/Νέα στη λίστα/).click();
    assert.equal(await plans.getByLabel('Κατάσταση').inputValue(),'submitted');
    const search=plans.getByRole('searchbox');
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
    await button(finance,'Αναίρεση').click();
    assert.ok(await button(finance,'Αποθήκευση').isDisabled());
    response='unavailable';await button(finance,'Ανανέωση').click();
    await finance.getByRole('alert').waitFor();
    assert.equal(await finance.getByRole('table').count(),0);
    response='empty';await button(finance,'Ανανέωση').click();
    await finance.getByText(/Δεν υπάρχουν καταχωρισμένες/).waitFor();
    user.role='accountant';user.permissions=['finance:read'];
    const before=reads.filter(r=>r.endsWith('footvers/finance')).length;
    await go('/admin/footvers');
    await page.getByText('Δεν έχεις πρόσβαση σε αυτή την ενότητα').waitFor();
    assert.equal(reads.filter(r=>r.endsWith('footvers/finance')).length,before);
    assert.deepEqual(writes,[]);assert.deepEqual(errors,[]);
    return {screenshots,checks:[{name:'Ledger separation, safe table controls, form feedback, scoped denial and recovery',viewport:name,status:'passed'}]};
  }catch(error){
    throw Error('Finance '+name+' '+page.url()+' '+JSON.stringify({writes,errors})+' '+error.message,{cause:error});
  }finally{await context.close();}
}
