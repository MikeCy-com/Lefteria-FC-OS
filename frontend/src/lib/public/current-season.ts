export type PublishedSeason = {
  id: string;
  organization_id: string;
  name: string;
  is_current: boolean;
  is_archived: boolean;
};

// One published current season per organization. Two current rows, an archived
// row, or a season owned by another organization are not shown as current.
export function publishedCurrentSeason<T extends PublishedSeason>(
  seasons: readonly T[] | null | undefined,
  organizationId: string
): T | null {
  const matches = (seasons ?? []).filter(season =>
    season.organization_id === organizationId &&
    season.is_current === true &&
    season.is_archived === false &&
    season.name.trim().length > 0);
  const ids = new Set(matches.map(season => season.id));
  return ids.size === 1 ? matches[0] : null;
}
