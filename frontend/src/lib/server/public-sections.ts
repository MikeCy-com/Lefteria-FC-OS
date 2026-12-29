import { clubFixtureDirectory, teamFixtureProjection } from '../public/fixture-directory';
import { error } from '@sveltejs/kit';
import * as privateEnv from '$app/env/private';
import { loadPublicSite, publicApi } from './public-content';
import { defaultPublicClubTeam, publishedClubTeams, requestedClubTeam } from '../public/team-scope';
import {academyGroupSegment,resolveAcademyGroup} from '../public/academy-group-urls';
import {clubRouteSegment,personPublicLink,rosterIdentity} from '../public/public-urls';
import type { PublicOrganization } from '../public/types';
import { readAcademySportingProfile, type AcademySportingProfile } from '../public/academy-sporting-profile';
import type { PublicSections, PublicSectionPageData, TeamPageData, TeamTab, PlayerPageData, StaffPageData } from '../public/sections-types';

export async function requestSections(organization: PublicOrganization): Promise<{ value: PublicSections | null; status: number }> {
  try {
    const result = await publicApi().GET('/api/public/sections', { params: { query: { organization_id: organization } } });
    if (result.response.status !== 200 || result.data?.organization_id !== organization) return { value: null, status: 503 };
    const data=result.data;
    return {value:{...data,players:(data.players??[]).filter(row=>row.organization_id===organization),
      staff:(data.staff??[]).filter(row=>row.organization_id===organization)},status:200};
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
  const selectedTeamId = requestedTeam?.id ?? firstTeam?.id ?? null;
  const history = data.site && (tab === 'overview' || tab === 'schedule' || tab === 'results')
    ? teamFixtureProjection(clubFixtureDirectory(data.site, data.sections, selectedTeamId, teams.length),
        tab, url.searchParams) : {};
  // The archive section contains nested fixture copies. Only the standalone
  // archive route consumes it, never serialize it alongside a team page.
  const sections = data.sections && { ...data.sections, fixtures: [], archived_seasons: [] };
  return { ...data, sections, ...history, tab, selectedTeamId };
}

// A player path is shared by the two organizations. An incomplete projection
// cannot establish uniqueness, so never select a legacy ID from just one side.
async function findPlayer(url: URL, id: string) {
  const sources = await Promise.all([loadSectionPage(url, 'lefteria_fc'), loadSectionPage(url, 'lefteria_fc_academy')]);
  if (sources.some(source => !source.sectionsAvailable)) error(503, 'Το προφίλ δεν είναι προσωρινά διαθέσιμο.');
  const rows = sources.flatMap(source => source.sections!.players.filter(player =>
    player.organization_id === source.sections!.organization_id &&
    (player.organization_id === 'lefteria_fc' || player.team_type === 'Academy')));
  const player = rosterIdentity('player', rows, id);
  const data = player && sources.find(source => source.sections!.organization_id === player.organization_id);
  if (!player || !data) error(404, 'Η σελίδα δεν βρέθηκε.');
  return { data, player };
}

const SPORTING_PROFILE_TIMEOUT_MS = 250;

async function requestAcademySportingProfile(playerId: string): Promise<AcademySportingProfile | null> {
  try {
    const reply = await publicApi(SPORTING_PROFILE_TIMEOUT_MS).GET('/api/public/academy/player-statistics', {
      params: { query: { player_id: playerId } }, redirect: 'error'
    });
    if (reply.response.status !== 200 || reply.response.redirected) return null;
    return readAcademySportingProfile(reply.data, playerId);
  } catch { return null; }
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
  const returnTeamSlug=team?(clubRouteSegment('team',team)??null):null;
  // Only siblings from the same unambiguous, published roster can appear in the pager.
  const groups=(data.site?.academy_groups??[]).filter(row=>row.organization_id==='lefteria_fc_academy');
  const assignments=player.organization_id==='lefteria_fc_academy'
    ?groups.filter(row=>player.academy_group_ids.includes(row.id)):[];
  const selection=url.searchParams.getAll('group');
  const candidate=selection.length===1?resolveAcademyGroup(selection[0],groups):undefined;
  const group=candidate&&assignments.includes(candidate)?candidate:assignments.length===1?assignments[0]:undefined;
  const source=team??group;
  const roster=source?sections.players.filter(row=>row.organization_id===player.organization_id&&
    (group?row.team_type==='Academy'&&row.academy_group_ids.includes(group.id):row.team_id===team?.id)&&
    !!personPublicLink('player',row)):[];
  const index=roster.findIndex(row=>row.id===player.id);
  const suffix=group?'?group='+encodeURIComponent(academyGroupSegment(group)):returnTeamSlug?'?team='+encodeURIComponent(returnTeamSlug):'';
  const neighbours=index<0?[]:(['previous','next'] as const).flatMap(direction=>{
    const row=roster[index+(direction==='previous'?-1:1)];
    const href=row&&personPublicLink('player',row);
    return href&&row.id!==player.id?[{direction,name:row.name,image:row.image_url,href:href+suffix}]:[];
  });
  const rosterContext=source?{groupId:group?.id??null,name:source.name,banner:source.banner_url??null,neighbours}:undefined;
  return { site: data.site, available: data.available, organization: data.organization,
    branding: data.branding, navigationGroups: data.navigationGroups, rosterContext, player, sportingProfile: null, gallery, season, returnTeamId, returnTeamSlug };
}

// Invoke only after the actual route has accepted the canonical player path.
// This optional enrichment is default-off, independently release-gated, and
// cannot hold up an otherwise valid published profile for the normal API budget.
export async function enrichPlayerSportingProfile(data: PlayerPageData): Promise<PlayerPageData> {
  const player = data.player;
  if (privateEnv.ACADEMY_PUBLIC_SPORTING_PROFILE_ENABLED !== true
      || player.organization_id !== 'lefteria_fc_academy' || player.team_type !== 'Academy')
    return { ...data, sportingProfile: null };
  return { ...data, sportingProfile: await requestAcademySportingProfile(player.id) };
}

export async function loadStaffPage(url: URL, id: string): Promise<StaffPageData> {
  const data = await loadSectionPage(url, 'lefteria_fc');
  if (!data.sectionsAvailable) error(503, 'Το προφίλ δεν είναι προσωρινά διαθέσιμο.');
  // A coach can be explicitly assigned to both organizations. The public
  // organization projection, rather than their primary team_type, owns scope.
  const published=data.sections!.staff.filter(row=>row.organization_id==='lefteria_fc');
  const staff=rosterIdentity('staff',published,id);
  if (!staff) error(404, 'Η σελίδα δεν βρέθηκε.');
  // Navigation context only: never accept an unrelated team_id as a return
  // destination. The staff member must be assigned to that published Club team.
  const requested=requestedClubTeam(url,publishedClubTeams(data.site?.teams));
  const team=requested&&staff.team_ids.includes(requested.id)?requested:undefined;
  const returnTeamId=team?.id??null;
  const returnTeamSlug=team?(clubRouteSegment('team',team)??null):null;
  return { site: data.site, available: data.available, organization: data.organization,
    branding: data.branding, navigationGroups: data.navigationGroups, staff, returnTeamId, returnTeamSlug };
}
