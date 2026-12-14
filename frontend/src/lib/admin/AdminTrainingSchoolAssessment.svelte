<script lang="ts">
  import {onMount,untrack} from 'svelte';
  import {readSchoolAssessment,schoolAssessmentDecision,effectiveSchoolAssessment,previewSchoolAssessment,
    type SchoolAssessment,type SchoolAssessmentRule} from './training-school-assessment.ts';
  import {readSchoolCadence,effectiveSchoolCadence,type SchoolCadence} from './training-school-cadence.ts';
  import type {SchoolCalendarScope} from './training-school-calendar.ts';
  let {actorId,canEdit,cadenceRevision=0,onExpired,onRevoked,onSaved}:{actorId:string;canEdit:boolean;cadenceRevision?:number;
    onExpired:()=>void;onRevoked:()=>void;onSaved?:()=>void}=$props();
  let assessment=$state.raw<SchoolAssessment|null>(null),cadence=$state.raw<SchoolCadence|null>(null);
  let selected=$state<SchoolCalendarScope>('all'),hours=$state<number|undefined>(96),reason=$state(''),confirmed=$state(false);
  let busy=$state(false),notice=$state(''),error=$state('');
  let alive=false,epoch=0,active:AbortController|null=null,loadedContext='';
  const endpoint='/api/admin/hub/school-assessment';
  const record=$derived(assessment?.rules.find(r=>r.scope===selected));
  const effective=$derived(assessment?effectiveSchoolAssessment(assessment,selected):null);
  const nextHours=$derived(cadence?effectiveSchoolCadence(cadence,selected).days*24:null);
  const preview=$derived(assessment&&record&&hours!==record.quiz_hours?previewSchoolAssessment(assessment,selected,hours):null);
  const ready=$derived(canEdit&&!!record&&!!cadence&&record.revision<2147483646&&hours!==undefined&&Number.isInteger(hours)
    &&hours>=96&&hours<=672&&hours!==record.quiz_hours&&confirmed&&reason.trim().length>=8&&reason.trim().length<=250
    &&!/[\u0000-\u001f\u007f-\u009f]/.test(reason.trim()));
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});

  function clear(){
    epoch++;active?.abort();active=null;assessment=null;cadence=null;busy=false;confirmed=false;notice='';error='';reason='';hours=96;
  }
  function select(rule:SchoolAssessmentRule){
    selected=rule.scope;hours=rule.quiz_hours;reason='';confirmed=false;notice='';error='';
  }
  function current(id:number,actor:string,edit:boolean,signal:AbortSignal){
    return alive&&id===epoch&&actorId===actor&&canEdit===edit&&!signal.aborted&&document.visibilityState==='visible';
  }
  async function run(save=false){
    if(!alive||busy||document.visibilityState!=='visible')return;
    const actor=actorId,edit=canEdit,prior=record;
    const payload=save&&ready&&prior?schoolAssessmentDecision(prior,hours,reason.trim(),confirmed,crypto.randomUUID()):null;
    if(save&&!payload)return;
    const selection=selected;
    clear();busy=true;
    const request=new AbortController(),id=epoch;active=request;
    try{
      // Re-read both saved settings. The adjacent cadence panel invalidates
      // this snapshot after a successful save, so its warning cannot linger.
      const [response,cadenceResponse]=await Promise.all([
        fetch(endpoint,{method:save?'POST':'GET',credentials:'same-origin',cache:'no-store',signal:request.signal,
          headers:save?{'Content-Type':'application/json','X-Lefteria-Admin':'1'}:{Accept:'application/json'},
          ...(payload?{body:JSON.stringify(payload)}:{})}),
        fetch('/api/admin/hub/school-cadence',{credentials:'same-origin',cache:'no-store',signal:request.signal,headers:{Accept:'application/json'}})
      ]);
      if(!current(id,actor,edit,request.signal))return;
      if(response.status===401||cadenceResponse.status===401){onExpired();return;}
      if(response.status===403||cadenceResponse.status===403){onRevoked();return;}
      if(response.status===409){error='Οι ρυθμίσεις άλλαξαν. Επανελέγξτε πριν αποθηκεύσετε.';return;}
      if(response.status===422){error='Επιλέξτε 96–672 ακέραιες ώρες και έγκυρη αιτιολογία.';return;}
      if(!response.ok||!cadenceResponse.ok)throw Error();
      const [raw,rawCadence]:unknown[]=await Promise.all([response.json(),cadenceResponse.json()]);
      if(!current(id,actor,edit,request.signal))return;
      const next=readSchoolAssessment(raw,edit),nextCadence=readSchoolCadence(rawCadence,edit),rule=next?.rules.find(r=>r.scope===selection);
      if(!next||!nextCadence||!rule||(payload&&(rule.revision!==payload.expected_revision+1
        ||rule.quiz_hours!==payload.quiz_hours||rule.reason!==payload.reason)))throw Error();
      assessment=next;cadence=nextCadence;select(rule);
      if(save){notice='Το άνοιγμα αξιολόγησης αποθηκεύτηκε για νέες αναθέσεις.';onSaved?.();}
    }catch{if(current(id,actor,edit,request.signal))error='Η κατάσταση δεν επιβεβαιώθηκε. Επανελέγξτε τις ρυθμίσεις αξιολόγησης και ρυθμού.';}
    finally{if(current(id,actor,edit,request.signal)){active=null;busy=false;}}
  }
  $effect(()=>{
    const key=actorId+':'+canEdit+':'+cadenceRevision;
    untrack(()=>{if(alive&&loadedContext!==key){loadedContext=key;clear();void run();}});
  });
  function visibility(){if(document.visibilityState!=='visible')clear();else void run();}
  function hide(){clear();}
  function show(){if(document.visibilityState==='visible')void run();}
  onMount(()=>{
    alive=true;loadedContext=actorId+':'+canEdit+':'+cadenceRevision;void run();
    document.addEventListener('visibilitychange',visibility);window.addEventListener('pagehide',hide);window.addEventListener('pageshow',show);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);window.removeEventListener('pageshow',show);};
  });
</script>
<section class="assessment" data-testid="school-assessment-settings" aria-labelledby="school-assessment-title">
  <header><div><h3 id="school-assessment-title">Άνοιγμα αξιολόγησης</h3>
    <p class="admin-muted">Πότε ανοίγουν οι ερωτήσεις κάθε νέας ενότητας, μετά την ολοκλήρωση του μαθήματος.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run()}>Επανέλεγχος αξιολόγησης</button></header>
  {#if busy}<p role="status">Επαλήθευση αξιολόγησης και ρυθμού…</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if assessment}
    <div class="rule-grid" aria-label="Κανόνες ανοίγματος αξιολόγησης">
      {#each assessment.rules as rule (rule.scope)}
        <button type="button" data-testid={'school-assessment-scope-'+rule.scope} aria-pressed={selected===rule.scope}
          class:selected={selected===rule.scope} disabled={busy} onclick={()=>select(rule)}>
          <strong>{rule.scope==='all'?'Όλη η Ακαδημία':rule.scope}</strong><span>Μετά από {rule.quiz_hours} ώρες</span>
        </button>
      {/each}
    </div>
    {#if record&&effective&&nextHours!==null}
      <div class="effective" data-testid="school-assessment-effective">
        <h4>{selected==='all'?'Γενικός κανόνας σχολής':selected}</h4>
        <p><strong>Ερωτήσεις: μετά από {effective.quizHours} ώρες</strong></p>
        <p class="admin-muted">Ισχύει το μεγαλύτερο διάστημα σχολής και ηλικιακής κατηγορίας. {effective.controlling.map(s=>s==='all'?'Σχολή':s).join(' · ')}</p>
        <p>Προαιρετική υπενθύμιση: μετά από {effective.reminderHours} ώρες από την ανάθεση, μέσα στην εφαρμογή, αν η αξιολόγηση εκκρεμεί.</p>
        <p class="admin-muted">Ελάχιστο διάστημα επόμενης ενότητας: {nextHours} ώρες, σύμφωνα με τον επανελεγμένο ρυθμό.</p>
        {#if effective.quizHours>=nextHours}<p class="timing-warning" role="status" data-testid="school-assessment-cadence-warning">Η αξιολόγηση ανοίγει μαζί με ή μετά το ελάχιστο διάστημα της επόμενης ενότητας. Η ολοκλήρωσή της μπορεί να καθυστερήσει το επόμενο μάθημα.</p>{/if}
        {#if record.reason}<p class="admin-muted">Αιτιολογία τελευταίας αλλαγής: {record.reason}</p>{/if}
        <p class="admin-muted">Έκδοση #{record.revision}{#if record.changed_at} · {date.format(new Date(record.changed_at))}{/if}</p>
      </div>
      {#if canEdit}
        <fieldset disabled={busy}>
          <legend>Νέο άνοιγμα αξιολόγησης</legend>
          <label>Ώρες από την αρχική ανάθεση<input type="number" min="96" max="672" step="1" aria-label="Άνοιγμα αξιολόγησης (ώρες)"
            bind:value={hours} oninput={()=>confirmed=false}/></label>
          {#if preview}
            <p class="admin-muted" data-testid="school-assessment-preview">Με τον νέο κανόνα, οι ερωτήσεις θα ανοίγουν μετά από {preview.quizHours} ώρες και η προαιρετική υπενθύμιση μετά από {preview.reminderHours} ώρες.</p>
            {#if preview.quizHours>=nextHours}<p class="timing-warning" role="status" data-testid="school-assessment-draft-warning">Η νέα ρύθμιση μπορεί να μεταθέσει το επόμενο μάθημα μέχρι να ολοκληρωθεί η αξιολόγηση.</p>{/if}
          {/if}
          <label>Αιτιολογία αλλαγής (χωρίς προσωπικά στοιχεία)<textarea rows="2" maxlength="250" aria-label="Αιτιολογία αλλαγής αξιολόγησης"
            bind:value={reason} oninput={()=>confirmed=false} placeholder="π.χ. Περισσότερος χρόνος για το μάθημα"></textarea></label>
          <label class="attest"><input type="checkbox" bind:checked={confirmed}/> Επιβεβαιώνω τη ρύθμιση μόνο για νέες αναθέσεις.</label>
          <button type="button" class="admin-primary" disabled={!ready||busy} onclick={()=>void run(true)}>Αποθήκευση αξιολόγησης</button>
        </fieldset>
      {:else}<p class="admin-muted">Το άνοιγμα αξιολόγησης ρυθμίζεται από Super Admin. Εδώ προβάλλονται οι αποθηκευμένοι κανόνες.</p>{/if}
    {/if}
  {/if}
  <p class="admin-muted scope">96–672 ώρες από την ανάθεση (4–28 ημέρες των 24 ωρών). Οι ήδη ανατεθειμένες ενότητες κρατούν τις αρχικές ημερομηνίες τους. Η ολοκλήρωση μαθήματος, η αξιολόγηση και οι έλεγχοι πρόσβασης εξακολουθούν να απαιτούνται. Η εξάσκηση Football IQ είναι προαιρετική.</p>
</section>
<style>
  .assessment{display:grid;gap:14px;min-width:0;padding:clamp(12px,2vw,20px);border:1px solid var(--admin-border,var(--admin-line));border-radius:8px}
  header{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}
  header>div,.effective{display:grid;gap:6px;min-width:0}
  h3,h4,p{margin:0}h3{font-size:1.1rem}h4{font-size:1rem}p{line-height:1.55;overflow-wrap:anywhere}
  .rule-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,150px),1fr));gap:10px;min-width:0}
  .rule-grid button{display:grid;gap:5px;text-align:start;padding:12px;min-height:64px;min-width:0;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;color:inherit;background:var(--admin-surface,transparent);font:inherit;cursor:pointer}
  .rule-grid button.selected{border-color:var(--admin-gold);box-shadow:inset 3px 0 var(--admin-gold)}
  .rule-grid span,.scope{font-size:13px}.effective{border-top:1px solid var(--admin-border,var(--admin-line));padding-top:12px}
  .timing-warning{border-inline-start:2px solid var(--admin-gold);padding-inline-start:10px}
  fieldset{display:grid;gap:10px;border:0;margin:0;padding:0;min-width:0}legend{font-weight:700;margin-bottom:8px}
  label{display:grid;gap:5px;min-width:0;font-size:14px}
  input,textarea{font:inherit;color:inherit;box-sizing:border-box;min-width:0;width:100%;min-height:44px;background:var(--admin-surface);border:1px solid var(--admin-border);border-radius:6px;padding:8px}
  .attest{display:flex;gap:10px;align-items:flex-start;line-height:1.5}.attest input{width:20px;height:20px;min-height:20px;flex:none;accent-color:var(--admin-gold)}
  .admin-primary,.admin-secondary{min-height:44px;justify-self:start;max-width:100%;white-space:normal}
</style>
