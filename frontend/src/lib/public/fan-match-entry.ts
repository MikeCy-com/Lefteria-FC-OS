import { fixtureSegment } from './public-urls.ts';
import { isPublishedFirstTeam, publishedClubTeams } from './team-scope.ts';
import type { PublicFixture, PublicTeam } from './types';

export type FanMatchEntry = 'prediction' | 'mvp';

// The protected ballot and prediction services decide whether a submission is open.
function fanMatchStatus(fixture: PublicFixture): FanMatchEntry | null {
  if (fixture.organization_id !== 'lefteria_fc' || fixture.academy_group_id ||
      /academy|ακαδημ/i.test(fixture.competition ?? '') || !fixtureSegment(fixture)) return null;
  if (fixture.status === 'Completed') return 'mvp';
  return ['Scheduled', 'Live', 'Half Time'].includes(fixture.status) ? 'prediction' : null;
}

export function fanMatchEntryKind(fixture: PublicFixture, teams: readonly PublicTeam[], signedFan = false): FanMatchEntry | null {
  const kind = fanMatchStatus(fixture);
  if (!kind) return null;
  const club = publishedClubTeams(teams);
  const candidates = fixture.team_id ? club.filter(team => team.id === fixture.team_id) : club;
  // Historical fixtures without a team ID only identify a team in a single-team edition.
  if (candidates.length === 1 && isPublishedFirstTeam(candidates[0])) return kind;
  if (!signedFan) return null;

  // Existing members may still have a saved guess or vote on an imported fixture.
  // When public team metadata is missing, the scoped participation API checks it.
  const knownOtherTeam = fixture.team_id && candidates.some(team => team.level?.trim() && !isPublishedFirstTeam(team));
  return knownOtherTeam ? null : kind;
}
