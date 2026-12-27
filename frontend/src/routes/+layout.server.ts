import { FOOTVERS_STANDALONE } from '$app/env/private';
import { isPublicReadRoute } from '../lib/public/refresh-football';
import { readWebsitePages } from '../lib/server/website-pages';

// Public navigation renders on the server, including SEO/crawlable new links.
// Admin and private app routes never request public CMS content.
export async function load({url,depends}: {url: URL; depends?: (id:'public:football')=>void}) {
  const academyInformation=url.pathname==='/academy' || url.pathname==='/academy/groups' ||
    /^\/academy\/[^/]+\/training$/.test(url.pathname);
  if(url.pathname==='/' || isPublicReadRoute(url.pathname)) depends?.('public:football');
  if (/^\/(admin|app|api)(\/|$)/.test(url.pathname))
    return {isFootVers:FOOTVERS_STANDALONE,websitePages: {lefteria_fc: [], lefteria_fc_academy: []}};
  // An unavailable homepage configuration must not look like a verified
  // empty CMS. A missing schedule must never enable a campaign by default.
  const strict = url.pathname === '/';
  const [firstTeam, academy] = await Promise.all([
    readWebsitePages('lefteria_fc', {strict}).catch(() => null),
    readWebsitePages('lefteria_fc_academy', {strict:strict || academyInformation || url.pathname==='/contact'}).catch(() => null)
  ]);
  return {
    isFootVers: false,
    websitePages: {lefteria_fc: firstTeam ?? [], lefteria_fc_academy: academy ?? []},
    websiteAvailability: {lefteria_fc: firstTeam !== null, lefteria_fc_academy: academy !== null}
  };
}
