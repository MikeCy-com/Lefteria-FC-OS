import { publicSlug } from './public-urls.ts';
export type CatalogKind = 'events' | 'partners' | 'sponsors' | 'seasons';
export type CatalogScope = 'first_team' | 'academy' | null;
export const catalogTitles: Record<CatalogKind, string> = { events: 'ΕΚΔΗΛΩΣΕΙΣ', partners: 'ΟΙ ΣΥΝΕΡΓΑΤΕΣ ΜΑΣ', sponsors: 'ΟΙ ΧΟΡΗΓΟΙ ΜΑΣ', seasons: 'ΠΑΛΑΙΟΤΕΡΕΣ ΣΕΖΟΝ' };
export function catalogScopeLabel(value: string) { return value === 'lefteria_fc_academy' ? 'ΑΚΑΔΗΜΙΑ' : 'ΠΡΩΤΗ ΟΜΑΔΑ'; }
type RouteFields = {
  id: string; organization_id: string; public_slug?: string | null;
  public_slug_aliases?: readonly string[] | null; transitional_slug?: string;
  slug?: string; title?: string; name?: string; season_name?: string;
};

const fallbackName: Record<CatalogKind,string> = { events:'event', partners:'partner', sponsors:'sponsor', seasons:'season' };
const opaqueToken = /[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}|(?:cms-)?[a-f0-9]{32}/gi;
function readable(kind: CatalogKind, value: string | null | undefined): value is string {
  return typeof value === 'string' && value.length <= 80 && /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(value)
    && value.replace(opaqueToken, '') === value && !(kind === 'sponsors' && ['academy','first-team'].includes(value));
}
function stem(kind: CatalogKind, row: RouteFields, title: string) {
  if (kind === 'partners' && row.slug !== row.id && readable(kind,row.slug)) return row.slug;
  return publicSlug(title.replace(opaqueToken,'')) || fallbackName[kind];
}
function nextName(kind: CatalogKind, basis: string, unavailable: ReadonlySet<string>) {
  let slug = basis;
  let ordinal = 2;
  while (!readable(kind,slug) || unavailable.has(slug)) {
    const suffix = '-' + ordinal++;
    slug = basis.slice(0,80-suffix.length).replace(/-+$/,'') + suffix;
  }
  return slug;
}

export function catalogTitle(row: RouteFields) { return row.title ?? row.season_name ?? row.name ?? ''; }

/** Scope the complete visible directory before filtering, paginating or rendering marks. */
export function withCatalogSlugs<T extends RouteFields>(kind: CatalogKind, rows: readonly T[], organization: string): T[] {
  const visible = rows.filter(row => row.organization_id === organization);
  const taken = new Set(visible.map(row => row.id));
  for (const row of visible) {
    if (readable(kind,row.public_slug)) taken.add(row.public_slug);
    for (const alias of row.public_slug_aliases ?? []) taken.add(alias);
  }
  const names = new Map<string,string>();
  for (const row of [...visible].sort((a,b) => a.id < b.id ? -1 : a.id > b.id ? 1 : 0)) {
    if (readable(kind,row.public_slug)) continue;
    const slug = nextName(kind,stem(kind,row,catalogTitle(row)),taken);
    taken.add(slug);
    names.set(row.id,slug);
  }
  return visible.map(row => names.has(row.id) ? { ...row, transitional_slug:names.get(row.id) } : row);
}

export function registeredCatalogRoute(kind: CatalogKind, row: RouteFields) { return readable(kind,row.public_slug); }

export function catalogHref(kind: CatalogKind, row: RouteFields, title: string) {
  const slug = readable(kind,row.public_slug) ? row.public_slug : readable(kind,row.transitional_slug) ? row.transitional_slug
    : nextName(kind,stem(kind,row,title),new Set([row.id]));
  return '/' + kind + '/' + slug + '?scope=' + (row.organization_id === 'lefteria_fc_academy' ? 'academy' : 'first_team');
}

export function catalogCanonicalDetailLink(kind: CatalogKind, row: RouteFields, title: string, partnerSlug?: string|null) {
  return catalogHref(kind, partnerSlug ? { ...row, slug:partnerSlug } : row, title);
}

export function matchingCatalogRows<T extends RouteFields>(kind: CatalogKind, value: string, rows: readonly T[]): T[] {
  const registered = rows.filter(row => registeredCatalogRoute(kind,row) && row.public_slug === value);
  if (registered.length) return registered;
  const aliases = rows.filter(row => registeredCatalogRoute(kind,row) && row.public_slug_aliases?.includes(value));
  if (aliases.length) return aliases;
  const exact = rows.filter(row => row.id === value);
  if (exact.length) return exact;
  const former = rows.filter(row => kind === 'partners' && row.slug === value);
  if (former.length) return former;
  const separator = value.indexOf('--');
  if (separator > 0) return rows.filter(row => row.id === value.slice(separator + 2));
  return rows.filter(row => !registeredCatalogRoute(kind,row) && row.transitional_slug === value);
}

/** Only forward validated list-navigation context, never secrets or arbitrary queries. */
export function catalogCanonicalRedirect(source: URL, canonical: string): string | null {
  const target = new URL(canonical,source.origin);
  if(source.pathname === target.pathname) return null;
  for(const key of ['list_scope','when','type'] as const) {
    const value = source.searchParams.get(key);
    if(value === null) continue;
    if(key === 'list_scope' && !['academy','first_team','all'].includes(value)) continue;
    if(key === 'when' && !['upcoming','past','all'].includes(value)) continue;
    if(key === 'type' && (value.length > 64 || [...value].some(char => char.charCodeAt(0) < 32 || char.charCodeAt(0) === 127))) continue;
    target.searchParams.set(key,value);
  }
  return target.pathname + target.search;
}

export function catalogListHref(kind: CatalogKind, scope: CatalogScope, when: 'upcoming' | 'past' | 'all' = 'all', eventType = 'all') {
  const query = new URLSearchParams();
  if (scope) query.set('scope', scope);
  if (kind === 'events') {
    query.set('when', when);
    if (eventType !== 'all') query.set('type', eventType);
  }
  return '/' + kind + (query.size ? '?' + query.toString() : '');
}
const partnerHeadings = {
    all: { badge:'Στρατηγικές συνεργασίες', lead:'ΛΕΥΤΕΡΙΑ FC', accent:'PARTNERS',
      description:'Ενισχύουμε το πρόγραμμα ανάπτυξης μέσα από συνεργασίες με ελίτ ακαδημίες, τεχνικούς και επαγγελματίες παγκόσμιου επιπέδου.' },
    first_team: { badge:'Πρώτη ομάδα', lead:'ΣΥΝΕΡΓΑΤΕΣ', accent:'ΠΡΩΤΗΣ ΟΜΑΔΑΣ',
      description:'Οι στρατηγικοί συνεργάτες που στηρίζουν την αγωνιστική δραστηριότητα της πρώτης ομάδας της Λευτεριάς FC.' },
    academy: { badge:'Ακαδημία', lead:'ΣΥΝΕΡΓΑΤΕΣ', accent:'ΑΚΑΔΗΜΙΑΣ',
      description:'Οι στρατηγικοί συνεργάτες που ενισχύουν το πρόγραμμα ανάπτυξης της Ακαδημίας Λευτεριάς FC.' }
  };
export function partnerIntroduction(scope: CatalogScope) { return partnerHeadings[scope ?? 'all']; }

export function partnerTypeLabel(value: string): string {
  const labels: Record<string,string> = { technical:'Τεχνικός συνεργάτης',coaching:'Coaching',sponsor:'Χορηγός',
    academic:'Ακαδημαϊκός', medical:'Ιατρικός', media:'Media',other:'Συνεργάτης' };
  return Object.hasOwn(labels,value) ? labels[value] : value;
}

export function eventTypeLabel(value: string): string {
  const labels: Record<string, string> = { open_day: 'Open Day', camp: 'Camp', tournament: 'Τουρνουά', webinar: 'Webinar', social: 'Κοινωνική', community: 'Κοινότητα', trial: 'Δοκιμαστικά', other: 'Εκδήλωση' };
  return Object.hasOwn(labels, value) ? labels[value] : value;
}
export function eventDateTime(value: string): string {
  const date = new Date(value);
  return Number.isFinite(date.getTime()) ? new Intl.DateTimeFormat('el-GR', { timeZone: 'Asia/Nicosia', day: 'numeric', month: 'long', year: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(date) : '—';
}
export function eventPrice(value: number | string): string {
  return Number(value) === 0 ? 'Δωρεάν' : new Intl.NumberFormat('el-GR', { style: 'currency', currency: 'EUR' }).format(Number(value));
}
