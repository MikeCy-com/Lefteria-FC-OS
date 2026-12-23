import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {fanAdvertisementHref} from '../src/lib/mobile/fan-advertisements.ts';
import {sponsorWebsiteLabel} from '../src/lib/mobile/fan-club-publications.ts';

const read=path=>readFileSync(new URL('../src/'+path,import.meta.url),'utf8');

test('ordinary navigation in the mobile application never launches a website or a second browser tab',()=>{
  const surfaces=[
    'lib/mobile/components/MobileFanAdvertisement.svelte',
    'lib/mobile/components/MobileFanClubFeed.svelte',
    'lib/mobile/components/MobileFanReels.svelte',
    'lib/mobile/components/MobileFanPayablHub.svelte',
    'lib/mobile/components/MobileTrainingFees.svelte',
    'lib/mobile/components/MobileCalendar.svelte',
    'lib/mobile/components/MobileDelegatedCalendar.svelte',
    'routes/app/[...path]/+page.svelte'
  ];
  for(const path of surfaces){
    const source=read(path);
    assert.doesNotMatch(source,/target\s*=\s*(?:['_"]_blank['"]|\{[^}]*_blank)/,path+' must not open another browser page');
    assert.doesNotMatch(source,/window\.location\.(?:assign|replace)|location\.assign\(/,path+' must not redirect the application shell');
  }
  assert.doesNotMatch(read(surfaces[1]),/href=\{(?:selected\.website|link\.url)\}/);
  assert.doesNotMatch(read(surfaces[2]),/href=\{row\.media_url\}/);
  assert.doesNotMatch(read(surfaces[3]),/href=\{status\.checkout_url\}|startFanHubCheckout/);
  assert.doesNotMatch(read(surfaces[4]),/href=\{fee\.checkout_url\}/);
  assert.doesNotMatch(read(surfaces[5]),/href=\{mapUrl\}/);
  assert.doesNotMatch(read(surfaces[6]),/href=\{mapUrl\}/);
  assert.doesNotMatch(read(surfaces[7]),/href=\{'mailto:'|href=\{'tel:'|href=\{url\}.*target/);
});

test('unsupported external destinations have honest in-app states while supported destinations stay internal',()=>{
  const advertisement=read('lib/mobile/fan-advertisements.ts');
  const fanFeed=read('lib/mobile/components/MobileFanClubFeed.svelte');
  const reels=read('lib/mobile/components/MobileFanReels.svelte');
  const fanHub=read('lib/mobile/components/MobileFanPayablHub.svelte');
  const fees=read('lib/mobile/components/MobileTrainingFees.svelte');
  const calendar=read('lib/mobile/components/MobileCalendar.svelte');
  const delegated=read('lib/mobile/components/MobileDelegatedCalendar.svelte');
  const sponsor={source_kind:'sponsor',source_id:'approved-partner',organization_id:'lefteria_fc',title:'Partner',summary:null,image_url:null,website:'https://example.test',price_eur:null,provider:null,media_url:null};
  const destination=new URL(fanAdvertisementHref(sponsor),'https://club.example');
  assert.equal(destination.pathname,'/app');
  assert.equal(destination.searchParams.get('tab'),'home');
  assert.equal(destination.searchParams.get('publication'),'sponsor:lefteria_fc:approved-partner');
  assert.equal(sponsorWebsiteLabel('https://www.example.test/partner'),'example.test');
  assert.equal(sponsorWebsiteLabel('javascript:alert(1)'),null);
  assert.match(fanFeed,/fan-sponsor-website-in-app/);
  assert.match(fanFeed,/social-notice/);
  assert.match(reels,/fan-reel-embed-unavailable/);
  assert.match(fanHub,/fan-in-app-checkout-unavailable/);
  assert.match(fanHub,/fan-in-app-payment-pending/);
  assert.match(fees,/parent-fee-in-app-payment-unavailable/);
  const paymentNotice=fees.indexOf('data-testid="parent-fee-in-app-payment-unavailable"');
  const invoiceMenu=fees.indexOf('<RecordActions label="Παραστατικό διδάκτρων"');
  const menuEnd=fees.indexOf('</RecordActions>',invoiceMenu);
  assert.ok(invoiceMenu>=0&&menuEnd>invoiceMenu&&paymentNotice>menuEnd,
    'The essential payment status is outside the optional invoice actions menu');
  assert.match(calendar,/calendar-map-in-app-unavailable/);
  assert.match(delegated,/delegated-calendar-map-in-app-unavailable/);
});
