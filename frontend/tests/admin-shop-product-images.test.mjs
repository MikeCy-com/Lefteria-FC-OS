import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
const read=p=>readFileSync(new URL('../../'+p,import.meta.url),'utf8');
const page=read('frontend/src/routes/admin/shop-images/+page.svelte');
test('public merchandise editor is separate from POS and uses exact scoped image-only mutations',()=>{
  assert.doesNotThrow(()=>compile(page,{filename:'shop-images/+page.svelte',generate:'server'}));
  assert.match(page,/<ImageFilePicker kind="product"/);
  assert.match(page,/api\.GET\('\/api\/admin\/website\/shop-products'/);
  assert.match(page,/api\.POST\('\/api\/admin\/website\/shop-products\/\{id\}\/media'/);
  assert.match(page,/api\.PUT\('\/api\/admin\/website\/shop-products\/\{id\}\/image'/);
  assert.doesNotMatch(page,/\bfetch\(/);
  assert.match(page,/body:\{alt:a\.alt,file:a\.file\}/);
  assert.match(page,/form\.append\('alt',alt\)/);
  assert.match(page,/form\.append\('file',file,a\.file\.name\)/);
  assert.match(page,/'Idempotency-Key':a\.key/);
  assert.match(page,/a\.scope===scope/);
  assert.match(page,/expected_version:item\.version,asset_id:asset\.asset_id,variant:asset\.variant/);
  assert.match(page,/expected_version:item\.version,asset_id:null,variant:null/);
  assert.match(page,/controller\.signal\.aborted\|\|currentScope!==scope/);
  assert.doesNotMatch(page,/\/api\/admin\/pos|checkout|cost_cents|price_cents|localStorage|\{@html/);
  const projection=read('backend/src/LefteriaFc.Infrastructure/PublicContent/PostgresPublicSectionsRepository.cs');
  assert.match(projection,/media\.read_published_shop_product_images/);
  assert.match(projection,/row with \{ ImageUrl = image.ImageUrl \}/);
  const api=read('backend/src/LefteriaFc.Api/PublicContent/AdminShopProductImageEndpoints.cs');
  assert.match(api,/\.MapGroup\("\/api\/admin\/website\/shop-products"\)/);
  assert.match(api,/media\.save_shop_product_image/);
  assert.doesNotMatch(api,/pos\.products|price_cents|MapDelete\(/);
});
test('a staged image and retryable upload are exclusive and uncertain saves refresh the selected item',()=>{
  assert.match(page,/pickerLocked=\$derived\(!!busy\|\|loading\|\|!!attempt\|\|!!staged\|\|!canWrite\)/);
  assert.match(page,/bind:value=\{alt\} disabled=\{pickerLocked\}/);
  assert.match(page,/disabled=\{pickerLocked\|\|!validWebsiteMediaAlt\(alt\)\}/);
  assert.match(page,/if\(pickerLocked\|\|!owner/);
  assert.match(page,/if\(busy\|\|loading\|\|attempt\|\|!canWrite/);
  assert.match(page,/restore\?!!staged\|\|!selected\.has_override:!staged/);
  assert.match(page,/recovery=\{organization,identity:authority,id:item\.id,message\};\s*reload\+\+/);
  assert.match(page,/previous\?\.organization===organization&&previous\.identity===identity/);
});
test('only assigned catalog managers receive the public shop image editor link',()=>{
  const user={id:'fixture',username:'fixture',name:'Fixture',role:'manager',permissions:['shop:read','shop:write'],
    organizations:[{id:'lefteria_fc',name:'FC'}]};
  const visible=u=>workspaceDirectoryFor(u).flatMap(area=>area.links).some(link=>link.href==='/admin/shop-images');
  assert.equal(visible(user),true);
  for(const patch of [{role:'cashier'},{role:'editor'},{permissions:['shop:read']},{organizations:[]}])
    assert.equal(visible({...user,...patch}),false);
});
