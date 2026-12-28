import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { clubLauncher, destinations, footVersOpenPath, storeFallback } from '../src/lib/server/footvers-launch.ts';

const config = {app:'https://fan.example.org',club:'https://club.example.org',appleId:'1234567890',applePublished:true,playPublished:true};
const open = config.app + '/app/footvers/open';
const choose = config.club + '/app/footvers/install#choose';
const ios = 'https://apps.apple.com/app/id1234567890';
const android = 'https://play.google.com/store/apps/details?id=cy.lefteria.footvers';
const fallback = (userAgent, settings=config, href=open, method='GET') =>
  storeFallback(new URL(href), new Request(href,{method,headers:{'user-agent':userAgent}}),settings);

test('the club button and native associations use one clean link, separate from player consent',()=>{
  assert.deepEqual(clubLauncher(config.club,config),{open,android,ios});
  assert.equal(clubLauncher(config.app,config),null);
  const template = JSON.parse(readFileSync(new URL('../../native/footvers/associations/apple-app-site-association.template',import.meta.url)));
  assert.deepEqual(template.applinks.details[0].components.map(entry=>entry['/']).sort(),
    ['/app/footvers/callback/ios',footVersOpenPath]);
  const manifest = readFileSync(new URL('../../native/footvers/android/src/main/AndroidManifest.xml',import.meta.url),'utf8');
  for(const path of [footVersOpenPath,'/app/footvers/callback/android']) assert.ok(manifest.includes('android:path="'+path+'"'));
});

test('missing app uses only the confirmed platform product and drops any inherited fragment',()=>{
  for (const [ua,expected] of [
    ['Android 15; Pixel',android+'#'], ['iPhone; CPU iPhone OS 18',ios+'#'], ['iPad; CPU OS 17',ios+'#'],
    ['Macintosh; Intel Mac OS X',choose],['Android iPhone',choose],['',choose]
  ]) {
    const response=fallback(ua);
    assert.equal(response.status,302);
    assert.equal(response.headers.get('Location'),expected);
    assert.equal(response.headers.get('Referrer-Policy'),'no-referrer');
    assert.match(response.headers.get('Cache-Control'),/no-store/);
    assert.equal(response.headers.get('Set-Cookie'),null);
    assert.equal(response.body,null);
  }
  assert.equal(fallback('Android',config,open,'HEAD').headers.get('Location'),android+'#');
});

test('missing product never sends someone to a search, wrong store, or made-up listing',()=>{
  for(const appleId of ['','0000000000','+123456789','12345678/app','https://test.example.org','1234567890123456']) {
    assert.equal(fallback('iPhone',{...config,appleId}).headers.get('Location'),choose);
  }
  for(const applePublished of [false,undefined,'true']) {
    assert.equal(fallback('iPhone',{...config,applePublished}).headers.get('Location'),choose);
  }
  assert.equal(fallback('Android',{...config,playPublished:false}).headers.get('Location'),choose);
  assert.equal(fallback('Android',{...config,playPublished:'true'}).headers.get('Location'),choose);
});

test('untrusted hosts, arbitrary parameters and player-return URLs cannot become a store redirect',()=>{
  for (const app of [config.club,'','https://bad.invalid','http://fan.example.org','https://x@fan.example.org',
    'https://fan.example.org:8888','https://fan.example.org/','https://fan.example.org?entry=ios','https://127.0.0.1']) {
    assert.equal(destinations({...config,app}),null);
  }
  for(const href of [config.club+footVersOpenPath,open+'?next=anything',open+'#state=unused',open+'/',
    config.app+'/app/footvers/callback/ios',config.app+'/app/footvers/callback/android']) {
    const response=fallback('iPhone',config,href);
    assert.equal(response.status,410);
    assert.equal(response.headers.get('Location'),null);
  }
  assert.equal(fallback('Android',config,open,'POST').status,410);
});

import { prepare } from '../../deploy/footvers/prepare-launch.mjs';

test('launch preparation keeps unpublished products out of the web and club settings',()=>{
  const values = {PUBLIC_ORIGIN:config.club, FOOTVERS_APP_ORIGIN:config.app,
    FOOTVERS_APP_ID_PREFIX:'A123B456CD',FOOTVERS_APP_STORE_ID:'1234567890',CLUBOS_APP_STORE_ID:'1234567891',
    FOOTVERS_PLAY_SIGNING_SHA256:'ab'.repeat(32)};
  const files=prepare(values);
  assert.match(files['web.env'], /FOOTVERS_APP_STORE_PUBLISHED=false/);
  assert.match(files['web.env'], /FOOTVERS_APP_STORE_ID=\nFOOTVERS_PLAY_PUBLISHED=false/);
  assert.match(files['ClubOS.xcconfig'], /FOOTVERS_APP_STORE_PUBLISHED = NO/);
  assert.match(files['android.properties'], /footversPlayPublished=false/);
  assert.deepEqual(JSON.parse(files['associations/apple-app-site-association']).applinks.details[0].appIDs,
    ['A123B456CD.cy.lefteria.footvers']);
  assert.deepEqual(JSON.parse(files['associations/assetlinks.json'])[0].target.sha256_cert_fingerprints,
    [Array(32).fill('AB').join(':')]);
  const published=prepare({...values,FOOTVERS_APP_STORE_PUBLISHED:'true',FOOTVERS_PLAY_PUBLISHED:'true'});
  assert.match(published['web.env'], /FOOTVERS_APP_STORE_PUBLISHED=true/);
  assert.match(published['web.env'],/FOOTVERS_APP_STORE_ID=1234567890\nFOOTVERS_PLAY_PUBLISHED=true/);
  assert.match(published['ClubOS.xcconfig'],/FOOTVERS_APP_STORE_PUBLISHED = YES/);
  assert.match(published['android.properties'],/footversPlayPublished=true/);
  const playOnly=prepare({PUBLIC_ORIGIN:config.club, FOOTVERS_APP_ORIGIN:config.app,
    FOOTVERS_PLAY_SIGNING_SHA256:'ab'.repeat(32),FOOTVERS_PLAY_PUBLISHED:'true'});
  assert.equal(playOnly['ClubOS.xcconfig'],undefined);
  assert.match(playOnly['web.env'],/FOOTVERS_APP_STORE_ID=\nFOOTVERS_PLAY_PUBLISHED=true/);
  for (const bad of [{CLUBOS_APP_STORE_ID:values.FOOTVERS_APP_STORE_ID},{FOOTVERS_APP_ID_PREFIX:'wrong'},
    {FOOTVERS_APP_STORE_ID:''},{FOOTVERS_PLAY_SIGNING_SHA256:'invalid'},{FOOTVERS_PLAY_PUBLISHED:'yes'},
    {FOOTVERS_APP_ORIGIN:config.club},{PUBLIC_ORIGIN:''}]) assert.throws(()=>prepare({...values,...bad}));
});

test('desktop handoff uses only the public link and requires a published platform', async () => {
  const { installation } = await import('../src/lib/server/footvers-install.ts');
  assert.equal(installation(config.app,config),null);
  assert.equal(installation(config.club,{...config,app:config.club}),null);
  for(const applePublished of [true,false]) for(const playPublished of [true,false]) {
    const data=installation(config.club,{...config,applePublished,playPublished});
    assert.equal(data.ios,applePublished ? ios : null);
    assert.equal(data.android,playPublished ? android : null);
    if (!applePublished && !playPublished) {
      assert.equal(data.transfer,null);
      assert.equal(JSON.stringify(data).includes(open),false);
      continue;
    }
    assert.equal(data.transfer.href,open);
    assert.match(data.transfer.image,/^data:image\/gif;base64,[A-Za-z0-9+/]+=*$/);
  }
  const first=installation(config.club,config).transfer;
  const second=installation(config.club,{...config,app:'https://other.example.org'}).transfer;
  assert.equal(second.href,'https://other.example.org/app/footvers/open');
  assert.notEqual(first.image,second.image);
  assert.deepEqual(installation(config.club,config).transfer,first);
  assert.equal(installation(config.club,{...config,appleId:'',playPublished:false}).transfer,null);
});
