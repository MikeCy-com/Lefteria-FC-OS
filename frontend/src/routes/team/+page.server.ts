import { fixtureHistoryHref, readFixtureQuery } from '../../lib/public/fixture-history';
import {redirect} from '@sveltejs/kit';
import {clubRouteSegment,registeredRosterSlug} from '../../lib/public/public-urls';
import {publishedClubTeams} from '../../lib/public/team-scope';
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

export async function load({ url, parent, depends }: {
  url: URL; parent?: () => Promise<{ websitePages: import('../../lib/public/website-pages').WebsiteNavigationData }>;
  depends?: (id: 'public:football') => void
}) {
  depends?.('public:football');
  const [team, pages] = await Promise.all([
    loadTeamPage(url),
    parent ? parent().then(layout => layout.websitePages.lefteria_fc) : readWebsitePages('lefteria_fc')
  ]);
  if(url.searchParams.has('team_id')||url.searchParams.has('team')){
    const selected=publishedClubTeams(team.site?.teams).find(row=>row.id===team.selectedTeamId);
    if(selected){
      const slug=clubRouteSegment('team',selected);
      if(slug && (url.searchParams.has('team_id')||url.searchParams.get('team')!==slug)){
        const query=new URLSearchParams();
        if(url.pathname!=='/team/standings'&&team.tab!=='overview')query.set('tab',team.tab);
        query.set('team',slug);
        let path = url.pathname + '?' + query;
        if (team.tab === 'schedule' || team.tab === 'results') {
          const {filters, page} = readFixtureQuery(url.searchParams);
          path = fixtureHistoryHref(path, filters, page);
        }
        redirect(registeredRosterSlug('team',selected)?301:307,path);
      }
    }
  }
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
