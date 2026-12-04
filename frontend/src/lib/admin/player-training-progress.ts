import {validEducationalAchievements,type EducationalAchievements} from '../mobile/training-achievements.ts';
export type PlayerTrainingProgress={organization_id:'lefteria_fc_academy';player_id:string}&(EducationalAchievements|{status:'not_enrolled';catalog_version:1;items:[]});
export function validPlayerTrainingProgress(value:unknown,playerId:string):value is PlayerTrainingProgress{
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const r=value as Record<string,unknown>;
  if(Object.keys(r).length!==5||!['organization_id','player_id','status','catalog_version','items'].every(k=>Object.hasOwn(r,k))||
    r.organization_id!=='lefteria_fc_academy'||r.player_id!==playerId||r.catalog_version!==1)return false;
  if(r.status==='not_enrolled')return Array.isArray(r.items)&&r.items.length===0;
  return validEducationalAchievements({status:r.status,catalog_version:r.catalog_version,items:r.items});
}
