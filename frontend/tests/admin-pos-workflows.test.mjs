import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {stripTypeScriptTypes} from 'node:module';
import {compile} from 'svelte/compiler';

const source=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');
const catalog=source('routes/admin/pos/+page.svelte');
const receipt=source('routes/admin/pos/receipts/[receiptId]/+page.svelte');
const checkout=source('lib/admin/AdminPosCashierCheckoutPanel.svelte');
const shifts=source('lib/admin/AdminPosCashierShiftsPanel.svelte');

test('opening and counted cash stay fixed while the shift request is unconfirmed',()=>{
  for(const field of ['bind:value={opening}','bind:value={counted}','bind:checked={confirmedClose}']){
    assert.ok(shifts.includes(field+' disabled={writing}'),field);
  }
  assert.ok(shifts.includes('pendingOpenId||crypto.randomUUID()'));
  assert.ok(shifts.includes('pendingCloseId||crypto.randomUUID()'));
  assert.ok(shifts.includes('finally{writing=false;}'));
});

test('prepared sales keep their register and organization until completion or cancellation',()=>{
  for(const panel of [checkout,shifts]){
    assert.deepEqual(compile(panel,{generate:'client'}).warnings,[]);
    assert.match(panel,/return \(\)=>notify\?\.\(false\)/);
  }
  assert.match(checkout,/checkoutLocked=\$derived\(preparing\|\|!!prepared\)/);
  assert.match(checkout,/!prepared&&!complete&&!preparing&&!writePending/);
  assert.match(checkout,/if\(!uuid\(tenderId\)\)tenderId=crypto\.randomUUID\(\)/);
  assert.match(shifts,/registerLocked=\$derived\(writing\|\|checkoutLocked\)/);
  assert.match(shifts,/select value=\{selected\} disabled=\{registerLocked\|\|catalogWriting\}/);
  assert.match(shifts,/if\(!browser\|\|registerLocked\|\|catalogWriting\|\|!selectedRegister/);
  assert.match(shifts,/writePending=\{writing\|\|catalogWriting\}/);
  assert.match(catalog,/fieldset class="admin-pos-owner-actions" disabled=\{registerLocked\}/);
  assert.match(catalog,/if\(!registerLocked&&assignments\.some/);
  assert.match(catalog,/!showCategoryForm \|\| writing \|\| registerLocked/);
  assert.match(catalog,/!showProductForm \|\| productMediaAttempt \|\| productWriting \|\| registerLocked/);
});

test('receipt line numbers and unit prices follow sale_lines bounds even when totals reconcile',()=>{
  const start=receipt.indexOf('function safeReceipt(');
  const validator=receipt.slice(start,receipt.indexOf('$effect(',start));
  const safeReceipt=new Function(stripTypeScriptTypes(validator)+'; return safeReceipt;')();
  const org='lefteria_fc_academy',id='11111111-1111-4111-8111-111111111118';
  const valid=(number,price)=>{
    const lines=[500,price].map((cents,index)=>({
      line_number:index?number:1,quantity:1,unit_price_cents:cents,line_total_cents:cents,
      product_name:'Εμφάνιση',variant_name:index?'Μ':'L'
    }));
    return safeReceipt({organization_id:org,receipt_id:id,register_id:'desk',receipt_number:123,
      issued_at:'2026-12-10T12:00:00Z',payload_sha256:'a'.repeat(64),
      receipt:{schema_version:1,receipt_kind:'pos_sale',organization_id:org,currency:'EUR',
        receipt_number:123,subtotal_cents:500+price,total_cents:400+price,tax_cents:0,
        discount_cents:100,fiscal_policy_version:'1',lines}},org,id);
  };
  assert.equal(valid(2,1),true);
  assert.equal(valid(30,10000000),true);
  for(const [number,price] of [[1,100],[0,100],[31,100],[2,-100],[2,0],[2,10000001]]){
    assert.equal(valid(number,price),false);
  }
});

test('checkout receipt links retain the one granted organization without silently selecting another',()=>{
  assert.deepEqual(compile(receipt,{generate:'client'}).warnings,[]);
  assert.match(checkout,/encodeURIComponent\(complete\.receipt_id\)[\s\S]*new URLSearchParams\(\{organization_id:owner\}\)/);
  assert.match(receipt,/page\.url\.searchParams\.getAll\('organization_id'\)/);
  assert.match(receipt,/requested\.length===1\?assigned\.find\(org=>org===requested\[0\]\)\?\?null:null/);
  assert.match(receipt,/!allowed\|\|!org\|\|!assigned\.includes\(org\)/);
  assert.match(receipt,/url\.searchParams\.set\('organization_id',value\)/);
  assert.match(receipt,/active=false;controller\.abort\(\)/);
  assert.match(receipt,/!safeReceipt\(value,org,id\)/);
  assert.match(receipt,/receipt\.organization_id===owner&&receipt\.receipt_id===page\.params\.receiptId/);
  assert.doesNotMatch(receipt,/method:|localStorage|sessionStorage|@html/);
});

test('receipt views show the stored lines, exempt VAT and full integrity evidence on screen and paper',()=>{
  assert.match(receipt,/each receipt\.receipt\.lines as line/);
  assert.match(receipt,/line\.quantity\} × \{euros\(line\.unit_price_cents\)/);
  assert.match(receipt,/euros\(line\.line_total_cents\)/);
  assert.match(receipt,/schema_version===2\}\s*<span>Απαλλαγή ΦΠΑ/);
  assert.match(receipt,/euros\(receipt\.receipt\.total_cents\)/);
  assert.match(receipt,/\{receipt\.payload_sha256\}/);
  assert.match(receipt,/onclick=\{\(\)=>window\.print\(\)\}/);
  assert.match(receipt,/@media print[\s\S]*\.no-print\{display:none!important/);
});

test('cashier tasks preserve the mounted shift and catalog searching never replaces basket inputs',()=>{
  assert.deepEqual(compile(catalog,{generate:'client'}).warnings,[]);
  assert.match(catalog,/cashierOwner&&hasAdminPermission\(\$auth\.session\.user\.permissions,'shop:operate'\)/);
  assert.match(catalog,/hidden=\{cashierView!=='shifts'\}>\s*<AdminPosCashierShiftsPanel/);
  assert.match(catalog,/hidden=\{cashierView!=='install'\}><AdminPosTerminalLink/);
  assert.match(catalog,/filteredProducts = \$derived\(catalog\?\.products\.filter/);
  assert.match(catalog,/each filteredCategories as category/);
  assert.match(catalog,/each filteredProducts as product/);
  assert.match(catalog,/AdminPosBasketPreview products=\{catalog\.products\} categories=\{catalog\.categories\}/);
  assert.match(catalog,/!canEdit \|\| !catalog \|\| showProductForm/);
  assert.match(catalog,/!canEdit \|\| showCategoryForm/);
  assert.match(catalog,/void actorId;\s*categoryQuery='';clearProducts\(\)/);
});
