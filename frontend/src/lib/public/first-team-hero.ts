import type { PublicTeam } from './types';
import { isPublishedFirstTeam } from './team-scope.ts';

/** The First Team slide must never inherit an unrelated Club or Academy banner.
 * Unknown or ambiguous team levels deliberately fall back to the published
 * Club stadium artwork in HomeHero, rather than guessing an identity.
 */
export function firstTeamHeroBanner(teams: readonly PublicTeam[] | null | undefined): string | null {
  const verified = teams?.find(isPublishedFirstTeam);
  return verified?.banner_url || null;
}
