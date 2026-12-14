import type {SchoolCalendarMode} from './training-school-calendar.ts';

export type SchoolPlayerCalendarRule={player_id:string;revision:number;mode:SchoolCalendarMode;
  not_before:string|null;not_before_local:string|null;reason:string|null;changed_at:string|null};
export type SchoolPlayerCalendar={organization_id:'lefteria_fc_academy';can_edit:true;evaluated_at:string;rule:SchoolPlayerCalendarRule};
export type SchoolPlayerCalendarDecision={expected_revision:number;mode:SchoolCalendarMode;not_before_local:string|null;
  reason:string;request_id:string;confirmed:true};

function exact(value:unknown,keys:string[]):value is Record<string,unknown>{
  return !!value&&typeof value==='object'&&!Array.isArray(value)&&Object.keys(value).length===keys.length&&
    keys.every(key=>Object.hasOwn(value,key));
}
function text(value:unknown,min:number,max:number):value is string{
  return typeof value==='string'&&value.length>=min&&value.length<=max&&value===value.trim()&&!/[\u0000-\u001f\u007f-\u009f]/.test(value);
}
function local(value:unknown):value is string{
  if(typeof value!=='string'||value.length!==16||!/^\d{4}-\d\d-\d\dT\d\d:\d\d$/.test(value)||value.startsWith('0000-'))return false;
  const parsed=new Date(value+':00Z');
  return Number.isFinite(parsed.getTime())&&parsed.toISOString().slice(0,16)===value;
}
function instant(value:unknown):value is string{
  if(typeof value!=='string')return false;
  const match=/^(\d{4}-\d\d-\d\dT\d\d:\d\d):(\d\d)(?:\.(\d{1,7}))?(Z|[+-]\d\d:\d\d)$/.exec(value);
  if(!match||!local(match[1])||Number(match[2])>59||!Number.isFinite(Date.parse(value)))return false;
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
const cyprus=new Intl.DateTimeFormat('en-GB',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit',
  hour:'2-digit',minute:'2-digit',hourCycle:'h23'});
function cyprusLocal(value:string){
  const parts=Object.fromEntries(cyprus.formatToParts(new Date(value)).map(part=>[part.type,part.value]));
  return `${parts.year}-${parts.month}-${parts.day}T${parts.hour}:${parts.minute}`;
}

export function schoolPlayerCalendarUrl(playerId:string){
  return text(playerId,1,128)?'/api/admin/hub/players/'+encodeURIComponent(playerId)+'/school-calendar':null;
}
/** Read only the exact selected player's Super Admin configuration. The rule
 * does not establish enrollment, present material access or delivery readiness. */
export function readSchoolPlayerCalendar(value:unknown,playerId:string,canEdit:boolean):SchoolPlayerCalendar|null{
  if(canEdit!==true||!text(playerId,1,128)||!exact(value,['organization_id','can_edit','evaluated_at','rule'])||
    value.organization_id!=='lefteria_fc_academy'||value.can_edit!==true||!instant(value.evaluated_at))return null;
  const rule=value.rule;
  if(!exact(rule,['player_id','revision','mode','not_before','not_before_local','reason','changed_at'])||rule.player_id!==playerId||
    typeof rule.revision!=='number'||!Number.isInteger(rule.revision)||rule.revision<0||rule.revision>2147483646||
    (rule.mode!=='normal'&&rule.mode!=='paused'&&rule.mode!=='not_before'))return null;
  if(rule.mode==='not_before'?!instant(rule.not_before)||!local(rule.not_before_local)||cyprusLocal(rule.not_before)!==rule.not_before_local:
    rule.not_before!==null||rule.not_before_local!==null)return null;
  if(rule.revision===0?rule.mode!=='normal'||rule.reason!==null||rule.changed_at!==null:
    !text(rule.reason,8,250)||!instant(rule.changed_at)||ticks(rule.changed_at)>ticks(value.evaluated_at))return null;
  return {organization_id:'lefteria_fc_academy',can_edit:true,evaluated_at:value.evaluated_at,
    rule:{player_id:playerId,revision:rule.revision,mode:rule.mode,not_before:rule.not_before as string|null,
      not_before_local:rule.not_before_local as string|null,reason:rule.reason as string|null,changed_at:rule.changed_at as string|null}};
}
export function canSaveSchoolPlayerCalendar(record:SchoolPlayerCalendarRule,mode:SchoolCalendarMode,notBeforeLocal:string,reason:string,confirmed:boolean){
  return confirmed===true&&text(record.player_id,1,128)&&Number.isInteger(record.revision)&&record.revision>=0&&record.revision<=2147483645&&
    text(reason,8,250)&&(mode==='normal'||mode==='paused'||mode==='not_before')&&
    (mode!=='not_before'||local(notBeforeLocal))&&(mode!==record.mode||(mode==='not_before'&&notBeforeLocal!==record.not_before_local));
}
export function schoolPlayerCalendarDecision(record:SchoolPlayerCalendarRule,mode:SchoolCalendarMode,notBeforeLocal:string,reason:string,
  confirmed:boolean,requestId:string):SchoolPlayerCalendarDecision|null{
  if(!canSaveSchoolPlayerCalendar(record,mode,notBeforeLocal,reason,confirmed)||
    typeof requestId!=='string'||requestId.length!==36||!/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(requestId)||
    requestId==='00000000-0000-0000-0000-000000000000')return null;
  return {expected_revision:record.revision,mode,not_before_local:mode==='not_before'?notBeforeLocal:null,
    reason,request_id:requestId,confirmed:true};
}
export function schoolPlayerCalendarReceipt(calendar:SchoolPlayerCalendar,decision:SchoolPlayerCalendarDecision){
  return calendar.rule.revision===decision.expected_revision+1&&calendar.rule.mode===decision.mode&&
    calendar.rule.not_before_local===decision.not_before_local&&calendar.rule.reason===decision.reason;
}
/** Evaluate only this saved personal restriction against the database snapshot. */
export function schoolPlayerCalendarState(calendar:SchoolPlayerCalendar){
  return calendar.rule.mode==='paused'?'paused':calendar.rule.mode==='not_before'&&
    ticks(calendar.rule.not_before!)>ticks(calendar.evaluated_at)?'delayed':'unrestricted';
}
