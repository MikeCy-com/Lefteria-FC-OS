import { publishedReport } from '../lib/server/match-report';
import { loadPublicHome, requestArticle } from '../lib/server/public-content';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ url, setHeaders, depends, parent }) => {
  depends?.('public:football');
  const cms=Promise.resolve(parent?.()).then(layout=>layout?.websitePages);
  const [home,pages]=await Promise.all([loadPublicHome(url,cms),cms]);
  const report=await publishedReport(pages?.lefteria_fc??[],home.site?.fixtures??[],requestArticle);
  // Homepage birthdays are consent-sensitive and may be withdrawn independently.
  // Never cache the rendered HTML/data, including empty or unavailable states.
  setHeaders({ 'cache-control': 'private, no-store', pragma: 'no-cache' });
  return {...home,report};
};
