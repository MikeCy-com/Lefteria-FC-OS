import { isCalendarDate } from './calendar.ts';

export type TrainingFee = {
  id:string;player_id:string;child_name:string;fee_month:string;
  amount_cents:number;currency:'EUR';status:'issued'|'paid'|'review_required';
  payment_status:string;checkout_url:string|null;due_date:string;
};
export type TrainingFeePreferences = {
  preferred_day:number;save_card_requested:boolean;
  automatic_collection_requested:boolean;automatic_collection_active:false;
  saved_card_available:false;
};

export type ParentTrainingFees = TrainingFeePreferences & { fees:TrainingFee[] };

export function trainingFeeSummary(fees: readonly TrainingFee[]) {
  return {
    billedMonths: new Set(fees.map(fee => fee.fee_month)).size,
    outstandingCents: fees.reduce((total, fee) => fee.status === 'issued' ? total + fee.amount_cents : total, 0)
  };
}

/** Child choices use current, server-authorized family or fee responses.
 * Names are display labels, never financial identities. */
export function parentFinanceChildren(fees:readonly TrainingFee[],family:readonly {id:string;name:string}[]=[]){
  const children=new Map<string,string>();
  for(const child of family)children.set(child.id,child.name.trim()||'Παιδί');
  for(const fee of fees)if(!children.has(fee.player_id))children.set(fee.player_id,fee.child_name.trim()||'Παιδί');
  const counts=new Map<string,number>(),seen=new Map<string,number>();
  for(const name of children.values())counts.set(name,(counts.get(name)??0)+1);
  return [...children].map(([id,name])=>{
    const order=(seen.get(name)??0)+1;seen.set(name,order);
    return {id,name,label:(counts.get(name)??0)>1?name+' ('+order+')':name};
  });
}
/** A completed family read authorizes only its own financial read lifetime.
 * Invalidation is monotonic, even if an identical family later becomes ready. */
export function createParentFinanceScopeGuard(){
  let actor:string|null=null,family:unknown=null,epoch=0;
  return {
    observe(nextActor:string|null,nextFamily:unknown){
      const verified=nextActor!==null&&nextFamily!=null?nextFamily:null;
      if(actor===nextActor&&family===verified)return false;
      actor=nextActor;family=verified;epoch++;
      return true;
    },
    capture(){return family===null?null:epoch;},
    current(marker:number|null){return marker!==null&&family!==null&&marker===epoch;}
  };
}

export type ParentFeeBucket='due'|'upcoming'|'pending'|'review'|'paid';

/** The canonical invoice status, not a hosted checkout result, proves payment.
 * Pending settlement and review are never classified as payable again. */
export function parentFeeBucket(fee:TrainingFee,today:string):ParentFeeBucket{
  if(fee.status==='paid')return 'paid';
  if(fee.status==='review_required'||fee.payment_status==='review_required'||fee.payment_status==='paid')return 'review';
  if(fee.payment_status==='awaiting_settlement'||fee.payment_status==='initiating')return 'pending';
  return fee.due_date<=today?'due':'upcoming';
}
export function parentFinanceView(fees:readonly TrainingFee[],playerId:string|null,today:string){
  if(!isCalendarDate(today))throw new Error('Invalid finance calendar date');
  const selected=fees.filter(fee=>playerId===null||fee.player_id===playerId);
  const groups:Record<ParentFeeBucket,TrainingFee[]>={due:[],upcoming:[],pending:[],review:[],paid:[]};
  for(const fee of selected)groups[parentFeeBucket(fee,today)].push(fee);
  for(const bucket of ['due','upcoming','pending','review'] as const)
    groups[bucket].sort((a,b)=>a.due_date.localeCompare(b.due_date)||a.id.localeCompare(b.id));
  groups.paid.sort((a,b)=>b.fee_month.localeCompare(a.fee_month)||a.id.localeCompare(b.id));
  const sum=(rows:readonly TrainingFee[])=>rows.reduce((total,row)=>total+row.amount_cents,0);
  return {fees:selected,groups,dueCents:sum(groups.due),upcomingCents:sum(groups.upcoming),
    pendingCents:sum(groups.pending),reviewCents:sum(groups.review),paidCents:sum(groups.paid),
    openCents:sum(selected.filter(fee=>fee.status!=='paid'))};
}

const uuid=/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const month=/^20\d{2}-(?:0[1-9]|1[0-2])-01$/;
const date=/^20\d{2}-(?:0[1-9]|1[0-2])-(?:0[1-9]|[12]\d|3[01])$/;
const paymentStates=['not_created','initiating','ready','awaiting_settlement','paid','failed','review_required'];

export function payablHostedLink(url:unknown):url is string {
  if(typeof url!=='string'||url.length>2048)return false;
  try {
    const parsed=new URL(url);
    return parsed.protocol==='https:' && !parsed.username && !parsed.password &&
      parsed.port==='' && (parsed.hostname==='sandbox.payabl.com' ||
      parsed.hostname==='pay4.sandbox.payabl.com');
  } catch {return false;}
}

export function validTrainingFee(value:unknown):value is TrainingFee {
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const f=value as Record<string,unknown>;
  return typeof f.id==='string'&&uuid.test(f.id) &&
    typeof f.player_id==='string'&&f.player_id.length>0&&f.player_id.length<=128 &&
    typeof f.child_name==='string'&&f.child_name.length<=200 &&
    typeof f.fee_month==='string'&&month.test(f.fee_month) &&
    typeof f.due_date==='string'&&date.test(f.due_date)&&isCalendarDate(f.due_date) &&
    typeof f.amount_cents==='number'&&Number.isSafeInteger(f.amount_cents) &&
      f.amount_cents>=1&&f.amount_cents<=100000000 &&
    f.currency==='EUR' &&
    (f.status==='issued'||f.status==='paid'||f.status==='review_required') &&
    typeof f.payment_status==='string'&&paymentStates.includes(f.payment_status) &&
    (f.checkout_url===null ||
       (f.status==='issued' && f.payment_status==='ready' && payablHostedLink(f.checkout_url)));
}

export function validTrainingFeePreferences(value:unknown):value is TrainingFeePreferences {
  if(!value||typeof value!=='object'||Array.isArray(value))return false;
  const row=value as Record<string,unknown>;
  return typeof row.preferred_day==='number'&&Number.isInteger(row.preferred_day) &&
      row.preferred_day>=1&&row.preferred_day<=31 &&
    typeof row.save_card_requested==='boolean' &&
    typeof row.automatic_collection_requested==='boolean' &&
    row.automatic_collection_active===false&&row.saved_card_available===false;
}

export function validParentTrainingFees(value:unknown):value is ParentTrainingFees {
  return validTrainingFeePreferences(value) && 'fees' in value &&
    Array.isArray(value.fees) && value.fees.length <= 100 && value.fees.every(validTrainingFee) &&
    new Set(value.fees.map(fee=>fee.id.toLowerCase())).size===value.fees.length;
}
