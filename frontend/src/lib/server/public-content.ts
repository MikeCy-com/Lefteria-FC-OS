import { INTERNAL_API_ORIGIN } from '$app/env/private';
import { error } from '@sveltejs/kit';
import { createApiClient } from '../api/client';
import { activeHomeSections } from '../public/homepage-editorial';
import { publishedHomeReviews, reviewSummary } from '../public/home-reviews';
import { homepagePlacements } from '../public/website-campaigns';
import type { WebsiteNavigationData } from '../public/website-pages';
import { publishedHomeSponsors } from '../public/home-sponsors';
import { publishedCurrentSeason } from '../public/current-season';
import { previewTable } from '../public/team-tables';
import { isPollList, type ClubPoll } from '../engagement/polls';
import { validGroupSlug, withAcademyGroupSlugs } from '../public/academy-group-urls';
import { verifiedPublicSite } from '../public/verified-site';
import { projectPotm } from '../public/potm';
import type { PublicSections } from '../public/sections-types';
import type { HomeSponsorCard, PublicReview, PublicArticle, PublicGroup, PublicHomeData, PublicNews, PublicNewsScope, PublicOrganization, PublicPageData, PublicSite } from '../public/types';

export function publicOrganization(url: URL, fixed?: PublicOrganization): PublicOrganization {
  const value = fixed ?? url.searchParams.get('organization_id') ?? 'lefteria_fc';
  if (value !== 'lefteria_fc' && value !== 'lefteria_fc_academy') error(400, 'Μη έγκυρος οργανισμός.');
  return value;
}

export function publicNewsScope(url: URL): PublicNewsScope {
  if (!url.searchParams.has('organization_id')) return null;
  return publicOrganization(url);
}

export function publicApi(timeoutMs = 3000) {
  const origin = new URL(INTERNAL_API_ORIGIN);
  if (!['http:', 'https:'].includes(origin.protocol) || origin.username || origin.password || origin.pathname !== '/' || origin.search || origin.hash) throw new Error('Invalid internal API origin.');
  return createApiClient({ baseUrl: origin.origin, fetch: (input, init) =>
    // No browser RequestEvent/cookies/Authorization enters this server client.
    fetch(input, { ...init, headers: { accept: 'application/json' }, credentials: 'omit', cache: 'no-store', signal: AbortSignal.timeout(timeoutMs) }) });
}
async function requestSite(organization: PublicOrganization, rejectRedirect = false): Promise<{ value: PublicSite | null; status: number }> {
  try {
    const result = await publicApi().GET('/api/public/site', { params: { query: { organization_id: organization } },
      ...(rejectRedirect ? { redirect: 'error' } : {}) });
    if (rejectRedirect && result.response.redirected) return { value: null, status: 503 };
    return { value: result.data ?? null, status: result.response.status };
  } catch { return { value: null, status: 503 }; }
}
const academyOrganization = 'lefteria_fc_academy';
const groupNullableStrings = ['age_range', 'city', 'location_name', 'training_schedule', 'description',
  'banner_url', 'season', 'city_id', 'location_id', 'city_slug', 'location_slug'] as const;
const academyNavigationGroupKeys = new Set<string>(['id', 'organization_id', 'name', 'display_order',
  'public_slug', 'public_slug_aliases', ...groupNullableStrings]);

function isAcademyNavigationGroup(group: unknown): group is PublicGroup {
  if (!group || typeof group !== 'object' || Array.isArray(group)) return false;
  const row = group as Record<string, unknown>;
  return Object.keys(row).every(key => academyNavigationGroupKeys.has(key))
    && row.organization_id === academyOrganization && typeof row.id === 'string' && row.id.length > 0
    && typeof row.name === 'string' && row.name.length > 0 && Number.isInteger(row.display_order)
    && groupNullableStrings.every(key => row[key] == null || typeof row[key] === 'string')
    && (row.public_slug == null || (typeof row.public_slug === 'string' && validGroupSlug(row.public_slug)))
    && (row.public_slug_aliases == null || (Array.isArray(row.public_slug_aliases)
      && row.public_slug_aliases.every(alias => typeof alias === 'string' && validGroupSlug(alias))));
}

function isAcademyNavigationDirectory(groups: unknown): groups is PublicGroup[] {
  return Array.isArray(groups) && groups.every(isAcademyNavigationGroup)
    && new Set(groups.map(group => group.id)).size === groups.length;
}

async function requestAcademyNavigation(): Promise<PublicGroup[]> {
  try {
    const result = await publicApi().GET('/api/public/academy/navigation', { redirect: 'error' });
    // Old ASP.NET deployments have no route and return a bare 404. Explicit
    // errors, redirects and malformed new responses must never widen the read.
    if (result.response.status === 404 && !result.response.redirected && !result.response.headers.has('content-type')
        && ((result.error as unknown) === '' || (result.error === undefined && result.response.headers.get('content-length') === '0'))) {
      const legacy = await requestSite(academyOrganization, true);
      if (legacy.status !== 200 || !isAcademyNavigationDirectory(legacy.value?.academy_groups)) return [];
      return verifiedPublicSite(legacy.value, academyOrganization)?.academy_groups ?? [];
    }
    const value = result.data;
    if (result.response.status !== 200 || result.response.redirected || value?.organization_id !== academyOrganization
        || Object.keys(value).length !== 2 || !isAcademyNavigationDirectory(value.academy_groups)) return [];
    return withAcademyGroupSlugs(value.academy_groups);
  } catch { return []; }
}

export async function requestNews(organization: PublicNewsScope, offset: number, category: string, limit = 12, summaries = false): Promise<{ value: PublicNews | null; status: number }> {
  try {
    const result = await publicApi().GET('/api/public/news', { params: { query: { ...(organization ? { organization_id: organization } : {}), offset, limit, ...(summaries ? { summaries:true } : {}), ...(category ? { category } : {}) } } });
    return { value: result.data ?? null, status: result.response.status };
  } catch { return { value: null, status: 503 }; }
}
export async function requestArticle(organization: PublicNewsScope, id: string): Promise<{ value: PublicArticle | null; status: number }> {
  try {
    const result = await publicApi().GET('/api/public/news/{id}', { params: { path: { id }, ...(organization ? { query: { organization_id: organization } } : {}) } });
    return { value: result.data ?? null, status: result.response.status };
  } catch { return { value: null, status: 503 }; }
}

// Bare Node preview has no edge proxy. This single public GET uses the same
// fixed, credential-free server client as SSR; no caller chooses its upstream.
export async function requestPublicSearchNews(url: URL) {
  const allowed = new Set(['organization_id', 'offset', 'limit', 'category', 'summaries']);
  const seen = new Set<string>();
  for (const key of url.searchParams.keys()) {
    if (!allowed.has(key) || seen.has(key)) error(400, 'Μη έγκυρα φίλτρα.');
    seen.add(key);
  }
  const organization = publicNewsScope(url);
  const offsetText = url.searchParams.get('offset') ?? '0';
  const limitText = url.searchParams.get('limit') ?? '100';
  if (!/^(0|[1-9][0-9]{0,4})$/.test(offsetText) || !/^[1-9][0-9]{0,2}$/.test(limitText)) error(400, 'Μη έγκυρα φίλτρα.');
  const offset = Number(offsetText); const limit = Number(limitText); const category = url.searchParams.get('category') ?? '';
  if (offset > 20000 || limit > 100 || category.length > 200) error(400, 'Μη έγκυρα φίλτρα.');
  const summaries = url.searchParams.get('summaries');
  if (summaries !== null && summaries !== 'true') error(400, 'Μη έγκυρα φίλτρα.');
  return requestNews(organization, offset, category, limit, summaries === 'true');
}

export async function loadPublicSite(url: URL, fixed?: PublicOrganization): Promise<PublicPageData> {
  const organization = publicOrganization(url, fixed);
  const resultTask = requestSite(organization);
  // Shared public navigation needs Academy groups even on an FC page. They
  // remain a separate explicit public request, never injected into FC site data.
  const navigationTask = organization === academyOrganization ? null : requestAcademyNavigation();
  // The masthead is shared. Academy contact details and every other page field stay scoped.
  const crestTask = organization === academyOrganization ? requestSite('lefteria_fc', true) : null;
  const [result, navigation, firstTeam] = await Promise.all([resultTask, navigationTask, crestTask]);
  const site = verifiedPublicSite(result.value, organization);
  const navigationGroups = navigation ?? site?.academy_groups ?? [];
  return { site, available: result.status === 200 && site !== null, organization,
    branding: site?.club ?? null, navigationGroups,
    mastheadCrest: (organization === 'lefteria_fc' ? site : verifiedPublicSite(firstTeam?.value ?? null, 'lefteria_fc'))?.club?.logo_url ?? null };
}

type HomepageSections = {
  sponsors: HomeSponsorCard[];
  reviews: PublicReview[];
  standings: PublicSections['standings'];
  productImage: string | null;
  product?: PublicHomeData['featuredProduct'];
  potm: PublicHomeData['homePotm'];
  available: boolean;
};

async function requestHomepageSections(organization: PublicOrganization, cms?:Promise<WebsiteNavigationData|undefined>): Promise<HomepageSections> {
  try {
    const result = await publicApi().GET('/api/public/sections', {
      cache: 'no-store', redirect: 'error',
      params: { query: { organization_id: organization, projection: 'home' } }
    });
    if (result.response.status !== 200 || result.data?.organization_id !== organization)
      return { sponsors: [], reviews: [], standings: [], productImage: null, potm: projectPotm(null), available: false };
    const data = result.data;
    const pages = await cms;
    const slug = organization === 'lefteria_fc' ? 'canonical-home-sections' : 'canonical-academy-sections';
    const layout = pages?.[organization]?.find(row => row.organization_id === organization && row.slug === slug)?.page.native_sections;
    const placement = await homepagePlacements(data, organization, layout, publishedHomeSponsors(data, organization));
    return {
      sponsors: placement.sponsors,
      product: placement.product,
      reviews: data.reviews ?? [],
      standings: organization === 'lefteria_fc' ? previewTable(
        data.standings.filter(row => row.organization_id === organization),
        null, publishedCurrentSeason(data.seasons, organization)?.name
      )?.rows ?? [] : [],
      productImage: organization === 'lefteria_fc' && layout?.shop_window?.artwork !== 'product' ? data.products.find(row => row.organization_id === organization && row.image_url)?.image_url ?? null : null,
      potm: organization === 'lefteria_fc' ? projectPotm(data) : projectPotm(null),
      available: true
    };
  } catch {
    return { sponsors: [], reviews: [], standings: [], productImage: null, potm: projectPotm(null), available: false };
  }
}

export async function loadPublicPolls(url: URL): Promise<PublicPageData & { polls: ClubPoll[]; pollsAvailable: boolean }> {
  const page = await loadPublicSite(url);
  try {
    const result = await publicApi().GET('/api/public/polls', { params: { query: { organization_id: page.organization } } });
    const polls = isPollList(result.data, page.organization) ? result.data : null;
    return { ...page, polls: polls ?? [], pollsAvailable: result.response.status === 200 && polls !== null };
  } catch {
    return { ...page, polls: [], pollsAvailable: false };
  }
}

type HomepageBirthdaysResult = {
  birthdays: PublicHomeData['birthdays'];
  available: boolean;
};

async function homepageBirthdays(): Promise<HomepageBirthdaysResult> {
  try {
    const result = await publicApi().GET('/api/public/birthdays', { cache:'no-store', redirect:'error' });
    const rows = result.data;
    if (result.response.status !== 200 || result.response.redirected || !Array.isArray(rows)) return { birthdays: [], available: false };

    const birthdays: PublicHomeData['birthdays'] = [];
    // A verified empty array is the only empty state. A malformed record
    // indicates an unavailable projection, not an absence of consent.
    // February 29 is a valid historical birthday even in a non-leap year.
    const monthDays = [31,29,31,30,31,30,31,31,30,31,30,31];
    for (const row of rows) {
      if (!row || typeof row !== 'object') return { birthdays: [], available: false };
      const day = typeof row.day === 'number' ? row.day :
        typeof row.day === 'string' && /^[0-9]{1,2}$/.test(row.day) ? Number(row.day) : NaN;
      const month = typeof row.month === 'number' ? row.month :
        typeof row.month === 'string' && /^[0-9]{1,2}$/.test(row.month) ? Number(row.month) : NaN;
      if (typeof row.name !== 'string' || !row.name.trim() ||
          !Number.isInteger(month) || month < 1 || month > 12 ||
          !Number.isInteger(day) || day < 1 || day > monthDays[month - 1] ||
          typeof row.today !== 'boolean') return { birthdays: [], available: false };
      birthdays.push({ name: row.name.trim(), day, month, today: row.today });
    }
    return { birthdays, available: true };
  } catch {
    return { birthdays: [], available: false };
  }
}

export async function loadPublicHome(url: URL, cms?:Promise<WebsiteNavigationData|undefined>,
  availability?:Promise<Partial<Record<PublicOrganization,boolean>>|undefined>): Promise<PublicHomeData> {
  const layout = Promise.all([cms,availability]).then(([pages,status]) => {
    const homeCmsAvailable = status?.lefteria_fc !== false;
    const academyCmsAvailable = status?.lefteria_fc_academy !== false;
    const enabled = new Set(activeHomeSections(pages?.lefteria_fc ?? [],homeCmsAvailable));
    return { enabled, homeCmsAvailable, academyCmsAvailable };
  });
  // Request one page of summary cards and category counts for the full published feed.
  // Sponsor reads stay parallel with the existing site and news calls. A failed
  // sections response omits that organization's marks and does not fail the page.
  const [site, news, firstTeamSections, academySections, birthdayResult, settings] = await Promise.all([
    loadPublicSite(url),
    requestNews(null, 0, '', 3, true),
    requestHomepageSections('lefteria_fc', cms),
    requestHomepageSections('lefteria_fc_academy', cms),
    layout.then(({enabled}) => enabled.has('birthdays') ? homepageBirthdays() : {birthdays:[],available:false}),
    layout
  ]);
  const { enabled,homeCmsAvailable,academyCmsAvailable } = settings;
  const reviews = enabled.has('reviews') ? publishedHomeReviews(firstTeamSections.reviews, academySections.reviews) : [];
  const potm = enabled.has('player-of-the-month') ? firstTeamSections.potm : projectPotm(null);
  return {
    ...site, homeCmsAvailable, academyCmsAvailable,
    site: site.site && { ...site.site, news: site.site.news.map(item => ({ ...item, content: '' })) },
    // Cards never render article bodies. Keep the complete category index.
    news: enabled.has('news') && news.value ? { ...news.value, items: news.value.items.map(item => ({ ...item, content: '' })) } : null,
    newsAvailable: news.status === 200 && news.value !== null,
    homeSponsors: enabled.has('sponsors')
      ? [...firstTeamSections.sponsors, ...(academyCmsAvailable ? academySections.sponsors : [])] : [],
    reviewStats: reviewSummary(reviews),
    reviews: reviews.slice(0,3),
    homeStandings: enabled.has('standings') ? firstTeamSections.standings.slice(0,5) : [],
    homeProductImage: homeCmsAvailable && (enabled.has('destinations') || enabled.has('sideline-promo'))
      ? firstTeamSections.productImage : null,
    featuredProduct: enabled.has('sideline-promo') ? firstTeamSections.product ?? null : null,
    // Eligibility and the tally use the complete roster on the server. The
    // homepage shows just the published winner, never the whole ballot.
    homePotm: {...potm, candidates:potm.status==='published' ? potm.candidates.slice(0,1) : []},
    birthdays: birthdayResult.birthdays,
    birthdaysAvailable: birthdayResult.available,
    homeAcademyAvailable: academySections.available,
    homeFootballAvailable: firstTeamSections.available
  };
}

export async function loadPublicNews(url: URL) {
  const newsScope = publicNewsScope(url);
  const raw = url.searchParams.get('page') ?? '1';
  if (!/^[1-9][0-9]{0,3}$/.test(raw)) error(400, 'Μη έγκυρη σελίδα.');
  const page = Number(raw);
  if (page > 1667) error(400, 'Μη έγκυρη σελίδα.');
  const category = url.searchParams.get('category') ?? '';
  if (category.length > 200) error(400, 'Μη έγκυρη κατηγορία.');
  const [site, news] = await Promise.all([
    loadPublicSite(url), requestNews(newsScope, (page - 1) * 12, category)
  ]);
  return { ...site, newsScope, news: news.value, newsAvailable: news.status === 200 && news.value !== null, page, category };
}

export async function loadPublicArticle(url: URL, slug: string) {
  const newsScope = publicNewsScope(url);
  if (!slug || slug.length > 210) error(404, 'Το άρθρο δεν βρέθηκε.');
  // Existing opaque IDs may contain the separator. Resolve the exact legacy
  // component first; generated title slugs contain only single hyphens.
  const separator = slug.indexOf('--');
  const fallback = separator > 0 ? slug.slice(separator + 2) : '';
  const candidates = [...new Set([slug, fallback].filter(id => id.length > 0 && id.length <= 128))];
  if (!candidates.length) error(404, 'Το άρθρο δεν βρέθηκε.');
  const articleTask = (async () => {
    let result = await requestArticle(newsScope, candidates[0]);
    if (result.status === 404 && candidates.length > 1) result = await requestArticle(newsScope, candidates[1]);
    if (result.status === 200 && result.value) {
      const owner = result.value.organization_id;
      if ((owner !== 'lefteria_fc' && owner !== 'lefteria_fc_academy') || (newsScope && newsScope !== owner))
        return {value:null,status:404};
    }
    return result;
  })();
  const [site, article] = await Promise.all([loadPublicSite(url), articleTask]);
  if (article.status === 404) error(404, 'Το άρθρο δεν βρέθηκε.');
  return { ...site, newsScope, article: article.value, articleAvailable: article.status === 200 && article.value !== null };
}
