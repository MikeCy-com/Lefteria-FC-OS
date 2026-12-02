// Private enrollment response. No client-provided learner, clock, age or owner.
export const TRAINING_BANDS=['U6','U8','U10','U12','U14','U16','U18'] as const;
export type TrainingBand=typeof TRAINING_BANDS[number];
const positions=['all','goalkeeper','defender','fullback','midfielder','winger','striker'] as const;
type Position=typeof positions[number];
export type TrainingRole='player'|'fan';
export type TrainingEnrollment=
  | {status:'not_started'|'legacy_review_required';created:false;learner_id?:null;started_at?:null;
      policy_version?:null;age_band?:null;verified_position?:null;classification_changed?:null}
  | {status:'enrolled';created:boolean;learner_id:string;started_at:string;policy_version:number;
      age_band:TrainingBand;verified_position:Position;classification_changed:boolean};
const fields=['status','created','learner_id','started_at','policy_version','age_band','verified_position','classification_changed'];
const uuid=/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i;
export function validTrainingEnrollment(value:unknown,role:TrainingRole,start=false):value is TrainingEnrollment{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const r=value as Record<string,unknown>;
  if(Object.keys(r).some(k=>!fields.includes(k))||typeof r.created!=='boolean'||(!start&&r.created))return false;
  if(r.status==='enrolled'){
    return typeof r.learner_id==='string'&&uuid.test(r.learner_id)&&r.learner_id!=='00000000-0000-0000-0000-000000000000'&&
      typeof r.started_at==='string'&&/^\d{4}-\d{2}-\d{2}T.*(?:Z|[+-]\d{2}:\d{2})$/.test(r.started_at)&&Number.isFinite(Date.parse(r.started_at))&&
      typeof r.policy_version==='number'&&Number.isSafeInteger(r.policy_version)&&r.policy_version>0&&
      TRAINING_BANDS.includes(r.age_band as TrainingBand)&&positions.includes(r.verified_position as Position)&&
      (role!=='fan'||r.verified_position==='all')&&typeof r.classification_changed==='boolean';
  }
  return (r.status==='legacy_review_required'||(!start&&r.status==='not_started'))&&r.created===false&&
    fields.slice(2).every(k=>r[k]===null||r[k]===undefined);
}
export type TrainingAccess={state:'available';enrollment:TrainingEnrollment}|{state:'unavailable'};
