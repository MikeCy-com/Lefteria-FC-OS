import { redirect } from '@sveltejs/kit';
import { personPublicLink, isIndexablePublicPlayer } from '../../../lib/public/public-urls';
import { loadPlayerPage } from '../../../lib/server/public-sections';

export const load = async ({ url, params, setHeaders }: {
  url: URL; params: { id: string }; setHeaders: (headers: Record<string,string>) => void;
}) => {
  const data = await loadPlayerPage(url, params.id);
  if (!isIndexablePublicPlayer(data.player)) {
    setHeaders({'x-robots-tag':'noindex, nofollow, noarchive','cache-control':'private, no-store'});
  }
  const canonical = personPublicLink('player', data.player);
  if (decodeURIComponent(url.pathname) !== decodeURIComponent(canonical)) {
    const team = data.returnTeamId ? '?team_id=' + encodeURIComponent(data.returnTeamId) : '';
    redirect(301, canonical + team);
  }
  return data;
};
