import {schoolCalendarScopes,type SchoolCalendarScope} from './training-school-calendar.ts';

export type SchoolAssessmentRule={scope:SchoolCalendarScope;revision:number;quiz_hours:number;reason:string|null;changed_at:string|null};
export type SchoolAssessment={organization_id:'lefteria_fc_academy';can_edit:boolean;rules:SchoolAssessmentRule[]};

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
export function readSchoolAssessment(value:unknown,canEdit:boolean):SchoolAssessment|null{
  if(!exact(value,['organization_id','can_edit','rules'])||value.organization_id!=='lefteria_fc_academy'||
    value.can_edit!==canEdit||!Array.isArray(value.rules)||value.rules.length!==schoolCalendarScopes.length)return null;
  const rules:SchoolAssessmentRule[]=[];
  for(const [index,r] of value.rules.entries()){
    if(!exact(r,['scope','revision','quiz_hours','reason','changed_at'])||r.scope!==schoolCalendarScopes[index]
      ||!int(r.revision,0,2147483646)||!int(r.quiz_hours,96,672))return null;
    if(r.revision===0?(r.quiz_hours!==96||r.changed_at!==null||r.reason!==null):
      (!instant(r.changed_at)||(canEdit?!text(r.reason,8,250):r.reason!==null)))return null;
    rules.push({scope:schoolCalendarScopes[index],revision:r.revision,quiz_hours:r.quiz_hours,
      reason:r.reason as string|null,changed_at:r.changed_at as string|null});
  }
  return {organization_id:'lefteria_fc_academy',can_edit:canEdit,rules};
}
export function schoolAssessmentDecision(record:SchoolAssessmentRule,hours:unknown,reason:string,confirmed:boolean,requestId:string){
  if(!confirmed||!schoolCalendarScopes.includes(record.scope)||!int(record.revision,0,2147483645)
    ||!int(hours,96,672)||hours===record.quiz_hours||!text(reason,8,250)
    ||!/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(requestId)||requestId.length!==36
    ||requestId==='00000000-0000-0000-0000-000000000000')return null;
  return {scope:record.scope,expected_revision:record.revision,quiz_hours:hours,reason,request_id:requestId,confirmed:true};
}
export function effectiveSchoolAssessment(value:SchoolAssessment,scope:SchoolCalendarScope){
  const rules=value.rules.filter(r=>r.scope==='all'||r.scope===scope);
  const quizHours=Math.max(...rules.map(r=>r.quiz_hours));
  return {quizHours,reminderHours:Math.max(144,quizHours+48),controlling:rules.filter(r=>r.quiz_hours===quizHours).map(r=>r.scope)};
}
/** Preview only the selected unsaved rule; retain the other saved restriction. */
export function previewSchoolAssessment(value:SchoolAssessment,scope:SchoolCalendarScope,hours:unknown){
  if(!int(hours,96,672))return null;
  return effectiveSchoolAssessment({...value,rules:value.rules.map(r=>r.scope===scope?{...r,quiz_hours:hours}:r)},scope);
}
