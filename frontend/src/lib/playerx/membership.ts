import type {components} from '../api/schema';

type Schema=components['schemas'];
export type Offer=Schema['PlayerXOffer'] & {price_cents:number;version:number;state:'draft'|'published'};
export type Ticket=Schema['PlayerXPaymentRequest'] & {price_cents:number;revision:number;state:'submitted'|'reviewing'};
export type Board={revision:number;offers:Offer[];queue_size:number;requests:Ticket[]};
export type Center={school_code:string;needs_review:boolean;offer:Offer|null;request:Ticket|null;notices:Notice[]};
type Notice=Schema['PlayerXNotice'] & {id:number;kind:keyof typeof messages};

export const messages={
  welcome:'Καλώς ήρθες στο PlayerX. Εδώ θα βλέπεις τις ενημερώσεις για τη συνδρομή σου.',
  age_review:'Η γραμματεία πρέπει να επιβεβαιώσει την ηλικία σου πριν επιλέξεις πρόγραμμα.',
  available:'Μπορείς πλέον να επιλέξεις το πρόγραμμα μαθητή.',
  submitted:'Η γραμματεία έλαβε το αίτημά σου. Δεν έγινε χρέωση.',
  reviewing:'Η γραμματεία εξετάζει το αίτημά σου.',
  declined:'Το αίτημά σου απορρίφθηκε. Μίλησε με τη γραμματεία για λεπτομέρειες.',
  closed:'Η εξέταση του αιτήματος ολοκληρώθηκε. Έλεγξε την κατάσταση της συνδρομής σου.',
  withdrawn:'Απέσυρες το αίτημά σου.',
  pending:'Αναμένουμε επιβεβαίωση της πληρωμής. Απόφυγε δεύτερη συναλλαγή.',
  active:'Η συνδρομή σου ενεργοποιήθηκε. Μπορείς να συνεχίσεις τα μαθήματα.',
  expires_soon:'Η συνδρομή λήγει μέσα στις επόμενες τρεις ημέρες.',
  inactive:'Η συνδρομή μαθητή δεν είναι πλέον ενεργή.'
} as const;

export function parseEuro(raw:string){
  const match=/^([1-9]\d{0,4})(?:[,.](\d{1,2}))?$/.exec(raw.trim());
  if(!match)return null;
  const cents=Number(match[1])*100+Number((match[2]||'').padEnd(2,'0'));
  return cents<=1000000?cents:null;
}
const euros=new Intl.NumberFormat('el-CY',{currency:'EUR',style:'currency'});
const dates=new Intl.DateTimeFormat('el-CY',{day:'numeric',month:'short',year:'numeric',hour:'2-digit',minute:'2-digit',timeZone:'Asia/Nicosia'});
export const euro=(cents:number)=>euros.format(cents/100);
export const stamp=(date:string)=>dates.format(new Date(date));
const number=(n:unknown,min=1,max=Number.MAX_SAFE_INTEGER):n is number=>
  typeof n==='number'&&Number.isSafeInteger(n)&&n>=min&&n<=max;
export const validLabel=(s:unknown):s is string=>typeof s==='string'&&s.trim()===s&&
  Array.from(s).length>=2&&s.length<=64&&!/[\p{Cc}\p{Cf}<>]/u.test(s);
const validDate=(s:unknown)=>typeof s==='string'&&Number.isFinite(Date.parse(s));
const school=(s:unknown)=>typeof s==='string'&&/^PX-[A-F0-9]{12}$/.test(s);
const priced=(v:Offer|Ticket)=>!!v&&typeof v.id==='string'&&
  /^[a-f\d]{8}(?:-[a-f\d]{4}){3}-[a-f\d]{12}$/i.test(v.id)&&validLabel(v.label)&&number(v.price_cents,100,1000000);

const offer=(v:Offer)=>priced(v)&&number(v.version)&&(v.state==='published'||v.state==='draft');
const ticket=(v:Ticket)=>priced(v)&&validDate(v.created_at)&&typeof v.current_offer==='boolean'&&school(v.school_code)&&
  ((v.state==='submitted'&&v.revision===1)||(v.state==='reviewing'&&v.revision===2));
const unique=(items:{id:string}[])=>new Set(items.map(item=>item.id)).size===items.length;

export function readBoard(data:unknown):Board|null{
  const v=data as Board;
  if(!v||!number(v.revision,0)||!number(v.queue_size,0)||!Array.isArray(v.offers)||v.offers.length>30||
     !v.offers.every(o=>offer(o)&&o.version<=v.revision)||!unique(v.offers)||v.offers.filter(o=>o.state==='published').length>1||
     !Array.isArray(v.requests)||v.requests.length!==Math.min(v.queue_size,40)||!v.requests.every(ticket)||!unique(v.requests))return null;
  return v;
}

export function readCenter(data:unknown,code:string):Center|null{
  const v=data as Center;
  if(!v||!school(code)||v.school_code!==code||typeof v.needs_review!=='boolean'||
    (v.offer!==null&&(!offer(v.offer)||v.offer.state!=='published'||v.needs_review))||
    (v.request!==null&&(!ticket(v.request)||v.request.school_code!==code||
      (v.request.current_offer&&(v.request.label!==v.offer?.label||v.request.price_cents!==v.offer?.price_cents))))||
    !Array.isArray(v.notices)||v.notices.length>30||
    !v.notices.every((n,i)=>n&&number(n.id)&&(!i||v.notices[i-1].id>n.id)&&validDate(n.occurred_at)&&
      typeof n.seen==='boolean'&&typeof n.kind==='string'&&Object.hasOwn(messages,n.kind)))return null;
  return v;
}

export function intent(o:Offer){
  return [o.id,o.version,o.price_cents,o.label].join('/');
}
