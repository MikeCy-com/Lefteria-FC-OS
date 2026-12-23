import test from 'node:test';
import assert from 'node:assert/strict';
import { projectFanPublications, publicationKey, fanPublicationBackHref, publicProductFacts } from '../src/lib/mobile/fan-club-publications.ts';

const first='lefteria_fc', academy='lefteria_fc_academy';
const source=(owner)=>({owner,articles:[],sections:{organization_id:owner,gallery:[],sponsors:[],products:[]}});
const row=(owner,id)=>({id,organization_id:owner,title:id,name:id,description:null,excerpt:null,
  created_at:'2026-03-01T12:00:00Z',image_url:'/media/'+id+'.jpg',banner_url:null,logo_url:null});

test('fan stream preserves the owner and published identity across different content types',()=>{
  const club=source(first),school=source(academy);
  club.articles=[{...row(first,'same'),public_slug:'nea-prwtis-omadas'},row(academy,'foreign')];
  school.sections.gallery=[row(academy,'same'),row(academy,'same'),{...row(academy,'bad'),image_url:'javascript:document.cookie'}];
  club.sections.sponsors=[{...row(first,'partner'),website:'https://example.test/partner'}];
  club.sections.products=[row(first,'kit')];
  const feed=projectFanPublications([club,school]);
  assert.equal(feed.partial,false);
  assert.deepEqual(feed.items.map(publicationKey),[
    'story:lefteria_fc:same','photo:lefteria_fc_academy:same','sponsor:lefteria_fc:partner','product:lefteria_fc:kit']);
  assert.equal(feed.items[2].website,'https://example.test/partner');
  assert.equal(feed.items[0].articleSlug,'nea-prwtis-omadas');
});

test('reports separate publication outages and strips unsafe sponsor links and images',()=>{
  const school=source(academy);
  school.articles=null;
  school.sections.sponsors=[{...row(academy,'partner'),website:'javascript:alert(1)',logo_url:'//example.test/a'}];
  const feed=projectFanPublications([{owner:first,articles:[],sections:null},school]);
  assert.equal(feed.partial,true);
  assert.equal(feed.items[0].website,null);
  assert.equal(feed.items[0].image,null);
  assert.deepEqual(projectFanPublications([source(first),source(academy)]),{items:[],partial:false});
});

test('publication return keeps only a supported public feed channel',()=>{
  const back=query=>fanPublicationBackHref(new URLSearchParams(query));
  assert.equal(back('publication=photo%3Ax%3Ay&channel=photo'),'/app?tab=home&channel=photo');
  assert.equal(back('publication=sponsor%3Ax%3Ay&channel=sponsor&organization_id=private&post=x'),'/app?tab=home&channel=sponsor');
  assert.equal(back('publication=x&channel=invalid'),'/app?tab=home');
  assert.equal(back('publication=x&channel=members'),null);
  assert.equal(back('publication=x&channel=mine'),null);
  assert.equal(back('channel=sponsor'),null);
});

test('public product facts do not turn missing or invalid values into free or available merchandise',()=>{
  for(const price of [null,undefined,'',' ',false,true,'0x20','Infinity',-1,NaN,{}])
    assert.equal(publicProductFacts(price,undefined,[]).priceEur,undefined);
  assert.equal(publicProductFacts(0,false,[]).priceEur,0);
  assert.deepEqual(publicProductFacts(' 39.50 ',false,[' S ','S','M','',42]),{priceEur:39.5,inStock:false,sizes:['S','M']});
  assert.equal(publicProductFacts(12,'true',null).inStock,undefined);
  const club=source(first),school=source(academy);
  club.sections.products=[{...row(first,'kit'),price:39,in_stock:true,sizes:['S','M']}];
  school.sections.products=[{...row(academy,'kit'),price:'45.00',in_stock:false,sizes:['XL']}];
  const items=projectFanPublications([club,school]).items;
  assert.equal(items.find(item=>publicationKey(item)==='product:lefteria_fc:kit').priceEur,39);
  assert.equal(items.find(item=>publicationKey(item)==='product:lefteria_fc_academy:kit').inStock,false);
  assert.equal(items.find(item=>publicationKey(item)==='product:lefteria_fc_academy:kit').priceEur,45);
});
