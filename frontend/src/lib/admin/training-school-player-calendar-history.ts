import type {SchoolCalendarMode} from './training-school-calendar.ts';

export type SchoolPlayerHistoryValues={mode:SchoolCalendarMode;not_before:string|null};
export type SchoolPlayerHistoryEntry={revision:number;recorded_at:string;reason:string;
  before:SchoolPlayerHistoryValues;after:SchoolPlayerHistoryValues};
export type SchoolPlayerCalendarHistory={organization_id:'lefteria_fc_academy';can_view_reasons:true;player_id:string;
  latest_revision:number;initial_values:SchoolPlayerHistoryValues;next_before_revision:number|null;entries:SchoolPlayerHistoryEntry[]};

function exact(value:unknown,keys:string[]):value is Record<string,unknown>{
  return !!value&&typeof value==='object'&&!Array.isArray(value)&&Object.keys(value).length===keys.length&&
    keys.every(key=>Object.hasOwn(value,key));
}
function integer(value:unknown,min:number,max:number):value is number{
  return typeof value==='number'&&Number.isInteger(value)&&value>=min&&value<=max;
}
function text(value:unknown,min:number,max:number):value is string{
  return typeof value==='string'&&value.length>=min&&value.length<=max&&value.trim()===value&&!/[\u0000-\u001f\u007f-\u009f]/.test(value);
}
function instant(value:unknown):value is string{
  if(typeof value!=='string')return false;
  const match=/^(\d{4}-\d\d-\d\dT\d\d:\d\d):(\d\d)(?:\.(\d{1,7}))?(Z|[+-]\d\d:\d\d)$/.exec(value);
  if(!match||value.startsWith('0000-')||Number(match[2])>59||!Number.isFinite(Date.parse(value)))return false;
  const civil=new Date(match[1]+':00Z');
  if(!Number.isFinite(civil.getTime())||civil.toISOString().slice(0,16)!==match[1])return false;
  if(match[4]!=='Z'){
    const hours=Number(match[4].slice(1,3)),minutes=Number(match[4].slice(4));
    if(hours>14||minutes>59||(hours===14&&minutes!==0))return false;
  }
  return true;
}
function ticks(value:string){
  const fraction=/\.(\d{1,7})/.exec(value)?.[1]??'';
  return BigInt(Date.parse(value))*10000n+BigInt(fraction.padEnd(7,'0').slice(3));
}
function values(value:unknown):SchoolPlayerHistoryValues|null{
  if(!exact(value,['mode','not_before'])||(value.mode!=='normal'&&value.mode!=='paused'&&value.mode!=='not_before')||
    (value.mode==='not_before'?!instant(value.not_before):value.not_before!==null))return null;
  return {mode:value.mode,not_before:value.not_before as string|null};
}
function same(left:SchoolPlayerHistoryValues,right:SchoolPlayerHistoryValues){
  return left.mode===right.mode&&(left.not_before===null||right.not_before===null?left.not_before===right.not_before:
    ticks(left.not_before)===ticks(right.not_before));
}
export function schoolPlayerCalendarHistoryUrl(playerId:string,beforeRevision:number|null=null){
  if(!text(playerId,1,128)||(beforeRevision!==null&&!integer(beforeRevision,1,2147483646)))return null;
  return '/api/admin/hub/players/'+encodeURIComponent(playerId)+'/school-calendar-history'+
    (beforeRevision===null?'':'?'+new URLSearchParams({before_revision:String(beforeRevision)}).toString());
}

/** This page contains recorded personal decisions. Its live head can advance
 * between reads; it does not reconstruct past eligibility or actual delivery. */
export function readSchoolPlayerCalendarHistory(value:unknown,playerId:string,canView:boolean,beforeRevision:number|null=null):SchoolPlayerCalendarHistory|null{
  if(canView!==true||!schoolPlayerCalendarHistoryUrl(playerId,beforeRevision)||
    !exact(value,['organization_id','can_view_reasons','player_id','latest_revision','initial_values','next_before_revision','entries'])||
    value.organization_id!=='lefteria_fc_academy'||value.can_view_reasons!==true||value.player_id!==playerId||
    !integer(value.latest_revision,0,2147483646)||!Array.isArray(value.entries))return null;
  const initial=values(value.initial_values);
  if(!initial||initial.mode!=='normal'||initial.not_before!==null)return null;
  const first=Math.min(value.latest_revision,beforeRevision===null?value.latest_revision:beforeRevision-1);
  const count=Math.min(25,first),last=first-count+1;
  if(value.entries.length!==count||value.next_before_revision!==(count>0&&last>1?last:null))return null;
  const entries:SchoolPlayerHistoryEntry[]=[];
  for(const [index,entry] of value.entries.entries()){
    if(!exact(entry,['revision','recorded_at','reason','before','after'])||entry.revision!==first-index||
      !instant(entry.recorded_at)||!text(entry.reason,8,250))return null;
    const before=values(entry.before),after=values(entry.after);
    if(!before||!after||(entry.revision===1&&!same(before,initial))||(index>0&&!same(entries[index-1].before,after)))return null;
    entries.push({revision:entry.revision,recorded_at:entry.recorded_at,reason:entry.reason,before,after});
  }
  return {organization_id:'lefteria_fc_academy',can_view_reasons:true,player_id:playerId,latest_revision:value.latest_revision,
    initial_values:initial,next_before_revision:value.next_before_revision as number|null,entries};
}
