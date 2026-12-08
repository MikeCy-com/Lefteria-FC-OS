import { loadPublicHome } from '../lib/server/public-content';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ url, setHeaders }) => {
  const home = await loadPublicHome(url);
  // A published wish can be withdrawn independently of the rest of the
  // homepage. Do not retain HTML or SvelteKit data containing a wish.
  if (home.birthdays.length) setHeaders({ 'cache-control': 'private, no-store' });
  return home;
};
