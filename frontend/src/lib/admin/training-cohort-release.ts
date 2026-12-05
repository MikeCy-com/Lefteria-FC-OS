import {validReleaseApproval} from './training-educational-release.ts';
export {validReleaseApproval};
export type CohortRelease={status:'available'|'unavailable';revision:number;enabled:boolean};
export function validCohortRelease(value:unknown):value is CohortRelease{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const r=value as Record<string,unknown>;
  return Object.keys(r).length===3&&['status','revision','enabled'].every(k=>Object.hasOwn(r,k))&&
    (r.status==='available'||r.status==='unavailable')&&typeof r.revision==='number'&&
    Number.isInteger(r.revision)&&r.revision>=0&&r.revision<=2147483646&&typeof r.enabled==='boolean'&&
    (r.status==='available'||r.revision===0&&!r.enabled);
}
