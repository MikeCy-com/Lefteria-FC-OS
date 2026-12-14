<script lang="ts">
  import {onMount} from 'svelte';
  import {readSchoolCadence,schoolCadenceDecision,effectiveSchoolCadence,type SchoolCadence,type SchoolCadenceRule} from './training-school-cadence.ts';
  import type {SchoolCalendarScope} from './training-school-calendar.ts';
  let {actorId,canEdit,onExpired,onRevoked,onSaved}:{actorId:string;canEdit:boolean;onExpired:()=>void;onRevoked:()=>void;onSaved?:()=>void}=$props();
  let cadence=$state.raw<SchoolCadence|null>(null);
  let selected=$state<SchoolCalendarScope>('all'),days=$state<number|undefined>(7),practiceHours=$state<number|undefined>(48),reason=$state(''),confirmed=$state(false);
  let busy=$state(false),notice=$state(''),error=$state('');
  let alive=false,epoch=0,active:AbortController|null=null;
  const endpoint='/api/admin/hub/school-cadence';
  const record=$derived(cadence?.rules.find(r=>r.scope===selected));
  const effective=$derived(cadence?effectiveSchoolCadence(cadence,selected):null);
  const ready=$derived(canEdit&&!!record&&record.revision<2147483646&&days!==undefined&&Number.isInteger(days)&&
    days>=7&&days<=28&&practiceHours!==undefined&&Number.isInteger(practiceHours)&&practiceHours>=48&&practiceHours<=168&&
    (days!==record.next_days||practiceHours!==record.practice_hours)&&confirmed&&reason.trim().length>=8&&reason.trim().length<=250);

  function clear(){
    epoch++;active?.abort();active=null;cadence=null;busy=false;confirmed=false;notice='';error='';reason='';days=7;practiceHours=48;
  }
  function select(rule:SchoolCadenceRule){
    selected=rule.scope;days=rule.next_days;practiceHours=rule.practice_hours;reason='';confirmed=false;notice='';error='';
  }
  function current(id:number,actor:string,edit:boolean,signal:AbortSignal){
    return alive&&id===epoch&&actorId===actor&&canEdit===edit&&!signal.aborted&&document.visibilityState==='visible';
  }
  async function run(save=false){
    if(!alive||busy||document.visibilityState!=='visible')return;
    const actor=actorId,edit=canEdit,prior=record;
    const payload=save&&ready&&prior?schoolCadenceDecision(prior,days,practiceHours,reason.trim(),confirmed,crypto.randomUUID()):null;
    if(save&&!payload)return;
    const selection=selected;
    clear();busy=true;
    const request=new AbortController(),id=epoch;active=request;
    try{
      const response=await fetch(endpoint,{method:save?'POST':'GET',credentials:'same-origin',cache:'no-store',
        signal:request.signal,headers:save?{'Content-Type':'application/json','X-Lefteria-Admin':'1'}:{Accept:'application/json'},
        ...(payload?{body:JSON.stringify(payload)}:{})});
      if(!current(id,actor,edit,request.signal))return;
      if(response.status===401){onExpired();return;}
      if(response.status===403){onRevoked();return;}
      if(response.status===409){error='Οι ρυθμίσεις άλλαξαν. Επανελέγξτε πριν αποθηκεύσετε.';return;}
      if(response.status===422){error='Επιλέξτε 7–28 ημέρες, 48–168 ώρες για εξάσκηση και αιτιολογία.';return;}
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();
      if(!current(id,actor,edit,request.signal))return;
      const next=readSchoolCadence(raw,edit),rule=next?.rules.find(r=>r.scope===selection);
      if(!next||!rule||(payload&&(rule.revision<=payload.expected_revision||rule.next_days!==payload.next_days||rule.practice_hours!==payload.practice_hours||rule.reason!==payload.reason)))throw Error();
      cadence=next;select(rule);
      if(save){notice='Ο κύκλος μάθησης αποθηκεύτηκε για νέες αναθέσεις.';onSaved?.();}
    }catch{if(current(id,actor,edit,request.signal))error='Η κατάσταση δεν επιβεβαιώθηκε. Ελέγξτε ξανά τις ρυθμίσεις.';}
    finally{if(current(id,actor,edit,request.signal)){active=null;busy=false;}}
  }
  function visibility(){if(document.visibilityState!=='visible')clear();else void run();}
  onMount(()=>{
    alive=true;void run();document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);};
  });
</script>
<section class="cadence" data-testid="school-lesson-cadence" aria-labelledby="school-cadence-title">
  <header><div><h3 id="school-cadence-title">Ρυθμός μαθημάτων & εξάσκησης</h3>
    <p class="admin-muted">Ελάχιστο διάστημα από την ανάθεση έως την επόμενη ενότητα και την προαιρετική εξάσκηση Football IQ.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run()}>Επανέλεγχος ρυθμού</button></header>
  {#if busy}<p role="status">Επαλήθευση…</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if cadence}
    <div class="rule-grid">
      {#each cadence.rules as rule (rule.scope)}
        <button type="button" data-testid={'school-cadence-scope-'+rule.scope} aria-pressed={selected===rule.scope}
          class:selected={selected===rule.scope} disabled={busy} onclick={()=>select(rule)}>
          <strong>{rule.scope==='all'?'Όλη η Ακαδημία':rule.scope}</strong>
          <span>Επόμενο μάθημα: {rule.next_days} ημέρες</span>
          <span>Εξάσκηση: {rule.practice_hours} ώρες</span>
        </button>
      {/each}
    </div>
    {#if record&&effective}
      <div class="effective" data-testid="school-cadence-effective">
        <h4>{selected==='all'?'Γενικός κανόνας σχολής':selected}</h4>
        <p><strong>{effective.days} ημέρες ({effective.days*24} ώρες)</strong> για νέες αναθέσεις</p>
        <p class="admin-muted">Ισχύει το μεγαλύτερο διάστημα από τους κανόνες σχολής και ηλικιακής κατηγορίας. {effective.controlling.map(s=>s==='all'?'Σχολή':s).join(' · ')}</p>
        <p><strong>Football IQ: μετά από {effective.practiceHours} ώρες</strong></p>
        <p class="admin-muted">Ισχύων κανόνας εξάσκησης: {effective.practiceControlling.map(s=>s==='all'?'Σχολή':s).join(' · ')}</p>
        {#if effective.practiceHours>=effective.days*24}<p class="admin-muted" role="status">Η εξάσκηση μπορεί να μην προλάβει να ανοίξει πριν από την επόμενη αυτόματη ανάθεση.</p>{/if}
        {#if record.reason}<p class="admin-muted">Αιτιολογία τελευταίας αλλαγής: {record.reason}</p>{/if}
        <p class="admin-muted">Έκδοση #{record.revision}. Τα ήδη ανατεθειμένα μαθήματα κρατούν τον αρχικό τους ρυθμό. Η επόμενη ενότητα απαιτεί και ολοκλήρωση αξιολόγησης, επιλεξιμότητα, εγκεκριμένο υλικό και ανοικτό ημερολόγιο.</p>
      </div>
      {#if canEdit}
        <fieldset disabled={busy}>
          <legend>Νέος ρυθμός παράδοσης</legend>
          <label>Διάστημα σε ημέρες<input type="number" min="7" max="28" step="1" aria-label="Διάστημα σε ημέρες"
            bind:value={days} oninput={()=>confirmed=false}/></label>
          <label>Άνοιγμα εξάσκησης Football IQ (ώρες)<input type="number" min="48" max="168" step="1" aria-label="Άνοιγμα εξάσκησης Football IQ (ώρες)"
            bind:value={practiceHours} oninput={()=>confirmed=false}/></label>
          {#if practiceHours!==undefined&&days!==undefined&&practiceHours>=days*24}<p class="admin-muted">Προσοχή: η επόμενη ενότητα μπορεί να προηγηθεί της προαιρετικής εξάσκησης.</p>{/if}
          <label>Αιτιολογία αλλαγής<textarea rows="2" maxlength="250" aria-label="Αιτιολογία αλλαγής ρυθμού"
            bind:value={reason} oninput={()=>confirmed=false} placeholder="π.χ. Περισσότερος χρόνος εξάσκησης"></textarea></label>
          <label class="attest"><input type="checkbox" bind:checked={confirmed}/> Επιβεβαιώνω τη ρύθμιση μόνο για νέες αναθέσεις.</label>
          <button type="button" class="admin-primary" disabled={!ready||busy} onclick={()=>void run(true)}>Αποθήκευση ρυθμού</button>
        </fieldset>
      {:else}<p class="admin-muted">Οι γενικές ρυθμίσεις ρυθμού επεξεργάζονται από Super Admin.</p>{/if}
    {/if}
  {/if}
  <p class="admin-muted scope">7–28 ημέρες για την επόμενη ενότητα και 48–168 ώρες για Football IQ, από την αρχική ανάθεση. Η εξάσκηση είναι προαιρετική. Οι ερωτήσεις εξακολουθούν να ανοίγουν με τον ισχύοντα κανόνα αξιολόγησης.</p>
</section>
<style>
  .cadence{display:grid;gap:14px;min-width:0;padding:clamp(12px,2vw,20px);border:1px solid var(--admin-border,var(--admin-line));border-radius:8px}
  header{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}
  header>div,.effective{display:grid;gap:6px;min-width:0}
  h3,h4,p{margin:0}h3{font-size:1.1rem}h4{font-size:1rem}p{line-height:1.55;overflow-wrap:anywhere}
  .rule-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,150px),1fr));gap:10px;min-width:0}
  .rule-grid button{display:grid;gap:5px;text-align:start;padding:12px;min-height:64px;min-width:0;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;color:inherit;background:var(--admin-surface,transparent);font:inherit;cursor:pointer}
  .rule-grid button.selected{border-color:var(--admin-gold);box-shadow:inset 3px 0 var(--admin-gold)}
  .rule-grid span,.scope{font-size:13px}.effective{border-top:1px solid var(--admin-border,var(--admin-line));padding-top:12px}
  fieldset{display:grid;gap:10px;border:0;margin:0;padding:0;min-width:0}legend{font-weight:700;margin-bottom:8px}
  label{display:grid;gap:5px;min-width:0;font-size:14px}
  input,textarea{font:inherit;color:inherit;box-sizing:border-box;min-width:0;width:100%;min-height:44px;background:var(--admin-surface);border:1px solid var(--admin-border);border-radius:6px;padding:8px}
  .attest{display:flex;gap:10px;align-items:flex-start;line-height:1.5}.attest input{width:20px;height:20px;min-height:20px;flex:none;accent-color:var(--admin-gold)}
  .admin-primary,.admin-secondary{min-height:44px;justify-self:start;max-width:100%;white-space:normal}
</style>
