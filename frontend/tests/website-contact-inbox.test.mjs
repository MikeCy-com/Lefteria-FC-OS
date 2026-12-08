import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';

const read=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');

test('website contact submits a private request and only acknowledges a committed receipt',()=>{
 const source=read('lib/public/PublicContactForm.svelte');
 assert.match(read('routes/contact/+page.svelte'),/<PublicContactForm organization=\{data.organization\}/);
 assert.match(read('routes/academy/+page.svelte'),/<PublicContactForm organization="lefteria_fc_academy"/);
 assert.ok(compile(source,{filename:'contact.svelte',generate:'server'}).js.code.length>100);
 assert.match(source,/fetch\('\/api\/public\/contact'/);
 assert.match(source,/credentials:'omit'/);
 assert.match(source,/privacy_acknowledged:true/);
 assert.match(source,/response.status!==202/);
 assert.match(source,/\.code!=='received'/);
 assert.match(source,/onclick=\{openEmailDraft\}/);
});
test('contact inbox is an actual owner-scoped super-admin view with verified writes',()=>{
 const source=read('lib/admin/WebsiteContactInbox.svelte');
 assert.ok(compile(source,{filename:'WebsiteContactInbox.svelte',generate:'server'}).js.code.length>100);
 assert.match(source,/role==='super_admin'/);
 assert.match(source,/row.organization_id===scope/);
 assert.match(source,/expected_archived:row.archived/);
 assert.match(source,/\.updated!==true/);
 assert.match(read('routes/admin/communications/+page.svelte'),/<WebsiteContactInbox\s*\/>/);
});
