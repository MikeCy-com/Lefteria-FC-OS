import { stateLabel, type Business, type Campaign, type Settings } from '../mobile/footvers/world';

export const deliveryFilters = ['pending','quoted','active','paused','refresh','expired','rejected','revoked'];
export function deliveryLabel(state: string) {
  switch (state) {
    case 'quoted': return 'Προς επαλήθευση';
    case 'paused': return 'Σε παύση';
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
  const enabled = c.kind === 'ad' ? saved.ads : c.kind === 'listing' && saved.paid_listings;
  return payment === 'current' && enabled && b.state === 'approved' && c.sponsored === true
    ? 'active' : 'paused';
}

export function deliveryReport(pages: Business[], saved: Settings, payment: string, now: number | null) {
  const states = new Map<string,string>();
  const groups = [
    {kind:'ad', title:'Διαφημίσεις', enabled:saved.ads, active:0, paused:0, refresh:0, expired:0},
    {kind:'listing', title:'Θέσεις στον χάρτη', enabled:saved.paid_listings, active:0, paused:0, refresh:0, expired:0}
  ];
  let nextExpiry = Infinity;
  for (const b of pages) for (const c of b.campaigns) {
    const state = classify(b,c,saved,payment,now);
    states.set(c.id,state);
    const group = groups.find(g => g.kind === c.kind);
    if (group && (state === 'active' || state === 'paused' || state === 'refresh' || state === 'expired'))
      group[state]++;
    if (c.state === 'active' && now !== null) {
      const end = Date.parse(c.expires_at ?? '');
      if (end > now) nextExpiry = Math.min(nextExpiry,end);
    }
  }
  return {groups, states, nextExpiry};
}

export type DeliveryReport = ReturnType<typeof deliveryReport>;
