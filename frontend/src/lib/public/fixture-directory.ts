import { validMatchDate, snapshotInstant } from './fixture-clock.ts';
import { matchesPublicClubTeam } from './team-scope.ts';
import type { PublicSite } from './types';
import type { PublicSections } from './sections-types';
import type { PublicFixture, PublicSectionFixture } from './types';

export function publishedSectionFixtures(rows: readonly (PublicFixture | PublicSectionFixture)[], owner: string): PublicFixture[] {
  return rows.flatMap(row => {
    const { id, organization_id, home_team, away_team, match_date, status } = row;
    if (!id || organization_id !== owner || !home_team || !away_team || !match_date || !status) return [];
    return [{
      id, organization_id, home_team, away_team, match_date, status,
      public_slug: row.public_slug, public_slug_aliases: row.public_slug_aliases,
      home_team_logo: row.home_team_logo ?? null, away_team_logo: row.away_team_logo ?? null,
      home_score: row.home_score ?? null, away_score: row.away_score ?? null, match_time: row.match_time ?? null,
      competition: row.competition ?? null, venue: row.venue ?? null,
      team_id: row.team_id ?? null, academy_group_id: row.academy_group_id ?? null
    }];
  });
}

export function publishedFixtureDirectory(site:readonly PublicFixture[],sections:readonly PublicSectionFixture[],owner:string):PublicFixture[]{
  const rows=new Map(site.filter(row=>row.organization_id===owner).map(row=>[row.id,row]));
  for(const row of publishedSectionFixtures(sections,owner)) if(!rows.has(row.id)) rows.set(row.id,row);
  return [...rows.values()];
}

export function academyGroupFixtureLists(site: readonly PublicFixture[], sections: PublicSections | null, groupId: string) {
  const academy = 'lefteria_fc_academy';
  const feed = sections?.organization_id === academy ? sections : null;
  const modules = Array.isArray(feed?.modules)
    ? feed.modules.filter(row => row.organization_id === academy && row.id === 'fixture') : [];
  const fixtureModule = modules.length === 1 ? modules[0] : null;
  const complete = Array.isArray(feed?.fixtures) && fixtureModule !== null &&
    (fixtureModule.status === 'ready' || fixtureModule.status === 'empty') && Number(fixtureModule.quarantined_count ?? 0) === 0;
  const sourceRows = Array.isArray(feed?.fixtures) ? feed.fixtures : [];
  const rows = new Map<string, PublicFixture>();
  if (!complete) {
    // An exact section row supersedes a stale site-window row even when it
    // moved to another group. The site DTO has no team_type in normal traffic.
    const known = new Set(sourceRows.filter(row => row.organization_id === academy).map(row => row.id));
    const fallback = site.filter(row => row.academy_group_id === groupId && !known.has(row.id) &&
      (!('team_type' in row) || row.team_type === 'Academy'));
    for (const row of publishedSectionFixtures(fallback, academy)) rows.set(row.id, row);
  }
  const groupRows = sourceRows.filter(row => row.team_type === 'Academy' && row.academy_group_id === groupId);
  for (const row of publishedSectionFixtures(groupRows, academy)) rows.set(row.id, row);

  function chronological(a: PublicFixture, b: PublicFixture) {
    return a.match_date.localeCompare(b.match_date) || (a.match_time ?? '').localeCompare(b.match_time ?? '');
  }
  const published = [...rows.values()];
  const matches = published.filter(row => row.status !== 'Completed')
    .sort((a, b) => chronological(a, b) || a.id.localeCompare(b.id));
  const results = published.filter(row => row.status === 'Completed')
    .sort((a, b) => chronological(b, a) || a.id.localeCompare(b.id));
  return { complete, matches, results };
}

// The site projection is a bounded window. A complete directory (including
// an explicitly empty one) supersedes it, so removed matches cannot reappear.
export function clubFixtureDirectory(site: PublicSite, sections: PublicSections | null, teamId: string | null, teamCount: number) {
  const owner = 'lefteria_fc';
  const feed = sections?.organization_id === owner ? sections : null;
  const modules = Array.isArray(feed?.modules)
    ? feed.modules.filter(row => row.organization_id === owner && row.id === 'fixture') : [];
  const source = Array.isArray(feed?.fixtures) ? feed.fixtures : [];
  const complete = Array.isArray(feed?.fixtures) && modules.length === 1 &&
    ['ready','empty'].includes(modules[0].status) && Number(modules[0].quarantined_count ?? 0) === 0;
  const directory = new Map<string, PublicFixture>();
  const instants = new Map<string, string | null>();
  const known = new Set<string>();
  const conflicts = new Set<string>();
  const belongs = (row: PublicFixture) => !row.academy_group_id && validMatchDate(row.match_date) &&
    matchesPublicClubTeam(row.team_id, teamId, teamCount);
  for (const row of source) {
    if (!row.id || row.organization_id !== owner) continue;
    if (known.has(row.id)) {
      conflicts.add(row.id);
      directory.delete(row.id);
      instants.delete(row.id);
      continue;
    }
    known.add(row.id);
    if (row.team_type === 'Academy') continue;
    const [match] = publishedSectionFixtures([row], owner);
    if (!match || !belongs(match)) continue;
    directory.set(match.id, match);
    instants.set(match.id, row.kickoff_at ?? null);
  }
  if (!complete) {
    const clock = new Map(site.fixture_clock?.map(row => [row.id, row.kickoff_at]));
    for (const row of publishedSectionFixtures(site.fixtures, owner)) {
      if (!known.has(row.id) && belongs(row)) {
        directory.set(row.id, row);
        instants.set(row.id, clock.get(row.id) ?? null);
      }
    }
  }
  const timestamp = feed && snapshotInstant(feed) !== null ? feed : site;
  return {
    fixtureHistoryComplete: complete && !conflicts.size,
    site: { ...site, generated_at: timestamp.generated_at, time_zone: timestamp.time_zone,
      fixtures: [...directory.values()], fixture_clock: [...instants].map(([id,kickoff_at]) => ({ id, kickoff_at })) }
  };
}
