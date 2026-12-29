import {adminOrganizationsFor, type AdminOrganizationId, type AdminOrganizationUser} from './admin-organization.ts';
import {hasAdminPermission} from './permissions.ts';
import {academyMonthWindow} from './academy-schedule.ts';

export type DashboardCalendarUser = AdminOrganizationUser & {permissions: readonly string[]};
export type CalendarOwner = AdminOrganizationId;
export type DashboardEvent = {
  owner: CalendarOwner;
  id: string;
  kind: 'training'|'match'|'event';
  day: string;
  end_day: string;
  title: string;
  time: string|null;
  location: string|null;
  is_cancelled: boolean;
  groups: {id:string; name:string}[];
};

export function dashboardCalendarOwners(user:DashboardCalendarUser):CalendarOwner[] {
  const has=(p:string)=>hasAdminPermission(user.permissions,p);
  const coach=user.role==='coach';
  if(coach ? !has('training:read_assigned')||!has('fixtures:read')
    : !['super_admin','manager'].includes(user.role)||!has('events:read')||!has('training:read')||!has('fixtures:read'))return [];
  return adminOrganizationsFor(user).filter(owner=>
    has((owner==='lefteria_fc'?'teams':'academy')+(coach?':read_assigned':':read')));
}

const record=(v:unknown):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v);
const text=(v:unknown,max:number):v is string=>typeof v==='string'&&!!v.trim()&&v.length<=max&&!/[\x00-\x1f\x7f]/.test(v);
const date=(v:unknown):v is string=>typeof v==='string'&&/^\d{4}-\d\d-\d\d$/.test(v)&&
  Number.isFinite(Date.parse(v))&&new Date(v).toISOString().slice(0,10)===v;

export function readDashboardMonth(value:unknown,owner:CalendarOwner,month:string,coach:boolean):DashboardEvent[]|null {
  const window=academyMonthWindow(month);
  if(!window||!record(value)||value.organization_id!==owner||value.month!==month||
    !Array.isArray(value.events)||value.events.length>1000)return null;
  const seen=new Set<string>();
  const result:DashboardEvent[]=[];
  for(const item of value.events){
    if(!record(item)||!text(item.id,128)||typeof item.kind!=='string'||!['training','match','event'].includes(item.kind)||
      !date(item.day)||!date(item.end_day)||item.day>item.end_day||
      item.end_day<window.start||item.day>window.end||!text(item.title,250)||
      !(item.time===null||typeof item.time==='string'&&/^([01]\d|2[0-3]):[0-5]\d$/.test(item.time))||
      !(item.location===null||text(item.location,250))||typeof item.is_cancelled!=='boolean'||
      !Array.isArray(item.groups)||item.groups.length>150||
      (coach&&(item.kind==='event'||item.groups.length===0)))return null;
    const key=item.kind+':'+item.id;
    if(seen.has(key))return null;
    seen.add(key);
    const groupIds=new Set<string>();
    for(const group of item.groups){
      if(!record(group)||!text(group.id,128)||!text(group.name,200)||groupIds.has(group.id))return null;
      groupIds.add(group.id);
    }
    result.push({...item,owner} as DashboardEvent);
  }
  return result.sort((a,b)=>a.day.localeCompare(b.day)||(a.time??'99:99').localeCompare(b.time??'99:99')||a.title.localeCompare(b.title,'el'));
}

export function monthGrid(month:string):string[] {
  const window=academyMonthWindow(month);
  if(!window)return [];
  const offset=(new Date(window.start).getUTCDay()+6)%7;
  return Array<string>(offset).fill('').concat(Array.from({length:Number(window.end.slice(-2))},
    (_,index)=>month+'-'+String(index+1).padStart(2,'0')));
}

export function moveMonth(month:string,delta:number) {
  const day=new Date(month+'-01T12:00:00Z');
  day.setUTCMonth(day.getUTCMonth()+delta);
  return day.toISOString().slice(0,7);
}

export const ownerNames={lefteria_fc:'Πρώτη ομάδα',lefteria_fc_academy:'Ακαδημία'};
export const eventNames={training:'Προπόνηση',match:'Αγώνας',event:'Εκδήλωση'};

export function dashboardAgenda(events:readonly DashboardEvent[],month:string,
  owner:CalendarOwner|'',kind:DashboardEvent['kind']|'') {
  const visible=events.filter(event=>(!owner||event.owner===owner)&&(!kind||event.kind===kind));
  const days=monthGrid(month).map(day=>{
    const entries=day?visible.filter(event=>event.day<=day&&day<=event.end_day):[];
    return {day,entries,active:entries.some(event=>!event.is_cancelled)};
  });
  // Cancellations remain visible on their original days, but never become
  // a suggestion to visit the ground. A multi-day activity spans every day.
  const activeDays=days.filter(cell=>cell.active).map(cell=>cell.day);
  return {visible,days,activeDays};
}

// Each dot and its matching text label use the same group key, even after filtering.
export function calendarLabels(events:DashboardEvent[]) {
  const palette=['#f9c251','#66d8bd','#91baff','#fb9297','#cba3ff','#98d46d','#f6a26a','#66d9f3'];
  const labels=new Map<string,{name:string;color:string}>();
  for(const event of events){
    const groups=event.groups.length?event.groups:[{id:'',name:ownerNames[event.owner]}];
    for(const group of groups)labels.set(event.owner+':'+group.id,{name:group.name,color:''});
  }
  [...labels.keys()].sort().forEach((key,i)=>{
    labels.get(key)!.color=palette[i]??'hsl('+Math.round((i*137.5)%360)+' 75% 72%)';
  });
  return (event:DashboardEvent)=>(event.groups.length?event.groups.map(g=>g.id):[''])
    .map(id=>labels.get(event.owner+':'+id)!);
}
