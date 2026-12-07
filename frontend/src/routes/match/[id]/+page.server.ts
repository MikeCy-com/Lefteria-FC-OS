import { redirect } from '@sveltejs/kit';
import { fixturePublicLink, validRosterSlug } from '../../../lib/public/public-urls';
import { loadPublicMatch } from '../../../lib/server/public-match';

export const load = async ({ url, params }: { url: URL; params: { id: string } }) => {
  const data = await loadPublicMatch(url, params.id);
  const canonical = fixturePublicLink(data.fixture);
  if (params.id !== canonical.slice('/match/'.length)) redirect(validRosterSlug(data.fixture.public_slug)?301:307, canonical);
  return data;
};
