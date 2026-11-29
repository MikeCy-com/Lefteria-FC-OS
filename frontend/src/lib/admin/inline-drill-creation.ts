import {validDrill, type Drill, type DrillForm} from './central-academy-drills.ts';
import {hasAdminPermission} from './permissions.ts';
export function matchingInlineDrill(raw:unknown,form:DrillForm,status:'draft'|'approved',previous?:Drill):raw is Drill{
  return validDrill(raw)&&raw.status===status&&raw.version===(previous?previous.version+1:1)&&
    (!previous||raw.id===previous.id)&&raw.title===form.title&&raw.category===form.category&&
    raw.age_band===form.age_band&&raw.duration_minutes===form.duration_minutes&&
    raw.objective===form.objective&&raw.instructions===form.instructions;
}
export function inlineDrillRole(role:string,permissions:readonly string[],academy:boolean):'admin'|'coach'|null{
  if(!academy)return null;
  if(role==='super_admin'&&hasAdminPermission(permissions,'training:write'))return 'admin';
  if(role==='coach'&&hasAdminPermission(permissions,'training:write_assigned'))return 'coach';
  return null;
}
