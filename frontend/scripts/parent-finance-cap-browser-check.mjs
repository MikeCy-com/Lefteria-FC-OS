/** Mounted parent finance acceptance with synthetic, loopback-only data; not a native ledger completeness proof. */
import assert from 'node:assert/strict';
import { mkdir, writeFile } from 'node:fs/promises';
import path from 'node:path';

export async function verifyParentFinanceCap(browser,origin,artifacts){
  assert.ok(['127.0.0.1','localhost','[::1]'].includes(new URL(origin).hostname));
  await mkdir(artifacts,{recursive:true});
  const results=[],failures=[];
  const viewports=[{name:'phone',width:390,height:844},{name:'desktop',width:1440,height:900}];
  for(const viewport of viewports){
    const context=await browser.newContext({viewport:{width:viewport.width,height:viewport.height},deviceScaleFactor:1,locale:'el-GR',colorScheme:'dark',reducedMotion:'reduce',serviceWorkers:'block'});
    const role='parent',bearer='Bearer mock-isolated-parent';
    const identity={id:'11111111-1111-4111-8111-111111111111',phone:'+35700000000',role,name:'Synthetic parent',platform:'Web/PWA',created_at:'2026-01-01T00:00:00Z',last_login:'2026-11-10T00:00:00Z',available_roles:[role],current_role_available:true,avatar_url:null,team_id:null,academy_group_ids:[],linked_player_ids:[]};
    let privateWrites=0; const offOrigin=[];
    await context.addInitScript(()=>{localStorage.setItem('mobile_token','mock-isolated-parent');localStorage.setItem('mobile_available_roles','["parent"]')});
    await context.route('**/*',async route=>{
      const req=route.request(),url=new URL(req.url());
      if(url.origin!==origin){offOrigin.push(req.url());return route.abort();}
      if(!url.pathname.startsWith('/api/'))return route.continue();
      if(!['GET','HEAD','OPTIONS'].includes(req.method()))privateWrites++;
      if(url.pathname==='/api/mobile/auth/me'&&req.headers().authorization===bearer)return route.fulfill({json:identity});
      return route.fulfill({status:503,json:{code:'fixture_unavailable'}});
    });
    const page=await context.newPage();
    try{
    const childA={id:'fixture-child',name:'Synthetic sibling',organization_id:'lefteria_fc_academy',team_type:'Academy',team_id:null,academy_group_ids:[]};
    const childB={...childA,id:'fixture-other',name:'Synthetic excluded row'};
    const childC={...childA,id:'fixture-no-fees',name:'Synthetic child without fees'};
    const feeA={id:'10000000-1000-4000-8000-000000000001',player_id:childA.id,child_name:childA.name,fee_month:'2020-12-01',due_date:'2020-12-10',amount_cents:6000,currency:'EUR',status:'issued',payment_status:'not_created',checkout_url:null};
    const feeB={...feeA,id:'10000000-1000-4000-8000-000000000002',player_id:childB.id,child_name:childB.name,status:'paid',payment_status:'paid',amount_cents:4000};
    let children=[childA],fees=[feeB],familyReads=0,feeReads=0,pdfReads=0;
    await context.route('**/api/mobile/family',route=>{
      assert.equal(route.request().headers().authorization,bearer);
      assert.equal(route.request().method(),'GET');familyReads++;
      return route.fulfill({json:{children}});
    });
    await context.route('**/api/mobile/finance/training-fees',route=>{
      assert.equal(route.request().headers().authorization,bearer);
      assert.equal(route.request().method(),'GET');feeReads++;
      return route.fulfill({json:{preferred_day:5,save_card_requested:false,automatic_collection_requested:false,automatic_collection_active:false,saved_card_available:false,fees}});
    });
    await context.route(/\/api\/mobile\/finance\/invoices\//,route=>{pdfReads++;return route.abort()});
    const fmt=c=>new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'}).format(c/100);
    const finance=page.getByTestId('parent-training-fees');
    const incomplete=finance.getByTestId('parent-finance-incomplete');
    const due=finance.getByTestId('parent-finance-due-total');
    const filter=finance.getByTestId('parent-finance-child-filter');
    const refresh=async()=>{
      await finance.getByTestId('parent-finance-refresh').click();
    };
    const assertIncomplete=async name=>{
      await incomplete.waitFor();
      assert.equal(await finance.locator('[data-fee-id]').count(),0);
      for(const testid of ['parent-finance-due-total','parent-finance-open-total','parent-finance-paid-total','parent-finance-history','parent-download-invoice','parent-download-family-invoice']){
        assert.equal(await finance.getByTestId(testid).count(),0,testid);
      }
      assert.equal(await finance.getByRole('button',{name:'Αποθήκευση προτιμήσεων'}).count(),0);
      assert.equal(await finance.getByText('Δεν υπάρχουν διαθέσιμες χρεώσεις διδάκτρων στο όνομά σου για αυτή την επιλογή.',{exact:true}).count(),0);
      assert.equal(await finance.getByTestId('parent-finance-incomplete-retry').isVisible(),true);
      assert.equal(await finance.getByText('Synthetic excluded row',{exact:true}).count(),0);
      await page.screenshot({path:path.join(artifacts,name+'-'+viewport.name+'.png')});
    };
    const assertZero=async name=>{
      await due.waitFor();assert.equal(await due.innerText(),fmt(0));
      assert.equal(await incomplete.count(),0);
      assert.equal(await finance.getByText('Δεν υπάρχουν διαθέσιμες χρεώσεις διδάκτρων στο όνομά σου για αυτή την επιλογή.',{exact:true}).count(),1);
      await finance.getByRole('button',{name:'Αποθήκευση προτιμήσεων'}).waitFor();
      await page.screenshot({path:path.join(artifacts,name+'-'+viewport.name+'.png')});
    };
    await page.goto(origin+'/app?tab=financials');
    await finance.getByRole('heading',{name:'Δίδακτρα Ακαδημίας',exact:true}).waitFor();
    await assertIncomplete('all-unmatched-nonempty-roster');
    children=[];await finance.getByTestId('parent-finance-incomplete-retry').click();
    await assertIncomplete('all-unmatched-empty-roster');
    fees=[];await finance.getByTestId('parent-finance-incomplete-retry').click();
    await assertZero('genuine-empty-roster');
    children=[childA,childC];fees=[feeA,feeB];await refresh();
    await due.waitFor();assert.equal(await due.innerText(),fmt(6000));
    assert.equal(await finance.locator('[data-player-id="'+childA.id+'"]').count(),1);
    assert.equal(await finance.locator('[data-player-id="'+childB.id+'"]').count(),0);
    assert.equal(await incomplete.count(),0);
    assert.equal(await finance.getByTestId('parent-finance-paid-total').innerText(),'Μη επιβεβαιωμένο');
    assert.match(await finance.getByTestId('parent-finance-history').locator('h2').innerText(),/εμφανιζόμενες χρεώσεις/);
    assert.equal(await finance.getByText('Ορισμένα στοιχεία δεν συμφωνούν με την τρέχουσα πρόσβαση στα παιδιά και δεν εμφανίζονται. Ανανέωσε τα οικονομικά.',{exact:true}).count(),1);
    await page.screenshot({path:path.join(artifacts,'partial-positive-'+viewport.name+'.png')});
    await filter.selectOption(childC.id);
    await assertIncomplete('selected-zero-with-mismatch');
    fees=[feeA];await finance.getByTestId('parent-finance-incomplete-retry').click();
    await assertZero('selected-zero-consistent');
    assert.equal(await filter.inputValue(),childC.id);
    // Model the capped family relation: older A is row 101 and NOT returned.
    const paidB=(n)=>Array.from({length:n},(_,i)=>({...feeB,id:'10000000-1000-4000-8000-'+String(1000+i).padStart(12,'0'),amount_cents:6500,fee_month:`${2020+Math.floor(i/12)}-${String(i%12+1).padStart(2,'0')}-01`,due_date:`${2020+Math.floor(i/12)}-${String(i%12+1).padStart(2,'0')}-10`}));
    const capped=finance.getByTestId('parent-finance-limited-history');
    const open=finance.getByTestId('parent-finance-open-total');
    const paid=finance.getByTestId('parent-finance-paid-total');
    const unknown='Μη επιβεβαιωμένο';
    const assertCapEmpty=async name=>{
      await incomplete.waitFor();await capped.waitFor();assert.match(await incomplete.innerText(),/Δεν έχει επιβεβαιωθεί το υπόλοιπο/);
      for(const id of ['parent-finance-due-total','parent-finance-open-total','parent-finance-paid-total','parent-finance-history','parent-download-invoice','parent-download-family-invoice'])assert.equal(await finance.getByTestId(id).count(),0,id);
      assert.equal(await finance.getByRole('button',{name:'Αποθήκευση προτιμήσεων'}).count(),0);
      assert.equal(await finance.locator('[data-fee-id]').count(),0);
      await page.screenshot({path:path.join(artifacts,name+'-'+viewport.name+'.png')});
    };
    const assertCapSettled=async name=>{
      await due.waitFor();await capped.waitFor();assert.equal(await due.innerText(),unknown);assert.equal(await open.innerText(),unknown);
      assert.equal(await paid.innerText(),fmt(650000));
      assert.match(await finance.getByTestId('parent-finance-due').locator('h3').innerText(),/Μη επιβεβαιωμένο/);
      assert.match(await finance.getByTestId('parent-finance-history').locator('h2').innerText(),/εμφανιζόμενες χρεώσεις/);
      assert.equal(await finance.getByTestId('parent-download-family-invoice').isVisible(),true);
      assert.equal(await page.evaluate(()=>{const w=document.querySelector('[data-testid="parent-finance-limited-history"]'),v=document.querySelector('[data-testid="parent-finance-due-total"]');return w.getBoundingClientRect().top<v.getBoundingClientRect().top}),true);
      await page.screenshot({path:path.join(artifacts,name+'-'+viewport.name+'.png')});
    };
    children=[childA,childB,childC];fees=paidB(99);await refresh();await due.waitFor();await filter.selectOption(childA.id);await assertZero('99-selected-A');assert.equal(await capped.count(),0);
    await filter.selectOption('');await due.waitFor();assert.equal(await due.innerText(),fmt(0));assert.equal(await capped.count(),0);
    fees=paidB(100);await refresh();await assertCapSettled('100-all');
    await filter.selectOption(childA.id);await assertCapEmpty('100-A-omitted-row101');
    await filter.selectOption(childB.id);await assertCapSettled('100-B-settled');
    await filter.selectOption(childC.id);await assertCapEmpty('100-C-no-visible');
    fees=[...paidB(99),{...feeA,amount_cents:6500}];await refresh();await assertCapEmpty('100-C-no-visible-positive-A');
    await filter.selectOption(childA.id);await due.waitFor();assert.equal(await due.innerText(),fmt(6500));assert.equal(await open.innerText(),fmt(6500));assert.equal(await paid.innerText(),unknown);
    assert.match(await finance.getByTestId('parent-finance-due').locator('h3').innerText(),/εμφανιζόμενες χρεώσεις/);
    assert.match(await finance.getByTestId('parent-finance-history').locator('strong').innerText(),/Μη επιβεβαιωμένο/);
    await page.screenshot({path:path.join(artifacts,'100-A-visible-due-'+viewport.name+'.png')});
    await filter.selectOption('');await due.waitFor();assert.equal(await due.innerText(),fmt(6500));assert.equal(await paid.innerText(),fmt(643500));
    await filter.selectOption(childB.id);await due.waitFor();assert.equal(await due.innerText(),unknown);
    fees=paidB(99);await refresh();await due.waitFor();assert.equal(await due.innerText(),fmt(0));assert.equal(await capped.count(),0);
    await filter.selectOption(childA.id);await assertZero('99-A-recovery');
    assert.equal(pdfReads,0);assert.equal(privateWrites,0);
    results.push({viewport:viewport.name, familyReads,feeReads,pdfReads,privateWrites,scenarios:['all unmatched nonempty roster','all unmatched empty roster','genuine verified empty','partial positive','selected zero with mismatch','selected zero consistent','99 A true zero','99 all zero','100 all unknown due','100 A omitted row101 unconfirmed','100 B unknown due','100 C no visible','100 C positive A elsewhere','100 A visible due','100 All visible due','100 B unknown due','99 B recovery','99 A recovery']});
      assert.deepEqual(offOrigin,[]);
    }catch(error){failures.push(viewport.name+': '+(error.stack||error.message));await page.screenshot({path:path.join(artifacts,'failure-'+viewport.name+'.png')}).catch(()=>{});}
    finally{await context.close();}
  }
  await writeFile(path.join(artifacts,'finance-scope-report.json'),JSON.stringify({results,failures},null,2));
  assert.deepEqual(failures,[],'Parent finance partial-history mounted checks failed');
  return results;
}
