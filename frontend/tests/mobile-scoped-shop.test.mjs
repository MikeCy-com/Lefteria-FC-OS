import test from 'node:test';
import assert from 'node:assert/strict';
import {existsSync,readFileSync} from 'node:fs';
import {registerHooks} from 'node:module';
import {fileURLToPath} from 'node:url';
import {createServer} from 'node:http';
import {compile} from 'svelte/compiler';
import {render} from 'svelte/server';

test('explicit mobile shop scope reads only the selected public catalog and preserves that scope',async()=>{
 const club='lefteria_fc',academy='lefteria_fc_academy';
 const product=(owner,name,price,id='shared')=>({id,organization_id:owner,name,price,category:'Εμφάνιση',description:null,image_url:null,in_stock:true,product_type:'clothing',sizes:['M'],delivery_options:[]});
 const ticket=(owner,name,price,id='ticket')=>({id,organization_id:owner,name,price,ticket_type:'match',available:true,description:null,fixture_id:null,max_quantity:4});
 const sections={
  [club]:{organization_id:club,products:[product(club,'FC edition',45)],tickets:[ticket(club,'FC ticket',12)]},
  [academy]:{organization_id:academy,products:[product(academy,'Academy edition',17),product(club,'Foreign disguised item',2,'foreign')],tickets:[ticket(academy,'Academy ticket',3),ticket(club,'Foreign disguised ticket',2,'foreign')]}
 };
 const requests=[];let failure=null;
 const server=createServer((req,res)=>{
  const u=new URL(req.url,'http://fixture.test'),owner=u.searchParams.get('organization_id');
  requests.push({path:u.pathname,owner,cookie:req.headers.cookie,authorization:req.headers.authorization,method:req.method});
  res.setHeader('content-type','application/json');
  if(u.pathname==='/api/public/sections'){
   if(failure===owner){res.statusCode=503;res.end('{}');return;}
   if(failure==='wrong-owner'){res.end(JSON.stringify(sections[club]));return;}
   if(failure==='malformed-array'){res.end(JSON.stringify({...sections[academy],products:null}));return;}
   if(failure==='malformed-stock'){res.end(JSON.stringify({...sections[academy],products:[{...sections[academy].products[0],in_stock:null}]}));return;}
   if(failure==='malformed-sizes'){res.end(JSON.stringify({...sections[academy],products:[{...sections[academy].products[0],sizes:null}]}));return;}
   if(failure==='malformed-price'){res.end(JSON.stringify({...sections[academy],products:[{...sections[academy].products[0],price:''}]}));return;}
   if(failure==='empty'){res.end(JSON.stringify({organization_id:owner,products:[],tickets:[]}));return;}
   res.end(JSON.stringify(sections[owner]));return;
  }
  if(u.pathname==='/api/public/site'){res.end(JSON.stringify({organization_id:owner,club:null,academy_groups:[],teams:[],fixtures:[],news:[]}));return;}
  if(u.pathname==='/api/public/academy/navigation'){res.end(JSON.stringify({organization_id:academy,academy_groups:[]}));return;}
  res.statusCode=404;res.end('{}');
 });
 await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));
 const origin='http://127.0.0.1:'+server.address().port;
 const hooks=registerHooks({
  resolve(specifier,context,nextResolve){
   if (specifier === '$app/state')
     return { url: 'data:text/javascript,export const page={url:new URL("https://fixture.test/app")}', shortCircuit: true };
   if (specifier === '$app/navigation')
     return { url: 'data:text/javascript,export function invalidate(){throw Error("Unexpected SSR invalidation")}', shortCircuit: true };
   if(specifier==='$app/env/private')return {url:'data:text/javascript,'+encodeURIComponent('export const INTERNAL_API_ORIGIN='+JSON.stringify(origin)),shortCircuit:true};
   if(specifier.startsWith('.') && /\/src\//.test(context.parentURL??'') && !/\.[a-z]+$/i.test(specifier)){
    const candidate=new URL(specifier+'.ts',context.parentURL);
    if(existsSync(candidate))return nextResolve(candidate.href,context);
   }
   return nextResolve(specifier,context);
  },
  load(url,context,nextLoad){
   if(url.endsWith('.css'))return {format:'module',source:'export {};',shortCircuit:true};
   if(url.endsWith('.svelte')){const filename=fileURLToPath(url);return {format:'module',source:compile(readFileSync(filename,'utf8'),{filename,generate:'server'}).js.code,shortCircuit:true};}
   return nextLoad(url,context);
  }
 });
 try{
  const {loadMobilePublicContent}=await import('../src/lib/server/mobile-public-content.ts');
  const {default:Screen}=await import('../src/lib/mobile/components/MobilePublicContent.svelte');
  const {page}=await import('$app/state');
  const read=async q=>{requests.length=0;page.url=new URL('https://fixture.test/app?tab=shop'+q);return loadMobilePublicContent(page.url);};
  const only=owner=>assert.deepEqual(requests,[{path:'/api/public/sections',owner,cookie:undefined,authorization:undefined,method:'GET'}]);
  const html=(view,guest)=>render(Screen,{props:{tab:'shop',view,guest}}).body;
  for(const [owner,productName,ticketName] of [[academy,'Academy edition','Academy ticket'],[club,'FC edition','FC ticket']]){
   failure=owner===academy?club:academy;
   const view=await read('&catalog=merchandise&organization_id='+owner);only(owner);
   assert.equal(view.kind,'shop');assert.equal(view.organization,owner);assert.equal(view.catalog.products.length,1);assert.equal(view.catalog.products[0].name,productName);
   for(const guest of [true,false]){
    const body=html(view,guest);
    assert.ok(body.includes(productName));assert.doesNotMatch(body,/Foreign disguised|checkout-submit|target="_blank"/);
    assert.ok(body.includes('href="/app?tab=shop&amp;organization_id='+owner+'"'));
    assert.ok(body.includes('href="/app?tab=shop&amp;organization_id='+owner+'&amp;catalog=merchandise"'));
    assert.match(body,/data-testid="mobile-shop-scope"/);
   }
   const tickets=await read('&organization_id='+owner);only(owner);assert.ok(html(tickets,true).includes(ticketName));
   assert.doesNotMatch(html(tickets,false),/Foreign disguised/);
  }
  for(const bad of ['&organization_id=','&organization_id=unknown','&organization_id='+academy+'&organization_id='+academy,'&organization_id='+club+'&organization_id='+academy]){
   const view=await read('&catalog=merchandise'+bad);
   assert.deepEqual(requests,[]);assert.equal(view.kind,'unavailable');assert.equal(view.shopRetry,null);
   assert.doesNotMatch(html(view,true),/href="\/app\?tab=shop/);
  }
  for(const problem of [academy,'wrong-owner','malformed-array','malformed-stock','malformed-sizes','malformed-price']){
   failure=problem;
   const view=await read('&organization_id='+academy+'&catalog=merchandise');only(academy);assert.equal(view.kind,'unavailable');
   assert.match(html(view,true),/href="\/app\?tab=shop&amp;organization_id=lefteria_fc_academy&amp;catalog=merchandise"/);
   assert.doesNotMatch(html(view,true),/Δεν υπάρχουν δημοσιευμένα προϊόντα|FC edition/);
  }
  failure='empty';
  const empty=await read('&organization_id='+academy+'&catalog=merchandise');only(academy);assert.equal(empty.kind,'shop');assert.match(html(empty,true),/Δεν υπάρχουν δημοσιευμένα προϊόντα/);
  failure=null;
  const combined=await read('&catalog=merchandise');assert.equal(combined.kind,'shop');assert.equal(combined.organization,null);
  assert.deepEqual(combined.catalog.products.map(row=>row.name),['FC edition']);
  assert.ok(requests.some(req=>req.path==='/api/public/sections'&&req.owner===club));
  assert.ok(requests.some(req=>req.path==='/api/public/sections'&&req.owner===academy));
  assert.ok(requests.every(req=>req.cookie===undefined&&req.authorization===undefined&&req.method==='GET'));
 }finally{hooks.deregister();await new Promise(resolve=>server.close(resolve));}
});
