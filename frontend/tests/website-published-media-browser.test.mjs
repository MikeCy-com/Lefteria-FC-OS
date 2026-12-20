import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {collectPublishedMedia,collectPublishedNewsMedia,mergePublishedMedia,publishedMediaUrl} from '../src/lib/admin/published-media.ts';
import {adminSectionsFor} from '../src/lib/admin/module-catalog.ts';
import {workspaceDirectoryFor} from '../src/lib/admin/workspace-directory.ts';
const file=path=>readFileSync(new URL('../../'+path,import.meta.url),'utf8');
const owner='lefteria_fc',academy='lefteria_fc_academy';
const photo=(id,organization_id,image_url)=>({id,organization_id,title:id,image_url});
const base={
  organization_id:owner,
  gallery:[photo('one',owner,'/api/uploads/gallery/one.jpg'),photo('wrong',academy,'https://example.com/wrong.jpg'),
    photo('evil',owner,'javascript:alert(1)'),photo('bad',owner,'/admin/private.jpg')],
  sponsors:[{id:'gold',organization_id:owner,name:'Gold sponsor',logo_url:'https://example.com/gold.png',banner_url:null},
    {id:'academy',organization_id:academy,name:'Academy',logo_url:'https://example.com/academy.png'}],
  partners:[{id:'partner',organization_id:owner,name:'Partner',hero_image_url:'https://example.com/partner.png',headshot_url:null}],
  events:[{id:'match-day',organization_id:owner,title:'Day',cover_image_url:'https://example.com/gold.png'}]
};
test('only safe public URLs can become CMS image sources',()=>{
  for(const value of ['https://example.com/a.png','/images/a.jpg','/api/uploads/gallery/a.png'])
    assert.equal(publishedMediaUrl(value),value);
  for(const value of ['javascript:alert(1)','data:image/svg+xml,a','//example.com/x','http://example.com/a.jpg',
    'https://name:secret@example.com/photo.png','/app/photo','/admin/photo','/api/private/file','/api/admin/secret',
    'https://example.com/evil\\path','https://example.com/a\n',null,4])
    assert.equal(publishedMediaUrl(value),null,String(value));
});
test('public media inventory is strictly scoped, deduplicated, typed and does not invent records',()=>{
  const results=collectPublishedMedia(base,owner);
  assert.ok(results);
  assert.equal(results.length,3);
  assert.deepEqual(results.map(item=>item.source),['gallery','sponsor','partner']);
  assert.ok(results.every(item=>item.organization_id===owner));
  assert.ok(results.every(item=>!item.url.includes('academy')&&!item.url.includes('private')));
  assert.equal(results[1].alt,'Gold sponsor');
  assert.deepEqual(collectPublishedMedia({...base,gallery:[],sponsors:[],partners:[],events:[]},owner),[]);
  assert.equal(collectPublishedMedia({...base,organization_id:academy},owner),null);
  assert.equal(collectPublishedMedia({...base,events:null},owner),null);
  assert.equal(collectPublishedMedia(null,owner),null);
  assert.equal(collectPublishedMedia({...base,organization_id:academy,gallery:[photo('one',academy,'/academy.png')],
    sponsors:[],partners:[],events:[]},academy)?.[0].organization_id,academy);
});
test('media module, page and image picker require organization grants and leave upload unavailable',()=>{
  const user=(permissions,organizations)=>({id:'actor',role:'editor',name:'Actor',username:'actor',permissions,
    organizations:organizations.map(id=>({id,name:id}))});
  const ids=actor=>adminSectionsFor(actor).flatMap(section=>section.modules).map(module=>module.id);
  assert.ok(ids(user(['gallery:read'],[academy])).includes('media'));
  assert.ok(!ids(user(['news:read'],[academy])).includes('media'));
  assert.ok(!ids(user(['gallery:read'],[])).includes('media'));
  const destination=actor=>workspaceDirectoryFor(actor).flatMap(area=>area.links
    .filter(link=>link.id==='media').map(link=>({area:area.id,href:link.href})));
  for(const organization of [owner,academy])
    assert.deepEqual(destination(user(['gallery:read'],[organization])),[{area:'marketing',href:'/admin/media'}]);
  for(const actor of [user(['news:read'],[academy]),user(['gallery:read'],[]),user(['gallery:write'],[academy])])
    assert.deepEqual(destination(actor),[],'Marketing grouping does not replace the media read grant');
  const page=file('frontend/src/routes/admin/media/+page.svelte');
  const frame=file('frontend/src/lib/admin/AdminFrame.svelte');
  const editor=file('frontend/src/routes/admin/website-pages/+page.svelte');
  const browser=file('frontend/src/lib/admin/PublishedMediaBrowser.svelte');
  assert.match(page,/hasAdminPermission\(\$auth\.session\.user\.permissions,'gallery:read'\)/);
  assert.match(page,/permitted\.some\(o=>o\.id===next\)/);
  assert.match(frame,/workspaceDirectoryFor\(user\)/);
  assert.match(frame,/workspaceAreas\.filter\(item=>\[[^\]]*'marketing'[^\]]*\]\.includes\(item\.id\)\)/);
  assert.match(frame,/data-workspace-domain=\{domain\.id\}/);
  assert.match(frame,/\{#each domain\.links as link,index \(link\.id\)\}/);
  assert.match(frame,/href=\{link\.href\}/);
  assert.match(browser,/credentials:'omit'/);
  assert.match(browser,/collectPublishedMedia\(data,owner\)/);
  assert.match(editor,/asset\.organization_id!==organization/);
  assert.match(editor,/draft\.blocks\[index\]\.url=url/);
  assert.match(editor,/onPick=\{usePublishedImage\}/);
  assert.doesNotMatch(browser,/\bPOST\b|\bDELETE\b|FormData/);
  for(const [path,source] of [
    ['src/routes/admin/media/+page.svelte',page],
    ['src/lib/admin/PublishedMediaBrowser.svelte',browser],
    ['src/routes/admin/website-pages/+page.svelte',editor]])
    assert.doesNotThrow(()=>compile(source,{filename:path,generate:'server'}),path);
});

test('published news imagery is owner verified, paged, and deduplicated against existing assets',()=>{
 const first={offset:0,limit:2,total:3,items:[
   {id:'news1',organization_id:owner,title:'First',image_url:'/api/uploads/news/first.jpg'},
   {id:'news2',organization_id:owner,title:'Second',image_url:'https://example.com/gold.png'}]};
 const next={offset:2,limit:2,total:3,items:[{id:'news3',organization_id:owner,title:'No image',image_url:null}]};
 const result=collectPublishedNewsMedia(first,owner,0,2);
 assert.equal(result?.nextOffset,2);
 assert.equal(result?.assets.length,2);
 assert.equal(collectPublishedNewsMedia(next,owner,2,2)?.nextOffset,null);
 assert.equal(collectPublishedNewsMedia(next,owner,2,2)?.assets.length,0);
 assert.equal(collectPublishedNewsMedia({...first,items:[first.items[0],{...first.items[1],organization_id:academy}]},owner,0,2),null);
 assert.equal(collectPublishedNewsMedia({...first,total:1},owner,0,2),null);
 assert.equal(collectPublishedNewsMedia({...first,items:[first.items[0],first.items[0]]},owner,0,2),null);
 const merged=mergePublishedMedia([collectPublishedMedia(base,owner),result.assets],owner);
 assert.equal(merged.length,4);
 assert.ok(merged.some(item=>item.source==='news'&&item.label==='First'));
 assert.ok(merged.every(item=>item.organization_id===owner));
});
test('absolute and encoded private media routes cannot be reused as public image URLs',()=>{
 for(const value of ['https://lefteriafc.cy/api/admin/auth/profile/photo','https://lefteriafc.cy/app/private',
 '/api/uploads/avatars/photo.jpg','/api/uploads/private_attachments/a.jpg','/api/%61dmin/photo',
 '/api/uploads/news/a%2fb.jpg','https://example.com/api/private/file','/api/uploads/news/%252e%252e'])
 assert.equal(publishedMediaUrl(value),null,value);
 assert.equal(publishedMediaUrl('https://lefteriafc.cy/api/uploads/news/photo.jpg'),'https://lefteriafc.cy/api/uploads/news/photo.jpg');
});
