import {schoolCalendarScopes,type SchoolCalendarScope} from './training-school-calendar.ts';

export type SchoolCadenceRule={scope:SchoolCalendarScope;revision:number;next_days:number;practice_hours:number;reason:string|null;changed_at:string|null};
export type SchoolCadence={organization_id:'lefteria_fc_academy';can_edit:boolean;rules:SchoolCadenceRule[]};

function exact(value:unknown,keys:string[]):value is Record<string,unknown>{
  return !!value&&typeof value==='object'&&!Array.isArray(value)&&
    Object.keys(value).length===keys.length&&keys.every(key=>Object.hasOwn(value,key));
}
function text(value:unknown,min:number,max:number):value is string{
  return typeof value==='string'&&value.length>=min&&value.length<=max&&value.trim()===value&&!/[\u0000-\u001f\u007f-\u009f]/.test(value);
}
function instant(value:unknown):value is string{
  return typeof value==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|[+-]\d\d:\d\d)$/.test(value)&&Number.isFinite(Date.parse(value));
}
function int(value:unknown,min:number,max:number):value is number{
  return typeof value==='number'&&Number.isInteger(value)&&value>=min&&value<=max;
}
export function readSchoolCadence(value:unknown,canEdit:boolean):SchoolCadence|null{
  if(!exact(value,['organization_id','can_edit','rules'])||value.organization_id!=='lefteria_fc_academy'||
    value.can_edit!==canEdit||!Array.isArray(value.rules)||value.rules.length!==schoolCalendarScopes.length)return null;
  const rules:SchoolCadenceRule[]=[];
  for(const [index,r] of value.rules.entries()){
    if(!exact(r,['scope','revision','next_days','practice_hours','reason','changed_at'])||r.scope!==schoolCalendarScopes[index]
      ||!int(r.revision,0,2147483646)||!int(r.next_days,7,28)||!int(r.practice_hours,48,168))return null;
    if(r.revision===0?(r.next_days!==7||r.practice_hours!==48||r.changed_at!==null||r.reason!==null):
      (!instant(r.changed_at)||(canEdit?!text(r.reason,8,250):r.reason!==null)))return null;
    rules.push({scope:schoolCalendarScopes[index],revision:r.revision,next_days:r.next_days,practice_hours:r.practice_hours,
      reason:r.reason as string|null,changed_at:r.changed_at as string|null});
  }
  return {organization_id:'lefteria_fc_academy',can_edit:canEdit,rules};
}
export function schoolCadenceDecision(record:SchoolCadenceRule,days:unknown,practiceHours:unknown,reason:string,confirmed:boolean,requestId:string){
  if(!confirmed||!schoolCalendarScopes.includes(record.scope)||!int(record.revision,0,2147483645)
    ||!int(days,7,28)||!int(practiceHours,48,168)||(days===record.next_days&&practiceHours===record.practice_hours)||!text(reason,8,250)
    ||!/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(requestId)||requestId.length!==36
    ||requestId==='00000000-0000-0000-0000-000000000000')return null;
  return {scope:record.scope,expected_revision:record.revision,next_days:days,practice_hours:practiceHours,reason,request_id:requestId,confirmed:true};
}
export function effectiveSchoolCadence(value:SchoolCadence,scope:SchoolCalendarScope){
  const rules=value.rules.filter(r=>r.scope==='all'||r.scope===scope);
  const days=Math.max(...rules.map(r=>r.next_days));
  const practiceHours=Math.max(...rules.map(r=>r.practice_hours));
  return {days,controlling:rules.filter(r=>r.next_days===days).map(r=>r.scope),practiceHours,
    practiceControlling:rules.filter(r=>r.practice_hours===practiceHours).map(r=>r.scope)};
}
