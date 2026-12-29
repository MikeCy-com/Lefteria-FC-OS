import { stateLabel, type Business, type Campaign, type Settings } from '../mobile/footvers/world.ts';
import { adFunds, campaignAmount, meteredAd, pageCredit } from './footvers-business-review.ts';

export const deliveryFilters = ['pending','quoted','funding','active','paused','exhausted','unfunded','refresh','expired','rejected','revoked'];
export function deliveryLabel(state: string) {
  switch (state) {
    case 'quoted': return 'Με προσφορά';
    case 'funding': return 'Προς έλεγχο παραστατικού';
    case 'paused': return 'Σε παύση';
    case 'exhausted': return 'Εξαντλήθηκε το όριο';
    case 'unfunded': return 'Αναμονή χρηματοδότησης';
    case 'refresh': return 'Χρειάζεται ανανέωση';
    default: return stateLabel(state);
  }
}

// Read-only projection. A current finance checkpoint alone cannot verify a
// particular campaign. Only the server can set sponsored for that placement.
function classify(b: Business, c: Campaign, saved: Settings, payment: string, now: number | null) {
  if (c.state !== 'active') return c.state;
  const end = Date.parse(c.expires_at ?? '');
  if (now === null || !Number.isFinite(end)) return 'refresh';
  if (end <= now) return 'expired';
  if (c.kind === 'ad' && c.owner_paused) return 'paused';
  if (payment === 'refresh') return 'refresh';
  if (meteredAd(c)) {
    if (b.funds_held===true || payment!=='current') return 'paused';
    const funds=adFunds(c);
    if (!funds || pageCredit(b)===null || b.funds_held!==false) return 'refresh';
    // A fully funded residual below one whole impression is released to the
    // page. This can exhaust an ad even when spend is below the nominal cap.
    if (funds.reserved===0 && funds.due===0) return 'exhausted';
    if (funds.reserved<funds.rate) return funds.due>0 ? 'unfunded' : 'refresh';
  }
  const enabled = c.kind === 'ad' ? saved.ads : c.kind === 'listing' && saved.paid_listings;
  return payment === 'current' && enabled && b.state === 'approved' && c.sponsored === true
    ? 'active' : 'paused';
}

export function deliveryReport(pages: Business[], saved: Settings, payment: string, now: number | null) {
  const states = new Map<string,string>();
  // Funding review is a separate filter: an active ad can still be spending
  // its original reserve while its additional funding awaits confirmation.
  const invoices = new Set<string>();
  const groups = [
    {kind:'ad', title:'Διαφημίσεις', enabled:saved.ads, active:0, paused:0, refresh:0, expired:0, exhausted:0, unfunded:0},
    {kind:'listing', title:'Θέσεις στον χάρτη', enabled:saved.paid_listings, active:0, paused:0, refresh:0, expired:0, exhausted:0, unfunded:0}
  ];
  let nextExpiry = Infinity;
  for (const b of pages) for (const c of b.campaigns) {
    const state = classify(b,c,saved,payment,now);
    states.set(c.id,state);
    if (b.state==='approved' && c.state!=='pending' && state!=='refresh' &&
        campaignAmount(c,0)!==null) invoices.add(c.id);
    const group = groups.find(g => g.kind === c.kind);
    if (group && (state === 'active' || state === 'paused' || state === 'refresh' || state === 'expired' ||
        state === 'exhausted' || state === 'unfunded')) group[state]++;
    if (c.state === 'active' && now !== null) {
      const end = Date.parse(c.expires_at ?? '');
      if (end > now) nextExpiry = Math.min(nextExpiry,end);
    }
  }
  return {groups, states, invoices, nextExpiry};
}

export type DeliveryReport = ReturnType<typeof deliveryReport>;
