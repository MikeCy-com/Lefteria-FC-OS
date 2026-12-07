import test from 'node:test';
import assert from 'node:assert/strict';
import { trainingFeeSummary, validParentTrainingFees, validTrainingFee, validTrainingFeePreferences } from '../src/lib/mobile/finance.ts';

const fee = {
  id: '10000000-1000-4000-8000-000000000001', player_id: 'child-one', child_name: 'Παίκτης Α',
  fee_month: '2026-12-01', due_date: '2026-12-10', amount_cents: 6000, currency: 'EUR',
  status: 'issued', payment_status: 'not_created', checkout_url: null
};
const preferences = { preferred_day: 5, save_card_requested: false,
  automatic_collection_requested: false, automatic_collection_active: false, saved_card_available: false };

test('two sibling charges in one billing month count one month and both issued amounts', () => {
  const sibling = {...fee, player_id: 'child-two', amount_cents: 4000};
  assert.deepEqual(trainingFeeSummary([fee,sibling]),{billedMonths:1,outstandingCents:10000});
  assert.deepEqual(trainingFeeSummary([fee,sibling,{...sibling,fee_month:'2025-12-01',status:'paid'},
    {...fee,fee_month:'2026-11-01',status:'review_required'}]),{billedMonths:3,outstandingCents:10000});
  assert.deepEqual(trainingFeeSummary([]),{billedMonths:0,outstandingCents:0});
});

test('fee dates are real calendar dates before localized display', () => {
  assert.equal(validTrainingFee({...fee,due_date:'2028-02-29'}),true);
  assert.equal(validTrainingFee({...fee,due_date:'2026-02-29'}),false);
  assert.equal(validTrainingFee({...fee,due_date:'2026-04-31'}),false);
});

test('a preference response must confirm card state, scheduled collection and provider inactivity', () => {
  assert.equal(validTrainingFeePreferences(preferences),true);
  assert.equal(validTrainingFeePreferences({preferred_day:5,automatic_collection_active:false}),false);
  assert.equal(validTrainingFeePreferences({...preferences,automatic_collection_active:true}),false);
  assert.equal(validParentTrainingFees({...preferences,fees:[fee]}),true);
  assert.equal(validParentTrainingFees(preferences),false);
});
