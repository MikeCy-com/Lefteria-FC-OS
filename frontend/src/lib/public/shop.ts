import type { components } from '../api/schema';
import { normalizeSearch } from './navigation.ts';

export type ShopProduct = components['schemas']['PublicSectionProduct'];
export type ShopTicket = components['schemas']['PublicSectionTicket'];
export type ShopTab = 'tickets' | 'merchandise';
export type ShopOrganization = 'lefteria_fc' | 'lefteria_fc_academy';

export function shopTab(url: URL): ShopTab {
  return url.searchParams.get('tab') === 'merchandise' ? 'merchandise' : 'tickets';
}

// A shared logical catalog item can occur in both FC and Academy public
// projections; render it once, preferring the FC public source.
export function uniquePublishedItems<T extends { id: string; organization_id: string }>(
  sources: readonly { organization: ShopOrganization; items: readonly T[] }[]
): T[] {
  const byId = new Map<string, T>();
  for (const { organization, items } of sources) {
    for (const item of items) {
      if (item.organization_id !== organization || typeof item.id !== 'string'
          || !item.id || item.id.length > 128 || byId.has(item.id)) continue;
      byId.set(item.id, item);
    }
  }
  return [...byId.values()];
}

function priceValue(value: number | string): number | null {
  if (typeof value !== 'number' && (typeof value !== 'string' || !value.trim())) return null;
  const numeric = typeof value === 'number' ? value : Number(value);
  if (!Number.isFinite(numeric) || numeric < 0 || numeric > 1_000_000) return null;
  return numeric;
}

export function formatShopPrice(value: number | string): string {
  const numeric = priceValue(value);
  if (numeric === null) return '—';
  return new Intl.NumberFormat('el-CY', {
    style: 'currency', currency: 'EUR', minimumFractionDigits: 2, maximumFractionDigits: 2
  }).format(numeric);
}

function teamFilter(rows: readonly {organization_id:string}[], query: URLSearchParams) {
  const teams = [...new Set(rows.map(item => item.organization_id))];
  const wanted = query.get('team') ?? '';
  return { teams, team: teams.includes(wanted) ? wanted : '' };
}

export function ticketFilter(tickets: readonly ShopTicket[], query: URLSearchParams) {
  const { teams, team } = teamFilter(tickets,query);
  const types = [...new Set(tickets.map(ticket => ticket.ticket_type).filter(Boolean))];
  const type = types.find(value => value === query.get('type')) ?? '';
  const available = query.get('availability') === 'available';
  return {
    teams, team, types, type, available,
    items: tickets.filter(ticket => (!team || team === ticket.organization_id) &&
      (!type || type === ticket.ticket_type) && (!available || ticket.available === true))
  };
}

export function merchandiseFilter(products: readonly ShopProduct[], query: URLSearchParams) {
  const sortLabels = (values: string[]) =>
    [...new Set(values.filter(Boolean))].sort((a, b) => a.localeCompare(b, 'el-CY', {numeric: true}));
  const categories = sortLabels(products.map(product => product.category));
  const sizes = sortLabels(products.flatMap(product => product.sizes));
  const wantedCategory = query.get('category') ?? '';
  const wantedSize = query.get('size') ?? '';
  const category = categories.includes(wantedCategory) ? wantedCategory : '';
  const size = sizes.includes(wantedSize) ? wantedSize : '';
  const search = (query.get('q') ?? '').trim().slice(0, 80);
  const words = normalizeSearch(search).split(/\s+/).filter(Boolean);
  const stockOnly = query.get('stock') === 'available';
  const { teams, team } = teamFilter(products, query);
  const order = query.get('sort');
  const sort = order === 'low' || order === 'high' ? order : '';
  const items = products.filter(product => {
    if (team && team !== product.organization_id) return false;
    if (category && product.category !== category) return false;
    if (size && !product.sizes.includes(size)) return false;
    if (stockOnly && product.in_stock !== true) return false;
    if (!words.length) return true;
    const owner = product.organization_id === 'lefteria_fc_academy' ? 'Ακαδημία' : 'Λευτεριά FC';
    const label = normalizeSearch([product.name,product.category,owner].join(' '));
    return words.every(word => label.includes(word));
  });
  // Only sort the filtered copy. Missing prices follow known prices in either direction.
  if (sort) items.sort((a,b) => {
    const first = priceValue(a.price), second = priceValue(b.price);
    if (first === null || second === null) return Number(first === null) - Number(second === null);
    return sort === 'low' ? first - second : second - first;
  });
  return { categories, sizes, category, size, search, stockOnly, teams, team, sort, items };
}
