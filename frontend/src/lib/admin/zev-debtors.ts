import type {components} from '../api/schema';
type S=components['schemas'];
export type DebtorRow=Omit<S['ZevDebtorRow'],'amount_cents'>&{amount_cents:number};
export type DebtorReport=Omit<S['ZevDebtorReport'],'rows'|'offset'|'next_offset'|'total'|'open_count'|'review_count'|'open_cents'|'review_cents'>&{
  rows:DebtorRow[];offset:number;next_offset:number|null;total:number;open_count:number;review_count:number;
  open_cents:number;review_cents:number;
};
const record=(v:unknown,keys:readonly string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const number=(v:unknown,min=0,max=Number.MAX_SAFE_INTEGER):v is number=>typeof v==='number'&&Number.isSafeInteger(v)&&v>=min&&v<=max;
const text=(v:unknown,max:number):v is string=>typeof v==='string'&&!!v.trim()&&v.length<=max&&!/[\x00-\x1f\x7f]/.test(v);
const id=(v:unknown):v is string=>typeof v==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(v)&&v!=='00000000-0000-0000-0000-000000000000';
export const validDebtorMonth=(v:string)=>/^(20[2-9][0-9]|2100)-(0[1-9]|1[0-2])$/.test(v);
export function debtorReport(v:unknown,month:string,offset:number):DebtorReport|null{
  if(!validDebtorMonth(month)||!number(offset,0,100000)||
    !record(v,['month','currency','offset','observed_at','total','open_count','review_count','open_cents','review_cents','next_offset','rows'])||
    v.month!==month+'-01'||v.currency!=='EUR'||v.offset!==offset||typeof v.observed_at!=='string'||
    !Number.isFinite(Date.parse(v.observed_at))||!number(v.total,0,2147483647)||!number(v.open_count)||!number(v.review_count)||
    v.open_count+v.review_count!==v.total||!number(v.open_cents)||!number(v.review_cents)||!Array.isArray(v.rows)||
    v.rows.length!==Math.min(100,Math.max(0,v.total-offset)))return null;
  const expectedNext=offset+100<v.total&&offset+100<=100000?offset+100:null;
  if(v.next_offset!==expectedNext)return null;
  const fees=new Set<string>(),players=new Set<string>();
  let open=0,review=0,openCents=0,reviewCents=0;
  for(const row of v.rows){
    if(!record(row,['fee_id','player_id','player_name','due_date','amount_cents','status'])||
      !id(row.fee_id)||!text(row.player_id,128)||!text(row.player_name,500)||
      typeof row.due_date!=='string'||!row.due_date.startsWith(month+'-')||
      !/^\d{4}-\d{2}-\d{2}$/.test(row.due_date)||!Number.isFinite(Date.parse(row.due_date))||
      new Date(row.due_date).toISOString().slice(0,10)!==row.due_date||
      !number(row.amount_cents,1,100000000)||(row.status!=='issued'&&row.status!=='review_required')||
      fees.has(row.fee_id)||players.has(row.player_id))return null;
    fees.add(row.fee_id);players.add(row.player_id);
    if(row.status==='issued'){open++;openCents+=row.amount_cents;}else{review++;reviewCents+=row.amount_cents;}
  }
  if(open>v.open_count||review>v.review_count||openCents>v.open_cents||reviewCents>v.review_cents||
    (v.rows.length===v.total&&(open!==v.open_count||review!==v.review_count||openCents!==v.open_cents||reviewCents!==v.review_cents)))return null;
  return v as unknown as DebtorReport;
}
