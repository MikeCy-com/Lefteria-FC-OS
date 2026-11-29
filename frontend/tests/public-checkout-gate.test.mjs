import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const read = (path) => readFileSync(new URL('../' + path, import.meta.url), 'utf8');
const checkout = read('src/routes/checkout/+page.svelte');
const checkoutLoad = read('src/routes/checkout/+page.server.ts');
const success = read('src/routes/checkout/success/+page.svelte');
const successLoad = read('src/routes/checkout/success/+page.server.ts');

test('public checkout stays a fail-closed placeholder', () => {
  assert.match(checkout, /data-testid="checkout-unavailable"/);
  assert.match(checkout, /Η ολοκλήρωση παραγγελίας δεν είναι ακόμη διαθέσιμη/);
  assert.match(checkout, /Δεν έχει γίνει καμία χρέωση/);
  assert.match(checkout, /noindex/);
  assert.doesNotMatch(checkout, /<form|place-order|stripe-session|\/api\/orders|fetch\(|method:\s*['"]POST/);
  assert.match(checkoutLoad, /loadPublicSite\(url, 'lefteria_fc'\)/);
  assert.doesNotMatch(checkoutLoad, /stripe|orders|fetch\(/);
});

test('checkout success never confirms a payment', () => {
  assert.match(success, /data-testid="stripe-success-page"/);
  assert.match(success, /Η πληρωμή με κάρτα δεν είναι ακόμη διαθέσιμη/);
  assert.match(success, /Δεν βρέθηκε ID συνεδρίας πληρωμής/);
  assert.match(success, /noindex/);
  assert.doesNotMatch(success, /καταχωρηθηκε|checkout-submit|fetch\(|method:\s*['"]POST/);
  assert.match(successLoad, /url\.searchParams\.has\('session_id'\)/);
  assert.doesNotMatch(successLoad, /stripe-session|\/api\/orders|fetch\(/);
});
