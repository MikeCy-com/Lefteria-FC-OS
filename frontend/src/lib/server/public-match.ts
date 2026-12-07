import { error } from '@sveltejs/kit';
import { loadPublicSite } from './public-content';
import { requestSections } from './public-sections';
import { hasRegisteredRoute, resolveFixture } from '../public/public-urls';
import {publishedFixtureDirectory} from '../public/fixture-directory';
import type { PublicFixture, PublicPageData } from '../public/types';

export type PublicMatchData = PublicPageData & { fixture: PublicFixture; kickoffAt: string | null };

export async function loadPublicMatch(url: URL, id: string): Promise<PublicMatchData> {
  if (!id || id.length > 400 || /[\u0000-\u001f\u007f]/.test(id)) error(404, 'Ο αγώνας δεν βρέθηκε.');
  // The original URL has no organization segment. Resolve only the two explicit
  // public projections; caller cookies and organization selectors never choose it.
  const scopes = await Promise.all([
    loadPublicSite(url, 'lefteria_fc'), loadPublicSite(url, 'lefteria_fc_academy')
  ]);
  const directories = await Promise.all(scopes.map(async scope => {
    const siteRows = scope.site?.fixtures ?? [];
    const listed = resolveFixture(siteRows,id);
    if (!scope.available || listed && siteRows.length<50)
      return {scope,fixture:listed,kickoffAt:null,incomplete:!scope.available};
    // The homepage projection is capped at 50. The signed section contains all
    // published fixtures, including older results linked from team schedules.
    const sections = await requestSections(scope.organization);
    const rows = publishedFixtureDirectory(siteRows,sections.value?.fixtures??[],scope.organization);
    const fixture = resolveFixture(rows,id);
    const kickoffAt = sections.value?.fixtures.find(row=>row.id===fixture?.id)?.kickoff_at ?? null;
    return {scope,fixture,kickoffAt,incomplete:sections.status!==200 && siteRows.length>=50};
  }));
  const found = directories.flatMap(({scope,fixture,kickoffAt})=>fixture?[{scope,fixture,kickoffAt}]:[]);
  // A raw legacy identifier can itself contain the old "--" delimiter.
  const registered = found.filter(match=>hasRegisteredRoute(match.fixture,id));
  const exact = found.filter(match=>match.fixture.id===id);
  const matches = registered.length ? registered : exact.length ? exact : found;
  if (matches.length > 1) error(503, 'Ο αγώνας δεν είναι προσωρινά διαθέσιμος.');
  const match = matches[0];
  if (!match) {
    if (directories.some(scope => scope.incomplete)) error(503, 'Ο αγώνας δεν είναι προσωρινά διαθέσιμος.');
    error(404, 'Ο αγώνας δεν βρέθηκε.');
  }
  return { ...match.scope, fixture: match.fixture,
    kickoffAt: match.kickoffAt ?? match.scope.site?.fixture_clock?.find(row => row.id === match.fixture.id)?.kickoff_at ?? null };
}
