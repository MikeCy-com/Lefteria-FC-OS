import { publishedReport } from '../lib/server/match-report';
import { loadPublicHome, requestArticle } from '../lib/server/public-content';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ url, setHeaders, depends, parent }) => {
  depends?.('public:football');
  const layout=Promise.resolve(parent?.());
  const cms=layout.then(value=>value?.websitePages);
  const availability=layout.then(value=>value?.websiteAvailability);
  const [home,pages]=await Promise.all([loadPublicHome(url,cms,availability),cms]);
  const report=await publishedReport(pages?.lefteria_fc??[],home.site?.fixtures??[],requestArticle);
  // Homepage birthdays are consent-sensitive and may be withdrawn independently.
  // Never cache the rendered HTML/data, including empty or unavailable states.
  setHeaders({ 'cache-control': 'private, no-store', pragma: 'no-cache' });
  // A resumed tab must only reveal consent-sensitive rows after a new load.
  return {...home,report,homeReadId:crypto.randomUUID()};
};
