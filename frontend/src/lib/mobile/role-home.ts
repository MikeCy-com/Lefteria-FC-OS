import {BOTH_ORGANIZATIONS,homeOwner} from './management-scope.ts';
import {calendarItemKey,isCalendarKind,type MobileCalendar,type MobileCalendarItem} from './calendar.ts';
import type {MobileRole} from './navigation.ts';

/**
 * Source of truth: only the authorized calendar response. No demo fixtures,
 * cached cross-role content, inferred membership or fabricated counts.
 */
/**
 * Matches the authenticated calendar service contract:
 * player => exactly one self-linked player and that player's organization;
 * coach => no selected player, organization null, scoped event organizations;
 * management => explicit selected organization and no player selection.
 * An unlinked player may receive a genuinely empty calendar.
 */
export function isTrustedRoleHomeContext(
  calendar:MobileCalendar|null,
  role:Extract<MobileRole,'player'|'coach'|'management'>,
  identityId:string,organizationId:string|null,today:string
):calendar is MobileCalendar {
  if(!calendar||!identityId||calendar.identity_id!==identityId||
    calendar.role!==role||calendar.month!==today.slice(0,7)||
    !Array.isArray(calendar.items)||!Array.isArray(calendar.players))return false;
  if(role==='player'){
    if(calendar.players.length===0)
      return calendar.selected_player_id===null&&calendar.organization_id===null&&calendar.items.length===0;
    const selected=calendar.players[0];
    return calendar.players.length===1&&!!selected&&
      calendar.selected_player_id===selected.id&&
      calendar.organization_id===selected.organization_id;
  }
  return calendar.selected_player_id===null&&calendar.players.length===0&&
    (role==='coach'?calendar.organization_id===null:
      organizationId===BOTH_ORGANIZATIONS ? calendar.organization_id===null : !!organizationId&&calendar.organization_id===organizationId);
}

function trustedRoleHomeItems(
  calendar:MobileCalendar|null,
  role:Extract<MobileRole,'player'|'coach'|'management'>,
  identityId:string,
  organizationId:string|null,
  today:string
):MobileCalendarItem[] {
  if(!isTrustedRoleHomeContext(calendar,role,identityId,organizationId,today))return [];
  const missingTime=role==='management' ? '24:00' : '';
  return calendar.items.filter(item=>
    (role==='coach'
      ? (item.organization_id==='lefteria_fc'||item.organization_id==='lefteria_fc_academy')
      :role==='management' ? homeOwner(organizationId,item.organization_id) : item.organization_id===calendar.organization_id)&&
    item.end_date>=today&&!item.is_cancelled&&
    (item.date.slice(0,7)===calendar.month || role==='management' && item.date<today))
    .toSorted((a,b)=>a.date.localeCompare(b.date)||
      (a.start_time || missingTime).localeCompare(b.start_time || missingTime)||
      a.id.localeCompare(b.id));
}

export function trustedRoleHomeEvents(
  calendar:MobileCalendar|null,
  role:Extract<MobileRole,'player'|'coach'|'management'>,
  identityId:string,organizationId:string|null,today:string,limit=4
):MobileCalendarItem[] {
  return trustedRoleHomeItems(calendar,role,identityId,organizationId,today)
    .slice(0,Math.max(0,Math.min(limit,10)));
}

/** The caller supplies the complete calendar loaded by Home, never a detail view. */
export function managementMonthReport(
  calendar:MobileCalendar|null, identityId:string, organizationId:string|null, today:string
) {
  if (!isTrustedRoleHomeContext(calendar,'management',identityId,organizationId,today) ||
      calendar.next_offset !== null) return null;
  const totals = {
    training: {past:0, currentAndUpcoming:0, cancelled:0},
    match: {past:0, currentAndUpcoming:0, cancelled:0},
    event: {past:0, currentAndUpcoming:0, cancelled:0}
  };
  const seen = new Set<string>();
  for (const item of calendar.items) {
    const key = item.organization_id+'/'+calendarItemKey(item);
    if (!homeOwner(organizationId,item.organization_id) || !isCalendarKind(item.kind) ||
        item.date.slice(0,7) > calendar.month || item.end_date.slice(0,7) < calendar.month ||
        seen.has(key)) return null;
    seen.add(key);
    const counts = totals[item.kind];
    if (item.is_cancelled) counts.cancelled++;
    else if (item.end_date < today) counts.past++;
    else counts.currentAndUpcoming++;
  }
  return totals;
}

export function trustedNextRoleMatch(
  calendar:MobileCalendar|null,
  role:Extract<MobileRole,'player'|'coach'|'management'>,
  identityId:string,organizationId:string|null,today:string
):MobileCalendarItem|null {
  return trustedRoleHomeItems(calendar,role,identityId,organizationId,today)
    .find(item=>item.kind==='match')??null;
}

/** Cancelled upcoming events remain visible as alerts without re-enabling
 * attendance/RSVP. Never infer coach, management or player access locally:
 * the exact current role + identity + owner calendar must match. */
export function trustedRoleHomeCancelledEvents(
  calendar:MobileCalendar|null,
  role:Extract<MobileRole,'player'|'coach'|'management'>,
  identityId:string,organizationId:string|null,today:string,limit=3
):MobileCalendarItem[] {
  if(!isTrustedRoleHomeContext(calendar,role,identityId,organizationId,today))return [];
  return calendar.items.filter(item=>
    (role==='coach'
      ? (item.organization_id==='lefteria_fc'||item.organization_id==='lefteria_fc_academy')
      :role==='management' ? homeOwner(organizationId,item.organization_id) : item.organization_id===calendar.organization_id)&&
    item.end_date>=today&&item.is_cancelled===true&&
    (item.date.slice(0,7)===calendar.month || role==='management' && item.date<today))
    .toSorted((a,b)=>a.date.localeCompare(b.date)||
      (a.start_time??'').localeCompare(b.start_time??'')||
      a.id.localeCompare(b.id))
    .slice(0,Math.max(0,Math.min(limit,5)));
}

export const ROLE_HOME_SHORTCUTS={
  player:['calendar','matches','hub','chat','announcements','profile'],
  coach:['squad','calendar','chat','announcements','profile'],
  management:['calendar','teams','financials','chat','announcements'],
  fan:['matches','news','team','shop','potm','hub']
} as const;


/** Player-only next training RSVP work queue. The calendar must belong to
 * exactly this authenticated player and month; no coach/parent/management
 * event is eligible. Missing or ambiguous response arrays are not assumed
 * to represent an outstanding RSVP. */
export function trustedPlayerTrainingResponsesNeeded(
  calendar:MobileCalendar|null,identityId:string,
  today:string,limit=3
):MobileCalendarItem[]{
  if(!isTrustedRoleHomeContext(calendar,'player',identityId,null,today)||
    !calendar.selected_player_id)return [];
  const playerId=calendar.selected_player_id;
  return trustedRoleHomeItems(calendar,'player',identityId,null,today)
    .filter(item=>{
      if(item.kind!=='training'||!Array.isArray(item.responses))return false;
      return item.responses.filter(r=>r.player_id===playerId).length===0;
    })
    .slice(0,Math.max(0,Math.min(limit,5)));
}
