<script lang="ts">
  import {onMount} from 'svelte';
  import {validCohortQueueStatus,type CohortStatus} from './training-cohort-queue.ts';
  let expanded=$state(false),busy=$state(false),band=$state('U10'),locale=$state('el'),focus=$state('passing_decisions');
  let attested=$state(false),status=$state<CohortStatus|null>(null),error=$state('');
  let generation=0,request:AbortController|null=null;
  const messages:Record<CohortStatus,string>={
    queued:'Το γενικό αίτημα προστέθηκε στην ουρά επεξεργασίας. Το υλικό χρειάζεται ανθρώπινο έλεγχο.',
    already_requested:'Υπάρχει ήδη σχετικό αίτημα. Δεν δημιουργήθηκε δεύτερο.',
    insufficient_demand:'Δεν πληρούνται οι προϋποθέσεις συγκεντρωτικής ζήτησης.',
    material_available:'Υπάρχει ήδη εγκεκριμένο σχετικό υλικό.',
    disabled:'Η λειτουργία ή η απαιτούμενη έγκριση δεν είναι ενεργή.',
    unavailable:'Η επιλεγμένη ηλικιακή κατηγορία δεν είναι διαθέσιμη.'
  };
  function reset(){attested=false;status=null;error='';}
  function clear(){generation++;request?.abort();request=null;busy=false;reset();}
  async function submit(){
    if(!expanded||busy||!attested||document.hidden)return;
    if(!window.confirm('Να καταχωριστεί γενικό αίτημα εκπαιδευτικού προσχεδίου;'))return;
    const id=++generation,abort=new AbortController();request=abort;busy=true;status=null;error='';
    const current=()=>id===generation&&!abort.signal.aborted&&!document.hidden;
    try{
      const response=await fetch('/api/admin/hub/training-cohort-brief',{
        method:'POST',credentials:'same-origin',cache:'no-store',signal:abort.signal,
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({age_band:band,locale,focus,attested:true})});
      if(!current())return;
      if(!response.ok)throw new Error(response.status===503?'Η λειτουργία δεν είναι διαθέσιμη.':'Το αίτημα δεν επιβεβαιώθηκε.');
      const data:unknown=await response.json();
      if(!current())return;
      if(!validCohortQueueStatus(data))throw new Error('Μη επαληθευμένη κατάσταση αιτήματος.');
      status=data.status;
    }catch(e){if(current())error=e instanceof Error?e.message:'Αποτυχία αιτήματος.';}
    finally{if(current()){busy=false;request=null;attested=false;}}
  }
  onMount(()=>{
    const visibility=()=>{if(document.hidden)clear();};
    document.addEventListener('visibilitychange',visibility);
    return()=>{clear();document.removeEventListener('visibilitychange',visibility);};
  });
</script>
<section class="cohort-panel" data-testid="training-cohort-editorial-queue">
  <header><h3>AI · Εκπαιδευτικές ανάγκες</h3><button type="button" aria-expanded={expanded} disabled={busy}
    onclick={()=>{expanded=!expanded;clear();}}>{expanded?'Απόκρυψη':'Νέο αίτημα'}</button></header>
  {#if expanded}
    <p>Δημιουργία γενικού προσχεδίου μόνο εφόσον υπάρχει επαρκής συγκεντρωτική ανάγκη και δεν υπάρχει ήδη κατάλληλο υλικό. Δεν αποστέλλονται στοιχεία παιδιών.</p>
    <fieldset disabled={busy}>
      <label>Ηλικιακή κατηγορία<select bind:value={band} onchange={reset}>{#each ['U6','U8','U10','U12','U14','U16','U18'] as b}<option value={b}>{b}</option>{/each}</select></label>
      <label>Γλώσσα<select bind:value={locale} onchange={reset}><option value="el">Ελληνικά</option><option value="en">English</option></select></label>
      <label>Εκπαιδευτική εστίαση<select bind:value={focus} onchange={reset}><option value="passing_decisions">Επιλογές πάσας</option><option value="passing_execution">Αποφυγή ανακοπών</option></select></label>
      <label class="attest"><input type="checkbox" bind:checked={attested}/> Επιβεβαιώνω ότι ζητώ μόνο γενικό εκπαιδευτικό προσχέδιο, όχι αξιολόγηση παιδιού ή αυτόματη δημοσίευση.</label>
      <button class="submit" type="button" disabled={!attested||busy} onclick={()=>void submit()}>{busy?'Επαλήθευση…':'Καταχώριση αιτήματος'}</button>
    </fieldset>
    {#if status}<p role="status">{messages[status]}</p>{/if}
    {#if error}<p role="alert">{error}</p>{/if}
    <p class="note">Τα προσχέδια ακολουθούν την υπάρχουσα διαδικασία ελέγχου κειμένου, εικόνων και δημοσίευσης. Δεν αποστέλλονται αυτόματα στους παίκτες.</p>
  {/if}
</section>
<style>
  .cohort-panel{border:1px solid var(--admin-border,var(--admin-line));padding:12px;margin-block:12px;min-width:0}
  header{display:flex;justify-content:space-between;align-items:center;gap:12px;flex-wrap:wrap}
  h3{margin:0;font-size:16px}p{line-height:1.55;overflow-wrap:anywhere}
  fieldset{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,180px),1fr));gap:10px;border:0;padding:0;min-width:0}
  label{display:grid;gap:5px;font-size:14px;min-width:0}
  .attest{grid-column:1/-1;display:flex;align-items:center;gap:10px}.attest input{width:20px;height:20px;flex-shrink:0}
  select,button{box-sizing:border-box;font:inherit;min-height:44px;padding:8px 12px;color:inherit;background:var(--admin-surface,var(--admin-surface));border:1px solid var(--admin-border);border-radius:6px;max-width:100%}
  button{font-weight:700;cursor:pointer}button:disabled{opacity:.5;cursor:default}.submit{background:var(--admin-gold);color:#17191d;border-color:var(--admin-accent-border)}.note{font-size:13px}
</style>
