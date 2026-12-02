// Private enrollment response. No client-provided learner, clock, age or owner.
export const TRAINING_BANDS=['U6','U8','U10','U12','U14','U16','U18'] as const;
export type TrainingBand=typeof TRAINING_BANDS[number];
const positions=['all','goalkeeper','defender','fullback','midfielder','winger','striker'] as const;
type Position=typeof positions[number];
import {classroomTopics,type PlayerClassroomTopic} from './player-classrooms.ts';
export type TrainingRole='player'|'fan';
export type TrainingClassroomReadiness={topic:PlayerClassroomTopic;locale:'el'|'en';reviewed_lessons:number};
export type TrainingEnrollment=
  | {status:'not_started'|'legacy_review_required';created:false;learner_id?:null;started_at?:null;
      policy_version?:null;age_band?:null;verified_position?:null;classification_changed?:null;classrooms?:null}
  | {status:'enrolled';created:boolean;learner_id:string;started_at:string;policy_version:number;
      age_band:TrainingBand;verified_position:Position;classification_changed:boolean;classrooms?:TrainingClassroomReadiness[]|null};
const fields=['status','created','learner_id','started_at','policy_version','age_band','verified_position','classification_changed','classrooms'];
const uuid=/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i;
export function validTrainingEnrollment(value:unknown,role:TrainingRole,start=false):value is TrainingEnrollment{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const r=value as Record<string,unknown>;
  if(Object.keys(r).some(k=>!fields.includes(k))||typeof r.created!=='boolean'||(!start&&r.created))return false;
  if(r.classrooms!==null&&r.classrooms!==undefined){
    if(start||r.status!=='enrolled'||r.classification_changed!==false||!Array.isArray(r.classrooms)||r.classrooms.length>22)return false;
    const seen=new Set<string>();
    for(const item of r.classrooms){
      if(!item||typeof item!=='object'||Array.isArray(item))return false;
      const room=item as Record<string,unknown>;
      if(Object.keys(room).some(k=>!['topic','locale','reviewed_lessons'].includes(k))||
         !classroomTopics.includes(room.topic as PlayerClassroomTopic)||(room.locale!=='el'&&room.locale!=='en')||
         typeof room.reviewed_lessons!=='number'||!Number.isSafeInteger(room.reviewed_lessons)||
         room.reviewed_lessons<1||room.reviewed_lessons>100000)return false;
      const key=room.topic+':'+room.locale;if(seen.has(key))return false;seen.add(key);
    }
  }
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
