import {validMemberTrainingSummary} from './academy-training-drills.ts';

export type TrainingIntensity=''|'low'|'medium'|'high';
export interface TrainingMetadata {intensity?:TrainingIntensity;arrival_time?:string|null;themes?:string[]}
export const emptyTrainingMetadata=()=>({intensity:'' as TrainingIntensity,arrival_time:'',themes:[] as string[]});
export type TrainingPlanStatus='draft'|'archived';
export interface TrainingPlanDraft extends TrainingMetadata {
  id:string;organization_id:'lefteria_fc_academy';group_id:string;
  day:string;start_time:string;duration_minutes:number;
  title:string;location:string;notes:string;status:TrainingPlanStatus;version:number;drill_count?:number|null;submitted_version?:number|null;delivery_drill_count?:number;delivery_game_minutes?:number;delivery_complete?:boolean;
}
export interface TrainingPlanPage {
  organization_id:'lefteria_fc_academy';group_id:string;
  from:string;to:string;total:number;plans:TrainingPlanDraft[];
}
export interface TrainingPlanForm extends TrainingMetadata {
  day:string;start_time:string;duration_minutes:number;
  title:string;location:string;notes:string;
}
const uuid=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const date=/^\d{4}-\d{2}-\d{2}$/;
const clock=/^([01][0-9]|2[0-3]):[0-5][0-9]$/;
const isDate=(d:unknown):d is string=>typeof d==='string'&&date.test(d)&&
  !Number.isNaN(Date.parse(d))&&new Date(d).toISOString().slice(0,10)===d;
const rec=(x:unknown):x is Record<string,unknown>=>
  x!==null&&typeof x==='object'&&!Array.isArray(x);
const safe=(x:unknown,max:number,empty=false)=>typeof x==='string'&&
  x.length<=max&&(empty||x.length>0)&&!/[\x00-\x1f\x7f]/.test(x);
export function validTrainingMetadata(value:Record<string,unknown>,start:string):boolean{
  const {intensity,arrival_time,themes}=value;
  return (intensity===undefined||intensity===''||intensity==='low'||intensity==='medium'||intensity==='high')&&
    (arrival_time===undefined||arrival_time===null||arrival_time===''||
      (typeof arrival_time==='string'&&clock.test(arrival_time)&&arrival_time<=start))&&
    (themes===undefined||(Array.isArray(themes)&&themes.length<=12&&new Set(themes).size===themes.length&&
      themes.every(t=>typeof t==='string'&&safe(t,80)&&t===t.trim()&&!/[\x7f-\x9f]/.test(t))));
}
export function matchingTrainingMetadata(value:TrainingMetadata,expected:TrainingMetadata):boolean{
  return (expected.intensity===undefined||value.intensity===expected.intensity)&&
    (expected.arrival_time===undefined||(value.arrival_time??'')===(expected.arrival_time??''))&&
    (expected.themes===undefined||(Array.isArray(value.themes)&&value.themes.length===expected.themes.length&&
      value.themes.every((t,i)=>t===expected.themes?.[i])));
}
export function validTrainingPlanDraft(
  value:unknown,group:string
):value is TrainingPlanDraft {
  if(!rec(value))return false;
  return typeof value.id==='string'&&uuid.test(value.id)&&
    value.organization_id==='lefteria_fc_academy'&&value.group_id===group&&
    isDate(value.day)&&typeof value.start_time==='string'&&clock.test(value.start_time)&&
    validTrainingMetadata(value,value.start_time)&&
    Number.isSafeInteger(value.duration_minutes)&&
    (value.duration_minutes as number)>=15&&(value.duration_minutes as number)<=240&&
    safe(value.title,180)&&value.title===(value.title as string).trim()&&
    safe(value.location,200,true)&&safe(value.notes,2000,true)&&
    (value.status==='draft'||value.status==='archived')&&
    Number.isSafeInteger(value.version)&&(value.version as number)>=1&&
    (value.version as number)<=10000&&
    (value.delivery_complete===undefined||typeof value.delivery_complete==='boolean')&&
    (value.delivery_game_minutes===undefined||(Number.isSafeInteger(value.delivery_game_minutes)&&(value.delivery_game_minutes as number)>=0&&(value.delivery_game_minutes as number)<=240))&&
    (value.delivery_drill_count===undefined||(Number.isSafeInteger(value.delivery_drill_count)&&(value.delivery_drill_count as number)>=0&&(value.delivery_drill_count as number)<=24))&&
    (value.submitted_version===undefined||value.submitted_version===null||value.submitted_version===value.version)&&
    (value.drill_count===undefined||value.drill_count===null||(Number.isSafeInteger(value.drill_count)&&(value.drill_count as number)>=0&&(value.drill_count as number)<=24));
}
export function validTrainingPlanPage(
  value:unknown,group:string,from:string,to:string
):value is TrainingPlanPage {
  if(!rec(value)||value.organization_id!=='lefteria_fc_academy'||
    value.group_id!==group||value.from!==from||value.to!==to||
    !Number.isSafeInteger(value.total)||(value.total as number)<0||
    (value.total as number)>500||!Array.isArray(value.plans)||
    value.plans.length!==(value.total as number))return false;
  const ids=new Set<string>();
  return value.plans.every((row:unknown)=>{
    if(!validTrainingPlanDraft(row,group)||row.day<from||row.day>to||
      ids.has(row.id))return false;
    ids.add(row.id);return true;
  });
}
export function validTrainingPlanForm(value:TrainingPlanForm):boolean{
  return isDate(value.day)&&clock.test(value.start_time)&&
    Number.isSafeInteger(value.duration_minutes)&&
    value.duration_minutes>=20&&value.duration_minutes<=240&&
    safe(value.title,180)&&value.title===value.title.trim()&&
    safe(value.location,200,true)&&safe(value.notes,2000,true)&&validTrainingMetadata({...value},value.start_time);
}
export function matchingTrainingPlanWrite(
  value:unknown,group:string,id:string|undefined,
  version:number,status:TrainingPlanStatus
):value is TrainingPlanDraft {
  return validTrainingPlanDraft(value,group)&&
    (id===undefined||value.id===id)&&value.version===version&&
    value.status===status;
}

export interface TrainingPlanApprovals{
  organization_id:'lefteria_fc_academy';group_id:string;from:string;to:string;
  published:false;approvals:{id:string;approved_version:number}[];
}
export function validTrainingPlanApprovals(
  value:unknown,group:string,from:string,to:string,
  plans:readonly TrainingPlanDraft[]
):value is TrainingPlanApprovals{
  if(!rec(value)||value.organization_id!=='lefteria_fc_academy'||
    value.group_id!==group||value.from!==from||value.to!==to||
    value.published!==false||!Array.isArray(value.approvals)||
    value.approvals.length>plans.length)return false;
  const known=new Map(plans.map(p=>[p.id,p]));
  const seen=new Set<string>();
  return value.approvals.every((entry:unknown)=>{
    if(!rec(entry)||typeof entry.id!=='string'||seen.has(entry.id))return false;
    const plan=known.get(entry.id);
    if(!plan||plan.status!=='draft'||entry.approved_version!==plan.version)return false;
    seen.add(entry.id);
    return true;
  });
}
export function validTrainingPlanApprovalResult(
  value:unknown,plan:TrainingPlanDraft
):boolean{
  return rec(value)&&value.id===plan.id&&
    value.organization_id==='lefteria_fc_academy'&&
    value.approved_version===plan.version&&
    value.approval_status==='approved'&&value.published===false;
}

export interface TrainingDistributionPreview {
  id:string;organization_id:'lefteria_fc_academy';group_id:string;
  version:number;day:string;start_time:string;duration_minutes:number;
  title:string;location:string;eligible_player_count:number;
  human_approved:true;published:false;member_summary?:string;
}
export function validTrainingDistributionPreview(
  value:unknown,plan:TrainingPlanDraft
):value is TrainingDistributionPreview {
  if(!rec(value)||value.id!==plan.id||
    value.organization_id!=='lefteria_fc_academy'||value.group_id!==plan.group_id||
    value.version!==plan.version||value.day!==plan.day||
    value.start_time!==plan.start_time||value.duration_minutes!==plan.duration_minutes||
    value.title!==plan.title||value.location!==plan.location||
    value.human_approved!==true||value.published!==false||
    !Number.isSafeInteger(value.eligible_player_count)||
    (value.eligible_player_count as number)<0||
    (value.eligible_player_count as number)>100000)return false;
  const hasSummary=Object.hasOwn(value,'member_summary');
  const allowedKeys=new Set(['id','organization_id','group_id','version','day',
    'start_time','duration_minutes','title','location','eligible_player_count',
    'human_approved','published',...(hasSummary?['member_summary']:[])]);
  const keys=Object.keys(value);
  return keys.length===allowedKeys.size&&keys.every(key=>allowedKeys.has(key))&&
    (!hasSummary||(typeof plan.drill_count==='number'&&plan.drill_count>0&&validMemberTrainingSummary(value.member_summary)));
}

export interface TrainingPublicationRecord {
  id:string;event_id:string;published_version:number;
  is_cancelled:boolean;cancel_reason:string|null;
}
export interface TrainingPublicationsPage {
  organization_id:'lefteria_fc_academy';group_id:string;from:string;to:string;
  publications:TrainingPublicationRecord[];
}
export function validTrainingPublicationsPage(
  value:unknown,group:string,from:string,to:string,
  plans:readonly TrainingPlanDraft[]
):value is TrainingPublicationsPage {
  if(!rec(value)||value.organization_id!=='lefteria_fc_academy'||
    value.group_id!==group||value.from!==from||value.to!==to||
    !Array.isArray(value.publications)||value.publications.length>plans.length)return false;
  const known=new Map(plans.map(p=>[p.id,p]));
  const seen=new Set<string>();
  return value.publications.every((row:unknown)=>{
    if(!rec(row)||typeof row.id!=='string'||seen.has(row.id))return false;
    const plan=known.get(row.id);
    if(!plan||row.published_version!==plan.version||
      row.event_id!=='os-training-'+row.id||
      typeof row.is_cancelled!=='boolean'||
      (row.is_cancelled ? (
        typeof row.cancel_reason!=='string'||
        row.cancel_reason.length<8||row.cancel_reason.length>500||
        row.cancel_reason!==row.cancel_reason.trim()||
        /[\x00-\x1f\x7f]/.test(row.cancel_reason)
      ) : row.cancel_reason!==null))return false;
    seen.add(row.id);return true;
  });
}
export function validPublishedTrainingResult(
  value:unknown,plan:TrainingPlanDraft
):value is {id:string;event_id:string;published_version:number;
  organization_id:'lefteria_fc_academy';event_type:'training';
  published:true;notifications_sent:false} {
  return rec(value)&&value.id===plan.id&&
    value.organization_id==='lefteria_fc_academy'&&
    value.event_id==='os-training-'+plan.id&&
    value.event_type==='training'&&value.published_version===plan.version&&
    value.published===true&&value.notifications_sent===false;
}

export function validTrainingCancellationResult(
  value:unknown,plan:TrainingPlanDraft,reason:string
):boolean{
  return rec(value)&&value.id===plan.id&&
    value.organization_id==='lefteria_fc_academy'&&
    value.event_id==='os-training-'+plan.id&&
    value.published_version===plan.version&&
    value.cancelled===true&&value.cancel_reason===reason&&
    value.notifications_sent===false;
}

export function validTrainingSubmission(value:unknown,plan:TrainingPlanDraft):boolean{
  return rec(value)&&Object.keys(value).length===6&&value.id===plan.id&&value.organization_id===plan.organization_id&&
    value.group_id===plan.group_id&&value.submitted_version===plan.version&&value.submitted===true&&value.published===false;
}

export type TrainingWorkflowStatus='draft'|'submitted'|'approved'|'published'|'cancelled'|'archived';
export function trainingWorkflowStatus(plan:TrainingPlanDraft,approved:ReadonlySet<string>,publications:ReadonlyMap<string,TrainingPublicationRecord>):TrainingWorkflowStatus{
 const publication=publications.get(plan.id);
 if(publication?.is_cancelled)return 'cancelled';
 if(publication)return 'published';
 if(plan.status==='archived')return 'archived';
 if(approved.has(plan.id))return 'approved';
 return plan.submitted_version===plan.version?'submitted':'draft';
}
const searchText=(s:string)=>s.normalize('NFD').replace(/\p{M}/gu,'').toLocaleLowerCase('el-CY').trim();
export function trainingPlanMatches(plan:TrainingPlanDraft,query:string):boolean{
 const terms=searchText(query).split(/\s+/).filter(Boolean);
 const haystack=searchText([plan.title,plan.location,plan.day,plan.start_time,...(plan.themes??[])].join(' '));
 return terms.every(term=>haystack.includes(term));
}
export function trainingWorkflowRows(plans:readonly TrainingPlanDraft[],approvedIds:readonly string[],publications:readonly TrainingPublicationRecord[],status:TrainingWorkflowStatus|'all',query:string){
 const approved=new Set(approvedIds),byId=new Map(publications.map(p=>[p.id,p]));
 const counts:Record<TrainingWorkflowStatus|'all',number>={all:plans.length,draft:0,submitted:0,approved:0,published:0,cancelled:0,archived:0};
 const rows=plans.map(plan=>({plan,status:trainingWorkflowStatus(plan,approved,byId)}));
 for(const row of rows)counts[row.status]++;
 return {counts,rows:rows.filter(row=>(status==='all'||row.status===status)&&trainingPlanMatches(row.plan,query))
   .sort((a,b)=>a.plan.day.localeCompare(b.plan.day)||a.plan.start_time.localeCompare(b.plan.start_time)||a.plan.id.localeCompare(b.plan.id))};
}
