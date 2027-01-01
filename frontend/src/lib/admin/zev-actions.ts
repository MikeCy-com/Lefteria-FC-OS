import type {components} from '../api/schema';
import {agentTopics} from './playerx-agents.ts';

type S=components['schemas'];
export type ActionCommand=S['ZevActionCommand'];
export type ActionName='academy_fee_report'|'footvers_safety_report'|'playerx_draft';
type Numeric<T>={[K in keyof T]:number};
type Training=Numeric<S['ZevTrainingSummary']>;
type General=Numeric<S['ZevGeneralSummary']>;
type Safety=Numeric<S['ZevSafetyResult']>;
type Draft=Omit<S['ZevDraftResult'],'age_min'|'age_max'|'agent_revision'>&{age_min:number;age_max:number;agent_revision:number};
export type ActionReceipt=Omit<S['ZevActionReceipt'],'expected_revision'|'fees'|'safety'|'draft'>&{
  expected_revision:number|null;fees:{currency:string;training:Training;general:General}|null;safety:Safety|null;draft:Draft|null;
};
export type ActionBoard={total:number;receipts:ActionReceipt[]};
export type ActionSelection={goal:string;planId:string};

export const actionLabels:Record<ActionName,string>={
  academy_fee_report:'Μηνιαία οικονομική αναφορά Ακαδημίας',
  footvers_safety_report:'Αναφορά ασφάλειας FootVers',
  playerx_draft:'Δημιουργία προσχεδίου PlayerX'
};
export function actionForGoal(goal:string):ActionName|null{
  return goal==='club_finance'?'academy_fee_report':goal==='footvers_review'?'footvers_safety_report':
    goal==='playerx_content'?'playerx_draft':null;
}
const rec=(v:unknown,keys:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&
  !Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(v:unknown,min=0,max=Number.MAX_SAFE_INTEGER):v is number=>
  typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const id=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(v)&&
  v!=='00000000-0000-0000-0000-000000000000';
const month=(v:unknown):v is string=>typeof v==='string'&&/^(20[2-9][0-9]|2100)-(0[1-9]|1[0-2])-01$/.test(v);
const time=(v:unknown)=>typeof v==='string'&&Number.isFinite(Date.parse(v));
export function validActionCommand(v:unknown):v is ActionCommand{
  if(!rec(v,['request_id','plan_id','action','month','agent','expected_revision','confirmed'])||
    !id(v.request_id)||!(v.plan_id===null||id(v.plan_id)))return false;
  if(v.action==='academy_fee_report')return month(v.month)&&v.agent===null&&v.expected_revision===null&&v.confirmed===false;
  if(v.action==='footvers_safety_report')return v.month===null&&v.agent===null&&v.expected_revision===null&&v.confirmed===false;
  return v.action==='playerx_draft'&&v.month===null&&typeof v.agent==='string'&&Object.hasOwn(agentTopics,v.agent)&&
    number(v.expected_revision,1,Number.MAX_SAFE_INTEGER-1)&&v.confirmed===true;
}
function numeric(v:unknown,keys:readonly string[]):v is Record<string,number>{
  return rec(v,keys)&&keys.every(key=>number(v[key]));
}
function fees(v:unknown):boolean{
  if(!rec(v,['currency','training','general'])||v.currency!=='EUR')return false;
  const t=v.training,g=v.general;
  return numeric(t,['issued_count','cancelled_count','cancelled_cents','issued_cents','paid_cents','open_cents','review_cents'])&&
    numeric(g,['issued_count','issued_cents','collected_cents','outstanding_cents','overdue_count'])&&
    t.paid_cents+t.open_cents+t.review_cents===t.issued_cents&&g.overdue_count<=g.issued_count;
}
function safety(v:unknown):boolean{
  return numeric(v,['total','urgent','unassigned'])&&v.urgent<=v.total&&v.unassigned<=v.total;
}
function draft(v:unknown,request:string,revision:number):boolean{
  return rec(v,['brief_id','status','agent_revision','age_min','age_max','language'])&&v.brief_id===request&&
    v.status==='pending'&&v.agent_revision===revision+1&&number(v.age_min,6,18)&&number(v.age_max,v.age_min,18)&&
    (v.language==='el'||v.language==='en');
}
export function actionReceipt(v:unknown):ActionReceipt|null{
  if(!rec(v,['id','plan_id','action','month','agent','expected_revision','created_at','fees','safety','draft'])||
    !time(v.created_at)||!validActionCommand({request_id:v.id,plan_id:v.plan_id,action:v.action,month:v.month,
      agent:v.agent,expected_revision:v.expected_revision,confirmed:v.action==='playerx_draft'}))return null;
  const valid=v.action==='academy_fee_report'?fees(v.fees)&&v.safety===null&&v.draft===null:
    v.action==='footvers_safety_report'?safety(v.safety)&&v.fees===null&&v.draft===null:
    v.action==='playerx_draft'&&typeof v.id==='string'&&typeof v.expected_revision==='number'&&
      draft(v.draft,v.id,v.expected_revision)&&v.fees===null&&v.safety===null;
  return valid?v as unknown as ActionReceipt:null;
}
export function receiptMatches(r:ActionReceipt,c:ActionCommand):boolean{
  return r.id===c.request_id&&r.plan_id===c.plan_id&&r.action===c.action&&r.month===c.month&&
    r.agent===c.agent&&r.expected_revision===c.expected_revision;
}
export function actionBoard(v:unknown):ActionBoard|null{
  if(!rec(v,['total','receipts'])||!number(v.total,0,10000)||!Array.isArray(v.receipts)||
    v.receipts.length!==Math.min(v.total,30))return null;
  const receipts=v.receipts.map(actionReceipt);
  return receipts.every(r=>r!==null)&&new Set(receipts.map(r=>r?.id)).size===receipts.length?v as unknown as ActionBoard:null;
}
