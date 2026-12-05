import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {indexingHeaders,isPrivateIndexPath} from '../src/lib/server/indexing-policy.ts';

test('private shells including missing routes, data requests, case aliases and encoded paths never index',()=>{
 for(const path of ['/admin','/admin/login','/ADMIN/not-a-route','/admin/users/__data.json','/%61dmin/users','/app','/profile','/register','/checkout/success','/cart','/payments/return','/academy/registration','/api/admin/settings/social','/api/mobile/auth/me']){
  assert.ok(isPrivateIndexPath(path),path);
  for(const status of [200,302,401,404,503])assert.deepEqual(indexingHeaders(new URL('https://lefteriafc.cy'+path),status),{'x-robots-tag':'noindex, nofollow, noarchive','cache-control':'private, no-store'});
 }
});
test('academy intake receipts and document routes stay private without blocking public API projections',()=>{
 const origin='https://lefteriafc.cy';
 for(const path of ['/api/public/academy/registration','/api/public/academy/registration/example/documents']){
  for(const status of [202,403,405,503]){
   assert.deepEqual(indexingHeaders(new URL(path,origin),status),{
    'x-robots-tag':'noindex, nofollow, noarchive',
    'cache-control':'private, no-store'
   },`${path} ${status}`);
  }
 }
 for(const path of ['/api/public/site','/api/public/news','/api/public/academy/registrations']){
  assert.deepEqual(indexingHeaders(new URL(path,origin),200),{},path);
 }
});
test('indexable public production pages retain cache policy; preview and errors do not index',()=>{
 for(const path of ['/','/academy','/academy/groups','/news','/apple','/administration','/sitemap.xml','/robots.txt']){
  assert.deepEqual(indexingHeaders(new URL('https://lefteriafc.cy'+path),200),{},path);
  assert.deepEqual(indexingHeaders(new URL('https://preview.example.test'+path),200),{'x-robots-tag':'noindex, nofollow, noarchive','cache-control':'private, no-store'});
 }
 assert.deepEqual(indexingHeaders(new URL('https://lefteriafc.cy/missing'),404),{'x-robots-tag':'noindex'});
});
test('primary public pages have distinct server-rendered metadata and home has valid structured data',()=>{
 const routes=['','academy/','about/','news/','contact/'];
 const titles=new Set(),descriptions=new Set();
 for(const path of routes){
  const source=readFileSync(new URL('../src/routes/'+path+'+page.svelte',import.meta.url),'utf8');
  assert.ok(compile(source,{filename:path+'page.svelte',generate:'server'}).js.code.length>100);
  const title=source.match(/<title>([^<]+)<\/title>/)?.[1];
  const description=source.match(/<meta name="description" content="([^"]+)"/)?.[1];
  assert.ok(title&&description);
  titles.add(title);descriptions.add(description);
  for(const key of ['og:title','og:description','og:url','og:image','og:locale'])assert.ok(source.includes('property="'+key+'"'),path);
  assert.ok(source.includes('name="twitter:card"'));
  if(!path){
   const json=JSON.parse(source.match(/<script type="application\/ld\+json">([\s\S]+?)<\/script>/)[1]);
   assert.deepEqual(json['@graph'].map(x=>x['@type']),['WebSite','SportsOrganization']);
   assert.equal(json['@graph'][0].url,'https://lefteriafc.cy/');
  }
 }
 assert.equal(titles.size,routes.length);assert.equal(descriptions.size,routes.length);
});
