<script lang="ts">
  import { onMount } from 'svelte';
  import type { MobileAuthController } from '../controller.ts';
  import type { SportingConsent, SportingConsentDecision } from '../sporting-publication.ts';

  let {controller,identityId,playerId}:{controller:MobileAuthController;identityId:string;playerId:string}=$props();
  type Capability = NonNullable<ReturnType<MobileAuthController['guardianSportingConsentSession']>>;
  let capability=$state.raw<Capability|null>(null);
  let consent=$state.raw<SportingConsent|null>(null);
  let expanded=$state(false),busy=$state(false),confirmed=$state(false),notice=$state('');
  let alive=false,epoch=0;
  let activeScope:{identityId:string;playerId:string}|null=null;

  function clear(){
    epoch++;capability=null;consent=null;confirmed=false;busy=false;notice='';activeScope=null;
  }
  function inScope(current:Capability,id:number){
    return alive&&expanded&&id===epoch&&activeScope?.identityId===identityId&&
      activeScope?.playerId===playerId&&current.isCurrent()&&document.visibilityState==='visible';
  }
  async function load(){
    clear();
    if(!alive||!expanded||document.visibilityState!=='visible')return;
    const current=controller.guardianSportingConsentSession(identityId,playerId),id=epoch;
    capability=current;activeScope={identityId,playerId};
    if(!current?.isCurrent()){
      notice='Η άδεια δεν είναι διαθέσιμη για αυτή τη σύνδεση κηδεμόνα.';return;
    }
    busy=true;
    try{
      const data=await current.consent();
      if(!inScope(current,id))return;
      consent=data;
      if(!data)notice='Η άδεια είναι διαθέσιμη μόνο στον επαληθευμένο κηδεμόνα που έχει δικαίωμα να αποφασίζει για τον παίκτη.';
    }catch{
      if(inScope(current,id))notice='Δεν ήταν δυνατή η επαλήθευση της άδειας. Δοκίμασε ξανά.';
    }finally{
      if(inScope(current,id))busy=false;
    }
  }
  async function decide(operation:'grant'|'withdraw'){
    const current=capability,record=consent,id=epoch;
    if(!current||!record||busy||!inScope(current,id)||
      (operation==='grant'&&(!record.can_grant||record.status!=='not_granted'||!confirmed))||
      (operation==='withdraw'&&record.status!=='granted'))return;
    busy=true;notice='';confirmed=false;
    try{
      const decision:SportingConsentDecision={operation,revision:record.revision,policy_version:1,request_id:crypto.randomUUID()};
      const next=await current.consent(decision);
      if(!inScope(current,id))return;
      consent=next;
      if(!next){notice='Η αλλαγή δεν επιβεβαιώθηκε. Επανέλεγξε την άδεια πριν κάνεις νέα επιλογή.';return;}
      if(operation==='grant'&&next.status==='granted')notice='Η άδεια καταχωρίστηκε. Δεν σημαίνει ότι τα στατιστικά έχουν δημοσιευτεί.';
      else if(operation==='withdraw'&&next.status==='not_granted')notice='Η άδεια ανακλήθηκε.';
      else notice='Η κατάσταση της άδειας έχει αλλάξει. Ελέγξτε την πιο πρόσφατη επιλογή.';
    }catch{
      if(inScope(current,id)){
        consent=null;notice='Η αλλαγή δεν επιβεβαιώθηκε. Επανέλεγξε την άδεια πριν κάνεις νέα επιλογή.';
      }
    }finally{
      if(inScope(current,id))busy=false;
    }
  }
  function toggle(){
    expanded=!expanded;
    if(expanded)void load();else clear();
  }
  function visibility(){
    if(document.visibilityState!=='visible')clear();
    else if(expanded)void load();
  }
  onMount(()=>{
    alive=true;
    const unsubscribe=controller.subscribe(()=>{
      if(capability&&!capability.isCurrent()){
        clear();
        if(expanded)notice='Η πρόσβαση άλλαξε. Επανέλεγξε την άδεια.';
      }
    });
    document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;clear();unsubscribe();document.removeEventListener('visibilitychange',visibility);};
  });
</script>

<section class="sporting-permission" aria-label="Δημοσίευση αγωνιστικών στατιστικών" data-testid="guardian-sporting-publication">
  <button class="heading" type="button" aria-expanded={expanded} onclick={toggle}>
    Δημοσίευση αγωνιστικών στατιστικών
    <span aria-hidden="true">{expanded?'−':'+'}</span>
  </button>
  {#if expanded}
    <div class="details">
      <p>Η άδεια είναι προαιρετική και ανεξάρτητη από τη συμμετοχή στην Ακαδημία, τη χρήση του Training Hub και την άδεια φωτογραφιών.</p>
      <p>Με την άδεια αυτή μπορούν να εμφανίζονται στο δημόσιο προφίλ του παίκτη στην ιστοσελίδα της ομάδας οι επαληθευμένες συμμετοχές σε επίσημους αγώνες, τα λεπτά, τα γκολ, οι ασίστ, ο μέσος χρόνος συμμετοχής και οι διακρίσεις Παίκτης του Αγώνα και Hat-trick.</p>
      <p>Η ιστοσελίδα είναι προσβάσιμη και χωρίς σύνδεση. Οι επισκέπτες μπορούν να αντιγράψουν τα δημοσιευμένα στοιχεία. Η ανάκληση εμποδίζει τη νέα προβολή των συγκεκριμένων στατιστικών, αλλά δεν διαγράφει αντίγραφα που έχουν ήδη αποθηκευτεί από τρίτους. Δεν αλλάζει τα ήδη δημοσιευμένα στοιχεία του ρόστερ.</p>
      <p>Απαιτείται και ξεχωριστή έγκριση της διοίκησης. Η άδεια από μόνη της δεν ενεργοποιεί τη δημοσίευση.</p>
      {#if consent}
        <p class="status"><strong>{consent.status==='granted'?'Έχει δοθεί άδεια':'Δεν έχει δοθεί άδεια'}</strong></p>
        {#if consent.status==='granted'}
          <button class="action withdraw" type="button" disabled={busy} onclick={()=>void decide('withdraw')}>Ανάκληση άδειας</button>
        {:else if consent.can_grant}
          <label class="confirmation">
            <input type="checkbox" bind:checked={confirmed} disabled={busy}/>
            <span>Έχω διαβάσει τους παραπάνω όρους (έκδοση 1) και επιτρέπω τη δημόσια εμφάνιση των συγκεκριμένων αγωνιστικών στατιστικών του παίκτη.</span>
          </label>
          <button class="action grant" type="button" disabled={busy||!confirmed} onclick={()=>void decide('grant')}>Δίνω άδεια</button>
        {:else}
          <p>Δεν είναι διαθέσιμη η καταχώριση νέας άδειας προς το παρόν.</p>
        {/if}
      {/if}
      {#if busy}<p role="status">Επαλήθευση…</p>{/if}
      {#if notice}<p role="status">{notice}</p>{/if}
      <button class="action" type="button" disabled={busy} onclick={()=>void load()}>Επανέλεγχος άδειας</button>
    </div>
  {/if}
</section>

<style>
  .sporting-permission{display:grid;min-width:0;border:1px solid var(--lf-line);border-radius:8px;background:var(--lf-surface)}
  .heading{display:flex;align-items:center;justify-content:space-between;gap:12px;padding:13px;width:100%;min-height:48px;color:var(--lf-text);background:transparent;border:0;text-align:start;font:600 15px/1.35 var(--lf-heading);cursor:pointer}
  .heading span{flex:none;color:var(--lf-accent);font-size:20px}
  .details{display:grid;gap:12px;padding:0 12px 12px;min-width:0}
  p{margin:0;color:var(--lf-text);font-size:14px;line-height:1.55;overflow-wrap:anywhere}
  .status{color:var(--lf-accent)}
  .confirmation{display:flex;align-items:flex-start;gap:10px;font-size:14px;line-height:1.5;overflow-wrap:anywhere}
  .confirmation input{flex:none;width:20px;height:20px;margin-top:3px;accent-color:var(--lf-accent)}
  .action{justify-self:start;min-height:44px;padding:9px 14px;max-width:100%;border:1px solid var(--lf-line);border-radius:6px;color:var(--lf-text);background:var(--lf-bg);font:inherit;cursor:pointer}
  .grant{background:var(--lf-accent);color:#111;border-color:var(--lf-accent);font-weight:700}
  .withdraw{border-color:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:not-allowed}
</style>
