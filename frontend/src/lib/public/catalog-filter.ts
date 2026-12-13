import type { CatalogCard } from '../server/public-catalog';
import { catalogScopeLabel, eventTypeLabel, partnerTypeLabel, type CatalogKind } from './PublicCatalog.ts';
import { clubDay, CLUB_TIME_ZONE } from './fixture-clock.ts';
import { normalizeSearch } from './navigation.ts';

const month = new Intl.DateTimeFormat('el-GR', { timeZone: CLUB_TIME_ZONE, month: 'long', year: 'numeric' });

export const sponsorTiers = [
  {key:'mega', title:'Mega Sponsor'}, {key:'gold', title:'Gold Sponsor'},
  {key:'silver', title:'Silver Sponsor'}, {key:'supporter', title:'Supporter'}
];

function category(kind: CatalogKind, card: CatalogCard) {
  if (kind === 'events') {
    const time = Date.parse(card.meta ?? '');
    const key = clubDay(time)?.slice(0, 7);
    return key ? { key, title: month.format(time) } : null;
  }
  if (kind === 'partners') return { key: card.label, title: partnerTypeLabel(card.label) };
  if (kind === 'sponsors') {
    const key = card.label.toLowerCase();
    return sponsorTiers.find(tier => tier.key === key) ?? { key, title: card.label };
  }
  return null;
}

// Index only cards returned for this list. Keep the server's display order and scoped detail URLs.
export function catalogIndex(kind: CatalogKind, cards: CatalogCard[]) {
  const options = new Map<string, string>();
  const entries = cards.map(card => {
    const group = category(kind, card);
    if (group?.key) options.set(group.key, group.title);
    const text = normalizeSearch([
      card.title, card.summary, card.scopeLabel || catalogScopeLabel(card.organization), group?.title,
      kind === 'events' ? eventTypeLabel(card.label) : null, card.event?.location,
      kind === 'seasons' ? card.label : null, card.executiveRole, card.executiveName
    ].join(' '));
    return { card, key: group?.key, text };
  });
  return {
    options: [...options],
    filter(query: string, key: string) {
      const terms = normalizeSearch(query).split(/\s+/);
      return entries.filter(entry => (!key || entry.key === key) &&
        terms.every(term => entry.text.includes(term))).map(entry => entry.card);
    }
  };
}
