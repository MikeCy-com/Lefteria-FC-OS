import test from 'node:test';
import assert from 'node:assert/strict';
import { matchesVatDecision, matchesVatProposal, vatOwner } from '../src/lib/admin/pos-vat-workspace.ts';

const academy='lefteria_fc_academy',club='lefteria_fc';
const both=[{id:academy},{id:club}];

test('VAT workspace only accepts one granted destination, with no fallback for ambiguous links',()=>{
  assert.equal(vatOwner(both,[]),null);
  assert.equal(vatOwner(both,[club]),club);
  assert.equal(vatOwner(both,[club,academy]),null);
  assert.equal(vatOwner(both,[club,club]),null);
  assert.equal(vatOwner([{id:academy}],[]),academy);
  assert.equal(vatOwner([{id:academy}],[club]),null);
  assert.equal(vatOwner(both,['']),null);
  assert.equal(vatOwner([], [academy]),null);
  assert.equal(vatOwner([{id:'other'}],['other']),null);
});

test('a pending VAT receipt must match the request, product, owner and evidence before the editor clears',()=>{
  const request={request_id:'req1',product_id:'shirt',variant_id:'medium',treatment_code:'zero_0',
    effective_from:'2026-12-01',authority_reference:'Synthetic reference',justification:'Example only'};
  const {request_id,...fields}=request;
  const receipt={...fields,id:request_id,organization_id:academy,status:'pending',checkout_enabled:false};
  assert.ok(matchesVatProposal(receipt,academy,request));
  for (const key of Object.keys(receipt)) {
    assert.equal(matchesVatProposal({...receipt,[key]:null},academy,request),false,key);
  }
  assert.equal(matchesVatProposal(receipt,club,request),false);
  assert.equal(matchesVatProposal(receipt,academy,{...request,treatment_code:'exempt'}),false);
  assert.equal(matchesVatProposal({...receipt,checkout_enabled:true},academy,request),false);
});

test('an independent decision requires the exact proposal, revision and disabled checkout and fiscal flags',()=>{
  const saved={proposal_id:'one',approved:true,treatment_revision:2,checkout_enabled:false,fiscal_policies_approved:false};
  assert.ok(matchesVatDecision(saved,'one',true));
  assert.equal(matchesVatDecision(saved,'two',true),false);
  assert.equal(matchesVatDecision(saved,'one',false),false);
  for(const field of ['checkout_enabled','fiscal_policies_approved'])
    assert.equal(matchesVatDecision({...saved,[field]:true},'one',true),false);
  for(const version of [null,undefined,'1',-1,0,1.5])
    assert.equal(matchesVatDecision({...saved,treatment_revision:version},'one',true),false);
  assert.ok(matchesVatDecision({...saved,approved:false,treatment_revision:null},'one',false));
  assert.equal(matchesVatDecision({...saved,approved:false},'one',false),false);
});
