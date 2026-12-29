import type { components } from '../api/schema';
import { validId } from './footvers-business-review.ts';
import { checkFields } from './footvers-subscription-plans.ts';

export const revisionLimit = 60;
export const statuses = {
  draft:'Προσχέδιο', published:'Δημοσιευμένο', paused:'Σε παύση', archived:'Αρχειοθετημένο'
};
export const coverage = {
  missing:'Δεν έχει γίνει έλεγχος', paused:'Ο έλεγχος είναι σε παύση', stale:'Ο έλεγχος έληξε',
  incomplete:'Ελλιπής έλεγχος', current:'Ενημερωμένος έλεγχος'
};

type Totals = {pending_count:number; settled_count:number; reversed_count:number; net_cents:number};
type Revision = components['schemas']['FootVersPlanRevision'] & Totals & {
  revision:number; duration_days:number; amount_cents:number; status:keyof typeof statuses;
};
export type SubscriptionHistory = Omit<components['schemas']['FootVersSubscriptionHistory'],'history'> & Totals & {
  payment_status:keyof typeof coverage; history:Revision[];
};

const integer = (n:unknown,min:number,max=2_147_483_647):n is number =>
  typeof n==='number' && Number.isSafeInteger(n) && n>=min && n<=max;
const record = (value:unknown):value is Record<string,unknown> => !!value && typeof value==='object' && !Array.isArray(value);
const utc = (value:unknown):value is string => typeof value==='string' &&
  /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(value) &&
  Number.isFinite(Date.parse(value)) && new Date(value).toISOString().slice(0,19)===value.slice(0,19);

function validTotals(row:Record<string,unknown>):row is Record<string,unknown> & Totals {
  const {pending_count,settled_count,reversed_count,net_cents}=row;
  return integer(pending_count,0) && integer(settled_count,0) && integer(reversed_count,0,settled_count) &&
    integer(net_cents,settled_count-reversed_count,(settled_count-reversed_count)*1_000_000);
}

function validRevision(value:unknown):value is Revision {
  if (!record(value) || !validTotals(value)) return false;
  const {plan_id,revision,name,duration_days,amount_cents,status,changed_at}=value;
  if (typeof plan_id!=='string' || !validId(plan_id) || !integer(revision,1) || typeof name!=='string' || !utc(changed_at) ||
      !integer(duration_days,1,366) || !integer(amount_cents,1,1_000_000) ||
      typeof status!=='string' || !Object.hasOwn(statuses,status)) return false;
  // Reuse the catalogue's name and normalization rules. The recorded price
  // belongs to this revision, even if its plan has since been retired.
  const fields={name,days:String(duration_days),price:(amount_cents/100).toFixed(2)};
  return checkFields([],plan_id,fields).terms?.name===name &&
    (status==='published' || (value.pending_count===0 && value.settled_count===0)) &&
    value.net_cents===(value.settled_count-value.reversed_count)*amount_cents;
}

export function readHistory(value:unknown):SubscriptionHistory|null {
  if (!record(value) || !validTotals(value) ||
      typeof value.requests_enabled!=='boolean' || typeof value.bank_transfer!=='boolean' || typeof value.card!=='boolean' ||
      typeof value.payment_status!=='string' || !Object.hasOwn(coverage,value.payment_status) ||
      !Array.isArray(value.history) || value.history.length>revisionLimit || !value.history.every(validRevision)) return null;

  // A full result can omit older revisions. Validate its remainder rather
  // than presenting a sum of the visible rows as all-time performance.
  const unseen={pending_count:value.pending_count,settled_count:value.settled_count,
    reversed_count:value.reversed_count,net_cents:value.net_cents};
  const seen=new Set<string>();
  for (const row of value.history) {
    const key=row.plan_id.toLowerCase()+'/'+row.revision;
    if (seen.has(key)) return null;
    seen.add(key);
    unseen.pending_count-=row.pending_count;
    unseen.settled_count-=row.settled_count;
    unseen.reversed_count-=row.reversed_count;
    unseen.net_cents-=row.net_cents;
  }
  if (!validTotals(unseen) || (value.history.length<revisionLimit && Object.values(unseen).some(n=>n!==0))) return null;
  return value as SubscriptionHistory;
}

export function requestStatus(data:SubscriptionHistory) {
  if (!data.requests_enabled) return 'Η υποβολή αιτημάτων είναι κλειστή';
  if (!data.card && !data.bank_transfer) return 'Χρειάζεται τρόπος πληρωμής';
  if (data.payment_status!=='current') return 'Αναμονή ελέγχου πληρωμών';
  return 'Η υποβολή αιτημάτων επιτρέπεται υπό όρους';
}

const fold = (text:string) => text.trim().normalize('NFD').replace(/\p{M}/gu,'').toLowerCase().replaceAll('ς','σ');
export function filterRevisions(rows:Revision[],query:string,status:string,activity:string) {
  const term=fold(query);
  return rows.filter(row=>(status==='all' || row.status===status) && fold(row.name).includes(term) &&
    (activity==='all' || (activity==='pending' && row.pending_count>0) ||
     (activity==='settled' && row.settled_count>0) || (activity==='reversed' && row.reversed_count>0)));
}
