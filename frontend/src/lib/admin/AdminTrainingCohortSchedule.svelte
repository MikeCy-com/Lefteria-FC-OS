<script lang="ts">
 import {onMount} from 'svelte';
 import {validReleaseApproval} from './training-educational-release.ts';
 import {validCohortScheduleStatus,type CohortScheduleStatus} from './training-cohort-schedule.ts';
 let expanded=$state(false),busy=$state(false),current=$state<CohortScheduleStatus|null>(null);
 let reference=$state(''),attested=$state(false),error=$state(''),notice=$state('');
 let generation=0,request:AbortController|null=null;
 const decision=$derived(current?.approval==='approved'?'revoke':current?.approval==='not_approved'?'approve':null);
 const canSave=$derived(!!decision&&!!current&&current.status==='available'&&current.release_revision>0&&attested&&validReleaseApproval(reference.trim())&&!busy);
 function clear(){generation++;request?.abort();request=null;current=null;reference='';attested=false;busy=false;error='';notice='';}
 async function execute(operation:'read'|'approve'|'revoke'){
   if(!expanded||busy||document.hidden)return;
   const prior=current;
   if(operation!=='read'&&(!canSave||decision!==operation||!prior||!window.confirm(operation==='approve'?'Έγκριση αυτόματης αξιολόγησης;':'Οριστική ανάκληση προγραμματισμού για την τρέχουσα έκδοση;')))return;
   const id=++generation,abort=new AbortController();request=abort;busy=true;error='';notice='';
   if(operation==='read'){current=null;reference='';attested=false;}
   const active=()=>id===generation&&!abort.signal.aborted&&!document.hidden;
   try{
     const response=await fetch('/api/admin/hub/training-cohort-schedule',{method:'POST',credentials:'same-origin',cache:'no-store',signal:abort.signal,
       headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},body:JSON.stringify(operation==='read'?{operation}:{operation,release_revision:prior?.release_revision,approval_reference:reference.trim(),attested:true})});
     if(!active())return;
     if(!response.ok)throw new Error(response.status===409?'Η έκδοση άλλαξε. Ανανέωσε την κατάσταση.':response.status===503?'Η λειτουργία ή η απαιτούμενη έγκριση δεν είναι διαθέσιμη.':'Η απόφαση δεν επιβεβαιώθηκε.');
     const data:unknown=await response.json();if(!active())return;
     if(!validCohortScheduleStatus(data)||(operation!=='read'&&(data.release_revision!==prior?.release_revision||data.approval!==(operation==='approve'?'approved':'revoked'))))throw new Error('Μη επαληθευμένη κατάσταση.');
     current=data;reference='';attested=false;
     if(operation!=='read')notice='Η απόφαση καταχωρίστηκε.';
   }catch(e){if(active()){current=null;reference='';attested=false;error=e instanceof Error?e.message:'Αποτυχία αιτήματος.';}}
   finally{if(active()){busy=false;request=null;}}
 }
 onMount(()=>{const visibility=()=>{if(document.hidden)clear();};document.addEventListener('visibilitychange',visibility);return()=>{clear();document.removeEventListener('visibilitychange',visibility);};});
</script>
<section class="schedule-panel" data-testid="training-cohort-schedule-management">
 <header><h3>AI · Αυτόματος προγραμματισμός</h3><button type="button" aria-expanded={expanded} disabled={busy} onclick={()=>{expanded=!expanded;clear();if(expanded)void execute('read');}}>{expanded?'Απόκρυψη':'Προγραμματισμός'}</button></header>
 {#if expanded}
  <p>Μία επιτυχής αξιολόγηση της εβδομαδιαίας ζήτησης ανά ημέρα, με ξεχωριστή έγκριση. Δεν γίνεται αυτόματη δημοσίευση.</p>
  <button type="button" disabled={busy} onclick={()=>void execute('read')}>Ανανέωση κατάστασης</button>
  {#if busy}<p role="status">Επαλήθευση…</p>{/if}
  {#if error}<p role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if current?.status==='unavailable'}<p>Δεν έχει οριστεί έκδοση Training Hub.</p>{/if}
  {#if current?.status==='available'}
   <div class="status-grid">
    <div><span>Έγκριση</span><strong>{current.approval==='approved'?'Εγκρίθηκε':current.approval==='revoked'?'Ανακλήθηκε':'Εκκρεμεί'}</strong></div>
    <div><span>Έλεγχος εξουσιοδότησης</span><strong>{current.eligible?'Επιτρέπεται':'Δεν επιτρέπεται'}</strong></div>
    <div><span>Σημερινή αξιολόγηση</span><strong>{current.evaluated_today?'Ολοκληρώθηκε':'Δεν έχει καταγραφεί'}</strong></div>
   </div>
   <p class="note">Έκδοση #{current.release_revision}. Η έγκριση δεν επιβεβαιώνει ότι η υπηρεσία εκτέλεσης είναι ενεργή. Η τελευταία ένδειξη αφορά την ημερομηνία Κύπρου.</p>
   {#if current.approval==='revoked'}<p>Για νέα έγκριση απαιτείται νέα έκδοση της συλλογικής ζήτησης AI.</p>
   {:else if current.release_revision>0}
    <fieldset disabled={busy}>
     <label>Αναφορά εγκεκριμένης απόφασης (UUID)<input bind:value={reference} maxlength="36" autocomplete="off" oninput={()=>attested=false}/></label>
     <label class="attest"><input type="checkbox" bind:checked={attested}/> Επιβεβαιώνω την απόφαση και τον απαιτούμενο έλεγχο προστασίας παιδιών.</label>
     <button type="button" disabled={!canSave} onclick={()=>{if(decision)void execute(decision);}}>{decision==='revoke'?'Ανάκληση αυτόματου προγραμματισμού':'Έγκριση αυτόματου προγραμματισμού'}</button>
    </fieldset>
   {/if}
   <p class="note">Η ανάκληση εμποδίζει νέες αυτόματες αξιολογήσεις. Δεν διαγράφει υπάρχοντα προσχέδια ή τη χειροκίνητη δημιουργία αιτημάτων.</p>
  {/if}
 {/if}
</section>
<style>
 .schedule-panel{border:1px solid var(--admin-border,var(--admin-line));padding:12px;margin-block:12px;min-width:0}header{display:flex;justify-content:space-between;align-items:center;gap:12px;flex-wrap:wrap}
 h3{margin:0;font-size:16px}p{line-height:1.55;overflow-wrap:anywhere}.status-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,160px),1fr));gap:8px;margin:12px 0}
 .status-grid div{display:grid;gap:6px;border:1px solid var(--admin-border);padding:10px;border-radius:6px}.status-grid span,.note{font-size:13px}
 fieldset{display:grid;gap:10px;border:0;padding:0;min-width:0}label{display:grid;gap:6px}.attest{display:flex;gap:10px;align-items:center}.attest input{width:20px;height:20px;flex-shrink:0}
 button,input{box-sizing:border-box;font:inherit;min-height:44px;max-width:100%;padding:8px 12px;color:inherit;background:var(--admin-surface,var(--admin-surface));border:1px solid var(--admin-border);border-radius:6px}button{cursor:pointer;font-weight:700}button:disabled{opacity:.5;cursor:default}
</style>
