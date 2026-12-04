import {educationalCatalog,type EducationCode,type EducationalAchievements} from './training-achievements.ts';
export type EducationalCelebrations={status:'available';catalog_version:1;pending:EducationCode[]};
export function validEducationalCelebrations(raw:unknown,acknowledged?:EducationCode):raw is EducationalCelebrations{
  if(!raw||typeof raw!=='object'||Array.isArray(raw))return false;
  const r=raw as Record<string,unknown>;
  if(Object.keys(r).length!==3||!['status','catalog_version','pending'].every(k=>Object.hasOwn(r,k))||
    r.status!=='available'||r.catalog_version!==1||!Array.isArray(r.pending)||r.pending.length>educationalCatalog.length)return false;
  let previous=-1;
  for(const code of r.pending){
    const index=educationalCatalog.findIndex(b=>b.code===code);
    if(index<=previous||code===acknowledged)return false;
    previous=index;
  }
  return true;
}
export function nextEducationalGoal(awards:EducationalAchievements){
  return educationalCatalog.find(meta=>awards.items.some(b=>b.code===meta.code&&!b.earned))??null;
}
