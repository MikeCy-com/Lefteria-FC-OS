import { readWebsitePages } from '../lib/server/website-pages';

// Public navigation renders on the server, including SEO/crawlable new links.
// Admin and private app routes never request public CMS content.
export async function load({url,depends}: {url: URL; depends?: (id:'public:football')=>void}) {
  if(url.pathname==='/'||url.pathname.startsWith('/match/')) depends?.('public:football');
  if (/^\/(admin|app|api)(\/|$)/.test(url.pathname))
    return {websitePages: {lefteria_fc: [], lefteria_fc_academy: []}};
  const [firstTeam, academy] = await Promise.all([
    readWebsitePages('lefteria_fc'), readWebsitePages('lefteria_fc_academy')
  ]);
  return {websitePages: {lefteria_fc: firstTeam, lefteria_fc_academy: academy}};
}
