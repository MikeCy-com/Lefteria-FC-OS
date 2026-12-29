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

export function calendarFile(entry: {
  kind: 'match' | 'event'; slug: string; published: number; start: number; publicUrl: string;
  end?: number | null; title: string; location?: string | null;
}) {
  return [
    'BEGIN:VCALENDAR', 'VERSION:2.0',
    'PRODID:-//Lefteria FC//' + (entry.kind === 'match' ? 'Fixtures' : 'Events') + '//EL',
    'BEGIN:VEVENT', 'UID:' + entry.kind + '-' + entry.slug + '@lefteriafc.cy',
    'DTSTAMP:' + calendarDate(entry.published),
    'DTSTART:' + calendarDate(entry.start),
    ...(entry.end != null ? ['DTEND:' + calendarDate(entry.end)] : []),
    'SUMMARY:' + escapeText(entry.title),
    'URL:' + entry.publicUrl,
    ...(entry.location ? ['LOCATION:' + escapeText(entry.location)] : []),
    'END:VEVENT', 'END:VCALENDAR', ''
  ].map(fold).join('\r\n');
}
