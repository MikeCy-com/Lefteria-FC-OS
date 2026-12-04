export type GuardianShareConsent={status:'granted'|'not_granted';revision:number;policy_version:1};
export type GuardianShareDecision={operation:'grant'|'withdraw';revision:number;request_id:string};
export function validGuardianShareConsent(value:unknown):value is GuardianShareConsent{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const r=value as Record<string,unknown>;
  return Object.keys(r).length===3&&['status','revision','policy_version'].every(k=>Object.hasOwn(r,k))&&
    (r.status==='granted'||r.status==='not_granted')&&r.policy_version===1&&
    typeof r.revision==='number'&&Number.isInteger(r.revision)&&r.revision>=0&&r.revision<=2147483646&&
    (r.revision>0||r.status==='not_granted');
}
