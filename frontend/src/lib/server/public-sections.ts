import { error } from '@sveltejs/kit';
import { loadPublicSite, publicApi } from './public-content';
import { defaultPublicClubTeam, publishedClubTeams, requestedClubTeam } from '../public/team-scope';
import {clubRouteSegment,hasRegisteredRoute,personBySlug,withFixtureRoutes,withRosterRoutes} from '../public/public-urls';
import {publishedSectionFixtures} from '../public/fixture-directory';
import type { PublicOrganization } from '../public/types';
import type { PublicSections, PublicSectionPageData, TeamPageData, TeamTab, PlayerPageData, StaffPageData } from '../public/sections-types';

export async function requestSections(organization: PublicOrganization): Promise<{ value: PublicSections | null; status: number }> {
  try {
    const result = await publicApi().GET('/api/public/sections', { params: { query: { organization_id: organization } } });
    if (result.response.status !== 200 || result.data?.organization_id !== organization) return { value: null, status: 503 };
    const data=result.data;
    return {value:{...data,fixtures:withFixtureRoutes(publishedSectionFixtures(data.fixtures??[],organization)),
      players:withRosterRoutes('player',(data.players??[]).filter(row=>row.organization_id===organization)),
      staff:withRosterRoutes('staff',(data.staff??[]).filter(row=>row.organization_id===organization))},status:200};
  } catch { return { value: null, status: 503 }; }
}

export async function loadSectionPage(url: URL, organization: PublicOrganization = 'lefteria_fc'): Promise<PublicSectionPageData> {
  const [site, sections] = await Promise.all([loadPublicSite(url, organization), requestSections(organization)]);
  return { ...site, sections: sections.value, sectionsAvailable: sections.status === 200 && sections.value !== null };
}

const tabs: readonly TeamTab[] = ['overview', 'roster', 'staff', 'schedule', 'results', 'gallery', 'venues', 'statistics', 'standings'];
export async function loadTeamPage(url: URL): Promise<TeamPageData> {
  const requested = url.pathname==='/team/standings'?'standings':url.searchParams.get('tab');
  const tab = tabs.find(item => item === requested) ?? 'overview';
  const data = await loadSectionPage(url, 'lefteria_fc');
  if (['roster', 'staff', 'gallery', 'venues', 'statistics', 'standings'].includes(tab) && !data.sectionsAvailable)
    error(503, 'Το περιεχόμενο της ομάδας δεν είναι προσωρινά διαθέσιμο.');
  const hasSelection=url.searchParams.has('team')||url.searchParams.has('team_id');
  // A team selector is a published club ID, never a free-form client scope.
  // Default to the actual first-team entry; other club teams require an
  // explicit selection and all downstream data must follow the chosen ID.
  const teams = publishedClubTeams(data.site?.teams);
  const requestedTeam=requestedClubTeam(url,teams);
  if (hasSelection && !requestedTeam)
    error(404, 'Η ομάδα δεν βρέθηκε.');
  const firstTeam = defaultPublicClubTeam(teams);
  return { ...data, tab, selectedTeamId: requestedTeam?.id ?? firstTeam?.id ?? null };
}

export function requirePublicId<T extends { id: string }>(rows: readonly T[], value: string): T {
  if (!value || value.length > 400) error(404, 'Η σελίδα δεν βρέθηκε.');
  const exact = rows.find(row => row.id === value);
  const separator = value.indexOf('--');
  const found = exact ?? (separator > 0 ? rows.find(row => row.id === value.slice(separator + 2)) : undefined);
  if (!found) error(404, 'Η σελίδα δεν βρέθηκε.');
  return found;
}

// Original PlayerProfilePage serves First Team and Academy players; Academy names arrive abbreviated from the API.
async function findPlayer(url: URL, id: string) {
  let missingProjection = false;
  const separator = id.indexOf('--');
  let exactMatch: { data: PublicSectionPageData; player: PlayerPageData['player'] } | undefined;
  const slugMatches: { data: PublicSectionPageData; player: PlayerPageData['player'] }[] = [];
  // First Team takes precedence for a shared legacy ID. An unavailable
  // First Team projection must not block an otherwise published Academy
  // player, but an unresolved ID cannot be called 404 if either source failed.
  for (const [organization, type] of [['lefteria_fc', 'First Team'], ['lefteria_fc_academy', 'Academy']] as const) {
    const data = await loadSectionPage(url, organization);
    if (!data.sectionsAvailable) {
      missingProjection = true;
      continue;
    }
    // Club players can belong to First, Women's, Selected or another published
    // team. Academy players remain separate and their names are abbreviated
    // in the Academy public projection. Never exclude a Club player merely
    // because their team_type is not the historical 'First Team' label.
    const rows = data.sections!.players.filter(row =>
      row.organization_id === organization && (organization === 'lefteria_fc' || row.team_type === type));
    const registered = rows.find(row=>hasRegisteredRoute(row,id));
    if(registered) return {data,player:registered};
    // Raw legacy IDs may themselves contain '--'. Search both organizations
    // for the exact ID before allowing a title-slug suffix to match another player.
    const exact = rows.find(row => row.id === id);
    if (exact && !exactMatch) exactMatch={data,player:exact};
    const suffix = separator > 0 ? rows.find(row => row.id === id.slice(separator + 2)) : undefined;
    const matched=suffix??personBySlug(rows,id);
    if (matched) slugMatches.push({data,player:matched});
  }
  if (exactMatch) return exactMatch;
  if (slugMatches.length) return slugMatches[0];
  if (missingProjection) error(503, 'Το προφίλ δεν είναι προσωρινά διαθέσιμο.');
  error(404, 'Η σελίδα δεν βρέθηκε.');
}

export async function loadPlayerPage(url: URL, id: string): Promise<PlayerPageData> {
  if (!id || id.length > 400) error(404, 'Η σελίδα δεν βρέθηκε.');
  const { data, player } = await findPlayer(url, id);
  const sections = data.sections!;
  const gallery = sections.gallery.filter(image => image.organization_id === player.organization_id && image.player_id === player.id);
  const season = sections.seasons.find(item => item.organization_id === player.organization_id && item.is_current && !item.is_archived)?.name ?? null;
  // Accept a team return context only for a player assigned to exactly that
  // published team. A forged query can never redirect a player to an
  // unrelated Club roster or turn Academy identity into a Club link.
  const teams=publishedClubTeams(data.site?.teams);
  const requested=url.searchParams.has('team')||url.searchParams.has('team_id')
    ?requestedClubTeam(url,teams):teams.find(team=>team.id===player.team_id);
  const team=player.organization_id==='lefteria_fc'&&requested?.id===player.team_id?requested:undefined;
  const returnTeamId=team?.id??null;
  const returnTeamSlug=team?clubRouteSegment('team',team):null;
  return { site: data.site, available: data.available, organization: data.organization,
    branding: data.branding, navigationGroups: data.navigationGroups, player, gallery, season, returnTeamId, returnTeamSlug };
}

export async function loadStaffPage(url: URL, id: string): Promise<StaffPageData> {
  const data = await loadSectionPage(url, 'lefteria_fc');
  if (!data.sectionsAvailable) error(503, 'Το προφίλ δεν είναι προσωρινά διαθέσιμο.');
  // A coach can be explicitly assigned to both organizations. The public
  // organization projection, rather than their primary team_type, owns scope.
  const published=data.sections!.staff.filter(row=>row.organization_id==='lefteria_fc');
  const staff=personBySlug(published,id)??requirePublicId(published,id);
  // Navigation context only: never accept an unrelated team_id as a return
  // destination. The staff member must be assigned to that published Club team.
  const requested=requestedClubTeam(url,publishedClubTeams(data.site?.teams));
  const team=requested&&staff.team_ids.includes(requested.id)?requested:undefined;
  const returnTeamId=team?.id??null;
  const returnTeamSlug=team?clubRouteSegment('team',team):null;
  return { site: data.site, available: data.available, organization: data.organization,
    branding: data.branding, navigationGroups: data.navigationGroups, staff, returnTeamId, returnTeamSlug };
}
