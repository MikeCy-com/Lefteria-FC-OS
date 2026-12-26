import type { PublicSectionStanding } from './types';
import { normalizeSearch } from './navigation.ts';
import { clubRow, standingsTables } from './team-tables.ts';

type Board = ReturnType<typeof standingsTables>[number];

// Search within each published table. Row identity keeps equal names and ranks in separate seasons.
export function standingsMatches(groups: Board[], selected: string, query: string) {
  const terms = normalizeSearch(query).split(/\s+/);
  const boards = groups.filter(group => !selected || selected === group.key);
  const rows = new Set(boards.flatMap(group => group.rows).filter(row => {
    const name = normalizeSearch(row.team_name);
    return terms.every(term => name.includes(term));
  }));
  return { rows, boards: boards.filter(group => group.rows.some(row => rows.has(row))) };
}

export function comparisonTeams(rows: PublicSectionStanding[]) {
  const teams = rows.map((row, i) => ({ row, rank: i + 1 }));
  const club = teams.filter(team => clubRow(team.row.team_name));
  if (club.length !== 1 || teams.length < 2) return null;
  return { club: club[0], opponents: teams.filter(team => team !== club[0]) };
}
