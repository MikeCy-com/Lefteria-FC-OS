import { loadPublicHome } from '../lib/server/public-content';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ url, setHeaders, depends }) => {
  depends?.('public:football');
  const home = await loadPublicHome(url);
  // Homepage birthdays are consent-sensitive and may be withdrawn independently.
  // Never cache the rendered HTML/data, including empty or unavailable states.
  setHeaders({ 'cache-control': 'private, no-store', pragma: 'no-cache' });
  return home;
};
