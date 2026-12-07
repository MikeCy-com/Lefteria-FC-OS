import type { RequestHandler } from './$types';
import { publicApi } from '../../lib/server/public-content';
import { withAcademyGroupSlugs } from '../../lib/public/academy-group-urls';
import { buildPublicSitemap, isIndexablePublicOrigin } from '../../lib/public/seo';
import { readWebsitePages } from '../../lib/server/website-pages';
import type { PublicArticle } from '../../lib/public/types';

const MAX_NEWS = 500;
const PAGE_SIZE = 100;
// Match the importer’s .NET Trim/IsControl checks rather than JS trim,
// which treats U+FEFF as whitespace even though it is a valid opaque ID character.
const INVALID_NEWS_ID = /^\p{White_Space}|\p{White_Space}$|\p{Cc}/u;

async function readPublicNews(api: ReturnType<typeof publicApi>): Promise<PublicArticle[]> {
  const all: PublicArticle[] = [];
  const ids = new Set<string>();
  let total: number | null = null;
  for (let offset = 0; offset < MAX_NEWS; offset += PAGE_SIZE) {
    const response = await api.GET('/api/public/news', {
      params: { query: { offset, limit: PAGE_SIZE } }
    });
    if (response.response.status !== 200 || !response.data)
      throw new Error('Public news projection unavailable');
    const { total: claimed, items } = response.data;
    if (typeof claimed !== 'number' || !Number.isSafeInteger(claimed) || claimed < 0)
      throw new Error('Invalid public news count');
    if (total === null) total = claimed;
    if (claimed !== total || !Array.isArray(items) || items.length !== Math.min(PAGE_SIZE, total - offset))
      throw new Error('Inconsistent public news projection');

    // The unscoped public endpoint emits one row per exact (ordinal) ID.
    // Repeated rows can signal a shifting offset window even with a stable total.
    for (const article of items) {
      const id = article?.id;
      if (typeof id !== 'string' || id.length === 0 || INVALID_NEWS_ID.test(id) || ids.has(id))
        throw new Error('Inconsistent public news identity');
      ids.add(id);
      all.push(article);
    }
    if (offset + PAGE_SIZE >= total) break;
  }
  return all;
}

let pendingSitemap: Promise<string> | undefined;

function getPendingSitemap(): Promise<string> {
  if (pendingSitemap) return pendingSitemap;

  // These reads do not depend on the caller's URL, cookies or abort signal.
  // Schedule each independently so a synchronous failure cannot leave a
  // previously launched sibling outside the batch's lifetime tracking.
  const api = publicApi();
  const start = <T>(read: () => T) => Promise.resolve().then(read);
  const reads = [
    start(() => api.GET('/api/public/site', { params: { query: { organization_id: 'lefteria_fc' } } })),
    start(() => api.GET('/api/public/site', { params: { query: { organization_id: 'lefteria_fc_academy' } } })),
    start(() => api.GET('/api/public/sections', { params: { query: { organization_id: 'lefteria_fc' } } })),
    start(() => api.GET('/api/public/sections', { params: { query: { organization_id: 'lefteria_fc_academy' } } })),
    start(() => readPublicNews(api)),
    start(() => readWebsitePages('lefteria_fc', { strict: true })),
    start(() => readWebsitePages('lefteria_fc_academy', { strict: true }))
  ] as const;
  const result = Promise.all(reads).then(([fcSite, academySite, fcSections, academySections, articles, fcPages, academyPages]) => {
    if (fcSite.response.status !== 200 || fcSite.data?.organization_id !== 'lefteria_fc'
      || academySite.response.status !== 200 || academySite.data?.organization_id !== 'lefteria_fc_academy'
      || fcSections.response.status !== 200 || fcSections.data?.organization_id !== 'lefteria_fc'
      || academySections.response.status !== 200 || academySections.data?.organization_id !== 'lefteria_fc_academy') {
      throw new Error('Public projection unavailable');
    }

    return buildPublicSitemap({
      articles,
      groups: withAcademyGroupSlugs(academySite.data.academy_groups),
      sites: [fcSite.data, academySite.data],
      sections: [fcSections.data, academySections.data],
      websitePages: [...fcPages, ...academyPages]
    });
  });
  pendingSitemap = result;
  // Respond immediately on failure, but don't start another batch on top of
  // any upstream reads still in flight. Never retain a fully settled batch.
  void Promise.allSettled([...reads, result]).then(() => {
    pendingSitemap = undefined;
  });
  return result;
}

export const GET: RequestHandler = async ({ url }) => {
  // An isolated preview cannot accidentally emit production URLs, even when
  // it has a full copy of the safe published content.
  if (!isIndexablePublicOrigin(url)) {
    return new Response('Not Found', {
      status: 404,
      headers: { 'cache-control': 'no-store', 'x-robots-tag': 'noindex, nofollow' }
    });
  }

  try {
    return new Response(await getPendingSitemap(), {
      status: 200,
      headers: {
        'content-type': 'application/xml; charset=utf-8',
        'cache-control': 'public, max-age=300'
      }
    });
  } catch {
    // Do not advertise a misleading empty sitemap during an outage; never
    // leak upstream/DB exceptions or any underlying source document content.
    return new Response('Public sitemap temporarily unavailable', {
      status: 503,
      headers: { 'cache-control': 'no-store', 'x-robots-tag': 'noindex' }
    });
  }
};
