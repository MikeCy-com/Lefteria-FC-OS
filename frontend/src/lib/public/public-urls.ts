/**
 * Human-readable URLs for public, already-published identities.
 * Stable opaque IDs are retained for uniqueness, renames and old bookmarks.
 * Never call this with private CRM names: use only public projection DTOs.
 */
const greek: Record<string,string> = {
  'α':'a','β':'v','γ':'g','δ':'d','ε':'e','ζ':'z','η':'i','θ':'th',
  'ι':'i','κ':'k','λ':'l','μ':'m','ν':'n','ξ':'x','ο':'o','π':'p',
  'ρ':'r','σ':'s','ς':'s','τ':'t','υ':'y','φ':'f','χ':'ch','ψ':'ps','ω':'o'
};

export function publicSlug(value: string): string {
  const folded = value.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLocaleLowerCase('el-GR');
  return [...folded].map(char => greek[char] ?? char).join('')
    .replace(/[^a-z0-9]+/g,'-').slice(0,80).replace(/^-+|-+$/g,'');
}

type PersonKind = 'player' | 'staff';
type ClubRouteKind = PersonKind | 'team';
type PublicEntity = {
  id: string; organization_id?: string; name?: string;
  public_slug?: string | null; public_slug_aliases?: readonly string[] | null;
  public_legacy_id_available?: boolean | null;
};
const canonicalAscii = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
const uuidLike = /[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}/;
const opaqueId = /^(?:[0-9a-f]{24}|[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})$/;
const legacyId = /^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$/;
function exactPattern(value: string, pattern: RegExp): boolean {
  return pattern.exec(value)?.[0] === value;
}
function knownOwner(row: PublicEntity): boolean {
  return row.organization_id === 'lefteria_fc' || row.organization_id === 'lefteria_fc_academy';
}
export function validRosterSlug(slug?: string | null): slug is string {
  return typeof slug === 'string' && slug.length <= 80 && exactPattern(slug, canonicalAscii) && !uuidLike.test(slug);
}
export function registeredRosterSlug(kind: ClubRouteKind, row: PublicEntity): string | undefined {
  const slug = row.public_slug;
  if (!knownOwner(row) || !validRosterSlug(slug)) return;
  if (kind !== 'player') return slug;
  const neutral = row.organization_id === 'lefteria_fc_academy'
    ? /^akadimia-paiktis(?:-[2-9]|-[1-9][0-9]+)?$/
    : /^paiktis(?:-[2-9]|-[1-9][0-9]+)?$/;
  if (exactPattern(slug, neutral)) return slug;
}
export function legacyRosterId(kind: ClubRouteKind, row: PublicEntity): string | undefined {
  if (knownOwner(row) && row.public_legacy_id_available === true &&
    exactPattern(row.id, kind === 'player' ? opaqueId : legacyId)) return row.id;
}
// A compound staff path and the explicit team_id parameter already identify
// their legacy namespace. A collision with a bare alias does not erase their
// exact legacy identity, but the row still needs a verified canonical route.
export function explicitRosterId(kind: 'staff' | 'team', row: PublicEntity): string | undefined {
  if (registeredRosterSlug(kind, row) && exactPattern(row.id, legacyId)) return row.id;
}
export function hasRegisteredRoute(kind: ClubRouteKind, row: PublicEntity, value: string): boolean {
  const canonical = registeredRosterSlug(kind, row);
  return !!canonical && validRosterSlug(value) && (canonical === value ||
    (kind !== 'player' && Array.isArray(row.public_slug_aliases) && row.public_slug_aliases.includes(value)));
}
export function rosterIdentity<T extends PublicEntity>(kind: ClubRouteKind, rows: readonly T[], value: string): T | undefined {
  const registered = rows.filter(row => hasRegisteredRoute(kind, row, value));
  if (registered.length) return registered.length === 1 ? registered[0] : undefined;
  const raw = rows.filter(row => legacyRosterId(kind, row) === value);
  if (raw.length) return raw.length === 1 ? raw[0] : undefined;
  if (kind !== 'staff') return;
  const compounds = rows.filter(row => {
    const id = explicitRosterId(kind, row);
    if (!id || !value.endsWith('--' + id)) return false;
    const prefix = value.slice(0, -id.length - 2);
    return validRosterSlug(prefix) && (hasRegisteredRoute(kind, row, prefix) ||
      (typeof row.name === 'string' && prefix === publicSlug(row.name)));
  });
  return compounds.length === 1 ? compounds[0] : undefined;
}
export function personPublicLink(kind: PersonKind, row: PublicEntity): string | undefined {
  const segment = clubRouteSegment(kind, row);
  return segment === undefined ? undefined : '/' + kind + '/' + segment;
}
export function clubRouteSegment(kind: ClubRouteKind, row: PublicEntity): string | undefined {
  return registeredRosterSlug(kind, row) ?? legacyRosterId(kind, row);
}

type FixtureRoute = {organization_id?:string|null;public_slug?:string|null};
export function fixtureSegment(fixture:FixtureRoute):string|undefined {
  return (fixture.organization_id==='lefteria_fc'||fixture.organization_id==='lefteria_fc_academy') &&
    validRosterSlug(fixture.public_slug) ? fixture.public_slug : undefined;
}
export function fixturePublicLink(fixture:FixtureRoute):string|undefined {
  const segment=fixtureSegment(fixture);
  return segment ? '/match/'+segment : undefined;
}

export function publicCanonicalHref(path: string): string {
  if (!path.startsWith('/') || path.startsWith('//')) return 'https://lefteriafc.cy/';
  const url = new URL(path, 'https://lefteriafc.cy');
  // Canonical only verified public owner scope, never return filters,
  // guardian/child context, arbitrary query, tokens or caller parameters.
  const routeParts = url.pathname.split('/');
  const isPublicCatalogDetail = routeParts.length === 3
    && ['events','partners','sponsors','seasons'].includes(routeParts[1])
    && routeParts[2].length > 0;
  const scope = url.searchParams.get('scope');
  const owner = isPublicCatalogDetail && (scope === 'academy' || scope === 'first_team') ? '?scope=' + scope : '';
  const newsOwner = url.searchParams.get('organization_id');
  const isNewsDetail = routeParts.length === 3 && routeParts[1] === 'news' && routeParts[2].length > 0;
  const newsOrganization = isNewsDetail &&
    (newsOwner === 'lefteria_fc' || newsOwner === 'lefteria_fc_academy')
    ? '?organization_id=' + newsOwner : '';
  // Native CMS pages share a route between First Team and Academy. The
  // verified Academy owner is part of the page identity and must survive
  // canonicalization; unrelated search params and spoofed owners must not.
  const websiteOrganization = routeParts.length === 3 && routeParts[1] === 'pages'
    && /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(routeParts[2])
    && newsOwner === 'lefteria_fc_academy'
    ? '?organization_id=lefteria_fc_academy' : '';
  return 'https://lefteriafc.cy' + url.pathname + owner + newsOrganization + websiteOrganization;
}

/** Only already-published HTTPS media URLs may be advertised to social crawlers.
 * Relative/private attachments are not transformed into crawlable endpoints.
 */
export function publicSocialImage(value: string | null | undefined): string | null {
  if (!value || value.length > 2048 || /[\u0000-\u001f\u007f\\]/.test(value)) return null;
  try {
    const url = new URL(value);
    if (url.protocol !== 'https:' || url.username || url.password) return null;
    return url.href;
  } catch { return null; }
}
