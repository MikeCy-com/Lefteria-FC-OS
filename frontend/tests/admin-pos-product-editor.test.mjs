import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import {compile} from 'svelte/compiler';
const page = readFileSync(new URL('../src/routes/admin/pos/+page.svelte', import.meta.url), 'utf8');

test('product editor uses only verified owner-scoped admin API and current write authority',()=>{
  assert.match(page,/data-testid="admin-pos-product-editor"/);
  assert.match(page,/data-testid="admin-pos-product-form"/);
  assert.match(page,/hasAdminPermission\(\$auth\.session\.user\.permissions, 'shop:write'\)/);
  assert.match(page,/if \(!browser \|\| !canEdit \|\| !owner \|\| !showProductForm/);
  assert.match(page,/method:currentId===null \? 'POST' : 'PUT'/);
  assert.match(page,/credentials:'same-origin',cache:'no-store'/);
  assert.match(page,/'X-Lefteria-Admin':'1'/);
  assert.match(page,/expected_version:productVersion/);
  assert.match(page,/response\.status===409/);
  assert.match(page,/response\.status===401 \|\| response\.status===403/);
  assert.match(page,/verifiedProduct\(result,currentId,name,variants\)/);
  assert.match(page,/showProductForm=false;\s*retry\+\+/);
  assert.doesNotMatch(page,/\binnerHTML\b|\{@html\}|\/api\/pos\/(checkout|sales|payments)/);
});

test('editor preserves currency cents, full variants, safe image URLs, 16-variant maximum and parent scale',()=>{
  assert.match(page,/centsFromEuros\(value: string\)/);
  assert.match(page,/price <= 0/);
  assert.match(page,/variants\.push\(\{id:variant\.id,name:variant\.name,cost_cents:cost,price_cents:price\}\)/);
  assert.match(page,/productVariants\.length > 16/);
  assert.match(page,/productVariants\.length >= 16/);
  assert.match(page,/newVariant\(next\)/);
  assert.match(page,/\/\^https:/);
  assert.match(page,/font-family:'Fira Sans Extra Condensed'/);
  assert.match(page,/\.admin-pos-variant-row\{display:grid/);
  assert.match(page,/@media\(max-width:600px\)/);
  assert.match(page,/Η παραγωγική διασύνδεση πληρωμών και οι ανεπαλήθευτες πωλήσεις παραμένουν ανενεργές/);
  assert.match(page,/<AdminPosCashierShiftsPanel/);
});

test('product form selection cannot leak across owner/permission changes',()=>{
  assert.match(page,/const selected = owner;\s*const permission = canEdit/);
  assert.match(page,/showProductForm = false;\s*editingProductId = null;\s*productVersion = null;/);
  assert.match(page,/owner !== selectedOwner \|\| \$auth\.session\?\.user\.id !== userId \|\| !canEdit/);
  assert.match(page,/!catalog\.categories\.some\(c => c\.id === selectedCategory && c\.active\)/);
});

test('private POS images stage against the selected saved product, then use the existing complete versioned save',()=>{
  const read=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8');
  const media=read('backend/src/LefteriaFc.Api/PublicContent/AdminWebsiteMediaEndpoints.cs');
  const delivery=read('backend/src/LefteriaFc.Api/PublicContent/PublicMediaEndpoints.cs');
  const api=read('backend/src/LefteriaFc.Api/Pos/AdminPosProductEndpoints.cs');
  const writer=read('backend/src/LefteriaFc.Infrastructure/Persistence/Migrations/20261227121000_PosProductManagedImageReferences.cs');
  assert.match(page,/<ImageFilePicker kind="product"/);
  assert.match(page,/Αποθηκεύστε πρώτα το νέο προϊόν/);
  assert.match(page,/api\.POST\('\/api\/admin\/pos\/products\/\{id\}\/media'/);
  assert.match(page,/query: \{ organization_id: attempt\.organization \}, path: \{ id: attempt\.id \}/);
  assert.match(page,/header: \{ 'X-Lefteria-Admin': '1', 'Idempotency-Key': attempt\.key \}/);
  assert.match(page,/body: \{ alt: attempt\.alt, file: attempt\.file \}/);
  assert.match(page,/form\.append\('alt', alt\);\s*form\.append\('file', file, attempt\.file\.name\)/);
  assert.match(page,/parseWebsiteMediaUpload\(data\)/);
  assert.match(page,/controller\.signal\.aborted\|\|!currentProductMedia\(attempt\)/);
  assert.match(page,/editingProductId===attempt\.id/);
  assert.match(page,/productImage=uploaded\.url/);
  assert.match(page,/managedWebsiteMediaUrl\(productImage\)/);
  assert.match(api,/group\.MapPost\("\/\{id\}\/media", AdminWebsiteMediaEndpoints\.UploadPosProduct\)/);
  assert.match(media,/posProduct \? "shop:write"/);
  assert.match(media,/pos\.read_admin_catalog\(@digest,@org\)/);
  assert.match(media,/media\.stage_pos_product_asset/);
  assert.match(delivery,/access\.PosEnabled \?/);
  assert.match(delivery,/media\.read_admin_pos_product_asset/);
  assert.match(writer,/CREATE OR REPLACE FUNCTION pos\.write_admin_product/);
  assert.match(writer,/version=_expected_version/);
  assert.match(writer,/INSERT INTO audit\.security_events/);
  assert.doesNotThrow(()=>compile(page,{filename:'admin/pos/+page.svelte',generate:'server'}));
});

test('a failed attempt must be retried or cancelled before another selection or save',()=>{
  assert.match(page,/function beginProductMedia\(file:File\) \{\s*if\(productMediaAttempt\|\|stagedProductImage\|\|/);
  assert.match(page,/!showProductForm \|\| productMediaAttempt \|\| productWriting/);
  assert.match(page,/\{#if !productMediaAttempt && !stagedProductImage\}/);
  assert.match(page,/stagedProductImage=\{previous:attempt\.previous\}/);
  assert.match(page,/productImage=stagedProductImage\.previous/);
  assert.match(page,/disabled=\{!!productMediaAttempt \|\| productWriting \|\| writing \|\| registerLocked\}/);
});
