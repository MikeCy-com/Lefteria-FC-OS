import {validPassingScenario,type PassingScenario,type PassingCommand,type PassingReplay} from './football-iq-engine.ts';

export type PassingTarget={assignment_id:string;unit_version_id:string;run_id:string};
export type PassingGameRequest=
  | {operation:'start';assignment_id:string;unit_version_id:string;request_id:string}
  | ({operation:'read'}&PassingTarget);
export type PassingRun={status:'issued';run_id:string;scenario_version_id:string;fingerprint:string;
  definition:PassingScenario;title:string;objective:string;issued_at:string;expires_at:string};
const holds=['locked','no_approved_scenario','run_in_progress','practice_limit'] as const;
export type PassingHold=typeof holds[number];
export type PassingGameResult=PassingRun|{status:PassingHold};
export type PassingSubmission=PassingTarget&{commands:PassingCommand[]};
export type PassingReceipt={status:'completed';run_id:string;rule_version:1;ticks:number;opportunities:number;
  received:number;intercepted:number;decision_points:number;execution_points:number;completed_at:string};
type Obj=Record<string,unknown>;
const obj=(x:unknown):x is Obj=>!!x&&typeof x==='object'&&!Array.isArray(x);
const shape=(x:unknown,keys:string[]):x is Obj=>obj(x)&&Object.keys(x).length===keys.length&&keys.every(k=>Object.hasOwn(x,k));
const id=(x:unknown):x is string=>typeof x==='string'&&/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i.test(x)&&x!=='00000000-0000-0000-0000-000000000000';
const text=(x:unknown,max:number):x is string=>typeof x==='string'&&x.trim()===x&&x.length>0&&x.length<=max;
const number=(x:unknown,min:number,max:number):x is number=>typeof x==='number'&&Number.isInteger(x)&&x>=min&&x<=max;
const time=(x:unknown):x is string=>typeof x==='string'&&/^\d{4}-\d{2}-\d{2}T.*(?:Z|[+-]\d{2}:\d{2})$/.test(x)&&Number.isFinite(Date.parse(x));

export function validPassingGame(x:unknown,request:PassingGameRequest):x is PassingGameResult{
  if(!obj(x)||typeof x.status!=='string')return false;
  if(holds.includes(x.status as PassingHold))return shape(x,['status']);
  if(!shape(x,['status','run_id','scenario_version_id','fingerprint','definition','title','objective','issued_at','expires_at'])||
    x.status!=='issued'||!id(x.run_id)||!id(x.scenario_version_id)||
    (request.operation==='read'&&request.run_id!==x.run_id)||
    typeof x.fingerprint!=='string'||!/^[a-f0-9]{64}$/.test(x.fingerprint)||
    !validPassingScenario(x.definition)||!text(x.title,120)||!text(x.objective,500)||
    !time(x.issued_at)||!time(x.expires_at))return false;
  const duration=Date.parse(x.expires_at)-Date.parse(x.issued_at);
  return duration>0&&duration<=900000;
}
export function validPassingReceipt(x:unknown,run:PassingRun,replay:PassingReplay):x is PassingReceipt{
  if(!shape(x,['status','run_id','rule_version','ticks','opportunities','received','intercepted','decision_points','execution_points','completed_at'])||
    x.status!=='completed'||x.run_id!==run.run_id||x.rule_version!==1||!replay.finished||
    !number(x.ticks,1,run.definition.tick_limit)||x.ticks!==replay.frames.length-1||
    !number(x.opportunities,0,x.ticks)||x.opportunities!==replay.evidence.length||
    x.received!==replay.evidence.filter(e=>e.outcome==='received').length||
    x.intercepted!==replay.evidence.filter(e=>e.outcome==='intercepted').length||
    x.decision_points!==replay.evidence.reduce((sum,e)=>sum+e.decision_points,0)||
    x.execution_points!==replay.evidence.reduce((sum,e)=>sum+e.execution_points,0)||
    !time(x.completed_at))return false;
  return Date.parse(x.completed_at)>=Date.parse(run.issued_at)&&Date.parse(x.completed_at)<Date.parse(run.expires_at);
}
