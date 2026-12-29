import { error, redirect } from '@sveltejs/kit';
import { personPublicLink, registeredRosterSlug } from '../../../lib/public/public-urls';
import { enrichPlayerSportingProfile, loadPlayerPage } from '../../../lib/server/public-sections';

export const load = async ({ url, params, setHeaders, depends }: {
  depends?: (id:'public:football')=>void;
  url: URL; params: { id: string }; setHeaders: (headers: Record<string,string>) => void;
}) => {
  depends?.('public:football');
  const data = await loadPlayerPage(url, params.id);
  setHeaders({'x-robots-tag':'noindex, nofollow, noarchive','cache-control':'private, no-store'});
  const canonical = personPublicLink('player', data.player);
  if (!canonical) error(404, 'Η σελίδα δεν βρέθηκε.');
  if (decodeURIComponent(url.pathname) !== decodeURIComponent(canonical) || url.searchParams.has('team_id') ||
      url.searchParams.has('team') && url.searchParams.get('team') !== data.returnTeamSlug) {
    const team = data.returnTeamSlug ? '?team=' + data.returnTeamSlug : '';
    redirect(registeredRosterSlug('player',data.player) ? 301 : 307, canonical + team);
  }
  return enrichPlayerSportingProfile(data);
};
