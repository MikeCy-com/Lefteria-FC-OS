/**
 * Human-readable URLs for public, already-published identities.
 * The server publishes the permanent URL and its historical names.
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
  id: string; name: string; organization_id?: string; age?: number | string | null;
  public_slug?: string | null; public_slug_aliases?: readonly string[] | null; transitional_slug?: string;
};
export function validRosterSlug(slug?: string | null): slug is string {
  return typeof slug === 'string' && slug.length<=80 && /^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(slug)
    && !/[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}/.test(slug);
}
function personBasis(kind: ClubRouteKind, person: PublicEntity): string {
  if(kind==='player' && (person.organization_id==='lefteria_fc_academy' || typeof person.age!=='number' || person.age<18))
    return person.organization_id==='lefteria_fc_academy'?'akadimia-paiktis':'paiktis';
  return publicSlug((person.name??'').replace(/[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}/gi,'')) || kind;
}
// Older API versions have no persisted aliases. Allocate transitional names
// using the complete visible edition, then keep the published order for display.
export function withRosterRoutes<T extends PublicEntity>(kind: ClubRouteKind, rows: readonly T[]): (T & {transitional_slug?:string})[] {
  if(rows.every(row=>validRosterSlug(row.public_slug))) return [...rows];
  const reserved=new Set(rows.flatMap(row=>[row.id,row.public_slug??'',...(row.public_slug_aliases??[])]));
  const names=new Map<string,string>();
  const pending=rows.filter(row=>!validRosterSlug(row.public_slug)).sort((a,b)=>a.id<b.id?-1:a.id>b.id?1:0);
  for(const person of pending){
    const basis=personBasis(kind,person);
    let slug=basis;
    for(let ordinal=2;reserved.has(slug);ordinal++){
      const suffix='-'+ordinal;
      slug=basis.slice(0,80-suffix.length).replace(/-+$/,'')+suffix;
    }
    reserved.add(slug);
    names.set(person.id,slug);
  }
  return rows.map(person=>names.has(person.id)?{...person,transitional_slug:names.get(person.id)}:person);
}
export function personBySlug<T extends PublicEntity>(rows: readonly T[], slug: string): T | undefined {
  if(!validRosterSlug(slug)) return undefined;
  const found=rows.filter(row=>row.public_slug===slug || row.public_slug_aliases?.includes(slug) || row.transitional_slug===slug);
  return found.length===1 ? found[0] : undefined;
}
export function hasRegisteredRoute(row: Pick<PublicEntity,'public_slug'|'public_slug_aliases'>, value:string): boolean {
  return validRosterSlug(row.public_slug) && validRosterSlug(value) &&
    (row.public_slug===value || row.public_slug_aliases?.includes(value)===true);
}
export function personPublicLink(kind: 'player'|'staff', person: PublicEntity): string {
  return '/' + kind + '/' + clubRouteSegment(kind,person);
}
export function clubRouteSegment(kind: ClubRouteKind, person: PublicEntity): string {
  return validRosterSlug(person.public_slug)?person.public_slug:
    validRosterSlug(person.transitional_slug)?person.transitional_slug:personBasis(kind,person);
}

type FixtureIdentity = Omit<PublicEntity,'name'> & {home_team?:string;away_team?:string;match_date?:string};

function fixtureName(fixture: FixtureIdentity): string {
  const teams = [fixture.home_team, fixture.away_team].filter(Boolean).join('-vs-');
  // During a rolling upgrade the two editions can be fetched separately.
  const edition = fixture.organization_id === 'lefteria_fc_academy' ? 'akadimia' : '';
  return [edition,fixture.match_date,teams].filter(Boolean).join('-') || 'match';
}
export function withFixtureRoutes<T extends FixtureIdentity>(rows: readonly T[]): T[] {
  const numbered = withRosterRoutes('team',rows.map(row => ({...row,name:fixtureName(row)})));
  return rows.map((row,index) => numbered[index].transitional_slug
    ? {...row,transitional_slug:numbered[index].transitional_slug} : row);
}
export function fixtureSegment(fixture: FixtureIdentity): string {
  return clubRouteSegment('team',{...fixture,name:fixtureName(fixture)});
}
export function resolveFixture<T extends FixtureIdentity>(rows: readonly T[], selector:string): T | undefined {
  const registered = rows.find(row=>hasRegisteredRoute(row,selector));
  if(registered) return registered;
  const exact = rows.find(row=>row.id===selector);
  if(exact) return exact;
  const separator = selector.indexOf('--');
  if(separator>0) return rows.find(row=>row.id===selector.slice(separator+2));
  return rows.find(row => validRosterSlug(selector) &&
    (fixtureSegment(row)===selector || row.public_slug_aliases?.includes(selector)));
}
export function fixturePublicLink(fixture: FixtureIdentity): string {
  return '/match/' + fixtureSegment(fixture);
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

/** A confirmed adult First Team public record is the only player identity
 * eligible for search indexing and social cards. Never coerce unknown ages. */
export function isIndexablePublicPlayer(player:{organization_id:unknown;team_type:unknown;age:unknown}):boolean {
  return player.organization_id === 'lefteria_fc' && player.team_type === 'First Team' &&
    typeof player.age === 'number' && Number.isInteger(player.age) && player.age >= 18;
}
