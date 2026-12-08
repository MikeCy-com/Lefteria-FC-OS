import { error, redirect } from '@sveltejs/kit';
import { loadPublicSite } from '../../../lib/server/public-content';
import { academySeasonRecord } from '../../../lib/public/academy-season-record';
import { requestSections } from '../../../lib/server/public-sections';
import { resolveAcademyGroup, validGroupSlug } from '../../../lib/public/academy-group-urls';
import { groupPagePath,isGroupPage } from '../../../lib/public/group-pages';

export async function load({ url, params }: { url: URL; params: { slug: string; section?:string } }) {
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
  const needsSections=['roster','statistics','gallery'].includes(section);
  const sections = needsSections ? await requestSections('lefteria_fc_academy') : null;
  const groupPlayers = sections?.value?.players.filter(player =>
    player.organization_id === 'lefteria_fc_academy' && player.team_type === 'Academy' &&
    player.academy_group_ids.includes(group.id)) ?? [];
  const groupGallery = sections?.value?.gallery.filter(photo =>
    photo.organization_id === 'lefteria_fc_academy' && photo.academy_group_id === group.id) ?? [];
  const groupCoaches = sections?.value?.staff.filter(coach =>
    coach.organization_id === 'lefteria_fc_academy' && coach.academy_group_ids.includes(group.id)) ?? [];
  const groupFixtures = data.site.fixtures
    .filter(fixture => fixture.organization_id === 'lefteria_fc_academy' && fixture.academy_group_id === group.id)
    .sort((left, right) => left.match_date.localeCompare(right.match_date) || (left.match_time ?? '').localeCompare(right.match_time ?? '') || left.id.localeCompare(right.id));
  const completedCount = groupFixtures.filter(fixture => fixture.status === 'Completed').length;
  return {
    ...data, group, section, canonicalPath: canonical,
    groupSeasonRecord: section === 'statistics' ? academySeasonRecord(sections?.value ?? null, group.id) : null,
    groupCounts: {
      roster: sections?.value ? groupPlayers.length : null,
      matches: groupFixtures.length - completedCount,
      results: completedCount,
      gallery: sections?.value ? groupGallery.length : null
    },
    groupFixtures: ['matches', 'results'].includes(section) ? groupFixtures : [],
    groupPlayers: ['roster', 'statistics'].includes(section) ? groupPlayers : [],
    groupGallery: section === 'gallery' ? groupGallery : [],
    groupCoaches: section === 'roster' ? groupCoaches : [],
    groupSectionsAvailable: sections?.status === 200
  };
}
