import type { PublicArticle, PublicFixture, PublicGroup } from './types';
import type { PublicSections } from './sections-types';
import { articleLink, articlePublicSlug } from './content.ts';
import { academyGroupLink } from './navigation.ts';
import { catalogHref, withCatalogSlugs } from './PublicCatalog.ts';
import { fixturePublicLink, registeredRosterSlug } from './public-urls.ts';
import { publishedFixtureDirectory } from './fixture-directory.ts';
import { isHomepageEditorialSlug, isPublishedWebsitePage, websiteMenuParentAllowed, websitePagePath } from './website-pages.ts';
import type { PublishedWebsitePage } from './website-pages.ts';

// Only the verified public host may advertise an indexable sitemap.
// Preview, localhost and host-header aliases must never list canonical content.
export const CANONICAL_PUBLIC_ORIGIN = 'https://lefteriafc.cy';
const PUBLIC_HOSTS = new Set([CANONICAL_PUBLIC_ORIGIN, 'https://www.lefteriafc.cy']);

export function isIndexablePublicOrigin(url: Pick<URL, 'origin' | 'username' | 'password'>): boolean {
  return PUBLIC_HOSTS.has(url.origin) && !url.username && !url.password;
}

const PUBLIC_ROUTES = [
  '/', '/about', '/team', '/news', '/academy', '/academy/philosophy',
  '/academy/groups', '/events', '/partners', '/sponsors',
  '/sponsors/first-team', '/sponsors/academy', '/seasons', '/contact',
  '/privacy', '/terms', '/polls'
] as const;

export function robotsFor(url: URL): string {
  if (!isIndexablePublicOrigin(url)) return 'User-agent: *\nDisallow: /\n';
  // Search engines must be able to read noindex on the public-facing
  // login/application shells; actual data stays behind authentication.
  // Allow the explicitly reviewed public image folders for search previews.
  return 'User-agent: *\n'
    + 'Disallow: /api/\n'
    + ['players','staff','news','partners','sponsors','gallery','opponent','groups','academy','products','venues','club','teams','events','reels','standings']
      .map(folder => 'Allow: /api/uploads/' + folder + '/\n').join('')
    + 'Allow: /\n\nSitemap: ' + CANONICAL_PUBLIC_ORIGIN + '/sitemap.xml\n';
}

export type PublicSitemapData = {
  articles: readonly PublicArticle[];
  groups: readonly PublicGroup[];
  sites: readonly { organization_id: string; fixtures: readonly PublicFixture[] }[];
  sections: readonly PublicSections[];
  // Optional for older callers; supplied by the indexable sitemap endpoint.
  websitePages?: readonly PublishedWebsitePage[];
};

type SitemapRow = { loc: string; lastmod?: string; frequency: 'daily' | 'weekly' | 'monthly'; priority: string };

function safeId(value: string | null | undefined): value is string {
  return typeof value === 'string' && value.length > 0 && value.length <= 128
    && value !== '.' && value !== '..' && !/[\u0000-\u001f\u007f\\/?#]/.test(value);
}

function xmlEscape(value: string): string {
  return value.replace(/[&<>"']/g, char => ({
    '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&apos;'
  })[char] ?? char);
}

function validLastMod(value: string | null | undefined): string | undefined {
  if (!value || !/^\d{4}-\d\d-\d\d(?:T|$)/.test(value)) return undefined;
  const date = new Date(value);
  return Number.isFinite(date.getTime()) ? date.toISOString().slice(0, 10) : undefined;
}

export function buildPublicSitemap(data: PublicSitemapData): string {
  const rows = new Map<string, SitemapRow>();
  function add(path: string, frequency: SitemapRow['frequency'] = 'weekly', priority = '0.6', lastmod?: string) {
    if (!path.startsWith('/') || path.startsWith('//')) return;
    const url = new URL(path, CANONICAL_PUBLIC_ORIGIN);
    if (url.origin !== CANONICAL_PUBLIC_ORIGIN) return;
    rows.set(url.href, { loc: url.href, frequency, priority, ...(lastmod ? { lastmod } : {}) });
  }

  for (const path of PUBLIC_ROUTES) add(path, path === '/' || path === '/news' ? 'daily' : 'weekly', path === '/' ? '1.0' : '0.7');

  // The authenticated source database never enters this feed. Articles come
  // exclusively from the safe, anonymous public-content projection.
  for (const article of data.articles) {
    if (safeId(article.id) && articlePublicSlug(article)) add(articleLink(article), 'weekly', '0.8', validLastMod(article.created_at));
  }

  for (const group of data.groups) {
    if (group.organization_id === 'lefteria_fc_academy' && safeId(group.id)) add(academyGroupLink(group));
  }

  // Publish only stored routes, never assign ordinals from a page-sized subset.
  const matchPaths=new Map<string,number>();
  for (const site of data.sites) {
    if(site.organization_id!=='lefteria_fc'&&site.organization_id!=='lefteria_fc_academy') continue;
    const sections=data.sections.find(row=>row.organization_id===site.organization_id);
    for(const fixture of publishedFixtureDirectory(site.fixtures,sections?.fixtures??[],site.organization_id)){
      const path=fixturePublicLink(fixture);
      if(safeId(fixture.id)&&path) matchPaths.set(path,(matchPaths.get(path)??0)+1);
    }
  }
  for(const [path,count] of matchPaths) if(count===1) add(path);

  for (const section of data.sections) {
    if (section.organization_id !== 'lefteria_fc' && section.organization_id !== 'lefteria_fc_academy') continue;
    // Imported ages are not current authority to index any player.
    if (section.organization_id === 'lefteria_fc') {
      const staffSlugs=section.staff.flatMap(staff => {
        const slug=staff.organization_id === section.organization_id && registeredRosterSlug('staff',staff);
        return slug ? [slug] : [];
      });
      const duplicateSlugs=new Set(staffSlugs.filter((slug,index)=>staffSlugs.indexOf(slug)!==index));
      for (const slug of staffSlugs) if (!duplicateSlugs.has(slug)) add('/staff/'+slug);
    }
    // Other published catalog records are safe public projections, not
    // unrestricted CRM, family, payments or player-development records.
    for (const event of withCatalogSlugs('events',section.events,section.organization_id)) {
      if (event.organization_id === section.organization_id && safeId(event.id))
        add(catalogHref('events', event, event.title));
    }
    for (const partner of withCatalogSlugs('partners',section.partners,section.organization_id)) {
      if (partner.organization_id === section.organization_id && safeId(partner.id))
        add(catalogHref('partners', partner, partner.name));
    }
    for (const sponsor of withCatalogSlugs('sponsors',section.sponsors,section.organization_id)) {
      if (sponsor.organization_id === section.organization_id && safeId(sponsor.id))
        add(catalogHref('sponsors', sponsor, sponsor.name));
    }
    for (const season of withCatalogSlugs('seasons',section.archived_seasons,section.organization_id)) {
      if (season.organization_id === section.organization_id && safeId(season.id))
        add(catalogHref('seasons', season, season.season_name));
    }
  }

  // Only explicitly published, correctly scoped and publicly navigable native
  // pages enter search indexing. Drafts, hidden hero slots and cross-owner
  // legacy menu assignments are never advertised in the sitemap.
  for (const record of data.websitePages ?? []) {
    const org = record.organization_id;
    if ((org !== 'lefteria_fc' && org !== 'lefteria_fc_academy')
      || !isPublishedWebsitePage(record, org)
      || isHomepageEditorialSlug(record.slug)
      || record.page.menu_parent === 'hidden'
      || !websiteMenuParentAllowed(org, record.page.menu_parent)) continue;
    add(websitePagePath(record.slug, org), 'monthly', '0.6', validLastMod(record.published_at));
  }

  const entries = [...rows.values()].sort((a, b) => a.loc.localeCompare(b.loc, 'en'));
  const xml = entries.map(row => '  <url>\n'
    + '    <loc>' + xmlEscape(row.loc) + '</loc>\n'
    + (row.lastmod ? '    <lastmod>' + xmlEscape(row.lastmod) + '</lastmod>\n' : '')
    + '    <changefreq>' + row.frequency + '</changefreq>\n'
    + '    <priority>' + row.priority + '</priority>\n'
    + '  </url>').join('\n');
  return '<?xml version="1.0" encoding="UTF-8"?>\n'
    + '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n'
    + xml + '\n</urlset>\n';
}
