<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import RecordActions from '../../public/RecordActions.svelte';
  import { flushSync, onMount, untrack } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import { validParentTrainingFees, validTrainingFeePreferences, parentFinanceChildren, parentFinanceView, createParentFinanceScopeGuard,
    type ParentTrainingFees, type TrainingFee, type ParentFeeBucket } from '../finance.ts';
  import { clubToday, formatCalendarDate } from '../calendar.ts';
  import './mobile-theme.css';

  let { controller }: {controller:MobileAuthController}=$props();
  let status=$state<'loading'|'ready'|'error'>('loading');
  let snapshot=$state<ParentTrainingFees|null>(null);
  let readError=$state(''),downloadError=$state(''),message=$state('');
  let saving=$state(false),downloading=$state<string|null>(null);
  let refresh=$state(0),day=$state(5);
  let saveCard=$state(false),automatic=$state(false),initialized=$state(false);
  let selectedChild=$state('');
  let today=$state(clubToday()),visible=$state(false);
  let alive=false,pageAway=false,generation=0,downloadSequence=0,refreshRun=0,loadingFamilyFor=0;
  const scope=createParentFinanceScopeGuard();
  let loadedScope:number|null=null;
  const familyVerified=$derived($controller.status==='authenticated'&&$controller.user?.role==='parent'&&
    !!$controller.user.current_role_available&&!$controller.busy&&!$controller.familyRevokingPlayerId&&
    !$controller.guardianRevokingId&&$controller.familyStatus==='ready'&&$controller.family!==null);
  const familyChildren=$derived(familyVerified?($controller.family?.children??[]).filter(child=>
    child.organization_id==='lefteria_fc_academy'&&child.team_type==='Academy'):[]);
  // Finance data is payer-authoritative; a verified current family is a
  // mandatory additional scope for this wallet. Never widen cached rows.
  const scopedFees=$derived(familyVerified?(snapshot?.fees??[]).filter(fee=>
    familyChildren.some(child=>child.id===fee.player_id)):[]);
  const scopeMismatch=$derived(!!snapshot&&scopedFees.length!==snapshot.fees.length);
  const historyLimited=$derived((snapshot?.fees.length??0)>=100);
  const displayedSubset=$derived(historyLimited||scopeMismatch);
  const children=$derived(parentFinanceChildren(scopedFees,familyChildren));
  const childId=$derived(selectedChild|| (children.length===1?children[0].id:null));
  const selectionMissing=$derived(!!selectedChild&&!children.some(child=>child.id===selectedChild));
  const view=$derived(parentFinanceView(scopedFees,childId,today));
  const sections=$derived([
    {key:'due' as const,title:'Οφειλές έως σήμερα',rows:view.groups.due,cents:view.dueCents},
    {key:'upcoming' as const,title:'Επόμενες χρεώσεις',rows:view.groups.upcoming,cents:view.upcomingCents},
    {key:'pending' as const,title:'Σε αναμονή επιβεβαίωσης',rows:view.groups.pending,cents:view.pendingCents},
    {key:'review' as const,title:'Χρειάζονται έλεγχο',rows:view.groups.review,cents:view.reviewCents}
  ]);
  const money=(cents:number)=>new Intl.NumberFormat('el-CY',
    {style:'currency',currency:'EUR'}).format(cents/100);
  const displayedMoney=(cents:number)=>displayedSubset&&cents===0?'Μη επιβεβαιωμένο':money(cents);

  function invalidateWallet(){
    generation++;downloadSequence++;loadedScope=null;
    snapshot=null;downloading=null;downloadError='';initialized=false;
  }
  function requestRefresh(){
    refreshRun++;loadingFamilyFor=0;invalidateWallet();
    status='loading';readError='';refresh++;
  }
  function suspend(){
    if(!alive)return;
    refreshRun++;loadingFamilyFor=0;
    flushSync(()=>{
      invalidateWallet();visible=false;status='loading';
      readError='';message='';
    });
  }
  function resume(){
    if(alive&&!pageAway&&document.visibilityState==='visible'&&!visible){
      today=clubToday();visible=true;requestRefresh();
    }
  }
  onMount(()=>{
    alive=true;
    // Store subscriptions are synchronous. Even a change which recovers
    // before the next render must permanently invalidate old completions.
    const unsubscribe=controller.subscribe(state=>{
      const actor=state.status==='authenticated'&&state.user?.role==='parent'&&state.user.current_role_available
        ?JSON.stringify([state.user.id,state.user.phone,state.user.role]):null;
      const verified=actor!==null&&!state.busy&&!state.familyRevokingPlayerId&&!state.guardianRevokingId&&
        state.familyStatus==='ready'?state.family:null;
      if(scope.observe(actor,verified)){
        invalidateWallet();
        if(visible&&!loadingFamilyFor){
          status='error';readError='Η πρόσβαση στα οικονομικά άλλαξε. Ανανέωσε για επαλήθευση.';
        }
      }
    });
    function visibility(){if(document.visibilityState==='visible')resume();else suspend();}
    function hide(){pageAway=true;suspend();}
    function show(){pageAway=false;resume();}
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',hide);
    window.addEventListener('pageshow',show);
    const timer=window.setInterval(()=>{if(visible)today=clubToday();},60000);
    resume();
    return()=>{
      alive=false;refreshRun++;generation++;downloadSequence++;
      unsubscribe();window.clearInterval(timer);
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);
      window.removeEventListener('pageshow',show);
    };
  });

  async function readWallet(){
    const run=++refreshRun;
    loadingFamilyFor=run;invalidateWallet();status='loading';
    today=clubToday();readError='';
    let marker:number|null=null;
    const active=()=>alive&&visible&&run===refreshRun;
    try{
      // Complete a fresh family verification BEFORE starting the fee read.
      // Loading/error is never authority to display a prior fee response.
      const verified=await controller.loadFamily();
      if(!active())return;
      loadingFamilyFor=0;
      marker=scope.capture();
      if(!verified||marker===null)throw new Error('Δεν επιβεβαιώθηκε η πρόσβαση στα παιδιά. Δοκίμασε ξανά.');
      const result=await controller.getTrainingFees();
      if(!active()||!scope.current(marker))return;
      if(!validParentTrainingFees(result))throw new Error('Μη επαληθευμένα στοιχεία χρεώσεων.');
      loadedScope=marker;snapshot=result;
      if(!initialized){
        day=result.preferred_day;saveCard=result.save_card_requested;
        automatic=result.automatic_collection_requested;initialized=true;
      }
      status='ready';
    }catch(error){
      if(!active()||(marker!==null&&!scope.current(marker)))return;
      invalidateWallet();status='error';
      readError=error instanceof Error?error.message:'Η οικονομική καρτέλα δεν είναι διαθέσιμη.';
    }finally{
      if(loadingFamilyFor===run)loadingFamilyFor=0;
    }
  }
  $effect(()=>{
    void refresh;
    if(!visible)return;
    untrack(()=>{void readWallet();});
    return()=>{refreshRun++;loadingFamilyFor=0;};
  });

  async function downloadPdf(ids:string[],receipt=false) {
    if(!alive||!visible||status!=='ready'||!scope.current(loadedScope)||downloading||selectionMissing||
      ids.length<1||ids.length>20||new Set(ids).size!==ids.length||
      !ids.every(id=>view.fees.some(fee=>fee.id===id&&(!receipt||fee.status==='paid'))))return;
    const marker=generation,operation=++downloadSequence,loaded=snapshot,authorization=loadedScope;
    const current=()=>alive&&visible&&scope.current(authorization)&&operation===downloadSequence&&marker===generation&&snapshot===loaded&&
      ids.every(id=>view.fees.some(fee=>fee.id===id&&(!receipt||fee.status==='paid')));
    downloading=ids.join(',');downloadError='';
    try{
      const file=await controller.downloadTrainingInvoice(ids);
      if(!current())return;
      const url=URL.createObjectURL(file);
      const anchor=document.createElement('a');
      anchor.href=url;
      anchor.download=ids.length===1?(receipt?'receipt-':'invoice-')+ids[0]+'.pdf':
        'family-invoice-'+ids.length+'.pdf';
      document.body.appendChild(anchor);anchor.click();anchor.remove();
      window.setTimeout(()=>URL.revokeObjectURL(url),30000);
    }catch(error){if(current())downloadError=error instanceof Error?error.message:'Το PDF δεν είναι διαθέσιμο.';}
    finally{if(alive&&operation===downloadSequence)downloading=null;}
  }
  async function savePreference(event:SubmitEvent){
    event.preventDefault();
    if(!alive||!visible||status!=='ready'||!scope.current(loadedScope)||saving||!Number.isInteger(day)||day<1||day>31||
       (automatic&&!saveCard))return;
    const marker=generation;
    saving=true;message='';
    try{
      const response=await controller.saveTrainingFeePreferences(day,saveCard,automatic);
      if(!alive||!visible||marker!==generation)return;
      if(!validTrainingFeePreferences(response) || response.preferred_day!==day ||
         response.save_card_requested!==saveCard || response.automatic_collection_requested!==automatic)
        throw new Error('Δεν επιβεβαιώθηκαν οι προτιμήσεις.');
      message='Οι προτιμήσεις καταχωρίστηκαν. Αυτόματες χρεώσεις δεν είναι ενεργές.';
      requestRefresh();
    }catch(error){
      if(alive&&visible&&marker===generation)message=error instanceof Error?error.message:'Η αποθήκευση δεν ολοκληρώθηκε.';
    }finally{if(alive)saving=false;}
  }
</script>

{#snippet feeRow(fee:TrainingFee,bucket:ParentFeeBucket)}
  <li data-fee-id={fee.id} data-player-id={fee.player_id} data-fee-bucket={bucket}>
    <div class="fee-row-title">
      <div>
        <strong>{children.find(child=>child.id===fee.player_id)?.name??fee.child_name}</strong>
        <small>Δίδακτρα · <time datetime={fee.fee_month.slice(0,7)}>{formatCalendarDate(fee.fee_month,{month:'long',year:'numeric'})}</time></small>
        {#if bucket!=='paid'}<small>Ημερομηνία πληρωμής <time datetime={fee.due_date}>{formatCalendarDate(fee.due_date,{day:'numeric',month:'long',year:'numeric'})}</time></small>{/if}
      </div>
      <strong class="row-amount">{money(fee.amount_cents)}</strong>
    </div>
    {#if bucket==='paid'}
      <p class="fee-status paid">Εξοφλήθηκε · επιβεβαιωμένη συναλλαγή</p>
    {:else if bucket==='review'}
      <p class="fee-status review">Αναμονή ελέγχου από την Ακαδημία</p>
    {:else if fee.payment_status==='awaiting_settlement'}
      <p class="fee-status review">Σε αναμονή εκκαθάρισης · δεν έχει εξοφληθεί</p>
    {:else if bucket==='pending'}
      <p class="fee-status review">Σε εξέλιξη συναλλαγή · δεν έχει εξοφληθεί</p>
    {:else if bucket==='due'}
      <p class="fee-status due">Οφειλή σε εκκρεμότητα</p>
      <small class="fee-caption">{fee.due_date===today?'Λήγει σήμερα':'Η ημερομηνία πληρωμής έχει περάσει'}</small>
    {:else}
      <p class="fee-status">Επόμενη χρέωση</p>
    {/if}
    <RecordActions label="Παραστατικό διδάκτρων" context={`${$controller.user?.id}:${$controller.user?.role}:${fee.id}:${fee.status}:${fee.payment_status}`}>
      {#snippet primary()}
        <button type="button" class="fee-secondary" data-row-action="download" disabled={downloading!==null}
          onclick={()=>void downloadPdf([fee.id],bucket==='paid')} data-testid="parent-download-invoice">
          {downloading===fee.id?'Λήψη…':bucket==='paid'?'Λήψη απόδειξης PDF':'Λήψη τιμολογίου PDF'}
        </button>
      {/snippet}
    </RecordActions>
    {#if fee.status==='issued'&&fee.payment_status==='ready'}
      <p class="fee-notice" role="status" data-testid="parent-fee-in-app-payment-unavailable">Η πληρωμή με κάρτα δεν είναι διαθέσιμη μέσα στην εφαρμογή ακόμη. Η οφειλή δεν θεωρείται εξοφλημένη μέχρι να επιβεβαιωθεί από την payabl. Επικοινώνησε με τη γραμματεία.</p>
    {/if}
    {#if fee.status==='issued'&&fee.payment_status==='not_created'}<p class="fee-notice">Ο ασφαλής σύνδεσμος πληρωμής δεν έχει εκδοθεί ακόμη.</p>{/if}
    {#if fee.status==='issued'&&fee.payment_status==='failed'}<p class="fee-notice">Η προηγούμενη συναλλαγή δεν ολοκληρώθηκε. Επιβεβαίωσε την κατάσταση με τη γραμματεία πριν από νέα πληρωμή.</p>{/if}
  </li>
{/snippet}

<section class="parent-fees app-destination" aria-label="Οικονομικά Ακαδημίας" data-testid="parent-training-fees">
  <header class="app-workspace-heading">
    <h1>Δίδακτρα Ακαδημίας</h1>
  </header>
  {#if status==='loading'}
    <p class="fee-notice" role="status">Έλεγχος οφειλών και επαληθευμένης κηδεμονίας…</p>
  {:else if status==='error'}
    <p class="fee-notice" role="alert">{readError}</p>
    <button class="fee-secondary" type="button" onclick={requestRefresh} data-testid="parent-finance-retry">Δοκιμή ξανά</button>
  {:else if snapshot&&familyVerified}
    <div class="finance-toolbar">
      {#if children.length>1||selectionMissing}
        <label for="parent-finance-child">Παιδί
          <select id="parent-finance-child" bind:value={selectedChild} disabled={downloading!==null}
            onchange={()=>{downloadError='';}} data-testid="parent-finance-child-filter">
            <option value="">Όλα τα παιδιά</option>
            {#if selectionMissing}<option value={selectedChild} disabled>Η προηγούμενη επιλογή δεν είναι διαθέσιμη</option>{/if}
            {#each children as child (child.id)}<option value={child.id}>{child.label}</option>{/each}
          </select>
        </label>
      {:else if children.length===1}
        <div class="finance-child-name" data-testid="parent-finance-single-child"><small>Παιδί</small><strong>{children[0].name}</strong></div>
      {:else}
        <p class="fee-caption">Δεν υπάρχουν διαθέσιμα στοιχεία παιδιών με χρεώσεις.</p>
      {/if}
      <button class="fee-secondary" type="button" disabled={saving}
        onclick={requestRefresh} data-testid="parent-finance-refresh">Ανανέωση</button>
    </div>
    {#if scopeMismatch}<p class="fee-notice" role="alert">Ορισμένα στοιχεία δεν συμφωνούν με την τρέχουσα πρόσβαση στα παιδιά και δεν εμφανίζονται. Ανανέωσε τα οικονομικά.</p>{/if}
    {#if historyLimited}
      <p class="fee-notice" role="status" data-testid="parent-finance-limited-history">Εμφανίζονται έως 100 πρόσφατες χρεώσεις της οικογένειας. Ενδέχεται να λείπουν παλαιότερες χρεώσεις. Τα ποσά αφορούν μόνο τις εμφανιζόμενες χρεώσεις· δεν έχει επιβεβαιωθεί το πλήρες υπόλοιπο.</p>
    {/if}
    {#if selectionMissing}
      <p class="fee-notice" role="status">Η πρόσβαση στο επιλεγμένο παιδί δεν είναι πλέον διαθέσιμη. Επίλεξε άλλο παιδί ή όλα τα παιδιά.</p>
    {:else if (scopeMismatch||historyLimited)&&view.fees.length===0}
      <p class="fee-notice" role="status" data-testid="parent-finance-incomplete">Δεν έχει επιβεβαιωθεί το υπόλοιπο για αυτή την επιλογή. Ανανέωσε για επαλήθευση.</p>
      <button class="fee-secondary" type="button" onclick={requestRefresh} data-testid="parent-finance-incomplete-retry">Δοκιμή ξανά</button>
    {:else}
      <p class="fee-caption">Επισκόπηση έως <time datetime={today}>{formatCalendarDate(today,{day:'numeric',month:'long',year:'numeric'})}</time> · διαθέσιμες χρεώσεις διδάκτρων</p>
      <dl class="fee-summary">
        <div><dt>Οφειλές έως σήμερα{#if displayedSubset} · εμφανιζόμενες χρεώσεις{/if}</dt><dd class:unconfirmed={displayedSubset&&view.dueCents===0} data-testid="parent-finance-due-total">{displayedMoney(view.dueCents)}</dd></div>
        <div><dt>Σύνολο μη εξοφλημένων{#if displayedSubset} · εμφανιζόμενες χρεώσεις{/if}</dt><dd class:unconfirmed={displayedSubset&&view.openCents===0} data-testid="parent-finance-open-total">{displayedMoney(view.openCents)}</dd></div>
        <div><dt>Εξοφλημένα δίδακτρα{#if displayedSubset} · εμφανιζόμενες χρεώσεις{/if}</dt><dd class:unconfirmed={displayedSubset&&view.paidCents===0} data-testid="parent-finance-paid-total">{displayedMoney(view.paidCents)}</dd></div>
      </dl>
      <p class="fee-caption">Οι μη εξοφλημένες χρεώσεις περιλαμβάνουν μελλοντικές οφειλές, συναλλαγές υπό επιβεβαίωση και ποσά υπό έλεγχο.</p>
      <div class="fee-workspace app-split-pane">
        <div class="finance-ledger">
          <section class="fee-card app-surface" data-testid="issued-training-months">
            <div class="fee-card-title"><h2>Εκκρεμότητες</h2></div>
            <p class="fee-caption">Η πληρωμή μέσα στην εφαρμογή δεν είναι ακόμη διαθέσιμη. Μην πληρώνεις ξανά ποσό που αναμένει επιβεβαίωση.</p>
            {#if view.fees.length>1}
              <button class="fee-secondary" type="button" disabled={downloading!==null}
                onclick={()=>void downloadPdf(view.fees.slice(0,20).map(fee=>fee.id))}
                data-testid="parent-download-family-invoice">
                {downloading?'Προετοιμασία PDF…':(childId?'Λήψη PDF επιλεγμένου παιδιού':'Λήψη οικογενειακού PDF')+(view.fees.length>20?' · 20 πρώτα':'')}
              </button>
            {/if}
            {#if downloadError}<p class="fee-notice" role="alert" data-testid="parent-finance-download-error">{downloadError}</p>{/if}
            {#if view.fees.length===0}
              <p class="fee-notice">Δεν υπάρχουν διαθέσιμες χρεώσεις διδάκτρων στο όνομά σου για αυτή την επιλογή.</p>
            {:else}
              {#each sections as section (section.key)}
                {#if section.key==='due'||section.rows.length}
                  <section class="fee-group" data-testid={'parent-finance-'+section.key}>
                    <h3>{section.title}{#if displayedSubset} · εμφανιζόμενες χρεώσεις{/if} <span>{displayedMoney(section.cents)}</span></h3>
                    {#if section.rows.length===0}
                      <p class="fee-caption">Δεν υπάρχουν οφειλές έως σήμερα στις εμφανιζόμενες χρεώσεις.</p>
                    {:else}<ul class="fee-list">{#each section.rows as fee (fee.id)}{@render feeRow(fee,section.key)}{/each}</ul>{/if}
                  </section>
                {/if}
              {/each}
            {/if}
          </section>
          <section class="fee-card app-surface" data-testid="parent-finance-history">
            <div class="fee-card-title">
              <div class="history-heading">
                <h2>Ιστορικό πληρωμών{#if displayedSubset} · εμφανιζόμενες χρεώσεις{/if}</h2>
                <ContextHint label="Πώς ταξινομούνται οι πληρωμές" context={childId??'all'} text="Επιβεβαιωμένα εξοφλημένα δίδακτρα κατά περίοδο χρέωσης. Η πραγματική ημερομηνία εξόφλησης και τα στοιχεία συναλλαγής αναγράφονται στο παραστατικό."/>
              </div>
              <strong>{displayedMoney(view.paidCents)}</strong>
            </div>
            {#if view.groups.paid.length===0}<p class="fee-notice">Δεν υπάρχουν εξοφλημένες χρεώσεις στις διαθέσιμες εγγραφές.</p>
            {:else}<ul class="fee-list">{#each view.groups.paid as fee (fee.id)}{@render feeRow(fee,'paid')}{/each}</ul>{/if}
            <p class="fee-caption">Για πληρωμές με κάρτα: Η οφειλή θεωρείται εξοφλημένη μόνον όταν επιβεβαιωθεί από την payabl. Οι πληρωμές με μετρητά απαιτούν επιβεβαιωμένη καταχώριση από την Ακαδημία.</p>
          </section>
        </div>
    <section class="fee-card app-surface">
      <h2>Προτιμήσεις μηνιαίων πληρωμών</h2>
      <form onsubmit={savePreference} class="fee-form">
        <label for="fee-preferred-day">Επιθυμητή ημέρα κάθε μήνα</label>
        <input id="fee-preferred-day" type="number" min="1" max="31" step="1"
          bind:value={day} disabled={saving} required/>
        <p class="fee-caption">Για μήνες με λιγότερες ημέρες επιλέγεται η τελευταία ημέρα του μήνα.
          Η επιλογή δεν δημιουργεί νέες χρεώσεις.</p>
        <label class="fee-check"><input type="checkbox" bind:checked={saveCard}
          onchange={(event)=>{ if(!event.currentTarget.checked) automatic=false; }} disabled={saving}/>
          Θέλω να αποθηκεύσω κάρτα με ασφάλεια στην payabl. όταν ενεργοποιηθεί η υπηρεσία.</label>
        <label class="fee-check"><input type="checkbox" bind:checked={automatic} disabled={saving||!saveCard}/>
          Αιτούμαι αυτόματη εξόφληση μόνο για μήνες που εκδίδει η Ακαδημία,
          την επιλεγμένη ημερομηνία, μετά από τη ρητή ενεργοποίηση της υπηρεσίας.</label>
        <p class="fee-notice">Οι κάρτες φυλάσσονται μόνο από την payabl., όχι από το σωματείο.
          Οι αυτόματες χρεώσεις <strong>δεν είναι ενεργές</strong>. Όταν υποστηρίζεται
          η αποθήκευση κάρτας από τον πάροχο, η επιλογή θα εμφανίζεται στην ασφαλή
          σελίδα πληρωμής.</p>
        <button class="fee-pay" type="submit" disabled={saving||!Number.isInteger(day)||day<1||day>31||automatic&&!saveCard}>
          {saving?'Αποθήκευση…':'Αποθήκευση προτιμήσεων'}</button>
        {#if message}<p class="fee-caption" role="status">{message}</p>{/if}
      </form>
    </section>

      </div>
    {/if}
  {:else}
    <p class="fee-notice" role="status">Η πρόσβαση στα οικονομικά χρειάζεται νέα επαλήθευση.</p>
    <button class="fee-secondary" type="button" onclick={requestRefresh} data-testid="parent-finance-retry">Δοκιμή ξανά</button>
  {/if}
</section>

<style>
  .parent-fees{max-width:1180px;color:var(--lf-text);min-width:0}
  .finance-toolbar{display:flex;align-items:end;justify-content:space-between;gap:12px;flex-wrap:wrap;margin:0 0 16px}
  .finance-toolbar label,.finance-child-name{display:grid;gap:6px;min-width:0;max-width:100%;font-size:14px}
  .finance-child-name small{color:var(--lf-muted)}
  .finance-toolbar select{max-width:100%;min-height:44px;background:var(--lf-surface);color:var(--lf-text);padding:10px 12px;border:1px solid var(--lf-line);border-radius:8px;font:inherit}
  .fee-summary{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:1px;margin:0;background:var(--lf-line);border:1px solid var(--lf-line);border-radius:12px;overflow:hidden}
  .fee-summary>div{padding:clamp(14px,3vw,25px);background:var(--lf-surface);overflow-wrap:anywhere;min-width:0}
  .fee-summary dt{color:var(--lf-muted);font-size:13px;line-height:1.35}
  .fee-summary dd{margin:8px 0 0;color:var(--lf-accent-bright);font:800 clamp(26px,4vw,48px)/1 var(--lf-heading);font-variant-numeric:tabular-nums}
  .fee-summary>div:first-child{background:var(--lf-accent)}
  .fee-summary>div:first-child :is(dt,dd){color:var(--lf-on-accent)}
  .finance-ledger{display:grid;gap:16px;min-width:0}
  .fee-card{min-width:0}
  .fee-card h2{margin:0 0 14px;font-family:var(--lf-heading);font-size:var(--lf-workspace-section)}
  .history-heading{display:flex;align-items:center;gap:4px;min-width:0}
  .fee-card-title{display:flex;flex-wrap:wrap;justify-content:space-between;gap:4px 12px;align-items:start}
  .fee-card-title>strong{font-variant-numeric:tabular-nums;color:var(--lf-accent-bright)}
  .fee-group{margin:18px 0 0}
  .fee-group h3{display:flex;flex-wrap:wrap;align-items:baseline;justify-content:space-between;gap:6px 12px;font-size:15px;margin:0 0 8px}
  .fee-group h3 span{color:var(--lf-muted);font-variant-numeric:tabular-nums}
  .fee-list{list-style:none;display:grid;gap:10px;padding:0;margin:10px 0}
  .fee-list li{padding:14px;background:var(--lf-bg);border:1px solid var(--lf-line);border-radius:10px;overflow-wrap:anywhere}
  .fee-row-title{display:flex;justify-content:space-between;gap:12px;align-items:flex-start}
  .fee-row-title>div{min-width:0}
  .fee-row-title strong{font-size:16px;font-variant-numeric:tabular-nums}
  .row-amount{flex-shrink:0}
  .fee-row-title small{display:block;color:var(--lf-muted);font-size:13px;margin-top:5px}
  .fee-status{font-size:13px;margin:12px 0 4px}.paid{color:#a8dfbc}.review{color:#ffc980}.due{color:var(--lf-accent-bright)}
  .fee-pay{display:inline-flex;align-items:center;min-height:44px;text-decoration:none;padding:9px 13px;background:var(--lf-accent);
    color:var(--lf-on-accent);border:0;border-radius:8px;font-weight:700;cursor:pointer}
  .fee-pay:disabled,.fee-secondary:disabled{opacity:.55;cursor:not-allowed}
  .fee-secondary{margin:0 0 5px 0;min-height:44px;padding:8px 12px;background:transparent;color:var(--lf-text);border:1px solid var(--lf-line);border-radius:8px;cursor:pointer}
  .fee-notice{color:var(--lf-text);font-size:14px;line-height:1.5}.fee-caption{color:var(--lf-muted);font-size:13px;line-height:1.5}
  .fee-form{display:grid;gap:11px}.fee-form>label:not(.fee-check){font-weight:700;font-size:14px}
  .fee-form>input{width:min(100%,140px);min-height:44px;background:var(--lf-bg);color:var(--lf-text);padding:11px;border:1px solid var(--lf-line);border-radius:8px}
  .fee-check{display:flex;gap:12px;align-items:flex-start;line-height:1.5;font-size:14px}
  .fee-check input{margin-top:5px;flex-shrink:0;width:17px;height:17px}
  @media(min-width:780px) and (max-width:1023px), (min-width:1180px){.fee-workspace{grid-template-columns:minmax(0,1.35fr) minmax(260px,.75fr)}}
  @media(max-width:620px){.fee-summary{grid-template-columns:repeat(2,minmax(0,1fr))}.fee-summary>div:first-child{grid-column:1/-1}}
  @media(max-width:360px){.fee-row-title{flex-direction:column}.finance-toolbar select{width:100%}}
  .fee-summary dd.unconfirmed{font-size:clamp(16px,2.4vw,25px);line-height:1.2}
</style>
