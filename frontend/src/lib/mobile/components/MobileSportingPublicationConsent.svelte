<script lang="ts">
  import { onMount, tick } from 'svelte';
  import MobileIcon from './MobileIcon.svelte';
  import type { MobileAuthController } from '../controller.ts';
  import type { SportingConsent, SportingConsentDecision } from '../sporting-publication.ts';

  let {controller,identityId,playerId}:{controller:MobileAuthController;identityId:string;playerId:string}=$props();
  type Capability = NonNullable<ReturnType<MobileAuthController['guardianSportingConsentSession']>>;
  let capability=$state.raw<Capability|null>(null);
  let consent=$state.raw<SportingConsent|null>(null);
  let expanded=$state(false),busy=$state(false),confirmed=$state(false),notice=$state('');
  const saving=$derived(busy&&!!consent);
  let result=$state<HTMLDivElement>();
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
  async function decide(operation:'grant'|'withdraw',trigger:HTMLButtonElement){
    const current=capability,record=consent,id=epoch;
    if(!current||!record||busy||!inScope(current,id)||
      (operation==='grant'&&(!record.can_grant||record.status!=='not_granted'||!confirmed))||
      (operation==='withdraw'&&record.status!=='granted'))return;
    const hadFocus=document.activeElement===trigger;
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
      if(inScope(current,id)){
        busy=false;
        await tick();
        if(hadFocus&&inScope(current,id)&&document.activeElement===document.body)result?.focus();
      }
    }
  }
  function toggle(){
    if(saving)return;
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
  <button class="heading" type="button" aria-expanded={expanded} disabled={saving} onclick={toggle}>
    <MobileIcon name="shield" size={20}/>
    Δημοσίευση αγωνιστικών στατιστικών
    <span aria-hidden="true">{expanded?'−':'+'}</span>
  </button>
  {#if expanded}
    <div class="details">
      <div class="status" role="status" tabindex="-1" bind:this={result}>
        {#if busy}
          <strong>{saving?'Αποθήκευση επιλογής…':'Επαλήθευση…'}</strong>
        {:else if consent}
          <strong>{consent.status==='granted'?'Έχει δοθεί άδεια':'Δεν έχει δοθεί άδεια'}</strong>
        {/if}
        {#if notice}<p>{notice}</p>{/if}
        {#if consent?.status==='granted'}
          <button type="button" class="withdraw" disabled={busy}
            onclick={event=>void decide('withdraw',event.currentTarget)}>Ανάκληση άδειας</button>
        {:else if consent&&!consent.can_grant}
          <p>Δεν είναι διαθέσιμη η καταχώριση νέας άδειας προς το παρόν.</p>
        {/if}
      </div>
      <p>Η άδεια είναι προαιρετική και ανεξάρτητη από τη συμμετοχή στην Ακαδημία, τη χρήση του Training Hub και την άδεια φωτογραφιών.</p>
      <div class="terms">
        <section>
          <h3>Τι μπορεί να εμφανιστεί</h3>
          <p>Στο δημόσιο προφίλ του παίκτη στην ιστοσελίδα της ομάδας μπορούν να εμφανίζονται οι επαληθευμένες συμμετοχές σε επίσημους αγώνες, τα λεπτά, τα γκολ, οι ασίστ, ο μέσος χρόνος συμμετοχής και οι διακρίσεις Παίκτης του Αγώνα και Hat-trick.</p>
        </section>
        <section>
          <h3>Ποιος βλέπει τα στοιχεία</h3>
          <p>Η ιστοσελίδα είναι προσβάσιμη και χωρίς σύνδεση. Οι επισκέπτες μπορούν να αντιγράψουν τα δημοσιευμένα στοιχεία.</p>
          <p>Η ανάκληση εμποδίζει τη νέα προβολή των συγκεκριμένων στατιστικών. Δεν διαγράφει αντίγραφα που έχουν ήδη αποθηκευτεί από τρίτους και δεν αλλάζει τα ήδη δημοσιευμένα στοιχεία του ρόστερ.</p>
        </section>
      </div>
      <p class="approval">Απαιτείται και ξεχωριστή έγκριση της διοίκησης. Η άδεια από μόνη της δεν ενεργοποιεί τη δημοσίευση.</p>
      {#if consent?.status==='not_granted'&&consent.can_grant}
        <label class="confirmation">
          <input type="checkbox" bind:checked={confirmed} disabled={busy}/>
          <span>Έχω διαβάσει τους παραπάνω όρους (έκδοση 1) και επιτρέπω τη δημόσια εμφάνιση των συγκεκριμένων αγωνιστικών στατιστικών του παίκτη.</span>
        </label>
      {/if}
      <div class="actions">
        {#if consent?.status==='not_granted'&&consent.can_grant}
          <button class="grant" type="button" disabled={busy||!confirmed}
            onclick={event=>void decide('grant',event.currentTarget)}>{saving?'Αποθήκευση επιλογής…':'Δίνω άδεια'}</button>
        {/if}
        <button type="button" disabled={busy} onclick={()=>void load()}>
          <MobileIcon name="refresh" size={16}/> Επανέλεγχος άδειας
        </button>
      </div>
    </div>
  {/if}
</section>

<style>
  .sporting-permission{container-type:inline-size;display:grid;grid-template-columns:minmax(0,1fr);min-width:0;background:var(--lf-surface);border:1px solid var(--lf-line);border-radius:var(--lf-radius);overflow-wrap:anywhere}
  button{display:inline-flex;align-items:center;justify-content:center;gap:8px;min-height:44px;background:var(--lf-bg);color:var(--lf-text);font:700 16px/1.2 var(--lf-heading);border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:10px 14px;cursor:pointer;scroll-margin-block:96px}
  .heading{display:grid;grid-template-columns:auto 1fr auto;text-align:start;gap:12px;padding:14px;background:transparent;border:0;font-size:18px}
  .heading span,.heading :global(svg){color:var(--lf-accent)}
  .heading span{font-size:23px}
  .details{display:grid;gap:15px;padding:0 14px 14px;font:400 15px/1.5 var(--lf-body)}
  p{margin:0;color:var(--lf-muted)}
  .status{display:grid;gap:6px;padding:14px;border-inline-start:3px solid var(--lf-accent);background:var(--lf-bg);scroll-margin-block:96px}
  .status:focus-visible{outline:2px solid var(--lf-accent)}
  .status strong,h3{font:700 var(--lf-workspace-section)/1.2 var(--lf-heading);color:var(--lf-text)}
  .withdraw{justify-self:start;margin-top:6px;border-color:var(--lf-brand-edge)}
  .terms{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,255px),1fr));gap:16px}
  h3{margin:0 0 6px;font-size:18px;color:var(--lf-accent)}
  p+p{margin-top:8px}
  .approval{padding-top:12px;border-top:1px solid var(--lf-line);color:var(--lf-text)}
  .confirmation{display:flex;align-items:flex-start;gap:12px;padding:12px;border:1px solid var(--lf-line);cursor:pointer}
  .confirmation:has(:checked){background:var(--lf-accent-wash);border-color:var(--lf-brand-edge)}
  input{flex:none;width:21px;height:21px;margin:1px 0 0;accent-color:var(--lf-accent)}
  .actions{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
  .grant{background:var(--lf-accent);color:var(--lf-on-accent);border-color:var(--lf-accent)}
  button:disabled{opacity:.55;cursor:default}
  @container(max-width:420px){.actions button,.withdraw{width:100%}}
</style>
