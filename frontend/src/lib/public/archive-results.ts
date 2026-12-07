import type { components } from '../api/schema';
import { displayedFinalScore } from './home-match-showcase.ts';

type Archive = components['schemas']['PublicSectionArchive'];
const teamKey = (name: string) => name.normalize('NFD').replace(/\p{M}/gu,'').toLocaleUpperCase('el-GR').replace(/[^\p{L}\p{N}]+/gu,' ').trim();

export function archiveResults(archive: Archive, clubName?: string | null) {
  const names = ['LEFTERIA FC', 'ΛΕΥΤΕΡΙΑ FC'];
  if (archive.organization_id === 'lefteria_fc_academy') names.push('LEFTERIA FC ACADEMY', 'ΛΕΥΤΕΡΙΑ FC ΑΚΑΔΗΜΙΑ', 'ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑ FC');
  if (clubName?.trim()) names.push(clubName);
  const clubTeams = new Set(names.map(teamKey));
  const completed = archive.fixtures.filter(row => row.status === 'Completed').sort((a,b) =>
    b.match_date.localeCompare(a.match_date) || (b.match_time ?? '').localeCompare(a.match_time ?? '') || a.id.localeCompare(b.id));
  let matches = 0, wins = 0, draws = 0, losses = 0, missingScores = 0;
  for (const row of completed) {
    const home = clubTeams.has(teamKey(row.home_team));
    const away = clubTeams.has(teamKey(row.away_team));
    if (home === away) continue;
    matches++;
    if (displayedFinalScore(row) === null) { missingScores++; continue; }
    const difference = (Number(row.home_score) - Number(row.away_score)) * (home ? 1 : -1);
    if (difference > 0) wins++; else if (difference < 0) losses++; else draws++;
  }
  const scorers = archive.player_stats.filter(row => Number(row.statistics.goals) > 0)
    .sort((a,b) => Number(b.statistics.goals) - Number(a.statistics.goals)).slice(0,10);
  return { matches, wins, draws, losses, missingScores, completed, scorers };
}
