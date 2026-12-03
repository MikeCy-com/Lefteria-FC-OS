export type OptionalPassingPractice={status:'optional_practice';policy_version:1;focus:'passing_decisions'|'passing_execution';
  assignment_id:string;unit_version_id:string;scenario_version_id:string};
export type PassingRecommendation=OptionalPassingPractice|{status:'current_unit_first'|'no_approved_practice'|'no_repeated_difficulty';policy_version:1};
const guid=(x:unknown):x is string=>typeof x==='string'&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(x)&&x!=='00000000-0000-0000-0000-000000000000';
export function validPassingRecommendation(x:unknown):x is PassingRecommendation{
  if(!x||typeof x!=='object'||Array.isArray(x))return false;
  const r=x as Record<string,unknown>,keys=Object.keys(r);
  if(!Object.hasOwn(r,'status')||!Object.hasOwn(r,'policy_version')||r.policy_version!==1)return false;
  if(r.status==='current_unit_first'||r.status==='no_approved_practice'||r.status==='no_repeated_difficulty')return keys.length===2;
  return r.status==='optional_practice'&&keys.length===6&&
    ['focus','assignment_id','unit_version_id','scenario_version_id'].every(k=>Object.hasOwn(r,k))&&
    (r.focus==='passing_decisions'||r.focus==='passing_execution')&&guid(r.assignment_id)&&guid(r.unit_version_id)&&guid(r.scenario_version_id);
}
export function matchesPractice(r:PassingRecommendation|null,assignment:string,unit:string):r is OptionalPassingPractice{
  return r?.status==='optional_practice'&&r.assignment_id===assignment&&r.unit_version_id===unit;
}
export function samePractice(a:OptionalPassingPractice,b:PassingRecommendation|null):boolean{
  return matchesPractice(b,a.assignment_id,a.unit_version_id)&&a.scenario_version_id===b.scenario_version_id&&a.focus===b.focus;
}
