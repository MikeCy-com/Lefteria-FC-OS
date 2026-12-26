<script lang="ts">
  import {onMount} from 'svelte';
  import MobileIcon from './MobileIcon.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {educationalCatalog,type EducationCode} from '../training-achievements.ts';
  import type {GuardianShareConsent,GuardianShareDecision} from '../training-guardian-share.ts';
  import MobileEducationalSharePanel from './MobileEducationalSharePanel.svelte';
  let {controller,playerId}:{controller:MobileAuthController;playerId:string}=$props();
  let consent=$state<GuardianShareConsent|null>(null),busy=$state(false),notice=$state('');
  let opened=$state(false),confirm=$state(false),code=$state<EducationCode>('first_lesson'),preview=$state(false);
  let earned=$state<EducationCode[]>([]),earnedAvailable=$state(false);
  let capability=$state<ReturnType<MobileAuthController['guardianEducationalShareSession']>>(null);
  let retry:GuardianShareDecision|null=null,alive=false,epoch=0;
  function clear(){epoch++;earned=[];earnedAvailable=false;consent=null;preview=false;confirm=false;busy=false;notice='';retry=null;}
  async function loadEarned(current:NonNullable<typeof capability>,id:number){
    earned=[];earnedAvailable=false;preview=false;
    try{
      const data=await current.earned();
      if(!alive||epoch!==id||!current.isCurrent()||document.hidden)return;
      if(data){earned=data.earned;earnedAvailable=true;if(earned.length&&!earned.includes(code))code=earned[0];}
    }catch{if(alive&&epoch===id)earnedAvailable=false;}
  }
  async function load(){
    clear();const id=epoch;
    capability=controller.guardianEducationalShareSession(playerId);
    const current=capability;
    if(!alive||document.hidden)return;
    if(!current?.isCurrent()){
      notice='Η άδεια κοινοποίησης δεν είναι διαθέσιμη για αυτή τη σύνδεση κηδεμόνα.';
      return;
    }
    busy=true;
    try{
      const data=await current.consent();
      if(alive&&epoch===id&&current.isCurrent()&&!document.hidden){
        consent=data;if(data?.status==='granted')await loadEarned(current,id);if(!data)notice='Η άδεια κοινοποίησης δεν είναι διαθέσιμη για αυτή τη σύνδεση κηδεμόνα.';
      }
    }catch{if(alive&&epoch===id)notice='Δεν ήταν δυνατή η επαλήθευση της άδειας.';}
    finally{if(alive&&epoch===id)busy=false;}
  }
  async function decide(operation:'grant'|'withdraw'){
    const current=capability,id=epoch;
    if(!consent||busy||!current?.isCurrent()||document.hidden||operation==='grant'&&!confirm)return;
    preview=false;earned=[];earnedAvailable=false;busy=true;notice='';
    const revision=consent.revision;
    try{
      if(!retry||retry.operation!==operation||retry.revision!==revision)
        retry={operation,revision,request_id:crypto.randomUUID()};
      const result=await current.consent(retry);
      if(!alive||epoch!==id||!current.isCurrent()||document.hidden)return;
      consent=result;confirm=false;
      if(result){
        retry=null;
        if(result.status!==(operation==='grant'?'granted':'not_granted'))notice='Η άδεια δεν άλλαξε. Έλεγξε την τρέχουσα κατάσταση.';
        else if(operation==='withdraw')notice='Η άδεια κοινοποίησης ανακλήθηκε.';
        if(result.status==='granted')await loadEarned(current,id);
      }
      else notice='Δεν επιβεβαιώθηκε η αλλαγή. Επανέλεγξε την άδεια.';
    }catch{if(alive&&epoch===id)notice='Η αλλαγή δεν επιβεβαιώθηκε. Δοκίμασε ξανά ή ανανέωσε.';}
    finally{if(alive&&epoch===id)busy=false;}
  }
  function toggle(){if(busy)return;opened=!opened;if(opened)void load();else clear();}
  function visibility(){if(document.hidden)clear();else if(opened)void load();}
  onMount(()=>{
    alive=true;const unsubscribe=controller.subscribe(()=>{if(capability&&!capability.isCurrent())clear();});
    document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;clear();unsubscribe();document.removeEventListener('visibilitychange',visibility);};
  });
</script>
<section class="guardian-share" data-testid="guardian-educational-sharing">
  <button type="button" class="open" aria-expanded={opened} disabled={busy} onclick={toggle}>
    <MobileIcon name="shield" size={20}/><span>Training Hub · Κοινοποίηση επιτευγμάτων</span><MobileIcon name="chevron" size={16}/>
  </button>
  {#if opened}
    <div class="settings" aria-busy={busy}>
      <div class="policy">
        <p>Η άδεια είναι προαιρετική και αφορά μόνο τον επαληθευμένο κηδεμόνα. Δεν επιτρέπει αυτόματη δημοσίευση ούτε κοινοποίηση από λογαριασμό παιδιού.</p>
        {#if consent}
          <strong class:granted={consent.status==='granted'} role="status">
            <MobileIcon name={consent.status==='granted'?'check':'shield'} size={18}/>
            {consent.status==='granted'?'Η άδεια είναι ενεργή':'Δεν έχει δοθεί άδεια'}
          </strong>
        {/if}
      </div>
      {#if consent?.status==='not_granted'}
        <label class="confirmation">
          <input type="checkbox" bind:checked={confirm} disabled={busy}/>
          Επιτρέπω την προαιρετική κοινοποίηση επαληθευμένων εκπαιδευτικών επιτευγμάτων από τον δικό μου λογαριασμό, χωρίς όνομα, εικόνα ή βαθμολογία του παιδιού.
        </label>
      {:else if consent?.status==='granted'}
        <div class="earned">
          {#if earnedAvailable&&earned.length}
            <label>Επίτευγμα
              <select bind:value={code} onchange={()=>{preview=false;}} disabled={busy}>
                {#each educationalCatalog.filter(b=>earned.includes(b.code)) as badge (badge.code)}<option value={badge.code}>{badge.title}</option>{/each}
              </select>
            </label>
            <p>Εμφανίζονται μόνο επαληθευμένα επιτεύγματα που έχουν κατακτηθεί.</p>
            <button type="button" class="primary" aria-expanded={preview} disabled={busy||!earned.includes(code)} onclick={()=>{preview=!preview;}}>
              {preview?'Κλείσιμο προεπισκόπησης':'Έλεγχος και προεπισκόπηση'}
            </button>
          {:else if earnedAvailable}<p>Δεν υπάρχουν ακόμη επιτεύγματα διαθέσιμα για κοινοποίηση.</p>
          {:else if !busy}<p>Η λίστα επιτευγμάτων δεν είναι διαθέσιμη. Μπορείς να ανακαλέσεις την άδεια.</p>{/if}
        </div>
      {/if}
      <div class="controls">
        {#if consent?.status==='not_granted'}
          <button type="button" class="primary" disabled={!confirm||busy} onclick={()=>void decide('grant')}>Δίνω άδεια</button>
        {:else if consent?.status==='granted'}
          <button type="button" disabled={busy} onclick={()=>void decide('withdraw')}>Ανάκληση άδειας</button>
        {/if}
        <button type="button" disabled={busy} onclick={()=>void load()}><MobileIcon name="refresh" size={16}/>Ανανέωση άδειας</button>
      </div>
      {#if busy}<p class="notice" role="status">Επαλήθευση…</p>{/if}
      {#if notice}<p class="notice" role="status">{notice}</p>{/if}
    </div>
    {#if consent?.status==='granted'&&earnedAvailable&&earned.includes(code)&&preview&&capability}
      {#key code}<MobileEducationalSharePanel {capability} {code} onClose={()=>{preview=false;}}/>{/key}
    {/if}
  {/if}
</section>
<style>
  .guardian-share { min-width:0; margin-top:12px; color:var(--lf-text); container-type:inline-size; overflow-wrap:anywhere; }
  button,select { box-sizing:border-box; min-height:44px; max-width:100%; min-width:0; border:1px solid var(--lf-line); padding:10px 12px; background:var(--lf-bg); color:var(--lf-text); font:700 16px/1.2 var(--lf-heading); cursor:pointer; }
  button,strong,.controls { display:flex; align-items:center; gap:8px; }
  button { justify-content:center; }
  button:disabled { opacity:.55; cursor:default; }
  button:not(:disabled):hover { border-color:var(--lf-accent); }
  :focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  .open { width:100%; text-align:start; font-size:18px; min-height:52px; border-left:3px solid var(--lf-accent); }
  .open span { flex:1; }
  .open :global(svg),.granted { color:var(--lf-accent); }
  .open[aria-expanded=true] :global(svg:last-child) { transform:rotate(180deg); }
  .guardian-share :global(svg) { flex-shrink:0; }
  .settings { display:grid; grid-template-columns:minmax(0,1fr); gap:14px; padding-top:14px; }
  p,.confirmation { margin:0; font:400 15px/1.4 var(--lf-body); color:var(--lf-muted); }
  strong { margin-top:12px; font:700 18px/1.2 var(--lf-heading); }
  .confirmation { display:flex; align-items:flex-start; gap:10px; padding:12px; border:1px solid var(--lf-line); color:var(--lf-text); background:var(--lf-bg); cursor:pointer; }
  .confirmation input { flex:none; margin:0; width:22px; height:22px; accent-color:var(--lf-accent); }
  .confirmation:has(:checked) { border-color:var(--lf-accent); }
  .controls,.notice { grid-column:1/-1; }
  .controls { flex-wrap:wrap; padding-top:12px; border-top:1px solid var(--lf-line); }
  .controls button { flex:1 1 auto; }
  .primary { color:var(--lf-on-accent); background:var(--lf-accent); }
  .earned { display:grid; gap:10px; }
  .earned label { font:700 17px/1.2 var(--lf-heading); }
  select { display:block; width:100%; margin-top:6px; font:400 16px/1.2 var(--lf-body); }
  .notice { color:var(--lf-text); }
  @container (min-width:650px){
    .settings { grid-template-columns:minmax(0,1fr) minmax(0,1.15fr); gap:20px; padding-top:20px; }
    .controls button { flex:none; }
  }
</style>
