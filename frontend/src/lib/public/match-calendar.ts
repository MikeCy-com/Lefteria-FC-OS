import type { PublicFixture, PublicSite } from './types';
import { kickoffInstant, snapshotInstant } from './fixture-clock.ts';
import { fixturePublicLink, fixtureSegment, publicCanonicalHref } from './public-urls.ts';
import { calendarFile } from './calendar-file.ts';

export function matchCalendar(fixture: PublicFixture, kickoffAt: string | null, site: PublicSite | null) {
  const slug = fixtureSegment(fixture);
  const path = fixturePublicLink(fixture);
  const start = kickoffInstant({ ...fixture, kickoff_at: kickoffAt });
  if (!site?.generated_at || !site.time_zone) return null;
  const published = snapshotInstant({ generated_at: site.generated_at, time_zone: site.time_zone });
  if (!slug || !path || fixture.status !== 'Scheduled' || site.organization_id !== fixture.organization_id ||
      start === null || published === null || start <= published) return null;
  // Only public match facts belong in the download. No inferred end time or local wall-clock conversion.
  return calendarFile({
    kind: 'match', slug, published, start, publicUrl: publicCanonicalHref(path),
    title: fixture.home_team + ' – ' + fixture.away_team, location: fixture.venue
  });
}
