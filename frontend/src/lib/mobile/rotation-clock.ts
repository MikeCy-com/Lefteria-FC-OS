import type {RotationPeriod} from './match-timing.ts';

export type ClockAction='read'|'start'|'pause'|'resume'|'confirm'|'finish';
export type ClockCommand={action:ClockAction;version?:number;step?:number};
export type RotationClock={
  status:'ready'|'running'|'paused'|'finished';version:number;
  confirmed_step:number;elapsed_seconds:number;duration_seconds:number;server_time:string;
  periods:RotationPeriod[];players:{id:string;name:string;number:number|null}[];
};

export function validRotationClock(raw:unknown):raw is RotationClock{
  if(!raw||typeof raw!=='object')return false;
  const c=raw as RotationClock;
  if(!['ready','running','paused','finished'].includes(c.status)||!Number.isSafeInteger(c.version)||c.version<1||
    !Number.isSafeInteger(c.duration_seconds)||c.duration_seconds<60||c.duration_seconds>10800||
    !Number.isSafeInteger(c.elapsed_seconds)||c.elapsed_seconds<0||c.elapsed_seconds>c.duration_seconds||
    !Number.isFinite(Date.parse(c.server_time))||!Array.isArray(c.players)||c.players.length<1||c.players.length>60||
    !Array.isArray(c.periods)||!c.periods.length||c.periods.length>180||!Number.isSafeInteger(c.confirmed_step)||
    c.confirmed_step<0||c.confirmed_step>=c.periods.length)return false;
  const ids=new Set<string>();
  for(const player of c.players){
    if(!player||typeof player.id!=='string'||!player.id||ids.has(player.id)||typeof player.name!=='string'||
       !player.name||!(player.number===null||Number.isSafeInteger(player.number)))return false;
    ids.add(player.id);
  }
  let end=0;
  let last=new Set<string>();
  for(const p of c.periods){
    if(!p||p.start_seconds!==end||!Number.isSafeInteger(p.end_seconds)||p.end_seconds<=end||p.end_seconds>c.duration_seconds||
       !Array.isArray(p.on_field)||!p.on_field.length||p.on_field.length>11||
       ![p.on_field,p.enter,p.leave].every(list=>Array.isArray(list)&&new Set(list).size===list.length&&list.every(id=>ids.has(id))))return false;
    const now=new Set(p.on_field);
    if((last.size>0&&now.size!==last.size)||p.enter.length!==p.on_field.filter(id=>!last.has(id)).length||
       p.leave.length!==[...last].filter(id=>!now.has(id)).length||p.enter.some(id=>last.has(id)||!now.has(id))||
       p.leave.some(id=>!last.has(id)||now.has(id)))return false;
    end=p.end_seconds;last=now;
  }
  return end===c.duration_seconds;
}

export function displayedClockSeconds(clock:RotationClock,receivedAt:number,now:number):number{
  return Math.min(clock.duration_seconds,clock.elapsed_seconds+
    (clock.status==='running'?Math.max(0,Math.floor((now-receivedAt)/1000)):0));
}
