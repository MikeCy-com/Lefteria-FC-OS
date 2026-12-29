import { completeFixtureFeed, publishedSectionFixtures } from '../public/fixture-directory.ts';
import { clubDay, snapshotInstant, validMatchDate } from '../public/fixture-clock.ts';
import type { PublicFixture, PublicOrganization, PublicSite } from '../public/types';
import type { PublicSections } from '../public/sections-types';

const pageSize = 30;
const visibleStatuses = new Set(['Scheduled', 'Live', 'Half Time', 'Postponed', 'Cancelled', 'Completed']);
export type MobileFixturePage = { page:number; pageCount:number; complete:boolean; requested:number };

// Keep an authoritative empty directory empty. On a partial read, an ID in
// the directory always supersedes the older site window, even if reclassified.
export function mobileFixtureDirectory(owner: PublicOrganization, source: PublicSections | null) {
  const feed = source?.organization_id === owner ? source : null;
  let complete = completeFixtureFeed(feed, owner);
  const known = new Set<string>();
  const entries = new Map<string, { fixture:PublicFixture; kickoff:string|null }>();
  const academy = owner === 'lefteria_fc_academy';
  function eligible(row: PublicFixture) {
    return validMatchDate(row.match_date) && visibleStatuses.has(row.status) &&
      (academy || !row.academy_group_id);
  }
  for (const row of feed?.fixtures ?? []) {
    if (!row?.id || row.organization_id !== owner) {
      complete = false;
      continue;
    }
    if (known.has(row.id)) {
      complete = false;
      entries.delete(row.id);
      continue;
    }
    known.add(row.id);
    if (row.team_type !== (academy ? 'Academy' : 'First Team')) continue;
    const [fixture] = publishedSectionFixtures([row], owner);
    if (!fixture || !eligible(fixture)) {
      complete = false;
      continue;
    }
    entries.set(row.id, { fixture, kickoff:row.kickoff_at ?? null });
  }

  function list(tab:'fixtures'|'matches', requested:number, fallback:PublicSite|null) {
    const site = !complete && fallback?.organization_id === owner ? fallback : null;
    const rows = new Map(entries);
    if (Array.isArray(site?.fixtures)) {
      const clock = new Map(site.fixture_clock?.map(row => [row.id, row.kickoff_at]));
      for (const fixture of publishedSectionFixtures(site.fixtures, owner)) {
        if (known.has(fixture.id) || !eligible(fixture)) continue;
        rows.set(fixture.id, { fixture, kickoff:clock.get(fixture.id) ?? null });
      }
    }
    const snapshot = snapshotInstant(feed) ?? (site?.generated_at && site.time_zone
      ? snapshotInstant({generated_at:site.generated_at,time_zone:site.time_zone}) : null);
    const today = snapshot === null ? null : clubDay(snapshot);
    const results = tab === 'matches';
    const direction = results ? -1 : 1;
    // Keep stale scheduled games visible for their actual status, after
    // current fixtures. Only the publisher can declare a game live or final.
    function group(row:PublicFixture) {
      if (results) return 0;
      if (row.status === 'Live' || row.status === 'Half Time') return 0;
      return today && row.match_date < today ? 2 : 1;
    }
    const order = (a:string, b:string) => a < b ? -1 : a > b ? 1 : 0;
    const matches = [...rows.values()].filter(({fixture}) => (fixture.status === 'Completed') === results)
      .sort(({fixture:a},{fixture:b}) => group(a) - group(b) || (group(a) === 2 ? -1 : direction) * (
        order(a.match_date,b.match_date) || order(a.match_time ?? '',b.match_time ?? '')
      ) || order(a.id,b.id));
    const pageCount = Math.max(1, Math.ceil(matches.length / pageSize));
    const page = Math.min(requested, pageCount);
    // A degraded feed cannot establish that the last page disappeared.
    const visible = !complete && requested > pageCount ? [] : matches.slice((page-1)*pageSize, page*pageSize);
    return {
      fixtures:visible.map(row => row.fixture),
      kickoffs:visible.map(row => ({id:row.fixture.id,kickoff_at:row.kickoff})),
      snapshot, fixturePage:{page,pageCount,complete,requested}
    };
  }
  return { complete, list };
}
