import { INTERNAL_API_ORIGIN } from '$app/env/private';
import { error } from '@sveltejs/kit';
import { createApiClient } from '../api/client';
import { publishedHomeReviews } from '../public/home-reviews';
import { publishedHomeSponsors } from '../public/home-sponsors';
import { articlePublicSlug, transitionalNewsDirectory } from '../public/content';
import { isPollList, type ClubPoll } from '../engagement/polls';
import { verifiedPublicSite } from '../public/verified-site';
import { withFixtureRoutes } from '../public/public-urls';
import { publishedFixtureDirectory } from '../public/fixture-directory';
import { projectPotm } from '../public/potm';
import type { PublicSections } from '../public/sections-types';
import type { HomeSponsorCard, PublicReview, PublicArticle, PublicHomeData, PublicNews, PublicNewsScope, PublicOrganization, PublicPageData, PublicSite } from '../public/types';

export function publicOrganization(url: URL, fixed?: PublicOrganization): PublicOrganization {
  const value = fixed ?? url.searchParams.get('organization_id') ?? 'lefteria_fc';
  if (value !== 'lefteria_fc' && value !== 'lefteria_fc_academy') error(400, 'Μη έγκυρος οργανισμός.');
  return value;
}

export function publicNewsScope(url: URL): PublicNewsScope {
  if (!url.searchParams.has('organization_id')) return null;
  return publicOrganization(url);
}

export function publicApi() {
  const origin = new URL(INTERNAL_API_ORIGIN);
  if (!['http:', 'https:'].includes(origin.protocol) || origin.username || origin.password || origin.pathname !== '/' || origin.search || origin.hash) throw new Error('Invalid internal API origin.');
  return createApiClient({ baseUrl: origin.origin, fetch: (input, init) =>
    // No browser RequestEvent/cookies/Authorization enters this server client.
    fetch(input, { ...init, headers: { accept: 'application/json' }, credentials: 'omit', cache: 'no-store', signal: AbortSignal.timeout(3000) }) });
}
async function requestSite(organization: PublicOrganization): Promise<{ value: PublicSite | null; status: number }> {
  try {
    const result = await publicApi().GET('/api/public/site', { params: { query: { organization_id: organization } } });
    const data = verifiedPublicSite(result.data ?? null, organization);
    if (!data) return {value:null,status:result.response.status};
    const fixtures = (data.fixtures??[]).filter(row=>row.organization_id===organization);
    if (fixtures.length>=50 && fixtures.some(row=>!row.public_slug)) {
      // Earlier APIs cap this list before allocating names. Use the same
      // complete directory as the schedule and match page to number homonyms.
      const sections = await publicApi().GET('/api/public/sections', {params:{query:{organization_id:organization}}});
      if(sections.data?.organization_id===organization) {
        const directory = new Map(publishedFixtureDirectory(fixtures,sections.data.fixtures??[],organization).map(row=>[row.id,row]));
        return {value:{...data,fixtures:fixtures.map(row=>directory.get(row.id)!)},status:result.response.status};
      }
    }
    return {value:{...data,fixtures:withFixtureRoutes(fixtures)},status:result.response.status};
  } catch { return { value: null, status: 503 }; }
}
async function requestNewsPage(organization: PublicNewsScope, offset: number, category: string, limit: number): Promise<{ value: PublicNews | null; status: number }> {
  try {
    const result = await publicApi().GET('/api/public/news', { params: { query: { ...(organization ? { organization_id: organization } : {}), offset, limit, ...(category ? { category } : {}) } } });
    return { value: result.data ?? null, status: result.response.status };
  } catch { return { value: null, status: 503 }; }
}
type LegacyArticleRoute = { id: string; slug: string };
const pendingNewsRoutes = new Map<PublicOrganization, Promise<LegacyArticleRoute[] | null>>();
// Older API versions accept only raw IDs. Build a deterministic directory from
// their published edition. Modern API responses take the direct detail path.
async function readLegacyNewsRoutes(owner: PublicOrganization): Promise<LegacyArticleRoute[] | null> {
  const rows: PublicArticle[] = [];
  const seen = new Set<string>();
  const limit = 100;
  let total: number | null = null;
  for (let offset=0; offset<=20000; offset+=limit) {
    const page = (await requestNewsPage(owner,offset,'',limit)).value;
    if (!page || typeof page.total !== 'number' || !Number.isSafeInteger(page.total) || page.total < 0 ||
      total !== null && total !== page.total || page.total > 20100 || !Array.isArray(page.items) ||
      page.items.length !== Math.min(limit,page.total-offset)) return null;
    total = page.total;
    for (const article of page.items) {
      if (article.organization_id !== owner || seen.has(article.id)) return null;
      seen.add(article.id);
      // Discard body, media and excerpts as each page arrives.
      rows.push({...article,content:'',excerpt:'',image_url:null});
    }
    if (offset+limit>=total)
      return transitionalNewsDirectory(rows).map(article => ({id:article.id,slug:article.transitional_slug!}));
  }
  return null;
}
function legacyNewsRoutes(owner: PublicOrganization): Promise<LegacyArticleRoute[] | null> {
  const pending = pendingNewsRoutes.get(owner);
  if (pending) return pending;
  const task = readLegacyNewsRoutes(owner).finally(() => pendingNewsRoutes.delete(owner));
  pendingNewsRoutes.set(owner,task);
  return task;
}
export async function requestNews(organization: PublicNewsScope, offset: number, category: string, limit = 12): Promise<{ value: PublicNews | null; status: number }> {
  const result = await requestNewsPage(organization,offset,category,limit);
  if (!result.value || result.value.items.every(article => articlePublicSlug(article))) return result;
  const entries = await Promise.all((['lefteria_fc','lefteria_fc_academy'] as const)
    .filter(owner => result.value!.items.some(article => article.organization_id===owner && !articlePublicSlug(article)))
    .map(async owner => [owner,new Map((await legacyNewsRoutes(owner))?.map(route => [route.id,route.slug]))] as const));
  const routes = new Map(entries);
  const items = result.value.items.map(article => ({...article,transitional_slug:routes.get(article.organization_id as PublicOrganization)?.get(article.id)}));
  return {...result, value:{...result.value,items}};
}
async function requestArticle(organization: PublicNewsScope, id: string): Promise<{ value: PublicArticle | null; status: number }> {
  try {
    const result = await publicApi().GET('/api/public/news/{id}', { params: { path: { id }, ...(organization ? { query: { organization_id: organization } } : {}) } });
    return { value: result.data ?? null, status: result.response.status };
  } catch { return { value: null, status: 503 }; }
}

// Bare Node preview has no edge proxy. This single public GET uses the same
// fixed, credential-free server client as SSR; no caller chooses its upstream.
export async function requestPublicSearchNews(url: URL) {
  const allowed = new Set(['organization_id', 'offset', 'limit', 'category']);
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
  return requestNews(organization, offset, category, limit);
}

export async function loadPublicSite(url: URL, fixed?: PublicOrganization): Promise<PublicPageData> {
  const organization = publicOrganization(url, fixed);
  const resultTask = requestSite(organization);
  // Shared public navigation needs Academy groups even on an FC page. They
  // remain a separate explicit public request, never injected into FC site data.
  const navigationTask = organization === 'lefteria_fc_academy' ? resultTask : requestSite('lefteria_fc_academy');
  // Organization branding is canonical to the page's selected organization.
  // Never substitute the First Team logo, contact details or social accounts
  // for Academy pages. Each organization's public profile is independently edited.
  const [result, navigation] = await Promise.all([resultTask, navigationTask]);
  const site = verifiedPublicSite(result.value, organization);
  const academyNavigation = verifiedPublicSite(navigation.value, 'lefteria_fc_academy');
  return { site, available: result.status === 200 && site !== null, organization,
    branding: site?.club ?? null, navigationGroups: academyNavigation?.academy_groups ?? [] };
}

type HomepageSections = {
  sponsors: HomeSponsorCard[];
  reviews: PublicReview[];
  standings: PublicSections['standings'];
  productImage: string | null;
  potm: PublicHomeData['homePotm'];
  available: boolean;
};

async function requestHomepageSections(organization: PublicOrganization): Promise<HomepageSections> {
  try {
    const result = await publicApi().GET('/api/public/sections', {
      params: { query: { organization_id: organization } }
    });
    if (result.response.status !== 200 || result.data?.organization_id !== organization)
      return { sponsors: [], reviews: [], standings: [], productImage: null, potm: projectPotm(null), available: false };
    const data = result.data;
    return {
      sponsors: publishedHomeSponsors(data, organization),
      reviews: data.reviews ?? [],
      standings: organization === 'lefteria_fc' ? data.standings.filter(row => row.organization_id === organization) : [],
      productImage: organization === 'lefteria_fc' ? data.products.find(row => row.organization_id === organization && row.image_url)?.image_url ?? null : null,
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

export async function loadPublicHome(url: URL): Promise<PublicHomeData> {
  // Filter the actual published feed before selecting the three homepage cards.
  // Sponsor reads stay parallel with the existing site and news calls. A failed
  // sections response omits that organization's marks and does not fail the page.
  const [site, news, firstTeamSections, academySections] = await Promise.all([
    loadPublicSite(url),
    requestNews(null, 0, '', 100),
    requestHomepageSections('lefteria_fc'),
    requestHomepageSections('lefteria_fc_academy')
  ]);
  return {
    ...site,
    news: news.value,
    newsAvailable: news.status === 200 && news.value !== null,
    homeSponsors: [...firstTeamSections.sponsors, ...academySections.sponsors],
    reviews: publishedHomeReviews(firstTeamSections.reviews, academySections.reviews),
    homeStandings: firstTeamSections.standings,
    homeProductImage: firstTeamSections.productImage,
    homePotm: firstTeamSections.potm,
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
    if (result.status === 404 && /^anagnosi-(akadimia|omada)-/.test(slug)) {
      const owner = slug.startsWith('anagnosi-akadimia-') ? 'lefteria_fc_academy' : 'lefteria_fc';
      if (newsScope && newsScope !== owner) return result;
      const directory = await legacyNewsRoutes(owner);
      if (!directory) return {value:null,status:503};
      const match = directory.find(route => route.slug===slug);
      if (match) {
        result = await requestArticle(owner,match.id);
        if (result.value?.organization_id !== owner || result.value.id !== match.id) return {value:null,status:503};
        return {...result,value:{...result.value,transitional_slug:match.slug}};
      }
    }
    if (result.value && !articlePublicSlug(result.value)) {
      const owner = result.value.organization_id;
      if (owner !== 'lefteria_fc' && owner !== 'lefteria_fc_academy') return {value:null,status:503};
      const id = result.value.id;
      const slug = (await legacyNewsRoutes(owner))?.find(route => route.id===id)?.slug;
      if (slug) return {...result,value:{...result.value,transitional_slug:slug}};
    }
    return result;
  })();
  const [site, article] = await Promise.all([loadPublicSite(url), articleTask]);
  if (article.status === 404) error(404, 'Το άρθρο δεν βρέθηκε.');
  return { ...site, newsScope, article: article.value, articleAvailable: article.status === 200 && article.value !== null };
}
