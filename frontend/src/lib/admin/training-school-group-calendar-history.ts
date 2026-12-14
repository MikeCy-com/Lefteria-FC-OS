import type {SchoolCalendarMode} from './training-school-calendar.ts';

export type SchoolGroupHistoryValues={mode:SchoolCalendarMode;not_before:string|null};
export type SchoolGroupHistoryEntry={revision:number;recorded_at:string;reason:string;
  before:SchoolGroupHistoryValues;after:SchoolGroupHistoryValues};
export type SchoolGroupCalendarHistory={organization_id:'lefteria_fc_academy';can_view_reasons:true;group_id:string;
  latest_revision:number;initial_values:SchoolGroupHistoryValues;next_before_revision:number|null;entries:SchoolGroupHistoryEntry[]};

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
  return typeof value==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|[+-]\d\d:\d\d)$/.test(value)&&Number.isFinite(Date.parse(value));
}
function values(value:unknown):SchoolGroupHistoryValues|null{
  if(!exact(value,['mode','not_before'])||(value.mode!=='normal'&&value.mode!=='paused'&&value.mode!=='not_before')||
    (value.mode==='not_before'?!instant(value.not_before):value.not_before!==null))return null;
  return {mode:value.mode,not_before:value.not_before as string|null};
}
function same(left:SchoolGroupHistoryValues,right:SchoolGroupHistoryValues){
  return left.mode===right.mode&&(left.not_before===null||right.not_before===null?left.not_before===right.not_before:
    Date.parse(left.not_before)===Date.parse(right.not_before));
}
export function schoolGroupCalendarHistoryUrl(groupId:string,beforeRevision:number|null=null){
  if(!text(groupId,1,128)||(beforeRevision!==null&&!integer(beforeRevision,1,2147483646)))return null;
  const query=new URLSearchParams({group_id:groupId});
  if(beforeRevision!==null)query.set('before_revision',String(beforeRevision));
  return '/api/admin/hub/school-group-calendar-history?'+query.toString();
}

/** A bounded page of recorded group decisions, not a reconstruction of past
 * membership or actual delivery. The live head may advance between pages. */
export function readSchoolGroupCalendarHistory(value:unknown,groupId:string,canView:boolean,beforeRevision:number|null=null):SchoolGroupCalendarHistory|null{
  if(canView!==true||!schoolGroupCalendarHistoryUrl(groupId,beforeRevision)||
    !exact(value,['organization_id','can_view_reasons','group_id','latest_revision','initial_values','next_before_revision','entries'])||
    value.organization_id!=='lefteria_fc_academy'||value.can_view_reasons!==true||value.group_id!==groupId||
    !integer(value.latest_revision,0,2147483646)||!Array.isArray(value.entries))return null;
  const initial=values(value.initial_values);
  if(!initial||initial.mode!=='normal'||initial.not_before!==null)return null;
  const first=Math.min(value.latest_revision,beforeRevision===null?value.latest_revision:beforeRevision-1);
  const count=Math.min(25,first),last=first-count+1;
  if(value.entries.length!==count||value.next_before_revision!==(count>0&&last>1?last:null))return null;
  const entries:SchoolGroupHistoryEntry[]=[];
  for(const [index,entry] of value.entries.entries()){
    if(!exact(entry,['revision','recorded_at','reason','before','after'])||entry.revision!==first-index||
      !instant(entry.recorded_at)||!text(entry.reason,8,250))return null;
    const before=values(entry.before),after=values(entry.after);
    if(!before||!after||(entry.revision===1&&!same(before,initial))||(index>0&&!same(entries[index-1].before,after)))return null;
    entries.push({revision:entry.revision,recorded_at:entry.recorded_at,reason:entry.reason,before,after});
  }
  return {organization_id:'lefteria_fc_academy',can_view_reasons:true,group_id:groupId,latest_revision:value.latest_revision,
    initial_values:initial,next_before_revision:value.next_before_revision as number|null,entries};
}
