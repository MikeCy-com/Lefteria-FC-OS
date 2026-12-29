import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import {
  campaignAmount, campaignAudience, readVerification, validCampaignTerms, verificationChange
} from '../src/lib/admin/footvers-business-review.ts';

const member={
  member_id:'01234567-aaaa-4bbb-8ccc-000000000001',revision:4,state:'listed',age_eligible:true,current_version:true
};
const pending={member_id:member.member_id,member_revision:4,revision:0,verified:false};
const approved={...pending,revision:1,verified:true};
const emptyId='00000000-0000-0000-0000-000000000000';

test('business attestation requires two independent checks on the live approved profile',()=>{
  for (const [identity,age] of [[false,false],[false,true],[true,false],[true,'true']]) {
    assert.equal(verificationChange(member,pending,identity,age),null);
  }
  for (const patch of [
    {state:'requested'},{state:'suspended'},{current_version:false},{age_eligible:false},
    {member_id:emptyId},{member_id:'other'},{revision:5}
  ]) assert.equal(verificationChange({...member,...patch},pending,true,true),null);
  assert.equal(verificationChange(member,null,true,true),null);

  // The verification request must never forward profile details or evidence.
  const body=verificationChange(member,{...pending,extra:'ignored'},true,true);
  assert.deepEqual(body,{...pending,verified:true});
  assert.deepEqual(readVerification(member,approved,body),approved);
});

test('verification rejects swapped and stale records, including unconfirmed writes',()=>{
  const changed=verificationChange(member,pending,true,true);
  for (const patch of [
    {member_id:'01234567-aaaa-4bbb-8ccc-000000000002'},{member_revision:5},
    {revision:0},{revision:1.5},{revision:'1'},{verified:'true'},{verified:false}
  ]) assert.equal(readVerification(member,{...approved,...patch},changed),null);
  assert.equal(readVerification(member,null),null);
  assert.equal(readVerification(member,{...pending,verified:true}),null);
  assert.equal(readVerification(member,{...pending,revision:-1}),null);

  const revoke=verificationChange({...member,age_eligible:false},approved,false,false);
  assert.deepEqual(revoke,{...approved,verified:false});
  assert.equal(readVerification(member,approved,revoke),null);
  assert.equal(readVerification(member,{...revoke},revoke),null);
  assert.deepEqual(readVerification(member,{...revoke,revision:2},revoke),{...revoke,revision:2});
});

const ad={kind:'ad',state:'pending',budget_cents:1925,amount_cents:null};
const boost={...ad,post_id:'01234567-bbbb-4ccc-8ddd-000000000002',post_revision:2};
test('ad and boost quotes lock the requested total in cents, including at the settlement boundary',()=>{
  for (const campaign of [ad,boost]) {
    assert.equal(campaignAmount(campaign,0),1925);
    assert.equal(campaignAmount(campaign,9999),1925);
    const quote={...campaign,state:'quoted',amount_cents:1925};
    assert.equal(campaignAmount(quote,9999),1925);
    assert.equal(campaignAmount({...quote,amount_cents:1926},1926),null);
    assert.equal(campaignAmount({...quote,state:'active'},1925),null);
    for (const value of [0,-1,'1925',19.25,10_000_001]) {
      assert.equal(campaignAmount({...campaign,budget_cents:value},1925),null);
    }
    for (const value of [1,10_000_000]) {
      assert.equal(campaignAmount({...campaign,budget_cents:value},0),value);
    }
  }
});

test('incomplete boost references block pricing without breaking legacy ad and listing prices',()=>{
  for (const patch of [
    {post_id:null},{post_id:emptyId},{post_id:'invalid'},{post_revision:null},{post_revision:0},
    {budget_cents:null},{kind:'listing'}
  ]) assert.equal(validCampaignTerms({...boost,...patch}),false);
  for (const kind of ['ad','listing']) {
    const legacy={kind,state:'pending',post_id:null,post_revision:null,budget_cents:null};
    assert.equal(campaignAmount(legacy,1499),1499);
    assert.equal(campaignAmount(legacy,0),null);
    assert.equal(campaignAmount({...legacy,state:'quoted',amount_cents:1499},1599),1499);
  }
});

test('verification stays in the dedicated staff console and uses its scoped API',()=>{
  const source=name=>readFileSync(new URL('../src/lib/admin/'+name+'.svelte',import.meta.url),'utf8');
  assert.match(source('AdminFanNetworkReview'),/footVers && actor && filter==='listed' && row.state==='listed' && inspecting===row.member_id/);
  const check=source('FootVersBusinessVerification');
  assert.match(check,/canOperateFootVers\(user\)/);
  assert.match(check,/\/api\/admin\/footvers\/business-verification/);
  assert.match(check,/api\.GET\(endpoint,\{\.\.\.options,params:\{query:\{member_id:member.member_id/);
  assert.match(check,/api\.PUT\(endpoint,\{\.\.\.options,body\}\)/);
  assert.match(check,/X-Lefteria-Admin/);
  assert.match(check,/if \(!confirm\(/);
  assert.doesNotMatch(check,/localStorage|sessionStorage|type="(?:file|date)"/);
  assert.doesNotMatch(source('FootVersFinance'),/business-verification|FootVersBusinessVerification/);
});

test('staff review preserves the chosen audience and rejects malformed or unexpected filters',()=>{
  const audience={districts:['limassol','paphos'],age_bands:['25_34','55_plus'],interests:['local','tactics']};
  assert.deepEqual(campaignAudience({...boost,audience}),{
    targeted:true,areas:'Λεμεσός, Πάφος',ages:'25–34, 55+',topics:'Κυπριακό ποδόσφαιρο, Τακτική'
  });
  assert.equal(campaignAudience(ad).targeted,false);
  assert.equal(campaignAudience({...ad,audience:{districts:[],age_bands:[],interests:[]}}).targeted,false);
  for(const patch of [{districts:['__proto__']},{interests:['local','local']},{interests:null},
      {age_bands:['16_17']},{age_bands:'18_24'},{member_id:member.member_id}]) {
    const malformed={...boost,audience:{...audience,...patch}};
    assert.equal(campaignAudience(malformed),null);
    assert.equal(campaignAmount(malformed,1925),null);
  }
  assert.equal(validCampaignTerms({...ad,kind:'listing',audience,budget_cents:null}),false);
});
