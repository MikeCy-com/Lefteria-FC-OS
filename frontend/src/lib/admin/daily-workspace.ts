import {dashboardCalendarOwners,type DashboardCalendarUser,type DashboardEvent} from './dashboard-calendar.ts';
import {isAcademyTrainingList} from './academy-schedule.ts';
import {hasAdminPermission} from './permissions.ts';
import {groupWorkspaceHref} from './group-workspace-navigation.ts';

type Task={id:string};
const reviewSlot='club.workboard.today.v1';

// The scope hashes the ordered, authorized task list and session, so only a
// bit per task and the day need to be kept alongside that opaque value.
export function readReviews(scope:string,day:string,tasks:readonly Task[]):string[]{
  try {
    const value=sessionStorage.getItem(reviewSlot);
    if(!value)return [];
    const prefix=scope+':'+day+':';
    const bits=value.slice(prefix.length);
    if(scope&&value.startsWith(prefix)&&bits.length===tasks.length&&/^[01]+$/.test(bits))
      return tasks.filter((_,index)=>bits[index]==='1').map(t=>t.id);
    sessionStorage.removeItem(reviewSlot);
  } catch { /* The review controls still work in memory. */ }
  return [];
}

export function writeReviews(scope:string,day:string,tasks:readonly Task[],checked:readonly string[]){
  const bits=tasks.map(t=>checked.includes(t.id)?'1':'0').join('');
  try {
    if(scope&&bits.includes('1'))sessionStorage.setItem(reviewSlot,scope+':'+day+':'+bits);
    else sessionStorage.removeItem(reviewSlot);
  } catch { /* Browser storage is optional. */ }
}

type TrainingTarget={group:string;event:string;day:string};
const validId=(id:unknown):id is string=>typeof id==='string'&&id.trim().length>0&&id.length<=128&&!/[\x00-\x1f\x7f]/.test(id);
export const validTrainingId=(id:unknown):id is string=>validId(id)&&id!=='.'&&id!=='..'&&!/[\/\\]/.test(id);
export const validTrainingDay=(day:unknown):day is string=>typeof day==='string'&&/^\d{4}-\d{2}-\d{2}$/.test(day)&&
  Number.isFinite(Date.parse(day))&&new Date(day).toISOString().slice(0,10)===day;

export function activityLinks(user:DashboardCalendarUser,event:DashboardEvent) {
  if(!user.id||event.is_cancelled||!dashboardCalendarOwners(user).includes(event.owner))return [];
  if(event.kind==='match'&&user.role!=='coach'){
    return event.groups.map(group=>({href:groupWorkspaceHref(event.owner,group.id,'matches'),label:'Αγώνες · '+group.name}));
  }
  if(event.owner!=='lefteria_fc_academy'||event.kind!=='training'||!validTrainingId(event.id)||
    !hasAdminPermission(user.permissions,user.role==='coach'?'attendance:read_assigned':'attendance:read'))return [];
  return event.groups.map(group=>({
    href:'/admin/attendance?'+new URLSearchParams({group_id:group.id,day:event.day,event_id:event.id}),
    label:'Παρουσίες · '+group.name
  }));
}

// A URL can narrow the group and date. The exact event must be returned
// by the server's scoped list before the private register can be requested.
export function dailyTarget(params:Pick<URLSearchParams,'get'|'getAll'|'has'>):TrainingTarget|null{
  const group=params.get('group_id'),event=params.get('event_id'),day=params.get('day');
  if(['group_id','event_id','day'].some(key=>params.getAll(key).length!==1)||
    params.has('organization_id')||!validId(group)||!validTrainingId(event)||!validTrainingDay(day))return null;
  return {group,event,day};
}

export function activeTraining(page:unknown,target:TrainingTarget){
  if(!isAcademyTrainingList(page,target.group,target.day,target.day)||page.sessions.length!==page.total)return null;
  return page.sessions.find(row=>row.id===target.event&&!row.is_cancelled&&!row.is_archived)?.id??null;
}

export function verifiedMark(payload:unknown,event:string,player:string,status:'present'|'absent',expected:number) {
  if(!payload||typeof payload!=='object'||Array.isArray(payload))return false;
  const row=payload as Record<string,unknown>;
  return row.event_id===event&&row.player_id===player&&row.status===status&&
    typeof row.version==='number'&&Number.isSafeInteger(row.version)&&row.version<=10000&&
    (row.changed===true&&row.replay===false&&row.version===expected+1||
     row.changed===false&&row.replay===true&&row.version>=expected);
}
