import type { PublicFixture } from './types';
import { displayedFinalScore } from './home-match-showcase.ts';

const teamName = (value: string) => value.normalize('NFC').trim().replace(/\s+/gu, ' ').toLocaleUpperCase('el-GR');

export function matchHistory(fixture: PublicFixture, published: readonly PublicFixture[]) {
  const home = teamName(fixture.home_team);
  const away = teamName(fixture.away_team);
  const results: PublicFixture[] = [];
  let homeWins = 0, awayWins = 0, draws = 0;
  if (!home || !away || home === away) return { results, homeWins, awayWins, draws };
  for (const other of published) {
    if (other.id === fixture.id || other.status !== 'Completed' ||
        other.organization_id !== fixture.organization_id || other.team_id !== fixture.team_id ||
        other.academy_group_id !== fixture.academy_group_id || displayedFinalScore(other) === null) continue;
    if (other.match_date > fixture.match_date || (other.match_date === fixture.match_date &&
        (!other.match_time || !fixture.match_time || other.match_time.slice(0, 5) >= fixture.match_time.slice(0, 5)))) continue;
    const otherHome = teamName(other.home_team), otherAway = teamName(other.away_team);
    const sameOrder = otherHome === home && otherAway === away;
    if (!sameOrder && (otherHome !== away || otherAway !== home)) continue;
    results.push(other);
    const margin = (Number(other.home_score) - Number(other.away_score)) * (sameOrder ? 1 : -1);
    if (margin > 0) homeWins++;
    else if (margin < 0) awayWins++;
    else draws++;
  }
  results.sort((a, b) => b.match_date.localeCompare(a.match_date) ||
    (b.match_time ?? '').localeCompare(a.match_time ?? '') || a.id.localeCompare(b.id));
  return { results, homeWins, awayWins, draws };
}
