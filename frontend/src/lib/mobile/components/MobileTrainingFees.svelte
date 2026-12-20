<script lang="ts">
  import RecordActions from '../../public/RecordActions.svelte';
  import { untrack } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import { validParentTrainingFees, validTrainingFeePreferences, trainingFeeSummary, payablHostedLink,
    type ParentTrainingFees } from '../finance.ts';
  import { formatCalendarDate } from '../calendar.ts';
  import './mobile-theme.css';

  let { controller }: {controller:MobileAuthController}=$props();
  let status=$state<'loading'|'ready'|'error'>('loading');
  let snapshot=$state<ParentTrainingFees|null>(null);
  let message=$state('');
  let saving=$state(false);
  let downloading=$state<string|null>(null);
  let refresh=$state(0);
  let day=$state(5);
  let saveCard=$state(false);
  let automatic=$state(false);
  let initialized=$state(false);
  const summary=$derived(trainingFeeSummary(snapshot?.fees ?? []));

  const money=(cents:number)=>new Intl.NumberFormat('el-CY',
    {style:'currency',currency:'EUR'}).format(cents/100);

  $effect(()=>{
    void refresh;
    let valid=true;
    status='loading';
    untrack(()=>{
      void controller.getTrainingFees().then(result=>{
        if(!valid)return;
        if(!validParentTrainingFees(result))throw new Error('Μη επαληθευμένα στοιχεία χρεώσεων.');
        snapshot=result;
        if(!initialized){
          day=result.preferred_day;saveCard=result.save_card_requested;
          automatic=result.automatic_collection_requested;initialized=true;
        }
        status='ready';
      }).catch(error=>{
        if(!valid)return;
        status='error';snapshot=null;
        message=error instanceof Error?error.message:'Η οικονομική καρτέλα δεν είναι διαθέσιμη.';
      });
    });
    return()=>{valid=false;};
  });

  async function downloadPdf(ids:string[]) {
    if(downloading||ids.length<1||ids.length>20)return;
    downloading=ids.join(',');message='';
    try{
      const file=await controller.downloadTrainingInvoice(ids);
      const url=URL.createObjectURL(file);
      const anchor=document.createElement('a');
      anchor.href=url;
      anchor.download=ids.length===1?'invoice-'+ids[0].slice(0,8)+'.pdf':
        'family-invoice-'+ids.length+'.pdf';
      document.body.appendChild(anchor);anchor.click();anchor.remove();
      window.setTimeout(()=>URL.revokeObjectURL(url),30000);
    }catch(error){message=error instanceof Error?error.message:'Το PDF δεν είναι διαθέσιμο.';}
    finally{downloading=null;}
  }
  async function savePreference(event:SubmitEvent){
    event.preventDefault();
    if(saving||!Number.isInteger(day)||day<1||day>31||
       (automatic&&!saveCard))return;
    saving=true;message='';
    try{
      const response=await controller.saveTrainingFeePreferences(day,saveCard,automatic);
      if(!validTrainingFeePreferences(response) || response.preferred_day!==day ||
         response.save_card_requested!==saveCard || response.automatic_collection_requested!==automatic)
        throw new Error('Δεν επιβεβαιώθηκαν οι προτιμήσεις.');
      message='Οι προτιμήσεις καταχωρίστηκαν. Αυτόματες χρεώσεις δεν είναι ενεργές.';
      refresh+=1;
    }catch(error){
      message=error instanceof Error?error.message:'Η αποθήκευση δεν ολοκληρώθηκε.';
    }finally{saving=false;}
  }
</script>

<section class="parent-fees app-destination" aria-label="Οικονομικά Ακαδημίας" data-testid="parent-training-fees">
  <header class="app-workspace-heading">
    <h1>Πληρωμές</h1>
    <p>Χρεώσεις προπονήσεων, παραστατικά και προτιμήσεις πληρωμής.</p>
  </header>
  {#if status==='loading'}
    <p class="fee-notice" role="status">Έλεγχος οφειλών και επαληθευμένης κηδεμονίας…</p>
  {:else if status==='error'}
    <p class="fee-notice" role="alert">{message}</p>
    <button class="fee-secondary" type="button" onclick={()=>refresh+=1}>Δοκιμή ξανά</button>
  {:else if snapshot}
    <dl class="fee-summary">
      <div><dt>Εκκρεμές ποσό</dt>
        <dd>{money(summary.outstandingCents)}</dd></div>
      <div><dt>Χρεωμένοι μήνες</dt><dd>{summary.billedMonths}</dd></div>
    </dl>
    {#if snapshot.fees.length===100}
      <p class="fee-caption">Τα σύνολα αφορούν τις 100 πιο πρόσφατες χρεώσεις που εμφανίζονται.</p>
    {/if}
    <div class="fee-workspace app-split-pane">
    <section class="fee-card app-surface" data-testid="issued-training-months">
      <div class="fee-card-title"><h2>Χρεώσεις ανά παιδί</h2>
        <button class="fee-secondary" type="button" onclick={()=>refresh+=1}>Ανανέωση</button></div>
      {#if snapshot.fees.length>1}
        <button class="fee-secondary" type="button" disabled={downloading!==null}
          onclick={()=>void downloadPdf(snapshot?.fees.slice(0,20).map(fee=>fee.id) ?? [])}
          data-testid="parent-download-family-invoice">
          {downloading?'Προετοιμασία PDF…':'Λήψη οικογενειακού PDF'+(snapshot.fees.length>20?' · 20 πρώτα':'')}
        </button>
      {/if}
      {#if snapshot.fees.length===0}
        <p class="fee-notice">Δεν έχουν εκδοθεί μηνιαίες χρεώσεις για αυτόν τον λογαριασμό.</p>
      {:else}
        <ul class="fee-list">
          {#each snapshot.fees as fee (fee.id)}
            <li>
              <div class="fee-row-title">
                <div><strong>{fee.child_name}</strong><small><time datetime={fee.fee_month.slice(0,7)}>{formatCalendarDate(fee.fee_month,{month:'long',year:'numeric'})}</time>
                  · Προτεινόμενη ημερομηνία πληρωμής <time datetime={fee.due_date}>{formatCalendarDate(fee.due_date,{day:'numeric',month:'long',year:'numeric'})}</time></small></div>
                <strong>{money(fee.amount_cents)}</strong>
              </div>
              {#if fee.status==='paid'}
                <p class="fee-status paid">Εξοφλήθηκε · επιβεβαιωμένη συναλλαγή</p>
              {:else if fee.status==='review_required'||fee.payment_status==='review_required'}
                <p class="fee-status review">Αναμονή ελέγχου από την Ακαδημία</p>
              {:else if fee.payment_status==='awaiting_settlement'}
                <p class="fee-status review">Σε αναμονή εκκαθάρισης · δεν έχει εξοφληθεί</p>
              {:else}
                <p class="fee-status due">Οφειλή σε εκκρεμότητα</p>
              {/if}
              <RecordActions label="Παραστατικό διδάκτρων" context={`${$controller.user?.id}:${$controller.user?.role}:${$controller.organization?.organization_id}:${fee.id}:${fee.status}:${fee.payment_status}`} >{#snippet more()}
              <button type="button" class="fee-secondary" disabled={downloading!==null}
                onclick={()=>void downloadPdf([fee.id])}
                data-testid="parent-download-invoice">
                {downloading===fee.id?'Λήψη…':'Λήψη PDF τιμολογίου / απόδειξης'}
              </button>
              {#if fee.status==='issued'&&fee.payment_status==='ready'&&payablHostedLink(fee.checkout_url)}
                <a class="fee-pay" href={fee.checkout_url} target="_blank" rel="noopener noreferrer"
                  data-testid="parent-fee-click-to-pay">Πληρωμή με κάρτα · payabl.</a>
              {/if}{/snippet}</RecordActions>
              {#if fee.status==='issued'&&fee.payment_status==='not_created'}<p class="fee-notice">Ο ασφαλής σύνδεσμος πληρωμής δεν έχει εκδοθεί ακόμη.</p>{/if}
            </li>
          {/each}
        </ul>
      {/if}
      <p class="fee-caption">Το άνοιγμα της σελίδας πληρωμής δεν θεωρείται εξόφληση.
        Το ποσό ενημερώνεται μόνον όταν επιβεβαιωθεί από την payabl.</p>
    </section>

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
</section>

<style>
  .parent-fees{max-width:1180px;color:var(--lf-text)}
  .fee-summary{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:1px;margin:0;background:var(--lf-line);border:1px solid var(--lf-line)}
  .fee-summary>div{padding:clamp(14px,3vw,25px);background:var(--lf-surface);overflow-wrap:anywhere}
  .fee-summary dt{color:var(--lf-muted);font-size:14px}
  .fee-summary dd{margin:6px 0 0;color:var(--lf-accent-bright);font:800 clamp(30px,5vw,56px)/1 var(--lf-heading);font-variant-numeric:tabular-nums}
  .fee-summary>div:first-child{background:var(--lf-accent)}
  .fee-summary>div:first-child :is(dt,dd){color:var(--lf-on-accent)}
  .fee-card h2{margin:0 0 14px;font-family:var(--lf-heading);font-size:23px}
  .fee-card-title{display:flex;flex-wrap:wrap;justify-content:space-between;gap:4px 12px;align-items:start}
  .fee-list{list-style:none;display:grid;gap:12px;padding:0;margin:10px 0}
  .fee-list li{padding:14px;background:var(--lf-bg);border:1px solid var(--lf-line);border-radius:10px}
  .fee-row-title{display:flex;justify-content:space-between;gap:12px;align-items:flex-start}
  .fee-row-title strong{font-size:16px;font-variant-numeric:tabular-nums}
  .fee-row-title small{display:block;color:var(--lf-muted);font-size:13px;margin-top:5px}
  .fee-status{font-size:13px;margin:14px 0}.paid{color:#a8dfbc}.review{color:#ffc980}.due{color:#d4d4d4}
  .fee-pay{display:inline-flex;align-items:center;min-height:44px;text-decoration:none;padding:9px 13px;background:var(--lf-accent);
    color:var(--lf-on-accent);border:0;border-radius:8px;font-weight:700;cursor:pointer}
  .fee-pay:disabled{opacity:.45;cursor:not-allowed}
  .fee-secondary{margin:0 4px 5px 0;min-height:44px;padding:8px 12px;background:transparent;color:var(--lf-text);border:1px solid var(--lf-line);border-radius:8px;cursor:pointer}
  .fee-notice{color:var(--lf-text);font-size:14px}.fee-caption{color:var(--lf-muted);font-size:13px;line-height:1.5}
  .fee-form{display:grid;gap:11px}.fee-form>label:not(.fee-check){font-weight:700;font-size:14px}
  .fee-form>input{width:min(100%,140px);min-height:44px;background:var(--lf-bg);color:var(--lf-text);padding:11px;border:1px solid var(--lf-line);border-radius:8px}
  .fee-check{display:flex;gap:12px;align-items:flex-start;line-height:1.5;font-size:14px}
  .fee-check input{margin-top:5px;flex-shrink:0;width:17px;height:17px}
  @media(min-width:780px) and (max-width:1023px), (min-width:1180px){.fee-workspace{grid-template-columns:minmax(0,1.35fr) minmax(260px,.75fr)}}
  @media(max-width:400px){.fee-summary{grid-template-columns:1fr}.fee-row-title{flex-direction:column}}
</style>
