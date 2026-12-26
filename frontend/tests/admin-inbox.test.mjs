import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import {fileURLToPath} from 'node:url';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';
import {get} from 'svelte/store';
import {createAdminInbox} from '../src/lib/admin/admin-inbox.svelte.ts';
import {inboxScopes,inboxReview,inboxSummaries,readInbox,validContactPage,validSites,validHistory} from '../src/lib/admin/admin-inbox.ts';
import {adminSectionsFor} from '../src/lib/admin/module-catalog.ts';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';

const club='lefteria_fc',academy='lefteria_fc_academy';
const session=(role='super_admin',permissions=['*:*'],organizations=[club])=>({
  id:'staff',role,permissions,organizations:organizations.map(id=>({id,name:id}))
});
const id=i=>'00000000-0000-4000-8000-'+String(i).padStart(12,'0');
const contact=(i,archived=false)=>({id:id(i),organization_id:club,sender_name:'Fixture',sender_email:'contact@example.test',
  subject:'general',message:'Example',received_at:'2026-12-01T10:00:00Z',archived});
const inbox=items=>({organization_id:club,offset:0,limit:50,total:items.length,items});
const site={pos_location_id:'site-one',name:'Point A',city_name:'Town',academy_city_id:null,academy_location_id:null};
const directory={organization_id:club,sites:[site]};
const sale=(i,status)=>({sale_id:id(i),register_id:'reg',register_label:'Register',status,total_cents:1295,
  created_at:'2026-12-01T10:00:00Z',paid_at:null,receipt_id:null,receipt_number:null});
const history=sales=>({organization_id:club,pos_location_id:'site-one',limit:50,sales});
const read=(user,request)=>readInbox(user,new AbortController().signal,request);

test('only assigned super admins can read website contacts, POS also requires both capabilities',async()=>{
  const permissions=['finance:read','shop:read'];
  for(const role of ['coach','marketing','accountant','cashier','editor','matchday_editor']){
    assert.deepEqual(await read(session(role),()=>assert.fail('Denied actor made a request')),[]);
  }
  for(const single of permissions)assert.deepEqual(inboxScopes(session('manager',[single],[academy])),[]);
  for(const role of ['manager','super_admin']){
    for(const owners of [[],[club],[academy],[club,academy]]){
      const scopes=inboxScopes(session(role,permissions,[...owners,...owners,'foreign']));
      assert.deepEqual(scopes.filter(s=>s.source==='orders').map(s=>s.owner),role==='super_admin'?owners:owners.filter(owner=>owner===academy));
      assert.deepEqual(scopes.filter(s=>s.source==='contact').map(s=>s.owner),role==='super_admin'?owners:[]);
    }
  }
});

test('First Team managers never request site sales and dual-owner managers only review Academy sales',async()=>{
  const permissions=['shop:read','finance:read'];
  for(const owners of [[club],[club,academy],[academy,club],[academy]]){
    const user=session('manager',permissions,owners),paths=[];
    const groups=await read(user,async url=>{
      paths.push(url);
      if(!url.endsWith('organization_id='+academy))return new Response(null,{status:403});
      return Response.json({...url.includes('/sales?')?history([sale(5,'awaiting_payment')]):directory,organization_id:academy});
    });
    const allowed=owners.includes(academy);
    assert.deepEqual(paths,allowed?['/api/admin/pos/sites?organization_id='+academy,
      '/api/admin/pos/sites/site-one/sales?organization_id='+academy]:[]);
    assert.deepEqual(groups.map(g=>g.entries[0].id),allowed?[id(5)]:[]);
    assert.equal(adminSectionsFor(user).flatMap(s=>s.modules).some(m=>m.id==='orders'),allowed);
    const link=workspaceDirectoryFor(user).flatMap(s=>s.links).find(m=>m.id==='pos-sites');
    assert.equal(link?.href,allowed?'/admin/pos?organization_id='+academy+'#pos-sites':undefined);
  }
});

test('only active contacts and unsettled POS sales enter the inbox and each link keeps its scope',async()=>{
  const contacts=Array.from({length:26},(_,i)=>contact(i,i!==25));
  const sales=['awaiting_payment','partially_paid','paid','voided'].map((status,i)=>sale(i,status));
  const paths=[];
  const groups=await read(session(),async(url,options)=>{
    assert.equal(options.credentials,'same-origin');assert.equal(options.cache,'no-store');
    assert.equal(options.method,'GET');assert.ok(options.signal instanceof AbortSignal);
    const parsed=new URL(url,'https://fixture.test');
    assert.equal(parsed.searchParams.get('organization_id'),club);
    paths.push(parsed.pathname);
    return Response.json(url.includes('/website/')?inbox(contacts):url.includes('/sales?')?history(sales):directory);
  });
  assert.equal(new Set(paths).size,3);
  const [contactsGroup,orders]=groups;
  assert.doesNotMatch(JSON.stringify(contactsGroup),/Fixture|contact@example|Example/);
  assert.equal(contactsGroup.entries.length,1);
  assert.equal(contactsGroup.entries[0].href,'/admin/marketing/contact-inbox?organization_id='+club+'&offset=25#message-'+id(25));
  assert.deepEqual(orders.entries.map(e=>e.id),[id(0),id(1)]);
  assert.equal(orders.entries[0].href,'/admin/pos?organization_id='+club+'&pos_location_id=site-one&sale_id='+id(0)+'#pos-sites');
  assert.ok(orders.entries.every(entry=>!entry.message));
});

test('cross-owner, duplicate or untrusted payloads never become a valid empty result',async()=>{
  assert.equal(validContactPage(inbox([contact(1)]),academy,0,50),false);
  assert.equal(validContactPage(inbox([contact(1),contact(1)]),club,0,50),false);
  assert.equal(validContactPage(inbox([{...contact(1),archived:0}]),club,0,50),false);
  assert.equal(validSites({...directory,sites:[site,site]},club),false);
  assert.equal(validHistory(history([]),club,'other-site'),false);
  assert.equal(validHistory(history([sale(1,'pending')]),club,'site-one'),false);
  assert.equal(validHistory(history([sale(1,'paid'),sale(1,'paid')]),club,'site-one'),false);
  const groups=await read(session(),async url=>url.includes('/website/')?new Response(null,{status:503}):Response.json({...directory,sites:[]}));
  assert.deepEqual(groups.map(g=>g.unavailable),[true,false]);
  assert.equal(groups[1].unassigned,true);
});

test('review links reject foreign owner, duplicate owner, absent owner, invalid site or mixed channels',()=>{
  for(const query of ['organization_id=unknown','organization_id='+club+'&organization_id='+club,
    'sale_id='+id(1),'pos_location_id=site','organization_id='+club+'&pos_location_id=../other',
    'organization_id='+club+'&offset=25'])assert.equal(inboxReview(query,'orders'),null);
  assert.equal(inboxReview('organization_id='+club+'&offset=3','contact'),null);
  assert.equal(inboxReview('organization_id='+club+'&offset=25','contact').offset,25);
  assert.equal(inboxReview('organization_id='+club+'&pos_location_id=site-one','orders').site,'site-one');
});

test('counts distinguish a capped recent page from a verified zero',async()=>{
  const contacts=Array.from({length:50},(_,i)=>contact(i,true));
  const sales=contacts.map((_,i)=>sale(i,'paid'));
  const groups=await read(session(),async url=>Response.json(url.includes('/website/')?{...inbox(contacts),total:75}:
    url.includes('/sales?')?history(sales):directory));
  assert.ok(groups.every(g=>g.limited&&!g.unavailable&&g.entries.length===0));
});

test('a concurrent assistant read waits for the dashboard snapshot without extra requests',async()=>{
  const wait=Promise.withResolvers();
  let calls=0;
  const store=createAdminInbox(()=>session('super_admin',[]),{},async()=>{calls++;return wait.promise;});
  const dashboard=store.load();
  const assistant=store.load().then(()=>get(store).status);
  await Promise.resolve();
  wait.resolve(Response.json(inbox([contact(1)])));
  assert.equal(await assistant,'ready');
  await dashboard;
  assert.equal(calls,1);
});

test('shared bell and panel coalesce requests and clear stale results on change of identity',async()=>{
  const wait=Promise.withResolvers();
  let actor=session('super_admin',[]),calls=0;
  const store=createAdminInbox(()=>actor,{},async()=>{calls++;return wait.promise;});
  const first=store.load(),second=store.load();
  assert.equal(calls,1);
  actor=session('editor');store.sync();
  wait.resolve(Response.json(inbox([contact(1)])));
  await Promise.all([first,second]);
  assert.equal(get(store).status,'idle');assert.deepEqual(get(store).groups,[]);
  await store.load();assert.equal(calls,1);
});

test('revoked sessions or failed session rechecks clear every source and revalidate only once',async()=>{
  for(const status of [401,403]){
    let expired=0,revoked=0;
    const store=createAdminInbox(()=>session(),{invalidateSession(){expired++;},bootstrap(){revoked++;}},
      async url=>url.includes('/website/')?Response.json(inbox([contact(1)])):new Response(null,{status}));
    await store.load();
    assert.equal(get(store).status,'denied');assert.deepEqual(get(store).groups,[]);
    assert.deepEqual([expired,revoked],status===401?[1,0]:[0,1]);
  }
});

test('a denied POS site hides all sales while other sources wait for successful live revalidation',async()=>{
  const recheck=Promise.withResolvers(),started=Promise.withResolvers();
  let rechecks=0;
  const store=createAdminInbox(()=>session(),{bootstrap(){rechecks++;started.resolve();return recheck.promise;}},
    async url=>{
      if(url.includes('/website/'))return Response.json(inbox([contact(1)]));
      if(url.includes('/site-one/'))return Response.json(history([sale(1,'awaiting_payment')]));
      if(url.includes('/site-two/'))return new Response(null,{status:403});
      return Response.json({...directory,sites:[site,{...site,pos_location_id:'site-two'}]});
    });
  const loading=store.load();
  await started.promise;
  assert.equal(get(store).status,'loading');assert.deepEqual(get(store).groups,[]);
  recheck.resolve(true);await loading;
  assert.equal(rechecks,1);assert.equal(get(store).status,'ready');
  const [contacts,orders]=get(store).groups;
  assert.equal(contacts.entries[0].id,id(1));
  assert.equal(orders.denied,true);assert.equal(orders.unavailable,true);assert.deepEqual(orders.entries,[]);
});

test('a successful recheck cannot revive another actor’s records, and a 401 takes priority over a 403',async()=>{
  let actor=session();
  const store=createAdminInbox(()=>actor,{async bootstrap(){actor={...actor,id:'another'};return true;}},
    async url=>url.includes('/website/')?Response.json(inbox([contact(1)])):new Response(null,{status:403}));
  await store.load();store.sync();
  assert.equal(get(store).status,'idle');assert.deepEqual(get(store).groups,[]);
  let invalidated=0,rechecked=0;
  const mixed=createAdminInbox(()=>actor,{invalidateSession(){invalidated++;},async bootstrap(){rechecked++;return true;}},
    async url=>new Response(null,{status:url.includes('/website/')?403:401}));
  await mixed.load();
  assert.deepEqual([invalidated,rechecked],[1,0]);assert.deepEqual(get(mixed).groups,[]);
});

test('inbox components compile, bell keeps senders private and authorized reviews stay in their original workspaces',()=>{
  for(const file of ['AdminInboxPanel','AdminInboxBell','AdminPosSitesPanel','WebsiteContactInbox']){
    const source=readFileSync(new URL('../src/lib/admin/'+file+'.svelte',import.meta.url),'utf8');
    for(const generate of ['client','server'])compile(source,{filename:file+'.svelte',generate});
    if(file==='AdminInboxBell')assert.doesNotMatch(source,/sender|\.message|\.email|\.description|\{@html/);
    if(file==='AdminPosSitesPanel')assert.match(source,/data\.sites\.find\(s=>s\.pos_location_id===targetSite\)/);
  }
});

test('one website summary counts only verified active messages, suppresses ambiguous counts and separates POS',async()=>{
  const user=session('super_admin',[],[club,academy]);
  const readBoth=async(academyResponse)=>read(user,async url=>url.endsWith('organization_id='+club+'&offset=0&limit=50')
    ?Response.json(inbox([contact(1),contact(2,true)])):academyResponse);
  const other=i=>Response.json({...inbox([{...contact(i),organization_id:academy}]),organization_id:academy});
  const [unified]=inboxSummaries(await readBoth(other(3)));
  assert.equal(unified.href,'/admin/marketing/contact-inbox');
  assert.equal(unified.count,2);assert.equal(unified.partial,false);
  const [partial]=inboxSummaries(await readBoth(new Response(null,{status:503})));
  assert.equal(partial.count,1);assert.equal(partial.partial,true);assert.equal(partial.unavailable,false);
  const [duplicate]=inboxSummaries(await readBoth(other(1)));
  assert.equal(duplicate.unavailable,true);assert.equal(duplicate.count,0);
});

test('dashboard and bell share a single website link, separate scoped POS reviews and private retries',async()=>{
  const panel=new URL('../src/lib/admin/AdminInboxPanel.svelte',import.meta.url);
  const bell=new URL('../src/lib/admin/AdminInboxBell.svelte',import.meta.url);
  const hooks=registerHooks({
    resolve(specifier,context,next){
      if([panel.href,bell.href].includes(context.parentURL)&&specifier==='./admin-inbox.svelte.ts')
        return {url:new URL('./test-inbox-context.mjs',panel).href,shortCircuit:true};
      return next(specifier,context);
    },
    load(url,context,next){
      if([panel.href,bell.href].includes(url))return {format:'module',shortCircuit:true,
        source:compile(readFileSync(new URL(url),'utf8'),{filename:fileURLToPath(url),generate:'server'}).js.code};
      if(url.endsWith('/test-inbox-context.mjs'))return {format:'module',shortCircuit:true,
        source:"import {getContext} from 'svelte'; export const useAdminInbox=()=>getContext('inbox');"};
      return next(url,context);
    }
  });
  try{
    const {default:Panel}=await import(panel.href);
    const {default:Bell}=await import(bell.href);
    const show=(store,component=Panel)=>render(component,{context:new Map([['inbox',store]])}).body.replaceAll('&amp;','&');
    let responseMode='active';
    const actor=session('super_admin',['*:*'],[club,academy]);
    const store=createAdminInbox(()=>actor,{async bootstrap(){return true;}},async url=>{
      const owner=new URL(url,'https://fixture.test').searchParams.get('organization_id');
      if(responseMode==='failed')return new Response(null,{status:owner===academy?503:403});
      if(url.includes('/website/')){
        if(responseMode==='partial'&&owner===academy)return new Response(null,{status:503});
        if(responseMode==='limited'&&owner===club)
          return Response.json({...inbox(Array.from({length:50},(_,i)=>contact(i,i!==0))),total:51});
        if(responseMode==='active'&&owner===academy)
          return Response.json({...inbox([{...contact(7),organization_id:academy}]),organization_id:academy});
        const page=owner===club?inbox([contact(2),contact(1)]):{...inbox([]),organization_id:academy};
        return Response.json(page);
      }
      if(responseMode==='limited'&&url.includes('/sales?'))
        return Response.json(history(Array.from({length:50},(_,i)=>sale(i,'paid'))));
      if(url.includes('/sales?'))return Response.json(history([sale(3,'partially_paid')]));
      return Response.json(owner===club?directory:{organization_id:academy,sites:[]});
    });
    assert.match(show(store),/Έλεγχος εκκρεμοτήτων/);
    await store.load();
    const html=show(store);
    for(const markup of [html,show(store,Bell)]){
      assert.equal(markup.match(/<a /g)?.length,3);
      assert.equal(markup.match(/href="\/admin\/marketing\/contact-inbox"/g)?.length,1);
      assert.doesNotMatch(markup,/Fixture|contact@example|Example|Register|#message-/);
    }
    assert.match(show(store,Bell),/Ειδοποιήσεις · 4 εκκρεμότητες/);
    assert.match(html,/data-testid="admin-inbox-contact"/);
    assert.ok(html.includes('href="/admin/pos?organization_id='+club+'&pos_location_id=site-one&sale_id='+id(3)+'#pos-sites"'));
    assert.ok(html.includes('href="/admin/pos?organization_id='+academy+'#pos-sites"'));
    assert.match(html,/Χωρίς σημείο POS/);
    assert.match(html,/<strong[^>]*>3<\/strong>/);
    assert.doesNotMatch(html,/Fixture|contact@example|Example|Register|<details|<button/);
    responseMode='limited';await store.load(true);
    const limited=show(store);
    assert.match(limited,/<strong[^>]*>1\+<\/strong>/);
    assert.match(limited,/Στα τελευταία 50 μηνύματα/);
    assert.match(limited,/Στις τελευταίες 50 πωλήσεις ανά σημείο/);
    assert.doesNotMatch(limited,/sale_id=/);
    responseMode='partial';await store.load(true);
    assert.match(show(store),/<strong[^>]*>2\+<\/strong>/);
    assert.match(show(store,Bell),/τουλάχιστον 3/);
    assert.match(show(store),/Μερικά στοιχεία/);
    responseMode='failed';await store.load(true);
    const unavailable=show(store);
    assert.doesNotMatch(unavailable,/href=|<strong|<a /);
    assert.equal(unavailable.match(/<button /g)?.length,3);
    assert.match(unavailable,/Χωρίς πρόσβαση/);
    assert.match(unavailable,/Μη διαθέσιμο/);
    assert.match(unavailable,/Δοκιμή ξανά/);
    assert.doesNotMatch(show(createAdminInbox(()=>session('manager'),{})),/admin-inbox-panel/);
  }finally{hooks.deregister();}
});
