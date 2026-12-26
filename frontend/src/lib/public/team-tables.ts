import type { PublicSectionStanding } from './types';
import type { SectionPlayer, SectionStatistics } from './sections-types';

// The API orders the entire projection by points and goal difference. Preserve
// that order inside each competition and season, including unlabelled rows.
export function standingsTables(rows: readonly PublicSectionStanding[]) {
  const groups = new Map<string, {
    key: string; competition: string; season: string; rows: PublicSectionStanding[];
  }>();
  for (const row of rows) {
    const competition = row.competition?.trim() ?? '';
    const season = row.season?.trim() ?? '';
    const key = JSON.stringify([row.organization_id, competition, season]);
    const existing = groups.get(key);
    if (existing) existing.rows.push(row);
    else groups.set(key, {key, competition, season, rows: [row]});
  }
  return [...groups.values()];
}

export function previewTable(rows: readonly PublicSectionStanding[], competition?: string | null, season?: string | null) {
  const candidates = standingsTables(rows).filter(group =>
    !competition?.trim() || group.competition === competition.trim());
  if (!season?.trim()) return candidates[0];
  return candidates.find(group => group.season === season.trim()) ?? candidates.find(group => !group.season);
}

export const statColumns = [
  ['appearances', 'Συμμετοχές'], ['goals', 'Γκολ'], ['assists', 'Ασίστ'],
  ['minutes_played', 'Λεπτά'], ['yellow_cards', 'Κίτρινες'], ['red_cards', 'Κόκκινες']
] as const satisfies readonly (readonly [keyof SectionStatistics, string])[];
export type StatKey = typeof statColumns[number][0];

export function recordedNumber(value: unknown): number | null {
  if (typeof value !== 'number' && !(typeof value === 'string' && /^\d+$/.test(value))) return null;
  const n = Number(value);
  return Number.isSafeInteger(n) && n >= 0 ? n : null;
}

export function statTotal(players: readonly SectionPlayer[], key: StatKey) {
  let total: number | null = null;
  for (const player of players) {
    const value = recordedNumber(player.statistics?.[key]);
    if (value !== null) total = (total ?? 0) + value;
  }
  return total;
}

export function orderedPlayers(players: readonly SectionPlayer[], key: StatKey, ascending: boolean) {
  return players.toSorted((a, b) => {
    const first = recordedNumber(a.statistics?.[key]);
    const second = recordedNumber(b.statistics?.[key]);
    if (first === null || second === null) return Number(first === null) - Number(second === null);
    return ascending ? first - second : second - first;
  });
}

export function clubRow(name: string) {
  const key = name.normalize('NFD').replace(/\p{M}/gu,'').trim().toLocaleLowerCase('el');
  return ['lefteria fc','λευτερια fc','λευτερια φκ'].includes(key);
}
