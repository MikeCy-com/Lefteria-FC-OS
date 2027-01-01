import type {components} from '../api/schema';
import {releaseReportFresh,releaseHealthFresh,type ReleaseBoard} from './zev-release-status.ts';
type Wire=components['schemas']['ZevReleaseRequestView'];
export type ReleaseAction='deploy'|'pause'|'rollback';
export type ReleaseRequest=Omit<Wire,'revision'|'report_sequence'|'action'> & {
  revision:number;report_sequence:number;action:ReleaseAction;
};
export type ReleaseRequests={enabled:boolean;requests:ReleaseRequest[]};
export type RequestCommand=components['schemas']['ZevReleaseRequestCommand'];
export const releaseActionLabels={deploy:'Αίτημα εγκατάστασης',pause:'Αίτημα παύσης',rollback:'Αίτημα επαναφοράς'} as const;
export const requestStateLabels={pending_review:'Αναμονή ανεξάρτητου ελέγχου',reviewed:'Ελέγχθηκε από τον host — όχι εκτέλεση',
  declined:'Απορρίφθηκε',cancelled:'Ακυρώθηκε',expired:'Έληξε',
  execution_claimed:'Δεσμεύτηκε για μία εκτέλεση · αποτέλεσμα άγνωστο',
  execution_dispatched:'Η εντολή ολοκληρώθηκε · αναμένεται έλεγχος λειτουργίας',
  execution_paused:'Η παύση μελλοντικών ενεργειών επιβεβαιώθηκε',
  execution_unconfirmed:'Μη επιβεβαιωμένη εκτέλεση · απαιτείται έλεγχος'} as const;
const rec=(v:unknown,keys:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(v:unknown,min:number):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min;
const id=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
const hash=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{64}$/.test(v);
const time=(v:unknown):v is string=>typeof v==='string'&&Number.isFinite(Date.parse(v))&&Date.parse(v)>0;
export function releaseRequest(v:unknown):ReleaseRequest|null{
  if(!rec(v,['request_id','release_id','plan_sha256','revision','report_sequence','action','state','requested_at','expires_at','resolved_at'])||
    !id(v.request_id)||!id(v.release_id)||!hash(v.plan_sha256)||!number(v.revision,0)||!number(v.report_sequence,1)||
    typeof v.action!=='string'||!Object.hasOwn(releaseActionLabels,v.action)||
    typeof v.state!=='string'||!Object.hasOwn(requestStateLabels,v.state)||!time(v.requested_at)||!time(v.expires_at)||
    Date.parse(v.expires_at)<=Date.parse(v.requested_at)||Date.parse(v.expires_at)-Date.parse(v.requested_at)>300000)return null;
  if((v.state==='execution_paused'&&v.action!=='pause')||
    (v.state==='execution_dispatched'&&v.action==='pause'))return null;
  if(v.state==='pending_review'?v.resolved_at!==null:(!time(v.resolved_at)||
    Date.parse(v.resolved_at)<Date.parse(v.requested_at)||Date.parse(v.resolved_at)>Date.parse(v.expires_at)))return null;
  return v as unknown as ReleaseRequest;
}
export function releaseRequests(v:unknown):ReleaseRequests|null{
  if(!rec(v,['enabled','requests'])||typeof v.enabled!=='boolean'||!Array.isArray(v.requests)||v.requests.length>50)return null;
  const rows=v.requests.map(releaseRequest);
  if(rows.some(r=>r===null))return null;
  const requests=rows as ReleaseRequest[];
  if(new Set(requests.map(r=>r.request_id)).size!==requests.length||
    requests.some((r,i)=>i>0&&Date.parse(r.requested_at)>Date.parse(requests[i-1].requested_at)))return null;
  return {enabled:v.enabled,requests};
}
export function pendingReleaseRequest(r:ReleaseRequest,now=Date.now()){
  return r.state==='pending_review'&&Date.parse(r.expires_at)>now;
}
export function cancellableReleaseRequest(r:ReleaseRequest,now=Date.now()){
  return (r.state==='pending_review'||r.state==='reviewed')&&Date.parse(r.expires_at)>now;
}
export function blockingReleaseRequest(r:ReleaseRequest,now=Date.now()){
  return cancellableReleaseRequest(r,now)||r.state==='execution_claimed'||r.state==='execution_unconfirmed';
}
export function canRequestRelease(board:ReleaseBoard|null,action:ReleaseAction,now=Date.now()):boolean{
  const r=board?.latest;
  if(!board?.fresh||!r||!releaseReportFresh(r,now)||r.revision===null||!r.execution_enabled)return false;
  if(action==='pause')return !['deployment_in_progress','rollback_in_progress','rolled_back'].includes(r.state);
  const o=r.observation;
  if(!o||!releaseHealthFresh(board,now))return false;
  const health=Object.values(o.health);
  return action==='deploy'?r.state==='ready'&&Date.parse(r.approval_expires_at)>now&&o.release_id!==r.release_id&&
    o.source_sha===r.previous_sha&&health.every(s=>s==='healthy'):
    action==='rollback'&&r.state==='rollback_required'&&r.auto_rollback&&!r.rollback_attempted&&o.release_id===r.release_id&&
    o.source_sha===r.source_sha&&health.every(s=>s==='healthy'||s==='failed')&&health.includes('failed');
}
export function releaseRequestCommand(board:ReleaseBoard|null,action:ReleaseAction,requestId:string,now=Date.now()):RequestCommand|null{
  if(!canRequestRelease(board,action,now)||!id(requestId)||!board?.latest||board.latest.revision===null)return null;
  const r=board.latest;
  return {request_id:requestId,release_id:r.release_id,plan_sha256:r.plan_sha256,revision:r.revision,
    report_sequence:r.sequence,action,consent:true};
}
export function requestMatchesReport(command:RequestCommand,board:ReleaseBoard|null,now=Date.now()){
  const current=releaseRequestCommand(board,command.action as ReleaseAction,command.request_id,now);
  return !!current&&command.consent===true&&current.release_id===command.release_id&&current.plan_sha256===command.plan_sha256&&
    current.revision===command.revision&&current.report_sequence===command.report_sequence;
}
export function requestMatchesResponse(command:RequestCommand,row:ReleaseRequest){
  return row.request_id===command.request_id&&row.release_id===command.release_id&&row.plan_sha256===command.plan_sha256&&
    row.revision===command.revision&&row.report_sequence===command.report_sequence&&row.action===command.action;
}
