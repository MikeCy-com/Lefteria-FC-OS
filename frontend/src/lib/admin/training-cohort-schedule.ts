export type CohortScheduleStatus={status:'available'|'unavailable';release_revision:number;approval:'not_approved'|'approved'|'revoked';eligible:boolean;evaluated_today:boolean};
export function validCohortScheduleStatus(value:unknown):value is CohortScheduleStatus{
 if(!value||typeof value!=='object'||Array.isArray(value))return false;
 const r=value as Record<string,unknown>;
 return Object.keys(r).length===5&&['status','release_revision','approval','eligible','evaluated_today'].every(k=>Object.hasOwn(r,k))&&
   (r.status==='available'||r.status==='unavailable')&&typeof r.release_revision==='number'&&Number.isInteger(r.release_revision)&&r.release_revision>=0&&r.release_revision<=2147483647&&
   (r.approval==='not_approved'||r.approval==='approved'||r.approval==='revoked')&&typeof r.eligible==='boolean'&&typeof r.evaluated_today==='boolean'&&
   (!r.eligible||r.approval==='approved')&&(r.status==='available'||r.release_revision===0&&r.approval==='not_approved'&&!r.eligible&&!r.evaluated_today);
}
