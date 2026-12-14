import type {SchoolCalendarMode} from './training-school-calendar.ts';

export type SchoolCalendarGroup={id:string;name:string};
export type SchoolGroupCalendarRule={group_id:string;revision:number;mode:SchoolCalendarMode;
  not_before:string|null;not_before_local:string|null;reason:string|null;changed_at:string|null};
export type SchoolGroupCalendar={organization_id:'lefteria_fc_academy';can_edit:true;evaluated_at:string;rule:SchoolGroupCalendarRule};

function object(value:unknown):value is Record<string,unknown>{
  return !!value&&typeof value==='object'&&!Array.isArray(value);
}
function exact(value:unknown,keys:string[]):value is Record<string,unknown>{
  return object(value)&&Object.keys(value).length===keys.length&&keys.every(key=>Object.hasOwn(value,key));
}
function text(value:unknown,min:number,max:number):value is string{
  return typeof value==='string'&&value.length>=min&&value.length<=max&&value===value.trim()&&!/[\u0000-\u001f\u007f-\u009f]/.test(value);
}
function instant(value:unknown):value is string{
  return typeof value==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|[+-]\d\d:\d\d)$/.test(value)&&Number.isFinite(Date.parse(value));
}
function local(value:unknown):value is string{
  if(typeof value!=='string'||value.length!==16||!/^\d{4}-\d\d-\d\dT\d\d:\d\d$/.test(value))return false;
  const parsed=new Date(value+':00Z');
  return Number.isFinite(parsed.getTime())&&parsed.toISOString().slice(0,16)===value;
}
const cyprus=new Intl.DateTimeFormat('en-GB',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit',
  hour:'2-digit',minute:'2-digit',hourCycle:'h23'});
function cyprusLocal(value:string){
  const parts=Object.fromEntries(cyprus.formatToParts(new Date(value)).map(part=>[part.type,part.value]));
  return `${parts.year}-${parts.month}-${parts.day}T${parts.hour}:${parts.minute}`;
}

/** Project only canonical group choices. Membership counts and other directory
 * fields never become panel state, authority, or a proposed recipient list. */
export function readSchoolCalendarGroups(value:unknown):SchoolCalendarGroup[]|null{
  if(!object(value)||value.organization_id!=='lefteria_fc_academy'||value.ready!==true||!Array.isArray(value.groups))return null;
  const groups:SchoolCalendarGroup[]=[],ids=new Set<string>();
  for(const group of value.groups){
    if(!object(group)||group.kind!=='academy_group'||!text(group.id,1,128)||!text(group.name,1,500)||ids.has(group.id))return null;
    ids.add(group.id);groups.push({id:group.id,name:group.name});
  }
  return groups.sort((a,b)=>a.name.localeCompare(b.name,'el')||a.id.localeCompare(b.id));
}
export function schoolGroupCalendarUrl(groupId:string){
  return text(groupId,1,128)?'/api/admin/hub/school-group-calendar?'+new URLSearchParams({group_id:groupId}).toString():null;
}
export function readSchoolGroupCalendar(value:unknown,groupId:string,canEdit:boolean):SchoolGroupCalendar|null{
  if(!canEdit||!text(groupId,1,128)||!exact(value,['organization_id','can_edit','evaluated_at','rule'])||
    value.organization_id!=='lefteria_fc_academy'||value.can_edit!==true||!instant(value.evaluated_at))return null;
  const rule=value.rule;
  if(!exact(rule,['group_id','revision','mode','not_before','not_before_local','reason','changed_at'])||rule.group_id!==groupId||
    typeof rule.revision!=='number'||!Number.isInteger(rule.revision)||rule.revision<0||rule.revision>2147483646||
    (rule.mode!=='normal'&&rule.mode!=='paused'&&rule.mode!=='not_before'))return null;
  if(rule.mode==='not_before'?!instant(rule.not_before)||!local(rule.not_before_local)||cyprusLocal(rule.not_before)!==rule.not_before_local:
    rule.not_before!==null||rule.not_before_local!==null)return null;
  if(rule.revision===0?rule.mode!=='normal'||rule.reason!==null||rule.changed_at!==null:
    !text(rule.reason,8,250)||!instant(rule.changed_at)||Date.parse(rule.changed_at)>Date.parse(value.evaluated_at))return null;
  return {organization_id:'lefteria_fc_academy',can_edit:true,evaluated_at:value.evaluated_at,
    rule:{group_id:groupId,revision:rule.revision,mode:rule.mode,not_before:rule.not_before as string|null,
      not_before_local:rule.not_before_local as string|null,reason:rule.reason as string|null,changed_at:rule.changed_at as string|null}};
}
export function canSaveSchoolGroupCalendar(record:SchoolGroupCalendarRule,mode:SchoolCalendarMode,notBeforeLocal:string,reason:string,confirmed:boolean){
  return confirmed===true&&text(record.group_id,1,128)&&Number.isInteger(record.revision)&&record.revision>=0&&record.revision<2147483646&&
    text(reason,8,250)&&(mode==='normal'||mode==='paused'||mode==='not_before')&&
    (mode!=='not_before'||local(notBeforeLocal))&&(mode!==record.mode||(mode==='not_before'&&notBeforeLocal!==record.not_before_local));
}
export function schoolGroupCalendarDecision(record:SchoolGroupCalendarRule,mode:SchoolCalendarMode,notBeforeLocal:string,reason:string,
  confirmed:boolean,requestId:string){
  if(!canSaveSchoolGroupCalendar(record,mode,notBeforeLocal,reason,confirmed)||
    typeof requestId!=='string'||requestId.length!==36||!/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(requestId)||
    requestId==='00000000-0000-0000-0000-000000000000')return null;
  return {group_id:record.group_id,expected_revision:record.revision,mode,not_before_local:mode==='not_before'?notBeforeLocal:null,
    reason,request_id:requestId,confirmed:true};
}
/** This is only this group's saved restriction at the server's evaluation
 * instant. It does not establish a learner's overall delivery eligibility. */
export function schoolGroupCalendarState(calendar:SchoolGroupCalendar){
  return calendar.rule.mode==='paused'?'paused':calendar.rule.mode==='not_before'&&
    Date.parse(calendar.rule.not_before!)>Date.parse(calendar.evaluated_at)?'delayed':'unrestricted';
}
