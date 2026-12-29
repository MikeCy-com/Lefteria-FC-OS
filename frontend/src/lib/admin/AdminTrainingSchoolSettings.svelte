<script lang="ts">
  import ContextHint from '../ui/ContextHint.svelte';
  import {onMount} from 'svelte';
  import AdminTrainingSchoolCadence from './AdminTrainingSchoolCadence.svelte';
  import AdminTrainingSchoolAssessment from './AdminTrainingSchoolAssessment.svelte';
  import AdminTrainingSchoolSettingsHistory from './AdminTrainingSchoolSettingsHistory.svelte';
  import AdminTrainingSchoolGroupCalendar from './AdminTrainingSchoolGroupCalendar.svelte';
  import {readSchoolCalendar,schoolCalendarDecision,schoolCalendarRestriction,effectiveSchoolCalendar,
    type SchoolCalendar,type SchoolCalendarMode,type SchoolCalendarScope,type SchoolCalendarRule} from './training-school-calendar.ts';

  let {actorId,canEdit,canReview,schoolManager=false,quizPath='/admin/hub/player-quizzes',canReadContent=false,canWriteContent,onExpired,onRevoked}:{
    actorId:string;canEdit:boolean;canReview:boolean;schoolManager?:boolean;quizPath?:'/admin/hub/player-quizzes'|'/admin/playerx/quizzes';canReadContent?:boolean;canWriteContent:boolean;
    onExpired:()=>void;onRevoked:()=>void;
  }=$props();
  let calendar=$state.raw<SchoolCalendar|null>(null);
  let cadenceRevision=$state(0);
  let historyRevision=$state(0);
  let selected=$state<SchoolCalendarScope>('all'),mode=$state<SchoolCalendarMode>('normal');
  let date=$state(''),reason=$state(''),confirmed=$state(false);
  let busy=$state(false),notice=$state(''),error=$state('');
  let alive=false,epoch=0,active:AbortController|null=null;
  const endpoint='/api/admin/hub/school-calendar';
  const record=$derived(calendar?.rules.find(rule=>rule.scope===selected));
  const all=$derived(calendar?.rules[0]);
  const now=$derived(calendar?Date.parse(calendar.evaluated_at):0);
  const effective=$derived(calendar?effectiveSchoolCalendar(calendar,selected):null);
  const dirty=$derived(!!record&&(mode!==record.mode||(mode==='not_before'&&date!==record.not_before_local)));
  const ready=$derived(canEdit&&!!record&&record.revision<2147483646&&dirty&&confirmed&&
    reason.trim().length>=8&&reason.trim().length<=250&&(mode!=='not_before'||date.length===16));
  const format=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});

  function clear(){
    epoch++;active?.abort();active=null;calendar=null;busy=false;confirmed=false;notice='';error='';reason='';date='';mode='normal';
  }
  function select(rule:SchoolCalendarRule){
    selected=rule.scope;mode=rule.mode;date=rule.not_before_local??'';reason='';confirmed=false;notice='';error='';
  }
  function current(id:number,actor:string,edit:boolean,signal:AbortSignal){
    return alive&&id===epoch&&actorId===actor&&canEdit===edit&&!signal.aborted&&document.visibilityState==='visible';
  }
  async function run(save=false){
    if(!alive||busy||document.visibilityState!=='visible')return;
    const actor=actorId,edit=canEdit,prior=record;
    const payload=save&&ready&&prior?schoolCalendarDecision(prior,mode,date,reason.trim(),confirmed,crypto.randomUUID()):null;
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
      if(response.status===422){error='Η ημερομηνία ή η αιτιολογία δεν είναι έγκυρη. Επιλέξτε μελλοντική ώρα Κύπρου.';return;}
      if(!response.ok)throw Error();
      const raw:unknown=await response.json();
      if(!current(id,actor,edit,request.signal))return;
      const next=readSchoolCalendar(raw,edit);
      if(!next)throw Error();
      const rule=next.rules.find(r=>r.scope===selection);
      if(!rule||(payload&&(rule.revision<=payload.expected_revision||rule.mode!==payload.mode||
        rule.not_before_local!==payload.not_before_local||rule.reason!==payload.reason)))throw Error();
      calendar=next;select(rule);
      if(save){notice='Η ρύθμιση αποθηκεύτηκε. Ισχύει για τις επόμενες νέες αναθέσεις μαθημάτων.';historyRevision++;}
    }catch{if(current(id,actor,edit,request.signal))error='Η κατάσταση δεν επιβεβαιώθηκε. Ελέγξτε ξανά τις ρυθμίσεις πριν από νέα αλλαγή.';}
    finally{if(current(id,actor,edit,request.signal)){active=null;busy=false;}}
  }
  function visibility(){if(document.visibilityState!=='visible')clear();else void run();}
  onMount(()=>{
    alive=true;void run();
    document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;clear();document.removeEventListener('visibilitychange',visibility);};
  });
  function status(rule:SchoolCalendarRule){
    if(rule.mode==='paused')return 'Σε παύση';
    if(rule.mode==='not_before'&&rule.not_before)return schoolCalendarRestriction(rule,now)
      ? 'Από '+format.format(new Date(rule.not_before))
      : 'Η ημερομηνία έχει περάσει';
    return 'Χωρίς πρόσθετο περιορισμό';
  }
</script>

<section class="school-settings" data-testid="training-school-settings" aria-labelledby="school-settings-title">
  <header>
    <h2 id="school-settings-title">Ρυθμίσεις σχολής</h2>
  </header>
  <section class="calendar-panel" aria-labelledby="school-calendar-title">
    <div class="panel-head"><div><div class="admin-with-hint"><h3 id="school-calendar-title">Ημερολόγιο παράδοσης μαθημάτων</h3>
      {#if calendar}<ContextHint label="Πότε παραδίδεται η επόμενη ενότητα;" text="Ισχύουν μαζί οι κανόνες σχολής, ηλικίας και τμήματος. Απαιτούνται έγκριση υλικού, επιλεξιμότητα και η αντίστοιχη πρόοδος του παίκτη."/>{/if}</div>
      <p class="admin-muted">Πότε επιτρέπεται η ανάθεση της επόμενης νέας ενότητας του Training Hub.</p></div>
      <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void run()}>Επανέλεγχος</button>
    </div>
    {#if busy}<p role="status">Επαλήθευση ρυθμίσεων…</p>{/if}
    {#if error}<p role="alert">{error}</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    {#if calendar}
      <div class="rule-grid" aria-label="Κανόνες παράδοσης">
        {#each calendar.rules as rule (rule.scope)}
          <button type="button" class="rule" class:selected={selected===rule.scope} aria-pressed={selected===rule.scope}
            data-testid={'school-calendar-scope-'+rule.scope} disabled={busy} onclick={()=>select(rule)}>
            <strong>{rule.scope==='all'?'Όλη η Ακαδημία':rule.scope}</strong>
            <span>{status(rule)}</span>
            {#if rule.scope!=='all'&&all&&schoolCalendarRestriction(all,now)}<small>Περιορισμός σχολής</small>{/if}
          </button>
        {/each}
      </div>
      {#if record}
        <div class="rule-detail">
          <h4>{selected==='all'?'Όλη η Ακαδημία':selected}</h4>
          <p>Έκδοση #{record.revision} · {status(record)}</p>
          {#if effective&&calendar}
            <section class="effective-calendar" aria-labelledby="school-effective-title" data-testid="school-calendar-effective">
              <h4 id="school-effective-title">{selected==='all'?'Ισχύς γενικού κανόνα':'Κανόνες σχολής και ηλικίας · '+selected}</h4>
              <p><strong>{effective.state==='paused'?'Σε παύση — χωρίς εγγυημένη ημερομηνία':
                effective.state==='delayed'&&effective.earliest?'Όχι πριν από '+format.format(new Date(effective.earliest)):
                selected==='all'?'Ο γενικός κανόνας δεν προσθέτει περιορισμό':'Οι κανόνες σχολής και ηλικίας δεν προσθέτουν περιορισμό'}</strong></p>
              {#if effective.blockers.length}
                <ul>
                  {#each effective.blockers as blocker (blocker.scope)}
                    <li>{blocker.scope==='all'?'Γενικός κανόνας σχολής':blocker.scope}: {status(blocker)}
                      {#if blocker.reason}<span> · {blocker.reason}</span>{/if}
                    </li>
                  {/each}
                </ul>
              {/if}
              <p class="admin-muted">Έλεγχος: {format.format(new Date(calendar.evaluated_at))} · ώρα Κύπρου. Αφορά τις αποθηκευμένες ρυθμίσεις σχολής και ηλικίας. Οι περιορισμοί των τμημάτων, η έγκριση υλικού, η επιλεξιμότητα και η πρόοδος του παίκτη εξακολουθούν να καθορίζουν την πραγματική παράδοση.</p>
            </section>
          {/if}
          {#if record.changed_at}<p class="admin-muted">Τελευταία αλλαγή: {format.format(new Date(record.changed_at))}</p>{/if}
          {#if record.reason}<p class="reason"><strong>Αιτιολογία:</strong> {record.reason}</p>{/if}
          {#if canEdit}
            <fieldset disabled={busy}>
              <legend>Νέα ρύθμιση παράδοσης</legend>
              <label>Τρόπος παράδοσης
                <select aria-label="Τρόπος παράδοσης" bind:value={mode} onchange={()=>confirmed=false}>
                  <option value="normal">Κανονική ροή — χωρίς πρόσθετο περιορισμό</option>
                  <option value="paused">Παύση νέων μαθημάτων</option>
                  <option value="not_before">Νέα μαθήματα από συγκεκριμένη ημερομηνία</option>
                </select>
              </label>
              {#if mode==='not_before'}
                <label>Ημερομηνία και ώρα Κύπρου
                  <input type="datetime-local" bind:value={date} oninput={()=>confirmed=false}/>
                </label>
              {/if}
              <label>Αιτιολογία αλλαγής (χωρίς προσωπικά στοιχεία)
                <textarea aria-label="Αιτιολογία αλλαγής (χωρίς προσωπικά στοιχεία)" rows="3" maxlength="250" bind:value={reason} oninput={()=>confirmed=false} placeholder="π.χ. Διάλειμμα Χριστουγέννων ή αλλαγή προγράμματος"></textarea>
              </label>
              <label class="attest"><input type="checkbox" bind:checked={confirmed}/>
                Επιβεβαιώνω την αλλαγή για {selected==='all'?'όλη την Ακαδημία':'την κατηγορία '+selected}.</label>
              <button type="button" class="admin-primary" disabled={!ready||busy} onclick={()=>void run(true)}>Αποθήκευση ρύθμισης</button>
            </fieldset>
          {:else}<p class="admin-muted">Οι γενικοί κανόνες παραμένουν αρμοδιότητα Super Admin. Εδώ μπορείτε να βλέπετε το ισχύον ημερολόγιο της σχολής.</p>{/if}
        </div>
      {/if}
    {/if}
    <p class="admin-muted scope-note">Οι κανόνες αφορούν νέες εγγενείς αναθέσεις μαθημάτων στους παίκτες της Ακαδημίας, χειροκίνητες ή αυτόματες. Δεν αλλάζουν το ήδη παραδομένο μάθημα, την αξιολόγηση, τα αποτελέσματα, την παλαιά εκπαιδευτική ροή ή τη συνδρομή φιλάθλων.</p>
  </section>
  {#if canEdit&&!schoolManager}<AdminTrainingSchoolGroupCalendar {actorId} {canEdit} {onExpired} {onRevoked}/>{/if}
  <AdminTrainingSchoolCadence {actorId} {canEdit} {onExpired} {onRevoked} onSaved={()=>{cadenceRevision++;historyRevision++;}}/>
  <AdminTrainingSchoolAssessment {actorId} {canEdit} {onExpired} {onRevoked} {cadenceRevision} onSaved={()=>historyRevision++}/>
  <AdminTrainingSchoolSettingsHistory {actorId} canViewReasons={canEdit} refreshRevision={historyRevision} {onExpired} {onRevoked}/>
  {#if canReadContent}
  <section class="settings-links" aria-labelledby="school-related-settings">
    <h3 id="school-related-settings">Υπόλοιπες ρυθμίσεις της σχολής</h3>
    <div class="link-grid">
      <a href="#hub-library"><strong>Τι παραδίδεται</strong><span>Βιβλιοθήκη, έλεγχος εκδόσεων και δημοσίευση υλικού.</span></a>
      {#if canWriteContent}<a href="#hub-create"><strong>Δημιουργία περιεχομένου</strong><span>Νέα μαθήματα, άρθρα, ασκήσεις και περιγραφές.</span></a>{/if}
      {#if canReview}
        <a href="#hub-review"><strong>Ηλικίες, πρόσβαση & εγκρίσεις</strong><span>Ηλικιακές πολιτικές, εβδομαδιαίες ενότητες, στόχοι, προσωπικό και αυτόματος προγραμματισμός.</span></a>
      {/if}
      {#if canReview||schoolManager}
        <a href="#hub-curriculum"><strong>Περιεχόμενο ανά αίθουσα</strong><span>Αντιστοίχιση εγκεκριμένων μαθημάτων σε θεματικές ενότητες.</span></a>
        <a href={quizPath+'?organization_id=lefteria_fc_academy&from=hub-settings'}><strong>Ερωτήσεις & αξιολογήσεις</strong><span>Δημιουργία, έλεγχος και έγκριση εβδομαδιαίων κουίζ.</span></a>
      {/if}
      {#if !schoolManager}<a href="#hub-fans"><strong>Συνδρομές</strong><span>Ξεχωριστή πρόσβαση εκπαιδευτικού περιεχομένου φιλάθλων.</span></a>{/if}
    </div>
  </section>
  {/if}
</section>
<style>
  .school-settings{display:grid;gap:22px;min-width:0}
  h2,h3,h4,p{margin:0}h2{font-size:clamp(1.3rem,3vw,1.8rem)}h3{font-size:1.1rem}h4{font-size:1rem}
  header,.calendar-panel,.rule-detail,.settings-links{display:grid;gap:12px;min-width:0}
  .calendar-panel{padding:clamp(12px,2vw,20px);border:1px solid var(--admin-border,var(--admin-line));border-radius:8px}
  .panel-head{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}
  .panel-head>div{display:grid;gap:5px}
  .rule-grid,.link-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,180px),1fr));gap:10px;min-width:0}
  .rule,.link-grid a{display:grid;gap:8px;text-align:start;padding:14px;min-width:0;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;color:inherit;background:var(--admin-surface,transparent);text-decoration:none;font:inherit;overflow-wrap:anywhere}
  .rule{cursor:pointer;min-height:84px}.rule.selected{border-color:var(--admin-gold);box-shadow:inset 3px 0 var(--admin-gold)}
  .rule span,.rule small,.link-grid span{font-size:13px;line-height:1.5}.rule small{color:var(--admin-gold)}
  .rule-detail{border-top:1px solid var(--admin-border,var(--admin-line));padding-top:16px}
  p{line-height:1.55;overflow-wrap:anywhere}
  .reason{padding:10px;border-inline-start:2px solid var(--admin-gold)}
  .effective-calendar{display:grid;gap:8px;padding:12px;border:1px solid var(--admin-border,var(--admin-line));border-radius:6px;min-width:0}
  .effective-calendar ul{margin:0;padding-inline-start:20px;overflow-wrap:anywhere;line-height:1.55}.effective-calendar .admin-muted{font-size:12px}
  fieldset{display:grid;gap:12px;border:0;margin:0;padding:0;min-width:0}
  legend{font-weight:700;margin-bottom:8px}label{display:grid;gap:5px;min-width:0;font-size:14px}
  input,select,textarea{font:inherit;color:inherit;box-sizing:border-box;min-width:0;width:100%;min-height:44px;background:var(--admin-surface);border:1px solid var(--admin-border);border-radius:6px;padding:8px}
  .attest{display:flex;gap:10px;align-items:flex-start;line-height:1.5}.attest input{width:20px;height:20px;min-height:20px;flex:none;accent-color:var(--admin-gold)}
  .admin-primary,.admin-secondary{min-height:44px;justify-self:start;max-width:100%;white-space:normal}
  .scope-note{font-size:12px}.link-grid a:hover{border-color:var(--admin-gold)}
</style>
