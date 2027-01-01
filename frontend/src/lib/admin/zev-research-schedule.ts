import type {components} from '../api/schema';
import {researchSearch,researchTopics,type ResearchSearch} from './zev-research.ts';

type S=components['schemas'];
export type ScheduleCommand=S['ZevResearchScheduleCommand'];
export type ResearchSchedule=Omit<S['ZevResearchSchedule'],'revision'|'interval_hours'|'last_search'>&{
  revision:number;interval_hours:number;last_search:ResearchSearch|null;
};
export type ResearchScheduleBoard={worker_configured:boolean;schedule:ResearchSchedule};
export const researchIntervals=[24,48,72,168] as const;
const rec=(v:unknown,keys:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(v:unknown,min:number,max:number):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
export function scheduleBoard(v:unknown):ResearchScheduleBoard|null{
  if(!rec(v,['worker_configured','schedule'])||typeof v.worker_configured!=='boolean')return null;
  const s=v.schedule;
  if(!rec(s,['revision','enabled','topic','interval_hours','next_due_at','running','last_search'])||
    !number(s.revision,0,Number.MAX_SAFE_INTEGER)||typeof s.enabled!=='boolean'||
    typeof s.topic!=='string'||!Object.hasOwn(researchTopics,s.topic)||
    typeof s.interval_hours!=='number'||!researchIntervals.some(h=>h===s.interval_hours)||
    typeof s.running!=='boolean')return null;
  if(s.enabled?(typeof s.next_due_at!=='string'||!Number.isFinite(Date.parse(s.next_due_at))):s.next_due_at!==null)return null;
  const last=s.last_search===null?null:researchSearch(s.last_search);
  if(s.last_search!==null&&!last||s.running&&(!s.enabled||last?.state!=='reserved'))return null;
  return v as unknown as ResearchScheduleBoard;
}
export function scheduleCommand(board:ResearchScheduleBoard,enabled:boolean,topic:string,hours:number):ScheduleCommand|null{
  if(board.schedule.revision>=Number.MAX_SAFE_INTEGER||
    !Object.hasOwn(researchTopics,topic)||!researchIntervals.some(h=>h===hours)||
    enabled&&!board.worker_configured)return null;
  return {expected_revision:board.schedule.revision,enabled,topic,interval_hours:hours};
}
export function matchesSchedule(board:ResearchScheduleBoard,command:ScheduleCommand):boolean{
  const s=board.schedule;
  return s.enabled===command.enabled&&s.topic===command.topic&&s.interval_hours===command.interval_hours&&
    typeof command.expected_revision==='number'&&
    (s.revision===command.expected_revision||s.revision===command.expected_revision+1);
}
