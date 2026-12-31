import type { CatalogDetailData } from '../server/public-catalog';
import { calendarFile } from './calendar-file.ts';
import { snapshotInstant } from './fixture-clock.ts';
import { catalogHref, registeredCatalogRoute } from './PublicCatalog.ts';
import { publicCanonicalHref } from './public-urls.ts';

export function eventCalendar(event: CatalogDetailData['event'], site: CatalogDetailData['site']) {
  if (!event || event.status !== 'live' || !site?.generated_at || !site.time_zone ||
      !['lefteria_fc','lefteria_fc_academy'].includes(event.organization_id) ||
      event.organization_id !== site.organization_id || !registeredCatalogRoute('events', event)) return null;

  // Require explicit offsets so the visitor's time zone cannot move a published event.
  const instant = (generated_at: string) => snapshotInstant({ generated_at, time_zone: site.time_zone! });
  const published = instant(site.generated_at);
  const start = instant(event.start_at);
  const end = event.end_at == null ? null : instant(event.end_at);
  if (published === null || start === null || start <= published ||
      (event.end_at != null && (end === null || end <= start))) return null;

  const team = event.organization_id === 'lefteria_fc_academy' ? 'academy' : 'club';
  return calendarFile({
    kind: 'event', slug: team + '-' + event.public_slug, published, start, end,
    publicUrl: publicCanonicalHref(catalogHref('events', event, event.title)),
    title: event.title, location: event.location
  });
}
