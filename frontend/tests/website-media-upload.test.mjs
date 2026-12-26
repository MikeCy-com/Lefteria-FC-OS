import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {compile} from 'svelte/compiler';
import {validWebsiteMediaAlt,parseWebsiteMediaUpload,websiteMediaUploadError} from '../src/lib/admin/website-media-upload.ts';
const id='01234567-89ab-cdef-0123-456789abcdef';
const good={asset_id:id,variant:'large',url:'/api/media/'+id+'/large',content_type:'image/webp',width:1920,height:1080};
test('CMS upload response accepts only exact bounded same-origin asset references',()=>{
  assert.deepEqual(parseWebsiteMediaUpload(good),{url:good.url,asset_id:id,variant:'large'});
  for(const bad of [{url:'https://example.com/image.jpg'},{url:good.url+'?x=1'},{variant:'secret'},
    {asset_id:'another'},{content_type:'image/svg+xml'},{width:8193},{height:0},{width:8192,height:8192}])
    assert.equal(parseWebsiteMediaUpload({...good,...bad}),null);
  assert.equal(parseWebsiteMediaUpload(null),null);
});
test('CMS image descriptions permit Greek and reject invalid text',()=>{
  assert.equal(validWebsiteMediaAlt('Προπόνηση της ΛΕΥΤΕΡΙΑΣ'),true);
  for(const bad of ['', '  ', 'a\nb','α'.repeat(501),null])assert.equal(validWebsiteMediaAlt(bad),false);
  assert.notEqual(websiteMediaUploadError(413),websiteMediaUploadError(422));
});
test('CMS reuses the picker and keeps upload separate from page publication',()=>{
  const page=readFileSync(new URL('../src/routes/admin/website-pages/+page.svelte',import.meta.url),'utf8');
  assert.match(page,/<ImageFilePicker/);
  assert.match(page,/form\.append\('alt',attempt\.alt\)/);
  assert.match(page,/form\.append\('file',attempt\.file\)/);
  assert.match(page,/'Idempotency-Key':attempt\.key/);
  assert.match(page,/controller\.signal\.aborted\|\|!sameMediaAttempt\(attempt\)/);
  assert.match(page,/attempt\.block\.url=uploaded\.url/);
  assert.doesNotThrow(()=>compile(page,{filename:'website-pages/+page.svelte',generate:'server'}));
});
