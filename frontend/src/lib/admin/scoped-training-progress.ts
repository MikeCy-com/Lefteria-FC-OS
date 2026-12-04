export type StaffProgressScope='group'|'location';
export type ScopedTrainingProgress={organization_id:'lefteria_fc_academy';player_id:string;group_id:string;status:'available';scope:StaffProgressScope;released_units:number;completed_lessons:number;assessed_units:number;practice_units:number};
const keys=['organization_id','player_id','group_id','status','scope','released_units','completed_lessons','assessed_units','practice_units'];
const count=(n:unknown):n is number=>typeof n==='number'&&Number.isInteger(n)&&n>=0&&n<=520;
export function validScopedTrainingProgress(value:unknown,player:string,group:string,scope:StaffProgressScope):value is ScopedTrainingProgress{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const r=value as Record<string,unknown>;
  return Object.keys(r).length===keys.length&&keys.every(k=>Object.hasOwn(r,k))&&
    r.organization_id==='lefteria_fc_academy'&&r.player_id===player&&r.group_id===group&&r.status==='available'&&r.scope===scope&&
    count(r.released_units)&&count(r.completed_lessons)&&count(r.assessed_units)&&count(r.practice_units)&&
    r.completed_lessons<=r.released_units&&r.assessed_units<=r.completed_lessons&&r.practice_units<=r.released_units;
}
