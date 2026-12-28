import type { components } from '../api/schema';
import { validCents, validId } from './footvers-business-review.ts';

export type AdvertisingPage = components['schemas']['FootVersAdvertising'];
export type Deposit = components['schemas']['FootVersAdDeposit'];

// Parse either Greek or dot decimals as whole cents, never rounding an
// operator's input to the nearest billable amount.
export function impressionPrice(input:string) {
  const match=/^(0|[1-9]\d{0,5})(?:[,.](\d{1,2}))?$/.exec(input.trim());
  if (!match) return null;
  const cents=Number(match[1])*100+Number((match[2]??'').padEnd(2,'0'));
  return validCents(cents) ? cents : null;
}

function instant(value:unknown) {
  return typeof value==='string' && /^\d{4}-\d{2}-\d{2}T.*(?:Z|[+-]\d{2}:\d{2})$/.test(value) &&
    Number.isFinite(Date.parse(value));
}

function validDeposit(row:Deposit) {
  return row && validId(row.request_id) && validId(row.business_id) &&
    typeof row.business_name==='string' && row.business_name.trim().length>0 &&
    validCents(row.amount_cents) && (row.method==='bank_transfer' || row.method==='card') &&
    instant(row.requested_at) && ((row.status==='awaiting' && row.paid_at===null) ||
      ((row.status==='received' || row.status==='refund_pending') && instant(row.paid_at)));
}

export function validAdvertisingPage(page:AdvertisingPage, cursors:readonly string[]) {
  return Number.isSafeInteger(page.revision) && Number(page.revision)>0 && validCents(page.unit_cost_cents) &&
    instant(page.changed_at) && typeof page.payment_status==='string' &&
    (page.paid_delivery_until===null || instant(page.paid_delivery_until)) &&
    Array.isArray(page.requests) && page.requests.every(validDeposit) &&
    new Set(page.requests.map(row=>row.request_id)).size===page.requests.length &&
    (page.next_before===null || (page.requests.length>0 && validId(page.next_before) &&
      !cursors.includes(page.next_before)));
}
