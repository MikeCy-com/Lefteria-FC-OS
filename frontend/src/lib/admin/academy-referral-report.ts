import {hasAdminPermission} from './permissions.ts';
export const referralStatuses=['new','contacted','trial_booked','registered','lost'] as const;
export type ReferralStatus=typeof referralStatuses[number];
export type ReferralReport={organization_id:'lefteria_fc_academy';source:'partner_referral';total:number;
 counts_by_status:{status:ReferralStatus;count:number}[];counts_by_partner_slug:{partner_slug:string|null;count:number}[]};
export function canReadAcademyReferrals(role:string,permissions:readonly string[],owners:readonly string[]):boolean{
 return ['super_admin','manager'].includes(role)&&owners.includes('lefteria_fc_academy')&&hasAdminPermission(permissions,'marketing:read');
}
const object=(value:unknown):value is Record<string,unknown>=>!!value&&typeof value==='object'&&!Array.isArray(value);
const count=(value:unknown):value is number=>Number.isSafeInteger(value)&&(value as number)>=0&&(value as number)<=2147483647;
function counts(rows:unknown,key:'status'|'partner_slug',total:number):boolean{
 if(!Array.isArray(rows)||rows.length>10000)return false;
 const seen=new Set<unknown>();let sum=0;
 for(const row of rows){
  if(!object(row)||Object.keys(row).length!==2||!count(row.count)||row.count===0)return false;
  const label=row[key];
  if(key==='status'?!referralStatuses.some(s=>s===label):!(label===null||typeof label==='string'&&/^[a-zA-Z0-9_-]{1,64}$/.test(label)))return false;
  if(seen.has(label))return false;
  seen.add(label);sum+=row.count;
 }
 return sum===total;
}
export function validReferralReport(raw:unknown):raw is ReferralReport{
 return object(raw)&&Object.keys(raw).length===5&&raw.organization_id==='lefteria_fc_academy'&&raw.source==='partner_referral'&&count(raw.total)&&
 counts(raw.counts_by_status,'status',raw.total)&&counts(raw.counts_by_partner_slug,'partner_slug',raw.total);
}
export function referralSummary(report:ReferralReport){
 const byStatus=Object.fromEntries(referralStatuses.map(status=>[status,report.counts_by_status.find(row=>row.status===status)?.count??0])) as Record<ReferralStatus,number>;
 return {byStatus,conversion:report.total?byStatus.registered/report.total*100:null};
}
