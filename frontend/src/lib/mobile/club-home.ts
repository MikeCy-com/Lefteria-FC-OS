import { footerSocialGroups } from '../public/footer-socials.mjs';
import { kickoffInstant } from '../public/fixture-clock.ts';
import { clubToday } from './calendar.ts';
import { publicLogoUrl } from './club-branding.ts';
import { fixtureSegment } from '../public/public-urls.ts';
import { articleSegment } from '../public/content.ts';

const OWNER = 'lefteria_fc';
type UpcomingMatch = { slug?: string; date: string; home: string; away: string; status: 'Scheduled' | 'Live' | 'Half Time'; score?: string; kickoff?: number };
type ClubStory = { id: string; slug: string; title: string; date: string; image: string | null };
export type ClubHomePreview = { next: UpcomingMatch | undefined; recent: ClubStory[]; scheduled?: UpcomingMatch; socials?: ReturnType<typeof footerSocialGroups> };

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
    const kickoff = kickoffInstant({id: typeof item.id === 'string' ? item.id : '', status: item.status,
      match_date: item.match_date, match_time: typeof item.match_time === 'string' ? item.match_time : null,
      kickoff_at: typeof item.kickoff_at === 'string' ? item.kickoff_at : null});
    const score = item.status !== 'Scheduled' && Number.isInteger(item.home_score) && Number.isInteger(item.away_score)
      && Number(item.home_score) >= 0 && Number(item.away_score) >= 0 ? item.home_score + ' – ' + item.away_score : null;
    matches.push({ ...(kickoff !== null ? {kickoff} : {}), ...(score ? {score} : {}), ...(slug ? {slug} : {}), date: item.match_date, home: item.home_team, away: item.away_team, status: item.status });
  }
  matches.sort((a, b) => a.date.localeCompare(b.date) || (a.kickoff ?? Infinity) - (b.kickoff ?? Infinity));
  const scheduled = matches.find(match => match.status === 'Scheduled');
  const next = matches.find(match => match.status !== 'Scheduled') ?? scheduled;
  const socials = footerSocialGroups(site);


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
  return { next, recent, ...(scheduled && next !== scheduled ? {scheduled} : {}), ...(socials.length ? {socials} : {}) };
}
