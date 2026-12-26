import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {readContactTimeline} from '../src/lib/admin/admin-inbox.ts';

const read=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');

const club='lefteria_fc',academy='lefteria_fc_academy';
const owners=[club,academy];
const messages=Array.from({length:56},(_,i)=>({
 id:'00000000-0000-4000-8000-'+String(i).padStart(12,'0'),
 organization_id:owners[i%2],sender_name:'Fixture',sender_email:'visitor@example.test',
 subject:'general',message:'Example',archived:i%5===0,
 received_at:new Date(Date.UTC(2026,0,1,1,0,0)-i*1000).toISOString()
}));
function contactReply(path){
 const query=new URL(path,'https://fixture.invalid').searchParams;
 const organization_id=query.get('organization_id'),offset=Number(query.get('offset')),limit=Number(query.get('limit'));
 const rows=messages.filter(row=>row.organization_id===organization_id);
 return {organization_id,offset,limit,total:rows.length,items:rows.slice(offset,offset+limit)};
}
const timeline=(recipients,offsets={},request=async path=>Response.json(contactReply(path)),revalidate=async()=>true)=>
 readContactTimeline(recipients,offsets,new AbortController().signal,revalidate,request);

test('one contact timeline advances only the displayed rows per recipient and supports legacy offsets',async()=>{
 const first=await timeline(owners),second=await timeline(owners,first.next),last=await timeline(owners,second.next);
 assert.deepEqual(first.next,{[club]:13,[academy]:12});
 assert.equal(first.total,messages.length);
 assert.deepEqual([...first.items,...second.items,...last.items],messages);
 assert.equal(last.more,false);
 const scoped=await timeline([academy],{[academy]:25});
 assert.deepEqual(scoped.items,messages.filter(row=>row.organization_id===academy).slice(25));
 assert.equal(scoped.total,28);
});
test('a recipient denial rechecks auth before releasing a healthy source and 401 invalidates the entire timeline',async()=>{
 const denied=status=>async path=>{
   const page=contactReply(path);
   return page.organization_id===academy?new Response(null,{status}):Response.json(page);
 };
 let checks=0;
 const result=await timeline(owners,{},denied(403),async()=>{checks++;return true;});
 assert.equal(checks,1);
 assert.deepEqual(result.failed,[{owner:academy,denied:true,page:null}]);
 assert.deepEqual(result.items,messages.filter(row=>row.organization_id===club).slice(0,25));
 await assert.rejects(timeline(owners,{},denied(403),async()=>false),{status:403});
 await assert.rejects(timeline(owners,{},denied(401)),{status:401});
});
test('mismatched and duplicate contact records cannot enter the combined inbox',async()=>{
 const wrong=await timeline([club],{},async path=>Response.json({...contactReply(path),organization_id:academy}));
 assert.deepEqual(wrong.items,[]);
 assert.equal(wrong.failed.length,1);
 await assert.rejects(timeline(owners,{},async path=>{
   const page=contactReply(path);
   page.items[0]={...page.items[0],id:messages[0].id};
   return Response.json(page);
 }),/Duplicate contact/);
});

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
 assert.match(source,/const scope=row.organization_id/);
 assert.match(source,/!scopes.includes\(scope\)/);
 assert.match(source,/item.organization_id===scope&&item.archived===row.archived/);
 assert.match(source,/notifications.reset\(\)/);
 assert.match(source,/if\(key!==identity\)return/);
 assert.match(source,/expected_archived:row.archived/);
 assert.match(source,/\.updated!==true/);
 const marketing=read('routes/admin/marketing/contact-inbox/+page.svelte');
 assert.ok(compile(marketing,{filename:'marketing/contact-inbox/+page.svelte',generate:'server'}).js.code.length>100);
 assert.match(marketing,/role==='super_admin'/);
 assert.match(marketing,/org.id==='lefteria_fc'\|\|org.id==='lefteria_fc_academy'/);
 assert.match(marketing,/\{#if allowed\}\s*<WebsiteContactInbox\s*\/>/);
 assert.match(marketing,/active="website-contact"/);
 const communications=read('routes/admin/communications/+page.svelte');
 assert.doesNotMatch(communications,/<WebsiteContactInbox/);
 assert.match(communications,/data-testid="website-contact-relocation"/);
 assert.match(communications,/href="\/admin\/marketing\/contact-inbox"/);
 assert.match(communications,/\{#if \$auth.session.user.role==='super_admin'/);
});
