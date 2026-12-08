import { requestedMatchSlug } from '../../../lib/mobile/guest-navigation';
import { fixtureSegment } from '../../../lib/public/public-urls';
import { loadFanMatchEntries } from '../../../lib/server/mobile-public-content';
import { lookupPublicMatch } from '../../../lib/server/public-match';
import type { PageServerLoad } from './$types';

export const load: PageServerLoad = async ({ url, setHeaders }) => {
  const slug = requestedMatchSlug(url.searchParams);
  if (!slug) return { matchReturn: null, matchUnavailable: false };
  setHeaders({ 'cache-control': 'no-store' });
  const match = await lookupPublicMatch(slug).catch(() => null);
  if (!match || fixtureSegment(match.fixture) !== slug || !(await loadFanMatchEntries(match.fixture)).matchEntry)
    return { matchReturn: null, matchUnavailable: true };
  const { home_team, away_team } = match.fixture;
  return { matchReturn: { slug, label: home_team + ' – ' + away_team }, matchUnavailable: false };
};
