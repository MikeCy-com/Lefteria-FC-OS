<script lang="ts">
  import {onMount} from 'svelte';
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
    if(!alive||document.hidden||!current?.isCurrent())return;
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
      if(result){retry=null;notice=result.status==='granted'?'Η άδεια είναι ενεργή.':'Η άδεια κοινοποίησης ανακλήθηκε.';if(result.status==='granted')await loadEarned(current,id);}
      else notice='Δεν επιβεβαιώθηκε η αλλαγή. Επανέλεγξε την άδεια.';
    }catch{if(alive&&epoch===id)notice='Η αλλαγή δεν επιβεβαιώθηκε. Δοκίμασε ξανά ή ανανέωσε.';}
    finally{if(alive&&epoch===id)busy=false;}
  }
  function toggle(){opened=!opened;if(opened)void load();else clear();}
  function visibility(){if(document.hidden)clear();else if(opened)void load();}
  onMount(()=>{
    alive=true;const unsubscribe=controller.subscribe(()=>{if(capability&&!capability.isCurrent())clear();});
    document.addEventListener('visibilitychange',visibility);
    return()=>{alive=false;clear();unsubscribe();document.removeEventListener('visibilitychange',visibility);};
  });
</script>
<section class="guardian-share" data-testid="guardian-educational-sharing">
  <button type="button" class="open" aria-expanded={opened} onclick={toggle}>Training Hub · Κοινοποίηση επιτευγμάτων</button>
  {#if opened}
    <p>Ξεχωριστή, προαιρετική άδεια για τον επαληθευμένο κηδεμόνα. Δεν επιτρέπει αυτόματη δημοσίευση ούτε κοινοποίηση από λογαριασμό παιδιού.</p>
    {#if consent}
      <p><strong>{consent.status==='granted'?'Η άδεια είναι ενεργή':'Δεν έχει δοθεί άδεια'}</strong></p>
      {#if consent.status==='not_granted'}
        <label class="confirmation"><input type="checkbox" bind:checked={confirm} disabled={busy}/>
          Επιτρέπω την προαιρετική κοινοποίηση επαληθευμένων εκπαιδευτικών επιτευγμάτων από τον δικό μου λογαριασμό, χωρίς όνομα, εικόνα ή βαθμολογία του παιδιού.</label>
        <button type="button" disabled={!confirm||busy} onclick={()=>void decide('grant')}>Δίνω άδεια</button>
      {:else}
        <button type="button" disabled={busy} onclick={()=>void decide('withdraw')}>Ανάκληση άδειας</button>
        {#if earnedAvailable&&earned.length}
        <label>Επίτευγμα
          <select bind:value={code} onchange={()=>{preview=false;}} disabled={busy}>
            {#each educationalCatalog.filter(b=>earned.includes(b.code)) as badge (badge.code)}<option value={badge.code}>{badge.title}</option>{/each}
          </select>
        </label>
        <p>Εμφανίζονται μόνο επαληθευμένα επιτεύγματα που έχουν κατακτηθεί.</p>
        <button type="button" disabled={busy||!earned.includes(code)} onclick={()=>{preview=true;}}>Έλεγχος και προεπισκόπηση</button>
        {#if preview&&capability}
          {#key code}<MobileEducationalSharePanel {capability} {code} onClose={()=>{preview=false;}}/>{/key}
        {/if}
        {:else if earnedAvailable}<p>Δεν υπάρχουν ακόμη επιτεύγματα διαθέσιμα για κοινοποίηση.</p>
        {:else if !busy}<p>Η λίστα επιτευγμάτων δεν είναι διαθέσιμη. Μπορείς να ανακαλέσεις την άδεια.</p>{/if}
      {/if}
    {/if}
    {#if busy}<p role="status">Επαλήθευση…</p>{/if}
    {#if notice}<p role="status">{notice}</p>{/if}
    <button type="button" disabled={busy} onclick={()=>void load()}>Ανανέωση άδειας</button>
  {/if}
</section>
<style>
  .guardian-share{min-width:0;border:1px solid var(--lf-brand-edge);border-radius:10px;padding:12px;margin:12px 0}
  p,label{font-size:13px;line-height:1.55;overflow-wrap:anywhere}
  button,select{font:inherit;color:inherit;background:var(--lf-line);border:1px solid #777;border-radius:8px;min-height:44px;padding:8px 12px;max-width:100%;margin:4px 4px 4px 0}
  button{cursor:pointer}button:disabled{opacity:.5}.open{width:100%;text-align:left;color:var(--lf-accent)}
  label{display:block;margin:10px 0}select{display:block;width:100%}.confirmation{display:flex;align-items:flex-start;gap:8px}.confirmation input{flex-shrink:0;margin-top:4px}
</style>
