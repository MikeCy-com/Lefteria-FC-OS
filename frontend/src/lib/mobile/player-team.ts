import { isCalendarDate } from './calendar.ts';
import { publicLogoUrl } from './club-branding.ts';

export type PlayerTeamKind = 'academy_group' | 'team';
export type PlayerTeam = {
  id:string; kind:PlayerTeamKind; name:string; banner_url:string|null;
};
export type PlayerTeamRosterEntry = { id:string; name:string; number:number; position:string };
export type PlayerTeamActivity = {
  id:string; kind:'training'|'match'; title:string; date:string; end_date:string;
  start_time:string|null; location:string|null; is_cancelled:boolean;
};
export type PlayerTeamDirectory = {
  identity_id:string; player_id:string;
  organization_id:'lefteria_fc'|'lefteria_fc_academy'; teams:PlayerTeam[];
};
export type PlayerTeamDetail = Omit<PlayerTeamDirectory,'teams'> & {
  team:PlayerTeam; today:string; training_schedule:string|null;
  roster:PlayerTeamRosterEntry[]; staff:{name:string;role:string}[];
  activities:PlayerTeamActivity[];
};
export type PlayerTeamSession = {
  isCurrent:()=>boolean;
  teams:(signal:AbortSignal)=>Promise<PlayerTeamDirectory|null>;
  detail:(kind:PlayerTeamKind,teamId:string,signal:AbortSignal)=>Promise<PlayerTeamDetail|null>;
};

function fields(value:unknown,keys:string):value is Record<string,unknown> {
  return !!value && typeof value==='object' && !Array.isArray(value) &&
    Object.keys(value).sort().join(',')===keys;
}
function text(value:unknown):value is string {
  return typeof value==='string' && !!value.trim();
}
function key(value:unknown):value is string {
  return text(value) && value.length<=128 && value===value.trim() &&
    !/[\u0000-\u001f\u007f-\u009f]/u.test(value);
}
function nullableText(value:unknown):value is string|null {
  return value===null || typeof value==='string';
}
export function playerTeamKind(value:unknown):value is PlayerTeamKind {
  return value==='academy_group' || value==='team';
}
function team(value:unknown):value is PlayerTeam {
  return fields(value,'banner_url,id,kind,name') && key(value.id) &&
    playerTeamKind(value.kind) && text(value.name) && nullableText(value.banner_url);
}
function unique<T>(rows:T[],identify:(row:T)=>string):boolean {
  return new Set(rows.map(identify)).size===rows.length;
}
function belongsToOrganization(team:PlayerTeam,organization:string):boolean {
  return team.kind===(organization==='lefteria_fc'?'team':'academy_group');
}

/** The current session supplies identityId; URL selectors never supply an owner. */
export function readPlayerTeams(value:unknown,identityId:string):PlayerTeamDirectory|null {
  if (!fields(value,'identity_id,organization_id,player_id,teams') ||
    !key(identityId) || value.identity_id!==identityId || !key(value.player_id) ||
    (value.organization_id!=='lefteria_fc' && value.organization_id!=='lefteria_fc_academy') ||
    !Array.isArray(value.teams) || !value.teams.every(team) ||
    !unique(value.teams,t=>t.kind+':'+t.id) ||
    !value.teams.every(t=>belongsToOrganization(t,value.organization_id as string))) return null;
  const directory=value as PlayerTeamDirectory;
  return {...directory,teams:directory.teams.map(t=>({...t,banner_url:publicLogoUrl(t.banner_url)}))};
}

function rosterEntry(value:unknown):value is PlayerTeamRosterEntry {
  return fields(value,'id,name,number,position') && key(value.id) && text(value.name) &&
    Number.isSafeInteger(value.number) && typeof value.position==='string';
}
function activity(value:unknown):value is PlayerTeamActivity {
  return fields(value,'date,end_date,id,is_cancelled,kind,location,start_time,title') &&
    key(value.id) && (value.kind==='training'||value.kind==='match') && text(value.title) &&
    isCalendarDate(value.date) && isCalendarDate(value.end_date) && value.end_date>=value.date &&
    nullableText(value.start_time) && nullableText(value.location) && typeof value.is_cancelled==='boolean';
}

/** Reject extra private fields and bind a detail to the verified membership list. */
export function readPlayerTeamDetail(value:unknown,directory:PlayerTeamDirectory,
  kind:PlayerTeamKind,teamId:string,today:string):PlayerTeamDetail|null {
  if (!isCalendarDate(today) || !directory.teams.some(t=>t.kind===kind && t.id===teamId) ||
    !fields(value,'activities,identity_id,organization_id,player_id,roster,staff,team,today,training_schedule') ||
    value.identity_id!==directory.identity_id || value.player_id!==directory.player_id ||
    value.organization_id!==directory.organization_id || value.today!==today ||
    !team(value.team) || value.team.kind!==kind || value.team.id!==teamId ||
    !belongsToOrganization(value.team,directory.organization_id) || !nullableText(value.training_schedule) ||
    !Array.isArray(value.roster) || !value.roster.every(rosterEntry) ||
    !unique(value.roster,p=>p.id) || !value.roster.some(p=>p.id===directory.player_id) ||
    !Array.isArray(value.staff) || !value.staff.every(p=>fields(p,'name,role') && text(p.name) && text(p.role)) ||
    !Array.isArray(value.activities) || !value.activities.every(activity) ||
    !unique(value.activities,a=>a.kind+':'+a.id)) return null;
  const detail=value as PlayerTeamDetail;
  return {...detail,team:{...detail.team,banner_url:publicLogoUrl(detail.team.banner_url)}};
}

export function playerTeamHref(kind?:PlayerTeamKind,teamId?:string):string {
  const query=new URLSearchParams({tab:'team'});
  if (kind && teamId) {query.set('kind',kind);query.set('team_id',teamId);}
  return '/app?'+query.toString();
}
export function playerTeamCommunicationHref(
  destination:'group'|'announcements'|'private',directory:PlayerTeamDirectory,team:PlayerTeam
):string|null {
  if (!directory.teams.some(t=>t.kind===team.kind && t.id===team.id)) return null;
  if (destination==='private') return '/app?tab=chat&chat_mode=private';
  const query=new URLSearchParams({
    tab:destination==='group'?'chat':'announcements',
    organization_id:directory.organization_id,group:team.id
  });
  if (destination==='group') {query.set('chat_mode','groups');query.set('channel','players');}
  return '/app?'+query.toString();
}
export function playerTeamActivityHref(team:PlayerTeam,activity:PlayerTeamActivity):string|null {
  if (!/^[A-Za-z0-9_-]{1,128}$/.test(activity.id) || !key(team.id) ||
    !playerTeamKind(team.kind) || !isCalendarDate(activity.date) ||
    (activity.kind!=='training' && activity.kind!=='match')) return null;
  const query=new URLSearchParams({date:activity.date,team_kind:team.kind,team_id:team.id});
  return '/app/'+activity.kind+'/'+encodeURIComponent(activity.id)+'?'+query.toString();
}
export function playerActivityReturnHref(query:Pick<URLSearchParams,'getAll'>):string|null {
  const [kind,...moreKinds]=query.getAll('team_kind');
  const [id,...moreIds]=query.getAll('team_id');
  if (query.getAll('player_id').length || moreKinds.length || moreIds.length ||
    !playerTeamKind(kind) || !key(id)) return null;
  return playerTeamHref(kind,id);
}
export { positionLabel } from '../player-position.ts';
