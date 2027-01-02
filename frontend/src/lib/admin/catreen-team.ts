import {createApiClient} from '../api/client.ts';
import {AccessChanged} from './assistant-knowledge.ts';

export const teamRoles=['manager','researcher','developer','reviewer'] as const;
export type TeamRole=typeof teamRoles[number];
export const teamRoleNames:Record<TeamRole,string>={manager:'Διευθυντής τμήματος',researcher:'Ερευνητής',developer:'Προγραμματιστής',reviewer:'Ελεγκτής ποιότητας'};
export const teamTopics={python_async:'Python · ασύγχρονος κώδικας',aspnet_background:'ASP.NET · εργασίες παρασκηνίου',
  postgres_queries:'PostgreSQL · γρήγορα ερωτήματα',svelte_state:'Svelte · κατάσταση εφαρμογής',sveltekit_loading:'SvelteKit · φόρτωση δεδομένων',
  typescript_types:'TypeScript · τύποι',unity_performance:'Unity · απόδοση',greek_grammar:'Ελληνική γραμματική'} as const;
export type TeamTopic=keyof typeof teamTopics;
export type TeamDepartment={id:string;name:string};
export type TeamMember={id:string;department_id:string;name:string;role:TeamRole;appearance:'female'|'male';enabled:boolean};
export type TeamConfig={revision:number;departments:TeamDepartment[];members:TeamMember[]};
export type MeetingResult={outcome:'draft'|'needs_revision'|'failed';draft:string|null;evidence:string|null;
  stages:{role:TeamRole;state:'completed'|'needs_revision'|'failed'|'skipped';summary:string}[];
  sources:{url:string;title:string;version:string;retrieved_at:string}[];next_step:'review_proposal'|'collect_evidence'|'retry_new_meeting'};
export type TeamMeeting={id:string;department_id:string;department_name:string;team_revision:number;topic:TeamTopic;language:'el-GR'|'en-US';
  status:'reserved'|'draft'|'needs_revision'|'failed'|'unconfirmed';requested_at:string;finished_at:string|null;participants:TeamMember[];result:MeetingResult|null};
export type TeamBoard={provider_enabled:boolean;team:TeamConfig;meetings:TeamMeeting[]};
const uuid=(value:unknown):value is string=>typeof value==='string'&&/^[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12}$/iu.test(value);
const record=(value:unknown):value is Record<string,unknown>=>!!value&&typeof value==='object'&&!Array.isArray(value);
const text=(value:unknown,max:number):value is string=>typeof value==='string'&&value.length>0&&value.length<=max&&!/[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/u.test(value);
const revision=(value:unknown):value is number=>Number.isSafeInteger(value)&&(value as number)>=0;
const time=(value:unknown):value is string=>typeof value==='string'&&value.length<=40&&/(?:Z|\+00:00)$/u.test(value)&&Number.isFinite(Date.parse(value));
const oneOf=<T extends string>(value:unknown,values:readonly T[]):value is T=>typeof value==='string'&&values.includes(value as T);
const member=(value:unknown):value is TeamMember=>record(value)&&uuid(value.id)&&uuid(value.department_id)&&text(value.name,60)&&
  oneOf(value.role,teamRoles)&&oneOf(value.appearance,['female','male'])&&typeof value.enabled==='boolean';
export function validTeamConfig(value:unknown):value is TeamConfig{
  if(!record(value)||!revision(value.revision)||!Array.isArray(value.departments)||value.departments.length>8||
    !Array.isArray(value.members)||value.members.length>24)return false;
  if(!value.departments.every(row=>record(row)&&uuid(row.id)&&text(row.name,60))||!value.members.every(member))return false;
  const ids=new Set(value.departments.map(row=>row.id)),members=new Set(value.members.map(row=>row.id));
  if(ids.size!==value.departments.length||members.size!==value.members.length||value.members.some(row=>!ids.has(row.department_id)))return false;
  const enabled=value.members.filter(row=>row.enabled).map(row=>row.department_id+'/'+row.role);
  return new Set(enabled).size===enabled.length;
}
const source=(value:unknown)=>{
  if(!record(value)||!text(value.url,500)||!text(value.title,120)||!text(value.version,120)||!time(value.retrieved_at))return false;
  try{const u=new URL(value.url);return u.protocol==='https:'&&!u.username&&!u.password&&!u.hash;}catch{return false;}
};
function result(value:unknown):value is MeetingResult{
  return record(value)&&oneOf(value.outcome,['draft','needs_revision','failed'])&&
    (value.draft===null||text(value.draft,900))&&(value.evidence===null||text(value.evidence,100))&&
    Array.isArray(value.stages)&&value.stages.length===4&&value.stages.every((row,index)=>record(row)&&row.role===teamRoles[index]&&
      oneOf(row.state,['completed','needs_revision','failed','skipped'])&&text(row.summary,160))&&
    Array.isArray(value.sources)&&value.sources.length<=3&&value.sources.every(source)&&
    oneOf(value.next_step,['review_proposal','collect_evidence','retry_new_meeting']);
}
export function teamMeeting(value:unknown):TeamMeeting|null{
  if(!record(value)||!uuid(value.id)||!uuid(value.department_id)||!text(value.department_name,60)||!revision(value.team_revision)||
    !oneOf(value.topic,Object.keys(teamTopics))||!oneOf(value.language,['el-GR','en-US'])||
    !oneOf(value.status,['reserved','draft','needs_revision','failed','unconfirmed'])||!time(value.requested_at)||
    !(value.finished_at===null||time(value.finished_at))||!Array.isArray(value.participants)||value.participants.length!==4||
    !value.participants.every((row,index)=>member(row)&&row.role===teamRoles[index]&&row.department_id===value.department_id&&row.enabled)||
    new Set(value.participants.map(row=>row.id)).size!==4||!(value.result===null||result(value.result)))return null;
  if(value.result!==null&&(value.result.outcome!==value.status||value.finished_at===null))return null;
  if(value.result===null&&!['reserved','unconfirmed'].includes(value.status))return null;
  return value as TeamMeeting;
}
export function teamBoard(value:unknown):TeamBoard|null{
  if(!record(value)||typeof value.provider_enabled!=='boolean'||!validTeamConfig(value.team)||!Array.isArray(value.meetings)||
    value.meetings.length>32||!value.meetings.every(row=>teamMeeting(row))||new Set(value.meetings.map(row=>row.id)).size!==value.meetings.length)return null;
  return value as TeamBoard;
}
export function departmentReady(config:TeamConfig,departmentId:string){
  return teamRoles.every(role=>config.members.filter(row=>row.department_id===departmentId&&row.role===role&&row.enabled).length===1);
}
function options(signal:AbortSignal,timeout=15000){return {signal:AbortSignal.any([signal,AbortSignal.timeout(timeout)]),
  credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const};}
function verified<T>(response:{data?:T;response:Response},signal:AbortSignal){
  signal.throwIfAborted();
  if([401,403].includes(response.response.status))throw new AccessChanged();
  if(!response.response.ok||!response.data||document.hidden)throw Error('Team operation not confirmed');
  return response.data;
}
export async function readTeam(signal:AbortSignal){
  const response=await createApiClient({baseUrl:location.origin}).GET('/api/admin/zev/team',options(signal));
  const board=teamBoard(verified(response,signal));if(!board)throw Error('Invalid team board');return board;
}
export async function saveTeam(config:TeamConfig,signal:AbortSignal){
  if(!validTeamConfig(config))throw Error('Invalid team');
  const response=await createApiClient({baseUrl:location.origin}).PUT('/api/admin/zev/team',{...options(signal),
    headers:{'X-Lefteria-Admin':'1'},body:{expected_revision:config.revision,departments:config.departments,members:config.members}});
  const saved=verified(response,signal);
  const content=(value:TeamConfig)=>JSON.stringify({departments:value.departments.map(row=>({id:row.id,name:row.name})).sort((a,b)=>a.id.localeCompare(b.id)),
    members:value.members.map(row=>({id:row.id,department_id:row.department_id,name:row.name,role:row.role,appearance:row.appearance,enabled:row.enabled}))
      .sort((a,b)=>a.id.localeCompare(b.id))});
  if(!validTeamConfig(saved)||![config.revision,config.revision+1].includes(saved.revision)||content(saved)!==content(config))throw Error('Team save not confirmed');
  return saved;
}
export async function startTeamMeeting(config:TeamConfig,departmentId:string,topic:TeamTopic,language:'el-GR'|'en-US',requestId:string,signal:AbortSignal){
  if(!validTeamConfig(config)||!departmentReady(config,departmentId)||!uuid(requestId)||!Object.hasOwn(teamTopics,topic))throw Error('Team is not ready');
  const response=await createApiClient({baseUrl:location.origin}).POST('/api/admin/zev/team/meetings',{...options(signal,95000),
    headers:{'X-Lefteria-Admin':'1'},body:{request_id:requestId,expected_revision:config.revision,department_id:departmentId,topic,language}});
  const meeting=teamMeeting(verified(response,signal));
  if(!meeting||meeting.id!==requestId||meeting.department_id!==departmentId||meeting.team_revision!==config.revision||meeting.topic!==topic||meeting.language!==language)
    throw Error('Meeting receipt not confirmed');
  return meeting;
}
