import { createApiClient } from '../api/client.ts';
import { clubDay, scheduledPhase, snapshotInstant, validMatchDate } from '../public/fixture-clock.ts';
import { fixturePublicLink } from '../public/public-urls.ts';
import { publishedCurrentSeason } from '../public/current-season.ts';
import { HOMEPAGE_HERO_SLUGS, type WebsitePageRecord } from '../public/website-pages.ts';
import type { PublicSections } from '../public/sections-types.ts';
import type { PublicOrganization } from '../public/types.ts';
import { managedWebsiteMediaUrl } from './website-media-upload.ts';
import { publishedMediaUrl } from './published-media.ts';

type PageIssue = { slug: string; title: string; reason: string };
type PublishedRecord = Pick<WebsitePageRecord,'organization_id'|'published'|'published_at'|'slug'>;
type Client = ReturnType<typeof createApiClient>;
export const mediaCheckLimit = 12;

function ready(feed: PublicSections, id: 'season' | 'fixture') {
  if (!Array.isArray(feed.modules)) return false;
  const rows = feed.modules.filter(row => row?.organization_id === feed.organization_id && row.id === id);
  return rows.length === 1 && ['ready','empty'].includes(rows[0].status) &&
    Number(rows[0].quarantined_count ?? 0) === 0;
}

function seasonDetails(feed: PublicSections | null, today: string | null) {
  if (!feed || !ready(feed,'season') || !Array.isArray(feed.seasons) ||
      !feed.seasons.every(row => row?.organization_id === feed.organization_id &&
        typeof row.name === 'string' && typeof row.id === 'string' &&
        typeof row.is_archived === 'boolean' && typeof row.is_current === 'boolean')) return null;
  const season = publishedCurrentSeason(feed.seasons, feed.organization_id);
  if (!season) return { label: 'Τρέχουσα περίοδος', notes: ['Δεν έχει δημοσιευτεί μία μοναδική ενεργή περίοδος.'] };
  const notes: string[] = [];
  const start = season.start_date?.slice(0,10), end = season.end_date?.slice(0,10);
  if (!start || !end || !validMatchDate(start) || !validMatchDate(end) || start > end)
    notes.push('Ελέγξτε την ημερομηνία έναρξης και λήξης.');
  else if (today && end < today) notes.push('Η περίοδος έχει λήξει αλλά παραμένει ενεργή.');
  if (!Array.isArray(season.competitions) || !season.competitions.some(value => typeof value === 'string' && value.trim()))
    notes.push('Δεν έχουν δημοσιευτεί διοργανώσεις.');
  return { label: season.name, notes };
}

function elapsedFixtures(feed: PublicSections | null, now: number | null) {
  if (!feed || now === null || !ready(feed,'fixture') || !Array.isArray(feed.fixtures)) return null;
  const seen = new Set<string>();
  const elapsed: { label:string; href?:string; groupId:string|null }[] = [];
  const today = clubDay(now);
  let uncertain = 0;
  for (const row of feed.fixtures) {
    if (!row?.id || seen.has(row.id) || row.organization_id !== feed.organization_id || !row.status ||
        !row.match_date || !validMatchDate(row.match_date) || !row.home_team || !row.away_team) return null;
    seen.add(row.id);
    if (row.status !== 'Scheduled') continue;
    const phase = scheduledPhase({ id:row.id,status:row.status,match_date:row.match_date,
      match_time:row.match_time ?? null,kickoff_at:row.kickoff_at ?? null }, now, today);
    if (phase === 'elapsed') {
      const academy=feed.organization_id==='lefteria_fc_academy';
      const groupId=academy ? row.team_type==='Academy' && row.academy_group_id
        : row.team_type==='First Team' && !row.academy_group_id && row.team_id;
      const link=fixturePublicLink(row);
      elapsed.push({
        label:row.match_date + ' · ' + row.home_team + ' – ' + row.away_team,
        href:link ? link+'?organization_id='+encodeURIComponent(feed.organization_id) : undefined,
        groupId:typeof groupId==='string' && groupId.length<=128 && groupId.trim()===groupId ? groupId : null
      });
    }
    if (phase === 'unknown') uncertain++;
  }
  const records=elapsed.reverse();
  return { count: records.length, examples: records.slice(0,3).map(row=>row.label), records, uncertain };
}

// Probe only stable anonymous image routes. No arbitrary CMS URL, external
// hostname, redirect, query string or administrator session enters a probe.
function imageTarget(url: string) {
  if (managedWebsiteMediaUrl(url)) return 'managed';
  if (!publishedMediaUrl(url) || url.includes('..')) return null;
  if (/^\/api\/uploads\/[a-z]+\/[\p{L}\p{N}][\p{L}\p{N} ._()+-]{0,192}\.(?:jpe?g|jfif|png|webp|gif|avif)$/iu.test(url)) return 'upload';
  if (/^\/club\/[a-z0-9][a-z0-9_-]*\.(?:jpe?g|png|webp|avif)$/i.test(url)) return 'bundled';
  return null;
}

function requestOptions(signal: AbortSignal) {
  return { credentials:'omit', mode:'same-origin', cache:'no-store', redirect:'error', signal } as const;
}

async function probe(api: Client, url: string, signal: AbortSignal, read: typeof fetch) {
  const options = requestOptions(signal);
  const [, , , first, second] = url.split('/');
  try {
    let response: Response;
    switch (imageTarget(url)) {
      case 'managed':
        response = (await api.HEAD('/api/media/{assetId}/{variant}', {
          ...options, params:{path:{assetId:first,variant:second}} })).response;
        break;
      case 'upload':
        response = (await api.HEAD('/api/uploads/{folder}/{fileName}', {
          ...options, params:{path:{folder:first,fileName:second}} })).response;
        break;
      case 'bundled':
        response = await read(url,{ ...options, method:'HEAD' });
        break;
      default: return 'unknown';
    }
    if (response.redirected) return 'unknown';
    if (response.status === 404 || response.status === 410) return 'missing';
    if (response.status !== 200) return 'unknown';
    const type = response.headers.get('content-type');
    return !type ? 'unknown' : /^image\//i.test(type) ? 'available' : 'missing';
  } catch { return 'unknown'; }
}

export async function websiteHealth(owner: PublicOrganization, records: readonly PublishedRecord[],
  signal: AbortSignal, origin: string, read: typeof fetch = globalThis.fetch) {
  const api = createApiClient({baseUrl:origin, fetch:read});
  const readFeed = api.GET('/api/public/sections', { ...requestOptions(signal),
    params: { query: { organization_id:owner } }
  }).then(({ response,data }) => response.status === 200 && !response.redirected &&
    data?.organization_id === owner ? data : null).catch(() => null);

  // The anonymous endpoint deliberately hides future and expired hero files.
  // Read the same server clock before probing images, never the browser date.
  const feed = await readFeed;
  const now = snapshotInstant(feed);
  const today = now === null ? null : clubDay(now);
  const expired: PageIssue[] = [];
  const scheduled: PageIssue[] = [];
  const pages = records.filter(record => record.organization_id === owner && record.published &&
    record.published_at && Number.isFinite(Date.parse(record.published_at)));
  const media: PageIssue[] = [];
  const targets = new Map<string, PageIssue[]>();
  let skipped = 0;
  for (const {slug,published} of pages) {
    if (!published) continue;
    const title = published.title || slug;
    const hero = slug === HOMEPAGE_HERO_SLUGS[owner] ? published.hero_window : null;
    const home = owner === 'lefteria_fc' && slug === 'canonical-home-sections';
    const academy = owner === 'lefteria_fc_academy' && slug === 'canonical-academy-sections';
    const campaigns = [
      {period:hero,label:'Κεντρική εικόνα'},
      {period:academy ? published.native_sections?.trial_window : null,label:'Αιτήματα για δοκιμαστικά'},
      {period:home ? published.native_sections?.shop_window : null,label:'Προβολή καταστήματος'},
      {period:home || academy ? published.native_sections?.sponsor_window : null,label:'Προβολή χορηγού'}
    ];
    for (const {period,label} of campaigns) {
      if (!period) continue;
      if (!validMatchDate(period.starts_on) || !validMatchDate(period.ends_on) || period.starts_on>period.ends_on) {
        media.push({slug,title,reason:label+' · Μη έγκυρη περίοδος προβολής.'});
      } else if (today && period.ends_on<today) {
        expired.push({slug,title,reason:label+' · Έληξε στις '+period.ends_on});
      } else if (today && period.starts_on>today) {
        scheduled.push({slug,title,reason:label+' · Από '+period.starts_on+' έως και '+period.ends_on});
      }
    }
    if (hero && published.blocks[2]?.type !== 'image')
      media.push({ slug,title,reason:'Η καμπάνια δεν έχει κεντρική εικόνα.' });
    for (const [index,block] of published.blocks.entries()) {
      if (block?.type !== 'image') continue;
      const label = 'Εικόνα ' + (index + 1);
      const url = block.url;
      if (!url || (!managedWebsiteMediaUrl(url) && !publishedMediaUrl(url))) {
        media.push({slug,title,reason:label + ' · Λείπει έγκυρη διεύθυνση.'});
        continue;
      }
      if (!block.text?.trim()) media.push({slug,title,reason:label + ' · Λείπει περιγραφή.'});
      if (hero && index===2 && (!today || !validMatchDate(hero.starts_on) || !validMatchDate(hero.ends_on) ||
          today<hero.starts_on || today>hero.ends_on)) continue;
      if (!imageTarget(url) || (!targets.has(url) && targets.size >= mediaCheckLimit)) { skipped++; continue; }
      const uses = targets.get(url) ?? [];
      uses.push({slug,title,reason:label + ' · Δεν επιστρέφει δημόσια εικόνα.'});
      targets.set(url,uses);
    }
  }
  let checked = 0, uncertain = 0;
  const jobs = [...targets];
  async function checkBatch() {
    while (jobs.length && !signal.aborted) {
      const job = jobs.shift();
      if (!job) break;
      const [url,uses] = job;
      const state = await probe(api,url,signal,read);
      if (state === 'unknown') { uncertain++; continue; }
      checked++;
      if (state === 'missing') media.push(...uses);
    }
  }
  await Promise.all([checkBatch(),checkBatch(),checkBatch()]);
  uncertain += jobs.length;
  return { owner, today, pages:pages.length, season:seasonDetails(feed,today), fixtures:elapsedFixtures(feed,now),
    expired, scheduled, media, checked, uncertain, skipped };
}

export type WebsiteHealthReport = Awaited<ReturnType<typeof websiteHealth>>;
