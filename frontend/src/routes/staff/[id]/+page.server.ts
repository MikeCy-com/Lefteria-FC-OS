import { error, redirect } from '@sveltejs/kit';
import { personPublicLink, registeredRosterSlug } from '../../../lib/public/public-urls';
import { loadStaffPage } from '../../../lib/server/public-sections';

export const load = async ({ url, params, depends }: { url: URL; depends?: (id:"public:football")=>void; params: { id: string } }) => {
  depends?.('public:football');
  const data = await loadStaffPage(url, params.id);
  const canonical = personPublicLink('staff', data.staff);
  if (!canonical) error(404, 'Η σελίδα δεν βρέθηκε.');
  if (decodeURIComponent(url.pathname) !== decodeURIComponent(canonical) || url.searchParams.has('team_id') ||
      url.searchParams.has('team') && url.searchParams.get('team') !== data.returnTeamSlug) {
    const team = data.returnTeamSlug ? '?team=' + data.returnTeamSlug : '';
    redirect(registeredRosterSlug('staff',data.staff) ? 301 : 307, canonical + team);
  }
  return data;
};
