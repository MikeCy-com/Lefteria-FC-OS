export const cohortStatuses=['queued','already_requested','insufficient_demand','material_available','disabled','unavailable'] as const;
export type CohortStatus=typeof cohortStatuses[number];
export function validCohortQueueStatus(value:unknown):value is {status:CohortStatus}{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const r=value as Record<string,unknown>;
  return Object.keys(r).length===1&&Object.hasOwn(r,'status')&&typeof r.status==='string'&&cohortStatuses.some(s=>s===r.status);
}
