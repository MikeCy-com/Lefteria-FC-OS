import { loadTeamPage } from '../../lib/server/public-sections';
import { readWebsitePages } from '../../lib/server/website-pages';
import { nativeEditorialBlocks, nativeEditorialPageLayout } from '../../lib/public/native-editorial-regions';
import { defaultNativeSectionLayout, resolveNativeSectionLayout, type NativeEditorialRegion } from '../../lib/public/website-pages';
import type { TeamTab } from '../../lib/public/sections-types';

const regions={
  overview:'canonical-team-overview-sections',
  roster:'canonical-team-roster-sections',
  staff:'canonical-team-staff-sections',
  schedule:'canonical-team-schedule-sections',
  results:'canonical-team-results-sections',
  statistics:'canonical-team-statistics-sections',
  gallery:'canonical-team-gallery-sections',
  venues:'canonical-team-venues-sections',
  standings:'canonical-team-standings-sections'
} as const satisfies Record<TeamTab, NativeEditorialRegion>;

export async function load({ url }: { url: URL }) {
  const [team, pages] = await Promise.all([
    loadTeamPage(url),
    readWebsitePages('lefteria_fc')
  ]);
  const region = regions[team.tab];
  const nativeSections = resolveNativeSectionLayout(region,pages.find(item=>item.slug===region)?.page.native_sections)
    ?? defaultNativeSectionLayout(region);
  return {
    ...team,
    nativeSectionOrder:nativeSections?.placements.filter(item=>item.enabled).map(item=>item.id) ?? ['editorial','team-content','sponsors'],
    editorialBlocks: nativeEditorialBlocks(pages, 'lefteria_fc', region),
    editorialLayout: nativeEditorialPageLayout(pages, 'lefteria_fc', region)
  };
}
