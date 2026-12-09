export const schoolCalendarScopes=['all','U6','U8','U10','U12','U14','U16','U18'] as const;
export type SchoolCalendarScope=typeof schoolCalendarScopes[number];
export type SchoolCalendarMode='normal'|'paused'|'not_before';
export type SchoolCalendarRule={scope:SchoolCalendarScope;revision:number;mode:SchoolCalendarMode;
  not_before:string|null;not_before_local:string|null;reason:string|null;changed_at:string|null};
export type SchoolCalendar={organization_id:'lefteria_fc_academy';can_edit:boolean;evaluated_at:string;rules:SchoolCalendarRule[]};

function object(value:unknown,keys:string[]):value is Record<string,unknown>{
  return !!value&&typeof value==='object'&&!Array.isArray(value)&&
    Object.keys(value).length===keys.length&&keys.every(key=>Object.hasOwn(value,key));
}
function text(value:unknown,min:number,max:number):value is string{
  return typeof value==='string'&&value.length>=min&&value.length<=max&&value.trim()===value&&!/[\u0000-\u001f\u007f-\u009f]/.test(value);
}
function instant(value:unknown):value is string{
  return typeof value==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|[+-]\d\d:\d\d)$/.test(value)&&Number.isFinite(Date.parse(value));
}
function local(value:unknown):value is string{
  return typeof value==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d$/.test(value)&&value.length===16;
}
export function readSchoolCalendar(value:unknown,canEdit:boolean):SchoolCalendar|null{
  if(!object(value,['organization_id','can_edit','evaluated_at','rules'])||value.organization_id!=='lefteria_fc_academy'||
    value.can_edit!==canEdit||!instant(value.evaluated_at)||!Array.isArray(value.rules)||value.rules.length!==schoolCalendarScopes.length)return null;
  const rules:SchoolCalendarRule[]=[];
  for(const [index,r] of value.rules.entries()){
    if(!object(r,['scope','revision','mode','not_before','not_before_local','reason','changed_at'])||
      r.scope!==schoolCalendarScopes[index]||typeof r.revision!=='number'||!Number.isInteger(r.revision)||
      r.revision<0||r.revision>2147483646||
      (r.mode!=='normal'&&r.mode!=='paused'&&r.mode!=='not_before'))return null;
    if(r.mode==='not_before'?!instant(r.not_before)||!local(r.not_before_local):r.not_before!==null||r.not_before_local!==null)return null;
    if(r.revision===0?(r.mode!=='normal'||r.changed_at!==null||r.reason!==null):
      (!instant(r.changed_at)||Date.parse(r.changed_at)>Date.parse(value.evaluated_at)||(canEdit?!text(r.reason,8,250):r.reason!==null)))return null;
    rules.push({scope:schoolCalendarScopes[index],revision:r.revision,mode:r.mode,
      not_before:r.not_before as string|null,not_before_local:r.not_before_local as string|null,
      reason:r.reason as string|null,changed_at:r.changed_at as string|null});
  }
  return {organization_id:'lefteria_fc_academy',can_edit:canEdit,evaluated_at:value.evaluated_at,rules};
}

export function schoolCalendarDecision(record:SchoolCalendarRule,mode:SchoolCalendarMode,notBeforeLocal:string,reason:string,
    confirmed:boolean,requestId:string){
  if(!confirmed||record.revision>=2147483646||!schoolCalendarScopes.includes(record.scope)||
    !Number.isInteger(record.revision)||record.revision<0||!text(reason,8,250)||
    !/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(requestId)||requestId.length!==36||
    requestId==='00000000-0000-0000-0000-000000000000'||
    (mode!=='normal'&&mode!=='paused'&&mode!=='not_before')||(mode==='not_before'&&!local(notBeforeLocal)))return null;
  return {scope:record.scope,expected_revision:record.revision,mode,not_before_local:mode==='not_before'?notBeforeLocal:null,
    reason,request_id:requestId,confirmed:true};
}
export function schoolCalendarRestriction(rule:SchoolCalendarRule,now:number){
  return rule.mode==='paused'||(rule.mode==='not_before'&&rule.not_before!==null&&Date.parse(rule.not_before)>now);
}

/** Explain the saved calendar as of its database evaluation instant. Never
 * use the viewer's device clock or imply that eligibility/approval is granted. */
export function effectiveSchoolCalendar(calendar:SchoolCalendar,scope:SchoolCalendarScope){
  const at=Date.parse(calendar.evaluated_at);
  const blockers=calendar.rules.filter(rule=>(rule.scope==='all'||rule.scope===scope)
    &&schoolCalendarRestriction(rule,at));
  const paused=blockers.some(rule=>rule.mode==='paused');
  const earliest=paused||!blockers.length?null:
    Math.max(...blockers.map(rule=>Date.parse(rule.not_before!)));
  return {state:paused?'paused' as const:blockers.length?'delayed' as const:'permitted' as const,
    blockers,earliest:earliest===null?null:new Date(earliest).toISOString()};
}
