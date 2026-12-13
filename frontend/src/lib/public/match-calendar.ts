import type { PublicFixture, PublicSite } from './types';
import { kickoffInstant, snapshotInstant } from './fixture-clock.ts';
import { fixtureSegment } from './public-urls.ts';

const calendarDate = (time: number) => new Date(time).toISOString().replace(/[-:]|\.\d{3}/g, '');
const escapeText = (value: string) => value.replace(/\\/g, '\\\\').replace(/\r\n?|\n/g, '\\n')
  .replace(/[,;]/g, '\\$&').replace(/[\u0000-\u001f\u007f]/g, ' ');

// iCalendar uses 75-octet lines. Keep Greek code points intact when folding.
function fold(line: string) {
  const encoder = new TextEncoder();
  let length = 0, output = '';
  for (const character of line) {
    const bytes = encoder.encode(character).length;
    if (length + bytes > 75) {
      output += '\r\n ';
      length = 1;
    }
    output += character;
    length += bytes;
  }
  return output;
}

export function matchCalendar(fixture: PublicFixture, kickoffAt: string | null, site: PublicSite | null) {
  const slug = fixtureSegment(fixture);
  const start = kickoffInstant({ ...fixture, kickoff_at: kickoffAt });
  if (!site?.generated_at || !site.time_zone) return null;
  const published = snapshotInstant({ generated_at: site.generated_at, time_zone: site.time_zone });
  if (!slug || fixture.status !== 'Scheduled' || site.organization_id !== fixture.organization_id ||
      start === null || published === null || start <= published) return null;
  // Only public match facts belong in the download. No inferred end time or local wall-clock conversion.
  return [
    'BEGIN:VCALENDAR', 'VERSION:2.0', 'PRODID:-//Lefteria FC//Fixtures//EL',
    'BEGIN:VEVENT', 'UID:match-' + slug + '@lefteriafc.cy',
    'DTSTAMP:' + calendarDate(published),
    'DTSTART:' + calendarDate(start),
    'SUMMARY:' + escapeText(fixture.home_team + ' – ' + fixture.away_team),
    ...(fixture.venue ? ['LOCATION:' + escapeText(fixture.venue)] : []),
    'END:VEVENT', 'END:VCALENDAR', ''
  ].map(fold).join('\r\n');
}
