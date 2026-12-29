import { FOOTVERS_STANDALONE } from '$app/env/private';
import { json } from '@sveltejs/kit';
import { nativeFeedScope } from '../../../lib/server/footvers';
import { publicApi } from '../../../lib/server/public-content';
import { readMixPage, type MixRules } from '../../../lib/mobile/fan-feed-mix';
import { projectFanPublications, type FanPublishingScope, type FanPublication } from '../../../lib/mobile/fan-club-publications';
import type { PublicOrganization } from '../../../lib/public/types';

const headers = { 'cache-control': 'no-store' };
const unavailable = () => json({ items: [], mix: null, partial: true }, { status: 503, headers });

// Use only public, credential-free OS reads. A partial failure never adds a
// substitute source. Explicitly refuse redirects on both editorial requests.
async function readScope(owner: PublicOrganization): Promise<FanPublishingScope> {
  const api = publicApi();
  const [news, sections] = await Promise.allSettled([
    api.GET('/api/public/news', {
      params: { query: { organization_id: owner, offset: 0, limit: 24 } }, redirect: 'error'
    }),
    api.GET('/api/public/sections', { params: { query: { organization_id: owner } }, redirect: 'error' })
  ]);
  const articles = news.status === 'fulfilled' && news.value.response.status === 200 &&
    !news.value.response.redirected && Array.isArray(news.value.data?.items) ? news.value.data.items : null;
  const data = sections.status === 'fulfilled' && sections.value.response.status === 200 &&
    !sections.value.response.redirected ? sections.value.data : null;
  return { owner, articles, sections: data?.organization_id === owner
    ? { ...data, products: [], sponsors: [] } : null };
}

function allowed(kind: FanPublication['kind'], rules: MixRules) {
  if (rules.club_share <= 0) return false;
  switch (kind) {
    case 'announcement':
    case 'story': return rules.stories > 0;
    case 'photo': return rules.photos > 0;
    case 'event': return rules.events > 0;
    default: return false;
  }
}

function publicImage(value: string | null, origin: string) {
  if (!value) return null;
  try {
    const url = new URL(value, origin);
    if (url.origin !== origin || url.username || url.password || url.hash ||
        !(url.pathname.startsWith('/api/public/') || url.pathname.startsWith('/api/uploads/'))) return null;
    return url.pathname + url.search;
  } catch { return null; }
}

export async function GET({ url }: { url: URL }) {
  if (!FOOTVERS_STANDALONE) return new Response(null, { status: 410, headers });
  const scope = await nativeFeedScope(url.origin);
  if (!scope) return unavailable();

  try {
    const sources = scope.public_organizations;
    const [policy, scopes] = await Promise.all([
      publicApi().GET('/api/public/fan-feed-mix', { cache: 'no-store', redirect: 'error' }),
      Promise.all(sources.map(readScope))
    ]);
    if (policy.response.status !== 200 || policy.response.redirected || !policy.data ||
        scopes.every(row => row.articles === null && row.sections === null)) return unavailable();

    const mix = readMixPage(policy.data);
    // readMixPage includes defaults for the entire OS, including the Academy.
    // Send only the four editorial controls for explicitly registered owners.
    const weights = Object.fromEntries(sources.map(owner => {
      const { club_share, stories, photos, events } = mix.scopes[owner];
      return [owner, { club_share, stories, photos, events }];
    }));
    const feed = projectFanPublications(scopes);
    const items = feed.items.flatMap(({ owner, kind, id, title, summary, image }) => {
      if (!sources.includes(owner) || !allowed(kind, mix.scopes[owner])) return [];
      const cover = publicImage(image, scope.app_origin);
      if (kind === 'photo' && !cover) return [];
      return [{ owner, kind, id, title, summary, image: cover }];
    });
    return json({ ...scope, items, mix: { scopes: weights }, partial: feed.partial }, { headers });
  } catch { return unavailable(); }
}
