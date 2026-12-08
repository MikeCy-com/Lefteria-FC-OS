export type MatchSeason = { id: string; name: string };

export function matchSeasonChoices(value: unknown): MatchSeason[] {
  if (!Array.isArray(value)) return [];
  const seen = new Set<string>();
  return value.filter((row): row is MatchSeason => {
    if (!row || typeof row.id !== 'string' || !row.id.trim() || row.id.length > 128 ||
        typeof row.name !== 'string' || !row.name.trim() || seen.has(row.id)) return false;
    seen.add(row.id);
    return true;
  });
}

export const matchTypeLabels: Record<string, string> = {
  friendly: 'Φιλικός', official: 'Επίσημος', tournament: 'Τουρνουά', other: 'Άλλος'
};
