import type {HubOrganization} from './hub-editorial.ts';

export const enrollmentKinds={
  academy_player:'Ακαδημία', first_team_player:'Πρώτη ομάδα', fan_player:'Εξωτερικός μαθητής'
} as const;
export const pauseReasons={
  school_review:'Έλεγχος συμμετοχής',learner_request:'Αίτημα μαθητή',safeguarding:'Προστασία μαθητή'
} as const;
export const positions:Record<string,string>={
  all:'Όλες οι θέσεις',goalkeeper:'Τερματοφύλακας',defender:'Αμυντικός',fullback:'Πλάγιος αμυντικός',
  midfielder:'Μέσος',winger:'Εξτρέμ',striker:'Επιθετικός'
};
export type Learner={
  learner_id:string;organization_id:HubOrganization;display_name:string;kind:keyof typeof enrollmentKinds;
  access:'active'|'paused';revision:number;age_band:string|null;position:string|null;
  started_at:string|null;joined_at:string;assigned_units:number;completed_lessons:number;assessments:number;
};
export type Directory={organization_id:HubOrganization,total:number,active:number,paused:number,items:Learner[]};
export type LearnerSearch={organization_id:HubOrganization,status:'all'|'active'|'paused',
  kind:'all'|Learner['kind'],q:string,offset:number,limit:number};
export type Unit={unit_number:number;title:string;lesson_count:number;completed_lessons:number;assessed:boolean;released_at:string};
export type AccessEvent={action:'pause'|'resume';reason:keyof typeof pauseReasons|'resolved';revision:number;occurred_at:string};
export type Profile={organization_id:HubOrganization;learner:Learner;units:Unit[];history:AccessEvent[]};
const count=(n:unknown)=>typeof n==='number'&&Number.isSafeInteger(n)&&n>=0;
const date=(v:unknown)=>typeof v==='string'&&Number.isFinite(Date.parse(v));
function valid(row:Learner,owner:HubOrganization){
  return row&&row.organization_id===owner&&typeof row.learner_id==='string'&&
    /^[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12}$/i.test(row.learner_id)&&
    typeof row.display_name==='string'&&/^PX-[A-F0-9]{12}$/.test(row.display_name)&&
    Object.hasOwn(enrollmentKinds,row.kind)&&(row.kind==='first_team_player')===(owner==='lefteria_fc')&&
    (row.access==='paused'||row.access==='active')&&
    count(row.revision)&&count(row.assessments)&&count(row.assigned_units)&&count(row.completed_lessons)&&
    (row.started_at===null||date(row.started_at))&&date(row.joined_at)&&
    (row.age_band===null||typeof row.age_band==='string'&&row.age_band.length<=18)&&
    (row.position===null||Object.hasOwn(positions,row.position));
}
export function directory(data:unknown,query:LearnerSearch){
  const page=data as Directory;
  if(!page||page.organization_id!==query.organization_id||![page.total,page.active,page.paused].every(count)||
     page.active+page.paused!==page.total||!Array.isArray(page.items))return null;
  const total=query.status==='all'?page.total:page[query.status];
  if(page.items.length!==Math.max(0,Math.min(query.limit,total-query.offset)))return null;
  const ids=new Set<string>();
  for(const item of page.items){
    if(!valid(item,query.organization_id)||ids.has(item.learner_id)||
      query.status!=='all'&&item.access!==query.status||query.kind!=='all'&&item.kind!==query.kind)return null;
    if(query.q&&!item.display_name.replaceAll('-','').includes(query.q.toUpperCase().replaceAll('-','')))return null;
    ids.add(item.learner_id);
  }
  return page;
}
export function profile(data:unknown,owner:HubOrganization,id:string){
  const detail=data as Profile;
  if(!detail||detail.organization_id!==owner||!valid(detail.learner,owner)||detail.learner.learner_id!==id||
    !Array.isArray(detail.units)||!Array.isArray(detail.history)||detail.history.length>50)return null;
  for(const row of detail.units){
    if(!row||!count(row.unit_number)||typeof row.title!=='string'||!row.title.trim()||!date(row.released_at)||
      !count(row.lesson_count)||!count(row.completed_lessons)||row.completed_lessons>row.lesson_count||
      typeof row.assessed!=='boolean')return null;
  }
  for(const event of detail.history){
    if(!event||!count(event.revision)||!date(event.occurred_at)||
      !(event.action==='pause'&&Object.hasOwn(pauseReasons,event.reason)||
        event.action==='resume'&&event.reason==='resolved'))return null;
  }
  return detail;
}

// These are subsets of the current response. Only the server knows directory totals.
export const progressLabels={
  all:'Όλοι οι μαθητές',unassigned:'Χωρίς ανάθεση',untouched:'Χωρίς ολοκληρωμένο μάθημα',
  studying:'Με μαθήματα, χωρίς αξιολόγηση',assessed:'Με αξιολόγηση'
} as const;
export type ProgressFilter=keyof typeof progressLabels;
export function pageProgress(rows:readonly Learner[],filter:ProgressFilter,id?:string){
  const counts={all:rows.length,unassigned:0,untouched:0,studying:0,assessed:0};
  const items=rows.filter(row=>{
    const key=row.assessments?'assessed':row.completed_lessons?'studying':row.assigned_units?'untouched':'unassigned';
    counts[key]++;
    return filter==='all'||filter===key;
  });
  const index=items.findIndex(row=>row.learner_id===id);
  return {counts,items,index,previous:index>0?items[index-1]:null,next:index>=0?items[index+1]??null:null};
}

export const unitLabels={
  all:'Όλες οι ενότητες',incomplete:'Με εκκρεμή μαθήματα',
  studied:'Όλα τα μαθήματα, χωρίς αξιολόγηση',assessed:'Αξιολογημένες'
} as const;
export type UnitFilter=keyof typeof unitLabels;
export function unitProgress(units:readonly Unit[],filter:UnitFilter){
  const counts={all:units.length,incomplete:0,studied:0,assessed:0};
  let lessons=0,completed=0;
  const items=units.filter(unit=>{
    lessons+=unit.lesson_count;
    completed+=unit.completed_lessons;
    const incomplete=unit.completed_lessons<unit.lesson_count;
    const studied=unit.lesson_count>0&&!incomplete&&!unit.assessed;
    if(incomplete)counts.incomplete++;
    if(studied)counts.studied++;
    if(unit.assessed)counts.assessed++;
    return filter==='all'||filter==='incomplete'&&incomplete||filter==='studied'&&studied||
      filter==='assessed'&&unit.assessed;
  });
  return {items,counts,lessons,completed,remaining:lessons-completed};
}
