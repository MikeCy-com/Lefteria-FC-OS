import { isCalendarDate, isAvailabilityStatus, type AvailabilityStatus } from './calendar.ts';
import { publicLogoUrl } from './club-branding.ts';

export type TeamKind = 'academy_group' | 'team';
export type ParentTeam = { id:string; kind:TeamKind; name:string; banner_url:string|null };
export type TeamPlayer = { id:string; name:string; number:number; position:string };
export type TeamActivity = { id:string; kind:'training'|'match'; title:string; date:string; end_date:string; start_time:string|null; location:string|null; is_cancelled:boolean };
export type TeamRsvp = { event_id:string; kind:TeamActivity['kind']; player_id:string; status:AvailabilityStatus };
export type ParentTeamDetail = { player_id:string; organization_id:string; team:ParentTeam; today:string; training_schedule:string|null; roster:TeamPlayer[]; staff:{name:string;role:string}[]; activities:TeamActivity[]; today_rsvps:TeamRsvp[] };
export type GuardianOption = { key:string; name:string };

function fields(value:unknown, keys:string):value is Record<string, unknown> {
  return !!value && typeof value==='object' && !Array.isArray(value) && Object.keys(value).sort().join(',')===keys;
}
function text(value:unknown):value is string { return typeof value==='string' && !!value.trim(); }
function nullableText(value:unknown): value is string|null { return value===null || typeof value==='string'; }
export function teamKind(value:unknown):value is TeamKind { return value==='academy_group' || value==='team'; }
function team(value:unknown):value is ParentTeam {
  return fields(value,'banner_url,id,kind,name') && text(value.id) && teamKind(value.kind) && text(value.name) &&
    nullableText(value.banner_url);
}
function unique<T>(rows:T[], key:(row:T)=>string) { return new Set(rows.map(key)).size===rows.length; }
export function readParentTeams(value:unknown, childId:string, owner:string):ParentTeam[]|null {
  if (!fields(value,'organization_id,player_id,teams') || value.organization_id!==owner || value.player_id!==childId ||
      !Array.isArray(value.teams) || !value.teams.every(team) || !unique(value.teams,t=>`${t.kind}:${t.id}`)) return null;
  return value.teams.map(t=>({...t,banner_url:publicLogoUrl(t.banner_url)}));
}
function player(value:unknown):value is TeamPlayer {
  return fields(value,'id,name,number,position') && text(value.id) && text(value.name) &&
    Number.isInteger(value.number) && typeof value.position==='string';
}
function activity(value:unknown):value is TeamActivity {
  return fields(value,'date,end_date,id,is_cancelled,kind,location,start_time,title') && text(value.id) &&
    (value.kind==='match'||value.kind==='training') && text(value.title) && isCalendarDate(value.date) &&
    isCalendarDate(value.end_date) && value.end_date>=value.date && nullableText(value.start_time) &&
    nullableText(value.location) && typeof value.is_cancelled==='boolean';
}
export function readParentTeamDetail(value:unknown, childId:string, owner:string, kind:TeamKind, teamId:string, today:string):ParentTeamDetail|null {
  if (!fields(value,'activities,organization_id,player_id,roster,staff,team,today,today_rsvps,training_schedule') ||
    value.player_id!==childId || value.organization_id!==owner || value.today!==today || !team(value.team) ||
    value.team.kind!==kind || value.team.id!==teamId || !nullableText(value.training_schedule) ||
    !Array.isArray(value.roster) || !value.roster.every(player) || !unique(value.roster,p=>p.id) ||
    !value.roster.some(p=>p.id===childId) || !Array.isArray(value.staff) ||
    !value.staff.every(row=>fields(row,'name,role') && text(row.name) && text(row.role)) ||
    !Array.isArray(value.activities) || !value.activities.every(activity) ||
    !unique(value.activities,a=>`${a.kind}:${a.id}`) || !Array.isArray(value.today_rsvps)) return null;
  const memberIds=new Set(value.roster.map(p=>p.id));
  const todayEvents=new Set(value.activities.filter(a=>!a.is_cancelled && a.date<=today && a.end_date>=today).map(a=>`${a.kind}:${a.id}`));
  if (!value.today_rsvps.every(r=>fields(r,'event_id,kind,player_id,status') && text(r.event_id) &&
    (r.kind==='match'||r.kind==='training') && todayEvents.has(`${r.kind}:${r.event_id}`) &&
    text(r.player_id) && memberIds.has(r.player_id) && isAvailabilityStatus(r.status)) ||
    !unique(value.today_rsvps,r=>JSON.stringify([r.kind,r.event_id,r.player_id]))) return null;
  const detail=value as ParentTeamDetail;
  return {...detail,team:{...detail.team,banner_url:publicLogoUrl(detail.team.banner_url)}};
}
export function readGuardianOptions(value:unknown):GuardianOption[]|null {
  if (!fields(value,'parents') || !Array.isArray(value.parents) ||
      !value.parents.every(p=>fields(p,'key,name') && typeof p.key==='string' && /^[a-f\d]{64}$/i.test(p.key) && text(p.name)) ||
      !unique(value.parents,p=>p.key)) return null;
  return value.parents as GuardianOption[];
}
export function parentTeamHref(childId:string, kind:TeamKind, teamId:string, memberId?:string) {
  const query=new URLSearchParams({tab:'children',player_id:childId,view:'team',kind,team_id:teamId});
  if (memberId) query.set('member_id',memberId);
  return '/app?'+query.toString();
}
const calendarKey = /^[A-Za-z0-9_-]{1,128}$/;
function validTeamKey(id:string|null): id is string {
  return !!id && id.length<=128 && id.trim()===id && !/[\u0000-\u001f\u007f-\u009f]/u.test(id);
}

export function parentTeamActivityHref(childId:string, team:ParentTeam, activity:TeamActivity):string|null {
  if (!calendarKey.test(childId) || !calendarKey.test(activity.id) || !validTeamKey(team.id)) return null;
  const query = new URLSearchParams({
    player_id:childId, date:activity.date, team_kind:team.kind, team_id:team.id
  });
  return '/app/' + activity.kind + '/' + encodeURIComponent(activity.id) + '?' + query.toString();
}

// Team selectors are only a local return destination. The destination checks live membership.
export function parentActivityReturnHref(query:Pick<URLSearchParams,'getAll'>):string|null {
  const [child,...moreChildren]=query.getAll('player_id');
  const [kind,...moreKinds]=query.getAll('team_kind');
  const [id,...moreTeams]=query.getAll('team_id');
  if (!child || !calendarKey.test(child) || !teamKind(kind) || !validTeamKey(id) ||
      moreChildren.length || moreKinds.length || moreTeams.length) return null;
  return parentTeamHref(child,kind,id);
}
const positions:Record<string,string>={goalkeeper:'Τερματοφύλακας',defender:'Αμυντικός',midfielder:'Μέσος',forward:'Επιθετικός'};
export function positionLabel(position:string) { return positions[position.trim().toLowerCase()] ?? (position.trim() || 'Δεν έχει οριστεί'); }
export const teamRsvpLabels={going:'Θα συμμετάσχει',not_going:'Δεν θα συμμετάσχει',maybe:'Ίσως',no_response:'Χωρίς απάντηση'} as const;
export function todayTeamResponses(detail:ParentTeamDetail,event:TeamActivity) {
  const declarations = new Map(detail.today_rsvps.filter(r=>r.event_id===event.id && r.kind===event.kind).map(r=>[r.player_id,r.status]));
  return detail.roster.map(player=>({player,status:declarations.get(player.id) ?? 'no_response' as const}));
}
