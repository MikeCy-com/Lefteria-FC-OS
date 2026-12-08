import { clubToday } from './calendar.ts';
import { publicLogoUrl } from './club-branding.ts';
import { fixtureSegment } from '../public/public-urls.ts';
import { articleSegment } from '../public/content.ts';

const OWNER = 'lefteria_fc';
type UpcomingMatch = { slug?: string; date: string; home: string; away: string; status: 'Scheduled' | 'Live' | 'Half Time' };
type ClubStory = { id: string; slug: string; title: string; date: string; image: string | null };
export type ClubHomePreview = { next: UpcomingMatch | undefined; recent: ClubStory[] };

function record(value: unknown): Record<string, unknown> | null {
  return value && typeof value === 'object' && !Array.isArray(value) ? value as Record<string, unknown> : null;
}

function publicText(value: unknown, limit: number): value is string {
  return typeof value === 'string' && value.trim().length > 0 && value.length <= limit;
}

export function readClubHome(raw: unknown, today = clubToday()): ClubHomePreview | null {
  const site = record(raw);
  if (site?.organization_id !== OWNER || !Array.isArray(site.fixtures) || !Array.isArray(site.news)) return null;

  const matches: UpcomingMatch[] = [];
  for (const value of site.fixtures) {
    const item = record(value);
    if (item?.organization_id !== OWNER || !publicText(item.home_team, 200) || !publicText(item.away_team, 200) ||
      typeof item.match_date !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(item.match_date) ||
      !Number.isFinite(Date.parse(item.match_date)) || item.match_date < today ||
      (item.status !== 'Scheduled' && item.status !== 'Live' && item.status !== 'Half Time')) continue;
    const slug = fixtureSegment({organization_id:OWNER,public_slug:typeof item.public_slug==='string'?item.public_slug:null});
    matches.push({ ...(slug ? {slug} : {}), date: item.match_date, home: item.home_team, away: item.away_team, status: item.status });
  }
  const next = matches.sort((a, b) => a.date.localeCompare(b.date))[0];

  const stories = new Map<string, ClubStory>();
  for (const value of site.news) {
    const item = record(value);
    if (item?.organization_id !== OWNER || !publicText(item.id, 128) || !publicText(item.title, 240) ||
      typeof item.created_at !== 'string' || !Number.isFinite(Date.parse(item.created_at)) || stories.has(item.id)) continue;
    const slug = articleSegment({id:item.id,
      public_slug:typeof item.public_slug==='string'?item.public_slug:null});
    stories.set(item.id, { id: item.id, slug, title: item.title, date: item.created_at, image: publicLogoUrl(item.image_url) });
  }
  const recent = [...stories.values()].sort((a, b) => Date.parse(b.date) - Date.parse(a.date)).slice(0, 2);
  return { next, recent };
}
