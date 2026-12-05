import type {OptionalPassingPractice} from './football-iq-recommendation.ts';
export type OptionalPassingMaterial=Omit<OptionalPassingPractice,'status'>&{status:'optional_material';content_id:string;revision_id:string;title:string;body:string};
export type PassingMaterial=OptionalPassingMaterial|{status:'no_material';policy_version:1};
const guid=(x:unknown):x is string=>typeof x==='string'&&/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(x)&&x!=='00000000-0000-0000-0000-000000000000';
const text=(x:unknown,min:number,max:number):x is string=>typeof x==='string'&&x.length>=min&&x.length<=max&&x.trim().length>0&&!/[<>\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f-\u009f]/.test(x);
export function validPassingMaterial(x:unknown):x is PassingMaterial{
  if(!x||typeof x!=='object'||Array.isArray(x))return false;
  const r=x as Record<string,unknown>,keys=Object.keys(r);
  if(!Object.hasOwn(r,'status')||!Object.hasOwn(r,'policy_version')||r.policy_version!==1)return false;
  if(r.status==='no_material')return keys.length===2;
  return r.status==='optional_material'&&keys.length===10&&
    ['focus','assignment_id','unit_version_id','scenario_version_id','content_id','revision_id','title','body'].every(k=>Object.hasOwn(r,k))&&
    (r.focus==='passing_decisions'||r.focus==='passing_execution')&&guid(r.assignment_id)&&guid(r.unit_version_id)&&
    guid(r.scenario_version_id)&&guid(r.content_id)&&guid(r.revision_id)&&text(r.title,8,180)&&text(r.body,80,6000);
}
export function matchesMaterial(r:PassingMaterial|null,p:OptionalPassingPractice):r is OptionalPassingMaterial{
  return r?.status==='optional_material'&&r.focus===p.focus&&r.assignment_id===p.assignment_id&&
    r.unit_version_id===p.unit_version_id&&r.scenario_version_id===p.scenario_version_id;
}
export function sameMaterial(a:OptionalPassingMaterial,b:OptionalPassingMaterial):boolean{
  return a.content_id===b.content_id&&a.revision_id===b.revision_id&&a.title===b.title&&a.body===b.body;
}

/** A private availability projection only; the article body is never retained
 * in preview state. Opening requires a fresh authorized material request. */
export type PassingMaterialPreview=Pick<OptionalPassingMaterial,'content_id'|'revision_id'|'title'>;
export function passingMaterialPreview(r:PassingMaterial|null,p:OptionalPassingPractice):PassingMaterialPreview|null{
  return matchesMaterial(r,p)?{content_id:r.content_id,revision_id:r.revision_id,title:r.title}:null;
}
export function matchesMaterialPreview(a:PassingMaterialPreview,b:OptionalPassingMaterial):boolean{
  return a.content_id===b.content_id&&a.revision_id===b.revision_id&&a.title===b.title;
}

export type PassingMaterialAvailability=Omit<OptionalPassingMaterial,'body'>|{status:'no_material';policy_version:1};
export function validPassingMaterialAvailability(x:unknown):x is PassingMaterialAvailability{
  if(!x||typeof x!=='object'||Array.isArray(x))return false;
  const r=x as Record<string,unknown>;
  if(Object.hasOwn(r,'body'))return false;
  if(r.status==='no_material')return validPassingMaterial(r);
  return Object.keys(r).length===9&&validPassingMaterial({...r,body:'Approved educational material. '.repeat(4)});
}
export function availabilityPreview(r:PassingMaterialAvailability|null,p:OptionalPassingPractice):PassingMaterialPreview|null{
  return r?.status==='optional_material'&&r.focus===p.focus&&r.assignment_id===p.assignment_id&&
    r.unit_version_id===p.unit_version_id&&r.scenario_version_id===p.scenario_version_id?
    {content_id:r.content_id,revision_id:r.revision_id,title:r.title}:null;
}

export type MaterialAcknowledgmentTarget=Pick<OptionalPassingMaterial,'assignment_id'|'unit_version_id'|'revision_id'>;
export type MaterialAcknowledgment={status:'available';acknowledged:boolean}&MaterialAcknowledgmentTarget|{status:'no_material'};
export function validMaterialAcknowledgment(x:unknown):x is MaterialAcknowledgment{
  if(!x||typeof x!=='object'||Array.isArray(x))return false;
  const r=x as Record<string,unknown>;
  if(!Object.hasOwn(r,'status'))return false;
  if(r.status==='no_material')return Object.keys(r).length===1;
  return r.status==='available'&&Object.keys(r).length===5&&
    ['assignment_id','unit_version_id','revision_id','acknowledged'].every(k=>Object.hasOwn(r,k))&&
    guid(r.assignment_id)&&guid(r.unit_version_id)&&guid(r.revision_id)&&typeof r.acknowledged==='boolean';
}
export function acknowledgmentTarget(p:OptionalPassingPractice,revision:string):MaterialAcknowledgmentTarget{
  return {assignment_id:p.assignment_id,unit_version_id:p.unit_version_id,revision_id:revision};
}
export function acknowledgedFor(r:MaterialAcknowledgment|null,target:MaterialAcknowledgmentTarget):boolean|null{
  return r?.status==='available'&&r.assignment_id===target.assignment_id&&
    r.unit_version_id===target.unit_version_id&&r.revision_id===target.revision_id?r.acknowledged:null;
}
