import { validMatchDate } from './fixture-clock.ts';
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

// A completed match alone is never evidence that its ballot is still open.
export function openMatchBallot(fixture: PublicFixture, teams: readonly PublicTeam[], now: number | null): boolean {
  const end = fixture.mvp_closes_at;
  if (now === null || !Number.isFinite(now) || typeof end !== 'string' ||
      !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$/.test(end) ||
      !validMatchDate(end.slice(0, 10)) || fanMatchEntryKind(fixture, teams) !== 'mvp') return false;
  const remaining = Date.parse(end) - now;
  return remaining > 0 && remaining <= 48 * 60 * 60 * 1000;
}
