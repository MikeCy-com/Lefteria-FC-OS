import type { PublicFixture } from './types';

export type FixtureFilters = {
  query: string; competition: string; season: string; cupOnly: boolean;
  calendar: boolean; month: string; day: string;
};

export type FixturePage = {
  filters: FixtureFilters;
  seasons: string[];
  competitions: string[];
  total: number;
  matched: number;
  visible: number;
  offset: number;
  page: number;
  pageCount: number;
  previousMonth: string | null;
  nextMonth: string | null;
  dayCounts: Record<string,number>;
  upcoming: PublicFixture[];
};

export function readFixtureQuery(params: URLSearchParams) {
  function text(key: string, limit: number) {
    const values = params.getAll(key);
    if (values.length !== 1 || values[0].length > limit || /\p{Cc}/u.test(values[0])) return '';
    return values[0].trim();
  }
  const day = text('day', 10);
  const month = text('month', 7);
  const page = text('page', 8);
  const filters: FixtureFilters = {
    query: text('q', 120), competition: text('competition', 200), season: text('season', 100),
    cupOnly: text('cup', 1) === '1', calendar: text('view', 8) === 'calendar',
    month: /^\d{4}-\d{2}$/.test(month) ? month : '',
    day: /^\d{4}-\d{2}-\d{2}$/.test(day) ? day : ''
  };
  return { filters, page: /^[1-9]\d*$/.test(page) ? Number(page) : 1 };
}

// The base path already contains the tab and the verified team slug. Never
// forward arbitrary query parameters when changing pages or canonicalizing.
export function fixtureHistoryHref(base: string, filters: FixtureFilters, page = 1) {
  const params = new URLSearchParams();
  if (filters.cupOnly) params.set('cup', '1');
  if (filters.competition) params.set('competition', filters.competition);
  if (filters.season) params.set('season', filters.season);
  if (filters.query.trim()) params.set('q', filters.query.trim());
  if (filters.calendar) {
    params.set('view', 'calendar');
    if (filters.month) params.set('month', filters.month);
    if (filters.day) params.set('day', filters.day);
  }
  if (page > 1) params.set('page', String(page));
  return params.size ? base + '&' + params : base;
}
