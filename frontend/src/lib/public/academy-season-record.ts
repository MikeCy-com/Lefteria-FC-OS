import type { PublicSections } from './sections-types';
import { publishedCurrentSeason } from './current-season.ts';
import { fixturePublicLink } from './public-urls.ts';

const academy = 'lefteria_fc_academy';
type MatchCategory = 'friendly' | 'competitive' | 'other';
type RecentResult = {
  outcome: 'W' | 'D' | 'L';
  date: string;
  home: string;
  away: string;
  homeScore: number;
  awayScore: number;
  href?: string;
};

function emptyRecord() {
  return { played: 0, wins: 0, draws: 0, losses: 0, goalsFor: 0, goalsAgainst: 0,
    unrecorded: 0, recent: [] as RecentResult[] };
}

function seasonKey(name: string) {
  const match = /^(\d{4})[-/](\d{2}|\d{4})$/.exec(name.trim());
  if (!match) return name.trim();
  const start = Number(match[1]);
  let end = Number(match[2]);
  if (match[2].length === 2) {
    end += Math.floor(start / 100) * 100;
    if (end < start) end += 100;
  }
  return start + '/' + end;
}

function score(value: number | string | null | undefined) {
  const n = typeof value === 'string' && /^\d{1,4}$/.test(value) ? Number(value) : value;
  return typeof n === 'number' && Number.isInteger(n) && n >= 0 && n <= 1000 ? n : null;
}

function matchCategory(value: string | null | undefined): MatchCategory | undefined {
  if (value === 'competitive' || value === 'friendly' || value === 'other') return value;
}

// Use the full published sections snapshot. The homepage fixture window and a group's
// display season cannot establish which completed fixtures belong to this record.
export function academySeasonRecord(sections: PublicSections | null, groupId: string) {
  if (sections?.organization_id !== academy || !groupId) return null;
  const season = publishedCurrentSeason(sections.seasons, academy);
  if (!season) return null;
  const key = seasonKey(season.name);
  const ambiguousName = sections.seasons.some(row => row.organization_id === academy && row.id !== season.id && seasonKey(row.name) === key);

  const records = { total: emptyRecord(), friendly: emptyRecord(), competitive: emptyRecord(), other: emptyRecord() };
  let unassigned = 0;
  let uncategorized = 0;
  const completed = sections.fixtures.filter(fixture => fixture.organization_id === academy &&
    fixture.team_type === 'Academy' && fixture.academy_group_id === groupId && fixture.status === 'Completed');
  if (ambiguousName && !completed.some(fixture => fixture.recorded_season_id === season.id)) return null;
  completed.sort((a, b) => (b.match_date ?? '').localeCompare(a.match_date ?? '') ||
    (b.match_time ?? '').localeCompare(a.match_time ?? '') || (a.id ?? '').localeCompare(b.id ?? ''));

  for (const fixture of completed) {
    if (fixture.recorded_season_id != null) {
      // A renamed or recycled season label must never override an explicit selection.
      if (!fixture.recorded_season_id.trim()) { unassigned++; continue; }
      if (fixture.recorded_season_id !== season.id) continue;
    } else {
      const name = fixture.recorded_season?.trim();
      if (!name || (ambiguousName && seasonKey(name) === key)) { unassigned++; continue; }
      if (seasonKey(name) !== key) continue;
    }
    const category = matchCategory(fixture.recorded_match_category);
    const buckets = [records.total];
    if (category) buckets.push(records[category]);
    else uncategorized++;
    const home = score(fixture.home_score);
    const away = score(fixture.away_score);
    for (const record of buckets) {
      record.played++;
      if (typeof fixture.club_is_home !== 'boolean' || home === null || away === null) {
        record.unrecorded++;
        continue;
      }
      const gf = fixture.club_is_home ? home : away;
      const ga = fixture.club_is_home ? away : home;
      const outcome = gf > ga ? 'W' : gf < ga ? 'L' : 'D';
      if (outcome === 'W') record.wins++;
      else if (outcome === 'D') record.draws++;
      else record.losses++;
      record.goalsFor += gf;
      record.goalsAgainst += ga;
      if (record.recent.length < 5 && fixture.id && fixture.match_date && fixture.home_team && fixture.away_team) {
        record.recent.push({ outcome, date: fixture.match_date, home: fixture.home_team, away: fixture.away_team,
          homeScore: home, awayScore: away, href: fixturePublicLink(fixture) });
      }
    }
  }
  const partial = ['fixture', 'season'].some(id => {
    const module = sections.modules?.find(row => row.id === id && row.organization_id === academy);
    return module?.status !== 'ready' && module?.status !== 'empty';
  });
  return { season: season.name, records, unassigned, uncategorized, partial };
}

export type AcademySeasonRecord = NonNullable<ReturnType<typeof academySeasonRecord>>;
