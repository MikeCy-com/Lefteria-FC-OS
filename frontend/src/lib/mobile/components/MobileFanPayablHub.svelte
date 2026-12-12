<script lang="ts">
 import {onMount,untrack} from 'svelte';
 import type {MobileAuthController} from '../controller.ts';
 import type {FanHubOrganization,FanHubTrack,FanHubAudience,FanHubStatus,
   FanHubLessonPage,FanHubDeliverySchedule,FanHubDeliveryInbox,FanHubPlan} from '../fan-payabl.ts';
 import {validHostedPayablUrl} from '../fan-payabl.ts';
 import './mobile-theme.css';

 let {controller,onOpenTraining}:{
   controller:MobileAuthController;onOpenTraining:()=>void|Promise<void>;
 }=$props();
 let organization=$state<FanHubOrganization>('lefteria_fc_academy');
 let track=$state<FanHubTrack>('parent');
 let audience=$state<FanHubAudience>('parent');
 let status=$state<FanHubStatus|null>(null);
 let plans=$state<FanHubPlan[]>([]);
 let lesson=$state<FanHubLessonPage|null>(null);
 let schedule=$state<FanHubDeliverySchedule|null>(null);
 let inbox=$state<FanHubDeliveryInbox|null>(null);
 let email=$state(''),firstName=$state(''),lastName=$state('');
 let consent=$state(false);
 let busy=$state(true),error=$state<string|null>(null);
 let alive=$state(false),epoch=0,lessonEpoch=0;
 let legacyPlayerLessons=$state(false);
 const active=$derived(status?.status==='active');
 const selectedPlan=$derived(plans.find(p=>p.track===track)??null);
 const allowed=$derived(active&&
   (audience==='parent'?status?.audience_parent:status?.audience_player));

 const academyPlayer=$derived(allowed&&audience==='player'&&organization==='lefteria_fc_academy');
 onMount(()=>{
   alive=true;
   return()=>{alive=false;epoch++;lessonEpoch++;status=null;plans=[];lesson=null;schedule=null;inbox=null;};
 });
 $effect(()=>{
   const owner=organization;
   if(alive)untrack(()=>{legacyPlayerLessons=false;void refresh(owner);});
 });
 $effect(()=>{
   const a=audience;
   if(alive&&allowed&&(!academyPlayer||legacyPlayerLessons))untrack(()=>void readLesson(a));
 });
 async function refresh(owner=organization){
   const token=++epoch;lessonEpoch++;busy=true;error=null;status=null;
   lesson=null;schedule=null;inbox=null;plans=[];consent=false;
   try{
     const data=await controller.getFanHubSubscription(owner);
     if(alive&&epoch===token&&organization===owner){
       status=data;
       if(data.status==='active'){
         audience=data.audience_parent?'parent':'player';
       }else if(data.status==='none'){
         const configured=await controller.getFanHubPlans(owner);
         if(alive&&epoch===token&&organization===owner){
           plans=configured.plans;
           if(!plans.some(p=>p.track===track))track=plans[0]?.track??'parent';
         }
       }
     }
   }catch{
     if(alive&&epoch===token)error='Δεν επαληθεύτηκε η συνδρομή HUB.';
   }finally{if(alive&&epoch===token)busy=false;}
 }
 async function readLesson(selected=audience){
   const owner=organization,token=++lessonEpoch;
   lesson=null;schedule=null;inbox=null;error=null;
   try{
     const data=await controller.getFanHubNextLesson(owner,selected);
     if(alive&&lessonEpoch===token&&organization===owner&&audience===selected){
       lesson=data;
       // Idempotent weekly delivery enrollment for this exact subscribed
       // interest. The other interest keeps its own independent clock.
       try{
         const enrolled=await controller.enrollFanWeeklyLessonDelivery(owner,selected);
         const deliveries=await controller.getFanWeeklyLessonDeliveries(owner,selected);
         if(alive&&lessonEpoch===token&&organization===owner&&audience===selected){
           schedule=enrolled;inbox=deliveries;
         }
       }catch{
         if(alive&&lessonEpoch===token){schedule=null;inbox=null;}
       }
     }
   }catch{
     if(alive&&lessonEpoch===token)error='Το εγκεκριμένο μάθημα δεν είναι διαθέσιμο. Έλεγξε τη συνδρομή.';
   }
 }
 async function checkout(){
   if(busy||!consent||!selectedPlan)return;
   const token=++epoch,owner=organization;busy=true;error=null;lesson=null;
   try{
     const data=await controller.startFanHubCheckout(owner,track,
       email,firstName,lastName,consent,selectedPlan.monthly_price_cents);
     if(!alive||epoch!==token||organization!==owner)return;
     await refresh(owner);
     if(!alive||organization!==owner||!status)return;
     if(status.status==='pending'&&status.checkout_url===data.checkout_url&&validHostedPayablUrl(data.checkout_url)){
       window.location.assign(data.checkout_url);
     }else if(status.status==='pending'){
       error='Υπάρχει ήδη αίτημα πληρωμής. Δεν θα ξεκινήσουμε δεύτερη χρέωση. Επικοινώνησε με τη διαχείριση.';
     }
   }catch{
     if(alive&&epoch===token)error='Η δοκιμαστική πληρωμή δεν ξεκίνησε. Δεν έγινε επιβεβαίωση χρέωσης.';
   }finally{if(alive&&epoch===token)busy=false;}
 }
 async function completeLesson(){
   if(!lesson?.next||busy)return;
   const token=++epoch,submitted=lesson;
   busy=true;error=null;lesson=null;
   try{
     await controller.completeFanHubLesson(submitted);
     if(alive&&epoch===token)await refresh();
   }catch{
     if(alive&&epoch===token)error='Το μάθημα δεν ολοκληρώθηκε. Ανανέωσε τη συνδρομή σου.';
   }finally{if(alive&&epoch===token)busy=false;}
 }
</script>

<section class="fan-hub" data-testid="fan-payabl-verified-hub" aria-labelledby="fan-hub-title">
 <header>
  <h1 id="fan-hub-title">Εκπαιδευτικό Hub φιλάθλων</h1>
 </header>
 <div class="toolbar" role="group" aria-label="Οργανισμός">
  <button type="button" class:chosen={organization==='lefteria_fc_academy'}
   aria-pressed={organization==='lefteria_fc_academy'} disabled={busy} onclick={()=>organization='lefteria_fc_academy'}>Ακαδημία</button>
  <button type="button" class:chosen={organization==='lefteria_fc'}
   aria-pressed={organization==='lefteria_fc'} disabled={busy} onclick={()=>organization='lefteria_fc'}>Lefteria FC</button>
  <button type="button" disabled={busy} onclick={()=>void refresh()}>Ανανέωση κατάστασης</button>
 </div>
 {#if busy}
  <p role="status">Γίνεται ασφαλής επαλήθευση…</p>
 {:else if active}
  <p role="status" class="success">Ενεργή επαληθευμένη συνδρομή.
   Λήξη: {status?.expires_at?.slice(0,10)}.</p>
  {#if status?.audience_parent&&status.audience_player}
   <div class="toolbar" role="group" aria-label="Εκπαιδευτική διαδρομή">
    <button type="button" aria-pressed={audience==='parent'} onclick={()=>audience='parent'}>Γονέας</button>
    <button type="button" aria-pressed={audience==='player'} onclick={()=>audience='player'}>Παίκτης</button>
   </div>
  {/if}
  <h2>{audience==='parent'?'Μαθήματα γονέων':'Εκπαίδευση παίκτη'}</h2>
  {#if academyPlayer}
   <p>Στο Training Hub θα βρεις την προπόνησή σου, τις ασκήσεις Football IQ και τα μαθήματα της ποδοσφαιρικής τάξης.</p>
   <button type="button" class="primary" onclick={()=>void onOpenTraining()}>Άνοιγμα προπόνησης και τάξης</button>
   {#if !legacyPlayerLessons}
    <details>
     <summary>Προηγούμενο πρόγραμμα μαθημάτων</summary>
     <p>Με το άνοιγμα ξεκινά η εβδομαδιαία διανομή μαθημάτων του προηγούμενου προγράμματος.</p>
     <button type="button" onclick={()=>legacyPlayerLessons=true}>Άνοιγμα προηγούμενου προγράμματος</button>
    </details>
   {/if}
  {/if}
  {#if schedule}
   <p data-testid="fan-personal-weekly-schedule" role="status">
    Εβδομαδιαία προσωπική ειδοποίηση. Επόμενος έλεγχος:
    {schedule.next_due_at.slice(0,10)}.
   </p>
  {/if}
  {#if inbox?.items.length}
   <p role="status" data-testid="fan-scheduled-lesson-notice">
    Έχεις {inbox.items.length} προσωπικές ειδοποιήσεις για το τρέχον εγκεκριμένο μάθημα.
   </p>
  {/if}
  {#if allowed&&lesson?.next}
   <article class="lesson">
    <p class="kicker">ΕΠΟΜΕΝΟ ΕΓΚΕΚΡΙΜΕΝΟ ΜΑΘΗΜΑ · {audience==='parent'?'ΓΟΝΕΙΣ':'ΠΑΙΚΤΕΣ'}</p>
    <h3>{lesson.next.title}</h3>
    <p class="body">{lesson.next.body}</p>
    <button type="button" class="primary" onclick={()=>void completeLesson()}>
     Ολοκλήρωσα · επόμενο μάθημα
    </button>
   </article>
  {:else if allowed&&lesson}
   <p role="status">Ολοκλήρωσες τα εγκεκριμένα μαθήματα αυτής της διαδρομής.</p>
  {/if}
 {:else if status?.status==='age_review_required'}
  <p role="status">Για πρόσβαση στη συνδρομή χρειάζεται επαλήθευση της ηλικίας σου για την επιλεγμένη διαδρομή. Επικοινώνησε με τη γραμματεία του συλλόγου.</p>
 {:else if status}
  <p>Η συνδρομή γονέα δίνει πρόσβαση σε μαθήματα για γονείς από 19 ετών. Η γραμματεία επαληθεύει την ηλικία του συνδρομητή πριν από την πληρωμή.</p>
  {#if organization==='lefteria_fc_academy'}
   <p>Η συνδρομή παίκτη καλύπτει ηλικίες από 6 έως και 18 ετών, σύμφωνα με την ενεργή πολιτική της Ακαδημίας. Περιλαμβάνει προπόνηση και μαθήματα της ποδοσφαιρικής τάξης.</p>
  {:else}
   <p>Για συνδρομή παίκτη με προπόνηση και ποδοσφαιρική τάξη, επίλεξε «Ακαδημία».</p>
  {/if}
  {#if status?.status==='pending'&&status.checkout_url}
   <p>Η συνδρομή σου αναμένει πληρωμή. Δεν έχει ενεργοποιηθεί.</p>
   {#if validHostedPayablUrl(status.checkout_url)}
    <a href={status.checkout_url} rel="noopener noreferrer">Συνέχεια στην ασφαλή δοκιμαστική πληρωμή Payabl</a>
   {/if}
  {:else if status?.status==='pending'}
   <p role="status">Η προηγούμενη πληρωμή είναι σε εκκρεμότητα. Επικοινώνησε με τη γραμματεία για έλεγχο της συναλλαγής πριν από νέα πληρωμή.</p>
  {:else if status.status==='past_due'}
   <p role="status">Η συνδρομή σου έχει λήξει. Επικοινώνησε με τη γραμματεία για ανανέωση.</p>
  {:else if !error}
   {#if !plans.length}
    <p role="status">Δεν υπάρχει διαθέσιμο πρόγραμμα για τον λογαριασμό σου σε αυτόν τον οργανισμό. Για έλεγχο ηλικίας και προγραμμάτων, επικοινώνησε με τη γραμματεία.</p>
   {:else}
   <div class="form">
    <label>Ενδιαφέρον συνδρομής
     <select bind:value={track} onchange={()=>consent=false}>
      {#each plans as plan (plan.track)}
       <option value={plan.track}>{plan.track==='parent'?'Μαθήματα γονέων':plan.track==='player'?'Μαθήματα αθλητών':'Και οι δύο διαδρομές'} · {(plan.monthly_price_cents/100).toFixed(2)} € / 30 ημέρες</option>
      {/each}
     </select>
    </label>
    {#if selectedPlan}
     <p class="note" data-testid="fan-exact-plan-price">
       Προς πληρωμή στο δοκιμαστικό Payabl: {(selectedPlan.monthly_price_cents/100).toFixed(2)} € για 30 ημέρες.
       Δεν ενεργοποιείται αυτόματη ανανέωση.
     </p>
    {/if}
    <label>Email πληρωτή <input type="email" maxlength="50" bind:value={email} autocomplete="email"/></label>
    <label>Όνομα πληρωτή <input maxlength="50" bind:value={firstName} autocomplete="given-name"/></label>
    <label>Επώνυμο πληρωτή <input maxlength="50" bind:value={lastName} autocomplete="family-name"/></label>
    <label class="consent"><input type="checkbox" bind:checked={consent}/>
     <span>Συναινώ στη δημιουργία μηνιαίας συνδρομής μέσω δοκιμαστικού περιβάλλοντος Payabl.
      Η ανανέωση δεν είναι ακόμη αυτόματη. Δεν θα χρεωθώ από παραγωγικό Payabl.</span></label>
    <button type="button" class="primary" disabled={!selectedPlan||!consent||busy||!email.includes('@')||
      firstName.trim().length===0||lastName.trim().length===0}
      onclick={()=>void checkout()}>Συνέχεια στο Payabl Sandbox</button>
   </div>
   {/if}
  {/if}
 {/if}
 {#if error}<p role="alert" class="error">{error}</p>{/if}
 <p class="note">Η επιλογή ενδιαφέροντος δεν αλλάζει τον πραγματικό ρόλο σου και δεν δίνει πρόσβαση σε προσωπικά στοιχεία παιδιών.</p>
</section>
<style>
 .fan-hub{margin:18px 0;padding:24px;background:#1b1d1c;border:1px solid var(--lf-brand-edge);border-radius:15px;color:#f1f0ee}
 .kicker{color:var(--lf-accent);font-weight:700;letter-spacing:.13em;font-size:11px}
 h1{font-size:var(--lf-workspace-title);line-height:1.2;margin:8px 0}h2{font-size:var(--lf-workspace-section)}details{margin-block:18px}summary{cursor:pointer}h3{font-size:1.0625rem;margin:9px 0}
 p{line-height:1.7;font-size:14px}.toolbar{display:flex;gap:10px;flex-wrap:wrap;margin:18px 0}
 button{min-height:44px;border:1px solid var(--lf-brand-edge);background:var(--lf-accent-wash);color:var(--lf-accent-bright);border-radius:9px;padding:10px 16px;cursor:pointer}
 button:disabled{opacity:.5;cursor:default}.chosen,.primary{background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700}
 .form{display:grid;gap:12px;max-width:560px;margin:20px 0}
 label{display:grid;gap:7px;font-size:14px;font-weight:600}
 input,select{background:#0f1111;color:white;border:1px solid #777;border-radius:9px;padding:10px;min-height:44px;font:inherit}
 .consent{display:flex;gap:12px;align-items:flex-start}.consent input{width:20px;min-height:20px}
 .note{font-size:12px;color:#c6beb0}.error{color:#ffbfb0}.success{color:#d8efa8}
 .lesson{padding-top:14px;border-top:1px solid #575047}.body{white-space:pre-wrap;overflow-wrap:anywhere}
 a{color:var(--lf-accent-bright)}button:focus-visible,a:focus-visible{outline:2px solid var(--lf-accent-bright);outline-offset:3px}
</style>
