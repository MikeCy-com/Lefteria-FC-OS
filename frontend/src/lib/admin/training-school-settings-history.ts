import {schoolCalendarScopes,type SchoolCalendarScope,type SchoolCalendarMode} from './training-school-calendar.ts';

export const schoolHistoryKinds=['calendar','cadence','assessment'] as const;
export type SchoolHistoryKind=typeof schoolHistoryKinds[number];
export type SchoolHistoryValues={mode:SchoolCalendarMode;not_before:string|null}|
  {next_days:number;practice_hours:number}|{quiz_hours:number};
export type SchoolHistoryEntry={revision:number;recorded_at:string;reason:string|null;
  before:SchoolHistoryValues;after:SchoolHistoryValues};
export type SchoolSettingsHistory={organization_id:'lefteria_fc_academy';can_view_reasons:boolean;
  kind:SchoolHistoryKind;scope:SchoolCalendarScope;latest_revision:number;initial_values:SchoolHistoryValues;
  next_before_revision:number|null;entries:SchoolHistoryEntry[]};

function exact(value:unknown,keys:string[]):value is Record<string,unknown>{
  return !!value&&typeof value==='object'&&!Array.isArray(value)&&Object.keys(value).length===keys.length&&
    keys.every(key=>Object.hasOwn(value,key));
}
function integer(value:unknown,min:number,max:number):value is number{
  return typeof value==='number'&&Number.isInteger(value)&&value>=min&&value<=max;
}
function instant(value:unknown):value is string{
  return typeof value==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|[+-]\d\d:\d\d)$/.test(value)&&Number.isFinite(Date.parse(value));
}
function reason(value:unknown):value is string{
  return typeof value==='string'&&value.length>=8&&value.length<=250&&value.trim()===value&&!/[\u0000-\u001f\u007f-\u009f]/.test(value);
}
function values(value:unknown,kind:SchoolHistoryKind):SchoolHistoryValues|null{
  if(kind==='calendar'){
    if(!exact(value,['mode','not_before'])||(value.mode!=='normal'&&value.mode!=='paused'&&value.mode!=='not_before')||
      (value.mode==='not_before'?!instant(value.not_before):value.not_before!==null))return null;
    return {mode:value.mode,not_before:value.not_before as string|null};
  }
  if(kind==='cadence')return exact(value,['next_days','practice_hours'])&&integer(value.next_days,7,28)&&integer(value.practice_hours,48,168)
    ?{next_days:value.next_days,practice_hours:value.practice_hours}:null;
  return exact(value,['quiz_hours'])&&integer(value.quiz_hours,96,672)?{quiz_hours:value.quiz_hours}:null;
}
function initial(kind:SchoolHistoryKind):SchoolHistoryValues{
  return kind==='calendar'?{mode:'normal',not_before:null}:kind==='cadence'?{next_days:7,practice_hours:48}:{quiz_hours:96};
}
function same(left:SchoolHistoryValues,right:SchoolHistoryValues){
  if('mode' in left&&'mode' in right)return left.mode===right.mode&&
    (left.not_before===null||right.not_before===null?left.not_before===right.not_before:Date.parse(left.not_before)===Date.parse(right.not_before));
  if('next_days' in left&&'next_days' in right)return left.next_days===right.next_days&&left.practice_hours===right.practice_hours;
  return 'quiz_hours' in left&&'quiz_hours' in right&&left.quiz_hours===right.quiz_hours;
}
export function schoolSettingsHistoryUrl(kind:SchoolHistoryKind,scope:SchoolCalendarScope,beforeRevision:number|null=null):string|null{
  if(!schoolHistoryKinds.includes(kind)||!schoolCalendarScopes.includes(scope)||
    (beforeRevision!==null&&!integer(beforeRevision,1,2147483646)))return null;
  const query=new URLSearchParams({kind,scope});
  if(beforeRevision!==null)query.set('before_revision',String(beforeRevision));
  return '/api/admin/hub/school-settings-history?'+query.toString();
}

/** One bounded page from one recorded rule stream. Its live head is not a
 * delivery promise, and timestamps never determine revision ordering. */
export function readSchoolSettingsHistory(value:unknown,canViewReasons:boolean,kind:SchoolHistoryKind,
  scope:SchoolCalendarScope,beforeRevision:number|null=null):SchoolSettingsHistory|null{
  if(!schoolSettingsHistoryUrl(kind,scope,beforeRevision)||
    !exact(value,['organization_id','can_view_reasons','kind','scope','latest_revision','initial_values','next_before_revision','entries'])||
    value.organization_id!=='lefteria_fc_academy'||value.can_view_reasons!==canViewReasons||value.kind!==kind||value.scope!==scope||
    !integer(value.latest_revision,0,2147483646)||!Array.isArray(value.entries))return null;
  const defaults=values(value.initial_values,kind);
  if(!defaults||!same(defaults,initial(kind)))return null;
  const first=Math.min(value.latest_revision,beforeRevision===null?value.latest_revision:beforeRevision-1);
  const count=Math.min(25,first),last=first-count+1;
  if(value.entries.length!==count||value.next_before_revision!==(count>0&&last>1?last:null))return null;
  const entries:SchoolHistoryEntry[]=[];
  for(const [index,entry] of value.entries.entries()){
    if(!exact(entry,['revision','recorded_at','reason','before','after'])||entry.revision!==first-index||
      !instant(entry.recorded_at)||(canViewReasons?!reason(entry.reason):entry.reason!==null))return null;
    const before=values(entry.before,kind),after=values(entry.after,kind);
    if(!before||!after||(entry.revision===1&&!same(before,defaults))||
      (index>0&&!same(entries[index-1].before,after)))return null;
    entries.push({revision:entry.revision,recorded_at:entry.recorded_at,reason:entry.reason as string|null,before,after});
  }
  return {organization_id:'lefteria_fc_academy',can_view_reasons:canViewReasons,kind,scope,
    latest_revision:value.latest_revision,initial_values:defaults,next_before_revision:value.next_before_revision as number|null,entries};
}
