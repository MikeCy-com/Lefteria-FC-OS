import type { components } from '../api/schema';
import { validId } from './footvers-business-review.ts';

export const planLimit = 25;
export type Plan = components['schemas']['FootVersSubscriptionPlan'] & {
  revision:number; duration_days:number; amount_cents:number; interested_count:number;
  status:'draft'|'published'|'paused';
};
type Transition = 'publish'|'pause'|'archive';
export type PlanChange = components['schemas']['FootVersSubscriptionPlanChange'] & {
  revision:number; duration_days:number; amount_cents:number; action:'create'|'edit'|Transition;
};
export type PlanFields = {name:string; days:string; price:string};

const integer = (n:unknown,min:number,max=2_147_483_647):n is number =>
  typeof n==='number' && Number.isSafeInteger(n) && n>=min && n<=max;
const validName = (name:string) =>
  /^[A-Za-zΑ-ΡΣ-Ωα-ωΆΈΉΊΌΎΏάέήίόύώϊϋΐΰΪΫ0-9 +-]{2,48}$/u.test(name) &&
  /\p{L}/u.test(name) && !name.includes('  ');
const normalized = (name:string) => name.trim().normalize('NFC');
const nameKey = (name:string) => name.toUpperCase();

// Split decimal digits before conversion. Never round a fractional cent or
// interpret a grouping separator as a different price.
export function priceCents(value:string) {
  const match = /^(0|[1-9]\d{0,4})(?:[,.](\d{1,2}))?$/.exec(value.trim());
  if (!match) return null;
  const cents = Number(match[1])*100 + Number((match[2]??'').padEnd(2,'0'));
  return integer(cents,1,1_000_000) ? cents : null;
}

export function planFields(plan:Plan|null):PlanFields {
  return plan ? {name:plan.name,days:String(plan.duration_days),price:(plan.amount_cents/100).toFixed(2).replace('.',',')} :
    {name:'',days:'',price:''};
}

export function checkFields(plans:Plan[],id:string,fields:PlanFields) {
  const name = normalized(fields.name);
  const duration_days = /^[1-9]\d{0,2}$/.test(fields.days.trim()) ? Number(fields.days) : 0;
  const amount_cents = priceCents(fields.price);
  const issues = {
    name:!validName(name) ? 'Χρειάζονται 2–48 χαρακτήρες και τουλάχιστον ένα γράμμα. Επιτρέπονται ελληνικά, λατινικά, ψηφία, +, παύλα και μονά κενά.' :
      plans.some(p=>p.plan_id!==id && nameKey(p.name)===nameKey(name)) ? 'Υπάρχει ήδη πλάνο με αυτό το όνομα.' : '',
    days:integer(duration_days,1,366) ? '' : 'Δώσε από 1 έως 366 ολόκληρες ημέρες.',
    price:amount_cents ? '' : 'Δώσε τιμή από 0,01 έως 10.000 € με έως δύο δεκαδικά, χωρίς διαχωριστικό χιλιάδων.'
  };
  return {issues,terms:issues.name || issues.days || amount_cents===null ? null : {name,duration_days,amount_cents}};
}

export function savePlan(plans:Plan[],id:string,original:Plan|null,fields:PlanFields):PlanChange|null {
  if (!validId(id)) return null;
  const prior = plans.find(p=>p.plan_id===id);
  if (original ? !prior || original.plan_id!==id || prior.revision!==original.revision || prior.status==='published' :
    !!prior || plans.length>=planLimit) return null;
  const {terms} = checkFields(plans,id,fields);
  if (!terms || (prior && sameTerms(prior,terms))) return null;
  return {plan_id:id,revision:prior?.revision??0,action:prior?'edit':'create',...terms};
}

function sameTerms(plan:Plan,terms:Pick<Plan,'name'|'duration_days'|'amount_cents'>) {
  return plan.name===terms.name && plan.duration_days===terms.duration_days && plan.amount_cents===terms.amount_cents;
}

export function transitionPlan(plan:Plan,action:Transition):PlanChange|null {
  if ((action==='pause')!==(plan.status==='published')) return null;
  const {plan_id,revision,name,duration_days,amount_cents} = plan;
  return {plan_id,revision,action,name,duration_days,amount_cents};
}

function isPlan(value:unknown):value is Plan {
  if (!value || typeof value!=='object') return false;
  const p = value as Record<string,unknown>;
  return validId(p.plan_id) && integer(p.revision,1) && integer(p.interested_count,0) &&
    typeof p.name==='string' && normalized(p.name)===p.name && validName(p.name) &&
    integer(p.duration_days,1,366) && integer(p.amount_cents,1,1_000_000) &&
    (p.status==='published' || ((p.status==='draft' || p.status==='paused') && p.interested_count===0)) &&
    typeof p.updated_at==='string' && /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?(?:Z|\+00:00)$/.test(p.updated_at) &&
    Number.isFinite(Date.parse(p.updated_at));
}

// A successful transport alone cannot acknowledge a change. Match the exact
// revision and terms, and only accept absence as a receipt for archival.
export function readPlans(value:unknown,change?:PlanChange,previous:Plan[]=[]):Plan[]|null {
  if (!value || typeof value!=='object' || !('plans' in value)) return null;
  const plans = value.plans;
  if (!Array.isArray(plans) || plans.length>planLimit || !plans.every(isPlan) ||
      new Set(plans.map(p=>p.plan_id.toLowerCase())).size!==plans.length ||
      new Set(plans.map(p=>nameKey(p.name))).size!==plans.length) return null;
  if (!change) return plans;
  const prior = previous.find(p=>p.plan_id===change.plan_id);
  const next = plans.find(p=>p.plan_id.toLowerCase()===change.plan_id.toLowerCase());
  if (change.action==='create' ? prior || change.revision!==0 : !prior || prior.revision!==change.revision) return null;
  if (change.action==='archive') return !next && prior?.status!=='published' ? plans : null;
  const status = change.action==='create' ? 'draft' : change.action==='edit' ? prior?.status :
    change.action==='publish' ? 'published' : 'paused';
  return next && next.revision===change.revision+1 && next.status===status && sameTerms(next,change) ? plans : null;
}
