import test from 'node:test';
import assert from 'node:assert/strict';
import {publishedChoices,homepagePlacements} from '../src/lib/public/website-campaigns.ts';
import {validSponsorWindow,validShopWindow} from '../src/lib/public/website-pages.ts';
const club='lefteria_fc',academy='lefteria_fc_academy';
const sponsor={organization_id:club,id:'s',name:'Test',public_slug:'test',logo_url:'/api/uploads/sponsors/one.webp'};
const product={organization_id:club,id:'p',name:'Kit',in_stock:true,image_url:'/api/uploads/products/kit.webp'};
const feed={generated_at:'2026-12-26T22:00:00Z',time_zone:'Asia/Nicosia',organization_id:club,sponsors:[sponsor],products:[product]};
const dates={starts_on:'2026-12-27',ends_on:'2026-12-27'};
const approved=async (kind,source=feed,owner=club)=>({audience:'all_ages',key:(await publishedChoices(source,owner,kind))[0].key});
const schedule={sponsor_window:{...dates,sponsor:await approved('sponsor')},
  shop_window:{...dates,artwork:'product',product:await approved('product')}};
const none={sponsors:[],product:null};
test('club sponsor and shop choices use independent public snapshots on Cyprus days',async()=>{
  const selected={sponsors:[sponsor],product:{name:product.name,image:product.image_url}};
  for(const time of [feed.generated_at,'2026-12-27T21:59:59Z']){
    assert.deepEqual(await homepagePlacements({...feed,generated_at:time},club,schedule,[sponsor]),selected);
  }
  for(const time of ['2026-12-26T21:59:59Z','2026-12-27T22:00:00Z','invalid'])
    assert.deepEqual(await homepagePlacements({...feed,generated_at:time},club,schedule,[sponsor]),none);
  assert.deepEqual(await homepagePlacements(feed,club,null,[sponsor]),{...none,sponsors:[sponsor]});
  assert.deepEqual(await homepagePlacements({...feed,products:[]},club,schedule,[sponsor]),{...none,sponsors:[sponsor]});
});
test('replaced, withdrawn, out-of-stock, duplicate and wrong-owner records lose promotion',async()=>{
  for(const change of [{sponsors:[],products:[]},{sponsors:[{...sponsor,name:'Renamed'}],products:[{...product,in_stock:false}]},
    {sponsors:[sponsor,sponsor],products:[product,product]},{sponsors:[{...sponsor,logo_url:'/api/uploads/sponsors/two.png'}],products:[{...product,name:'New'}]},
    {sponsors:[{...sponsor,organization_id:academy}],products:[{...product,organization_id:academy}]}]){
    assert.deepEqual(await homepagePlacements({...feed,...change},club,schedule,[sponsor]),none);
  }
  const junior={...sponsor,organization_id:academy};
  const source={...feed,organization_id:academy,sponsors:[junior],products:[{...product,organization_id:academy}]};
  assert.deepEqual(await homepagePlacements(source,academy,schedule,[junior]),none);
  const local={...schedule,sponsor_window:{...dates,sponsor:await approved('sponsor',source,academy)}};
  assert.deepEqual(await homepagePlacements(source,academy,local,[junior]),{...none,sponsors:[junior]});
});
test('unverified audience, mismatched channels, private and third-party media cannot supply a public ad',async()=>{
  for(const audience of ['adult','unknown',null]){
    const target={...schedule.sponsor_window.sponsor,audience};
    assert.equal(validSponsorWindow({...dates,sponsor:target}),false);
    assert.equal(validShopWindow({...dates,artwork:'product',product:target}),false);
  }
  for(const image_url of ['https://invalid.example/photo','/api/mobile/private.jpg','/api/uploads/sponsors/one.webp'])
    assert.deepEqual(await publishedChoices({...feed,products:[{...product,image_url}]},club,'product'),[]);
});
