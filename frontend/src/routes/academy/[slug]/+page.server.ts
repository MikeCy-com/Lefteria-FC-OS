import { error, redirect } from '@sveltejs/kit';
import { loadPublicSite } from '../../../lib/server/public-content';
import { academyGroupFixtureLists } from '../../../lib/public/fixture-directory';
import { academySeasonRecord } from '../../../lib/public/academy-season-record';
import { requestSections } from '../../../lib/server/public-sections';
import { resolveAcademyGroup, validGroupSlug } from '../../../lib/public/academy-group-urls';
import { groupPagePath,isGroupPage } from '../../../lib/public/group-pages';
import { personPublicLink } from '../../../lib/public/public-urls';

export async function load({ url, params, depends }: { url: URL; depends?: (id:'public:football')=>void; params: { slug: string; section?:string } }) {
  depends?.('public:football');
  const data = await loadPublicSite(url, 'lefteria_fc_academy');
  if (!data.available || !data.site) error(503, 'Το τμήμα της ακαδημίας δεν είναι προσωρινά διαθέσιμο.');
  const slug = params.slug;
  if (!slug || slug.length > 400) error(404, 'Το τμήμα δεν βρέθηκε.');
  const groups = data.site.academy_groups.filter(group => group.organization_id === 'lefteria_fc_academy');
  const group = resolveAcademyGroup(slug, groups);
  if (!group) error(404, 'Το τμήμα δεν βρέθηκε.');
  const section=params.section??'roster';
  if(!isGroupPage(section))error(404,'Η σελίδα δεν βρέθηκε.');
  const canonical = groupPagePath(group,section);
  if (decodeURIComponent(url.pathname) !== decodeURIComponent(canonical)) redirect(validGroupSlug(group.public_slug) ? 301 : 307,canonical);
  // Never serialize unrelated public sections to a group page. The API
  // projection already abbreviates youth identities; filter membership again
  // by this published Academy group before rendering them.
  const { value: sections } = await requestSections('lefteria_fc_academy');
  const groupPlayers = sections?.players.filter(player =>
    player.organization_id === 'lefteria_fc_academy' && player.team_type === 'Academy' &&
    player.academy_group_ids.includes(group.id)) ?? [];
  const groupGallery = sections?.gallery?.filter(photo =>
    photo.organization_id === 'lefteria_fc_academy' && photo.academy_group_id === group.id) ?? [];
  const groupCoaches = (sections?.staff ?? [])
    .filter(coach => coach.organization_id === 'lefteria_fc_academy' && coach.academy_group_ids.includes(group.id))
    .map(coach => ({ name: coach.name, href: personPublicLink('staff', coach) ?? null }));
  const fixtures = academyGroupFixtureLists(data.site.fixtures, sections, group.id);
  const groupFixtures = section === 'matches' ? fixtures.matches : section === 'results' ? fixtures.results : [];
  const clock = new Map(data.site.fixture_clock?.map(row => [row.id, row.kickoff_at]));
  for (const row of sections?.fixtures ?? []) {
    if (row.id && row.organization_id === 'lefteria_fc_academy' && row.academy_group_id === group.id && row.team_type === 'Academy')
      clock.set(row.id, row.kickoff_at ?? null);
  }
  return {
    ...data,
    site: { ...data.site, fixtures: [], news: [],
      fixture_clock: groupFixtures.map(({id}) => ({ id, kickoff_at: clock.get(id) ?? null })) },
    group, section, canonicalPath: canonical,
    groupSeasonRecord: section === 'statistics' ? academySeasonRecord(sections, group.id) : null,
    groupCounts: {
      roster: sections ? groupPlayers.length : null,
      matches: fixtures.complete ? fixtures.matches.length : null,
      results: fixtures.complete ? fixtures.results.length : null,
      gallery: sections ? groupGallery.length : null
    },
    groupFixtures,
    groupFixturesComplete: fixtures.complete,
    groupPlayers: ['roster', 'statistics'].includes(section) ? groupPlayers : [],
    groupGallery: section === 'gallery' ? groupGallery : [],
    groupCoaches,
    groupSectionsAvailable: sections !== null
  };
}
