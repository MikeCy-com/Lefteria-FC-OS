import type {components} from '../api/schema';

type Wire=components['schemas']['ZevMonitorSnapshot'];
export type ZevJob=components['schemas']['ZevMonitorJob'];
export type ZevMonitor=Omit<Wire,'revision'|'interval_minutes'|'queued_count'|'total_count'> & {
  revision:number;interval_minutes:number;queued_count:number;total_count:number;
};
export type ZevBoard={worker_configured:boolean;monitor:ZevMonitor};

function record(value:unknown,keys:readonly string[]):value is Record<string,unknown>{
  return !!value&&typeof value==='object'&&!Array.isArray(value)&&
    Object.keys(value).length===keys.length&&keys.every(key=>Object.hasOwn(value,key));
}
const integer=(v:unknown,min:number,max:number):v is number=>
  typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const time=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v));
const id=(v:unknown):v is string=>typeof v==='string'&&
  /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(v)&&v!=='00000000-0000-0000-0000-000000000000';

function job(value:unknown):value is ZevJob{
  if(!record(value,['id','source','action','requested_at','expires_at','state','finished_at','club_schema','playerx_schema','footvers_schema']) ||
    !id(value.id)||(value.source!=='operator'&&value.source!=='scheduled')||
    value.action!=='inspect_platform_schema'||!time(value.requested_at)||!time(value.expires_at)||
    Date.parse(value.expires_at)-Date.parse(value.requested_at)!==86400000)return false;
  const observed=[value.club_schema,value.playerx_schema,value.footvers_schema];
  if(value.state==='queued')return value.finished_at===null&&observed.every(v=>v===null);
  if(!time(value.finished_at)||Date.parse(value.finished_at)<Date.parse(value.requested_at))return false;
  return value.state==='completed'?observed.every(v=>typeof v==='boolean'):
    (value.state==='cancelled'||value.state==='expired')&&observed.every(v=>v===null);
}

/** Generated wire contract permits numeric strings. The server emits numbers;
 * fail closed on ambiguous or malformed values rather than inventing a state. */
export function zevMonitorBoard(value:unknown):ZevBoard|null{
  if(!record(value,['worker_configured','monitor'])||typeof value.worker_configured!=='boolean')return null;
  const m=value.monitor;
  if(!record(m,['revision','enabled','interval_minutes','next_due_at','last_tick_at','last_tick_state','queued_count','total_count','jobs'])||
    !integer(m.revision,0,Number.MAX_SAFE_INTEGER)||typeof m.enabled!=='boolean'||
    !integer(m.interval_minutes,5,60)||!(m.enabled?time(m.next_due_at):m.next_due_at===null)||
    !(m.last_tick_at===null?m.last_tick_state===null:
      time(m.last_tick_at)&&typeof m.last_tick_state==='string'&&['paused','idle','completed','expired','capacity'].includes(m.last_tick_state))||
    !integer(m.queued_count,0,32)||!integer(m.total_count,0,25000)||m.queued_count>m.total_count||
    !Array.isArray(m.jobs)||m.jobs.length!==Math.min(m.total_count,50)||!m.jobs.every(job)||
    new Set(m.jobs.map(j=>j.id)).size!==m.jobs.length||
    m.jobs.filter(j=>j.state==='queued').length!==m.queued_count)return null;
  return value as unknown as ZevBoard;
}

export const monitorStates:Readonly<Record<string,string>>={
  paused:'Σε παύση',idle:'Αναμονή προγράμματος',completed:'Ολοκληρώθηκε',expired:'Έληξε',
  capacity:'Όριο ιστορικού',queued:'Στην ουρά',cancelled:'Ακυρώθηκε'
};

export function monitorCanConfigure(board:ZevBoard|null,enabled:boolean,minutes:number):boolean{
  return !!board&&(!enabled||board.worker_configured)&&integer(minutes,5,60)&&
    board.monitor.revision<Number.MAX_SAFE_INTEGER&&
    (enabled!==board.monitor.enabled||minutes!==board.monitor.interval_minutes);
}
