import type {Activity} from './zev-neural.ts';
import type {VoicePhase} from './zev-voice.ts';

export const activityLimit=20,signalLimit=4,signalLifetime=8000,sourceLifetime=10000;
export const admissionLabels={
  ready:'Διαθέσιμοι πόροι',user_requests:'Δραστηριότητα χρηστών',quiet_period:'Αναμονή ήσυχου διαστήματος',
  memory_pressure:'Αναμονή διαθέσιμης μνήμης',cpu_pressure:'Αναμονή διαθέσιμου επεξεργαστή',
  stale_load:'Παλιές μετρήσεις φόρτου',load_unavailable:'Δεν επιβεβαιώθηκε ο φόρτος',
  capacity_unconfigured:'Δεν έχουν οριστεί όρια πόρων',activity_unconfigured:'Δεν έχει οριστεί παρακολούθηση φόρτου',
  admission_unavailable:'Δεν επιβεβαιώθηκε η διαθεσιμότητα',invalid_load:'Μη έγκυρη μέτρηση φόρτου',stopping:'Η υπηρεσία σταματά'
} as const;
const stageLabels={code:'Κώδικας',lesson:'Μάθημα',quiz:'Κουίζ',game:'Παιχνίδι',session:'Προπόνηση',drill:'Άσκηση',improvement:'Πρόταση βελτίωσης'} as const;
const phaseLabels={off:'Αυτόματη εργασία ανενεργή',waiting:'Αναμονή επόμενου βήματος',testing:'Δοκιμή υποψήφιας μεθόδου',
  researching:'Ανάγνωση δημόσιων πηγών',verifying:'Έλεγχος στοιχείων',retrying:'Προγραμματισμένη νέα προσπάθεια',
  backoff:'Αναμονή πριν από νέα προσπάθεια',unavailable:'Μη επιβεβαιωμένη εργασία'} as const;
export const checkedTargetLabels={reader_excerpt:'Επιλογή αποσπασμάτων',answer_verification:'Επαλήθευση απαντήσεων',retrieval_controls:'Όρια ανάκτησης πηγών'} as const;
const checkLabels={not_run:'Δεν έχει καταγραφεί έλεγχος',running:'Στοχευμένοι έλεγχοι σε εξέλιξη',passed:'Ολοκληρώθηκαν οι στοχευμένοι έλεγχοι',
  failed:'Αποτυχία συγκεκριμένου ελέγχου',interrupted:'Ο έλεγχος διακόπηκε',unconfirmed:'Το αποτέλεσμα δεν επιβεβαιώθηκε'} as const;
type Reason=keyof typeof admissionLabels;
export type ActivitySnapshot={
  observed_at:string;freshness:'off'|'unavailable'|'fresh'|'stale';source_id:string|null;
  source_observed_at:string|null;revision:number|null;changed_at:string|null;
  cycle:{enabled:boolean;operation_id:string|null;stage:keyof typeof stageLabels|null;phase:keyof typeof phaseLabels;
    pause_reason:Reason|null;next_run:string|null}|null;
  admission:{start_allowed:boolean;reason:Reason}|null;
  code:{source_sha256:string|null;checked_at:string|null;check_state:keyof typeof checkLabels;
    checked_targets:(keyof typeof checkedTargetLabels)[];proposal_id:string|null;proposal_source_sha256:string|null;
    approval:'none'|'external_review_required'}|null;
};
const record=(v:unknown,keys:string[]):v is Record<string,unknown>=>!!v&&typeof v==='object'&&!Array.isArray(v)&&
  Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const key=<T extends object>(v:unknown,values:T):v is keyof T=>typeof v==='string'&&Object.hasOwn(values,v);
const date=(v:unknown):v is string=>typeof v==='string'&&v.length<=40&&/(?:Z|\+00:00)$/.test(v)&&Date.parse(v)>0;
const hex=(v:unknown,n:number):v is string=>typeof v==='string'&&v.length===n&&/^[0-9a-f]+$/.test(v);
const id=(v:unknown)=>hex(v,32)&&v!=='0'.repeat(32);
const nullable=(v:unknown,valid:(v:unknown)=>boolean)=>v===null||valid(v);

/** Fail closed before any status text or review link is derived from the wire. */
export function activitySnapshot(v:unknown):ActivitySnapshot|null{
  if(!record(v,['observed_at','freshness','source_id','source_observed_at','revision','changed_at','cycle','admission','code'])||
    !date(v.observed_at)||typeof v.freshness!=='string'||!['off','unavailable','fresh','stale'].includes(v.freshness))return null;
  if(v.freshness==='off'||v.freshness==='unavailable')return ['source_id','source_observed_at','revision','changed_at','cycle','admission','code']
    .every(k=>v[k]===null)?v as ActivitySnapshot:null;
  if(!id(v.source_id)||!date(v.source_observed_at)||!date(v.changed_at)||
    typeof v.revision!=='number'||!Number.isSafeInteger(v.revision)||v.revision<0)return null;
  if(Date.parse(v.changed_at)>Date.parse(v.source_observed_at)||Date.parse(v.source_observed_at)>Date.parse(v.observed_at))return null;
  const c=v.cycle,a=v.admission,b=v.code;
  if(!record(c,['enabled','operation_id','stage','phase','pause_reason','next_run'])||typeof c.enabled!=='boolean'||
    !nullable(c.operation_id,id)||!nullable(c.stage,s=>key(s,stageLabels))||!key(c.phase,phaseLabels)||
    !nullable(c.pause_reason,s=>key(s,admissionLabels)&&s!=='ready')||!nullable(c.next_run,date)||
    !c.enabled!==(c.phase==='off')||(['testing','researching','verifying'].includes(c.phase)&&(c.operation_id===null||c.stage===null))||
    c.phase==='testing'&&c.stage!=='code')return null;
  if(!record(a,['start_allowed','reason'])||typeof a.start_allowed!=='boolean'||!key(a.reason,admissionLabels)||
    a.start_allowed!==(a.reason==='ready'))return null;
  if(!record(b,['source_sha256','checked_at','check_state','checked_targets','proposal_id','proposal_source_sha256','approval'])||
    !nullable(b.source_sha256,s=>hex(s,64))||!nullable(b.checked_at,date)||!key(b.check_state,checkLabels)||
    !Array.isArray(b.checked_targets)||b.checked_targets.length>3||!b.checked_targets.every(t=>key(t,checkedTargetLabels))||
    new Set(b.checked_targets).size!==b.checked_targets.length||
    !nullable(b.proposal_id,s=>typeof s==='string'&&/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/.test(s)&&s!=='00000000-0000-0000-0000-000000000000')||
    !nullable(b.proposal_source_sha256,s=>hex(s,64))||typeof b.approval!=='string'||!['none','external_review_required'].includes(b.approval))return null;
  if((b.approval==='external_review_required')!==(b.proposal_id!==null&&b.proposal_source_sha256!==null)||
    (b.proposal_id===null)!==(b.proposal_source_sha256===null)||b.proposal_id!==null&&b.source_sha256===null)return null;
  if(b.check_state==='not_run'&&(b.checked_targets.length||b.source_sha256!==null)||
    b.check_state!=='not_run'&&b.source_sha256===null||
    ['not_run','running'].includes(b.check_state)!==(b.checked_at===null)||
    typeof b.checked_at==='string'&&Date.parse(b.checked_at)>Date.parse(v.source_observed_at))return null;
  if(b.check_state==='passed'&&(!b.checked_at||!b.source_sha256||
    !b.checked_targets.includes('reader_excerpt')||!b.checked_targets.includes('retrieval_controls')))return null;
  return v as ActivitySnapshot;
}

/** Receipt elapsed time is monotonic; changing the device clock cannot revive a snapshot. */
export function freshFor(board:ActivitySnapshot,elapsed:number){
  if(board.freshness!=='fresh'||!board.source_observed_at||!Number.isFinite(elapsed)||elapsed<0)return 0;
  return Math.max(0,sourceLifetime-Math.max(0,Date.parse(board.observed_at)-Date.parse(board.source_observed_at))-elapsed);
}
export function acceptsSnapshot(previous:ActivitySnapshot|null,next:ActivitySnapshot){
  if(!previous||previous.source_id!==next.source_id||previous.revision===null)return true;
  if(next.revision===null||next.revision<previous.revision||
    Date.parse(next.source_observed_at??'')<Date.parse(previous.source_observed_at??'')||
    Date.parse(next.changed_at??'')<Date.parse(previous.changed_at??''))return false;
  return next.revision!==previous.revision||JSON.stringify([next.changed_at,next.cycle,next.admission,next.code])===
    JSON.stringify([previous.changed_at,previous.cycle,previous.admission,previous.code]);
}
export type ActivityObservation={
  id:string;source:'worker'|'local';kind:'cycle'|'admission'|'check'|'proposal'|'local';title:string;detail:string;
  at:string;expires:number;tone:'active'|'waiting'|'done'|'review'|'error';
  sourceId:string|null;revision:number|null;operationId:string|null;fingerprint:string|null;proposalId:string|null;
  targets:string[];href:string|null;
};
const same=(a:unknown,b:unknown)=>JSON.stringify(a)===JSON.stringify(b);

/** These are observed changes, never reconstructed intermediate steps. */
export function observedChanges(next:ActivitySnapshot,previous:ActivitySnapshot|null,now:number,requestElapsed=0):ActivityObservation[]{
  if(!next.cycle||!next.code||!next.admission||!next.source_id||!next.changed_at)return [];
  const old=previous?.source_id===next.source_id?previous:null;
  if(old?.revision===next.revision)return [];
  const result:ActivityObservation[]=[];
  const base={source:'worker' as const,at:next.changed_at,expires:now+Math.min(signalLifetime,freshFor(next,requestElapsed)),
    sourceId:next.source_id,revision:next.revision,operationId:next.cycle.operation_id,fingerprint:null,proposalId:null,targets:[],href:null};
  const add=(kind:ActivityObservation['kind'],data:Partial<ActivityObservation>&Pick<ActivityObservation,'title'|'detail'|'tone'>)=>
    result.push({...base,kind,id:`${next.source_id}:${next.revision}:${kind}`,...data});
  const c=next.cycle,b=next.code;
  if(!same(c,old?.cycle))add('cycle',{
    title:phaseLabels[c.phase]+(c.stage?' · '+stageLabels[c.stage]:''),
    detail:c.pause_reason?admissionLabels[c.pause_reason]:c.enabled?'Τελευταίο παρατηρημένο βήμα της αυτόματης εργασίας.':'Η αυτόματη εργασία είναι απενεργοποιημένη.',
    tone:['testing','researching','verifying'].includes(c.phase)?'active':'waiting',href:'/admin/zev#zev-creations-title'});
  if(!same(next.admission,old?.admission)&&!next.admission.start_allowed)add('admission',{
    title:admissionLabels[next.admission.reason],detail:'Η έναρξη εργασίας περιμένει τον έλεγχο φόρτου και διαθέσιμων πόρων.',tone:'waiting'});
  const check=(v:ActivitySnapshot['code'])=>v&&[v.check_state,v.source_sha256,v.checked_at,v.checked_targets];
  if(b.check_state!=='not_run'&&!same(check(b),check(old?.code??null)))add('check',{
    title:checkLabels[b.check_state],detail:'Στοχευμένοι έλεγχοι σε τρέχοντα ή προτεινόμενο κώδικα. Δεν αποτελούν πλήρη επιθεώρηση του repository, πλήρες CI ή απόδειξη εγκατάστασης διόρθωσης.',
    tone:b.check_state==='passed'?'done':b.check_state==='running'?'active':['failed','interrupted'].includes(b.check_state)?'error':'waiting',
    at:b.checked_at??next.changed_at,fingerprint:b.source_sha256,targets:b.checked_targets.map(t=>checkedTargetLabels[t]),
    href:'/admin/zev#zev-creations-title'});
  if(b.approval==='external_review_required'&&b.proposal_id&&
    (b.proposal_id!==old?.code?.proposal_id||b.proposal_source_sha256!==old?.code?.proposal_source_sha256))add('proposal',{
    title:'Πρόταση κώδικα για εξωτερικό έλεγχο',detail:'Το patch χρειάζεται ανθρώπινο τεχνικό έλεγχο. Δεν αποτελεί έγκριση ή εγκατάσταση ενημέρωσης.',
    tone:'review',fingerprint:b.proposal_source_sha256,proposalId:b.proposal_id,href:'/admin/zev#zev-creations-title'});
  return result;
}

export function localSignal(phase:VoicePhase,activity:Activity){
  if(activity==='review'||phase==='review')return {key:'review',title:'Αναμονή δικού σου ελέγχου',detail:'Η τοπική συνομιλία περιμένει την επόμενη ενέργειά σου.',tone:'review' as const};
  if(phase==='speaking')return {key:'speaking',title:'Η απάντηση εκφωνείται',detail:'Φωνητική αναπαραγωγή σε αυτή τη συνεδρία.',tone:'active' as const};
  if(phase==='listening')return {key:'listening',title:'Η φωνή ακούει',detail:'Το μικρόφωνο είναι ενεργό σε αυτή τη συνεδρία.',tone:'active' as const};
  if(activity!=='idle'||phase==='processing')return {key:'request',title:'Το αίτημά σου επεξεργάζεται',detail:'Τοπική κατάσταση αιτήματος. Δεν επιβεβαιώνει εκτέλεση εργαλείου ή αλλαγή δεδομένων.',tone:'active' as const};
  if(phase==='error')return {key:'error',title:'Η φωνητική ενέργεια διακόπηκε',detail:'Έλεγξε την ένδειξη φωνής πριν συνεχίσεις.',tone:'error' as const};
  return null;
}
export function retainObservations(history:ActivityObservation[],incoming:ActivityObservation[],pinned:string[]=[]){
  const unique=[...incoming.slice().reverse(),...history].filter((item,i,all)=>all.findIndex(row=>row.id===item.id)===i);
  const kept=unique.slice(0,activityLimit);
  for(const id of pinned){
    const item=unique.find(row=>row.id===id);
    if(item&&!kept.some(row=>row.id===id)){
      const replace=kept.findLastIndex(row=>!pinned.includes(row.id));
      if(replace>=0)kept[replace]=item;
    }
  }
  return kept;
}
export function visibleSignals(history:ActivityObservation[],now:number,pinned:string[]=[],workerFresh=true){
  const eligible=history.filter(row=>pinned.includes(row.id)||(row.expires>now&&(row.source==='local'||workerFresh)));
  const visible=eligible.slice(0,signalLimit);
  for(const row of eligible.filter(row=>pinned.includes(row.id)&&!visible.includes(row))){
    const replace=visible.findLastIndex(item=>!pinned.includes(item.id));
    if(replace>=0)visible[replace]=row;
  }
  // Focusing/hovering a visible control must not move it under the pointer.
  return visible.sort((a,b)=>eligible.indexOf(a)-eligible.indexOf(b));
}
