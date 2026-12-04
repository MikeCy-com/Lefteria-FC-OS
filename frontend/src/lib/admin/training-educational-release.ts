export type EducationalRelease={status:'available'|'unavailable';revision:number;adult_enabled:boolean;guardian_enabled:boolean};
export function validEducationalRelease(value:unknown):value is EducationalRelease{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const r=value as Record<string,unknown>;
  return Object.keys(r).length===4&&['status','revision','adult_enabled','guardian_enabled'].every(k=>Object.hasOwn(r,k))&&
    (r.status==='available'||r.status==='unavailable')&&typeof r.revision==='number'&&
    Number.isInteger(r.revision)&&r.revision>=0&&r.revision<=2147483646&&
    typeof r.adult_enabled==='boolean'&&typeof r.guardian_enabled==='boolean'&&
    (r.status==='available'||r.revision===0&&!r.adult_enabled&&!r.guardian_enabled);
}
export function validReleaseApproval(value:string):boolean{
  return /^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i.test(value)&&
    value!=='00000000-0000-0000-0000-000000000000';
}
