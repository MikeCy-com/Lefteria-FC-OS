import { redirect } from '@sveltejs/kit';
import { personPublicLink } from '../../../lib/public/public-urls';
import { loadStaffPage } from '../../../lib/server/public-sections';

export const load = async ({ url, params }: { url: URL; params: { id: string } }) => {
  const data = await loadStaffPage(url, params.id);
  const canonical = personPublicLink('staff', data.staff);
  if (decodeURIComponent(url.pathname) !== decodeURIComponent(canonical) || url.searchParams.has('team_id') ||
      url.searchParams.has('team') && url.searchParams.get('team') !== data.returnTeamSlug) {
    const team = data.returnTeamSlug ? '?team=' + data.returnTeamSlug : '';
    redirect(data.staff.public_slug ? 301 : 307, canonical + team);
  }
  return data;
};
