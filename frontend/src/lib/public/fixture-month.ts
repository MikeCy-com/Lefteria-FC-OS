// Use the published match day as a calendar date, independent of the viewer's time zone.
export function calendarMonths(rows: readonly {match_date: string}[]) {
  const months = new Map<string, Map<string, number>>();
  for (const {match_date: date} of rows) {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(date)) continue;
    const instant = new Date(date + 'T00:00:00Z');
    if (!Number.isFinite(instant.getTime()) || instant.toISOString().slice(0,10) !== date) continue;
    const month = date.slice(0,7);
    const days = months.get(month) ?? new Map<string,number>();
    days.set(date, (days.get(date) ?? 0) + 1);
    months.set(month, days);
  }
  return months;
}

export function monthGrid(month: string) {
  const start = new Date(month + '-01T00:00:00Z');
  const end = new Date(start);
  end.setUTCMonth(end.getUTCMonth() + 1, 0);
  return {
    label: start.toLocaleDateString('el-GR',{month:'long',year:'numeric',timeZone:'UTC'}),
    offset: (start.getUTCDay()+6)%7,
    days: Array.from({length:end.getUTCDate()}, (_,i) => month + '-' + String(i+1).padStart(2,'0'))
  };
}

export function searchKey(value: string) {
  return value.trim().normalize('NFD').replace(/\p{M}/gu,'').toLocaleLowerCase('el-GR').replaceAll('ς','σ');
}

export function matchesFixture(row: {
  home_team: string; away_team: string; competition?: string | null; venue?: string | null;
}, query: string) {
  return !query || [row.home_team, row.away_team, row.competition, row.venue]
    .some(field => field && searchKey(field).includes(query));
}
