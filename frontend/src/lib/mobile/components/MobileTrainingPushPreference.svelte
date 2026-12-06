<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {browserPushSubscription} from '../web-push.ts';
  let {controller}:{controller:MobileAuthController}=$props();
  let enabled=$state<boolean|null>(null),busy=$state(false),error=$state(false);
  let alive=false,epoch=0,session:ReturnType<MobileAuthController['passingGameSession']>=null;
  // Re-read after every await; the browser can change visibility in flight.
  function hidden():boolean{return document.visibilityState==='hidden';}
  function clear(){epoch++;enabled=null;busy=false;error=false;}
  async function check(wanted:boolean|null=null){
    const capability=session;
    if(!alive||busy||hidden()||!capability?.isCurrent())return;
    const id=++epoch;busy=true;error=false;enabled=null;
    try{
      // Never create a generic subscription or prompt for browser permission
      // here; this is a distinct preference for an already registered device.
      const device=await browserPushSubscription();
      if(!alive||id!==epoch||!capability.isCurrent()||hidden())return;
      if(!device){error=wanted!==null;return;}
      const digest=await crypto.subtle.digest('SHA-256',new TextEncoder().encode(device.endpoint));
      if(!alive||id!==epoch||!capability.isCurrent()||hidden())return;
      const hash=Array.from(new Uint8Array(digest),n=>n.toString(16).padStart(2,'0')).join('');
      const result=await capability.materialPushPreference(hash,wanted);
      if(!alive||id!==epoch||!capability.isCurrent()||hidden())return;
      enabled=result;error=wanted!==null&&result!==wanted;
    }catch{if(alive&&id===epoch){enabled=null;error=wanted!==null;}}
    finally{if(alive&&id===epoch)busy=false;}
  }
  function visible(){if(hidden())clear();else void check();}
  function focus(){if(!busy)void check();}
  onMount(()=>{
    alive=true;session=controller.passingGameSession();void check();
    const unsubscribe=controller.subscribe(()=>{if(session&&!session.isCurrent())clear();});
    window.addEventListener('focus',focus);document.addEventListener('visibilitychange',visible);
    return()=>{alive=false;clear();unsubscribe();session=null;window.removeEventListener('focus',focus);
      document.removeEventListener('visibilitychange',visible);};
  });
</script>
{#if enabled!==null||error}
  <section class="preference" data-testid="training-material-push-preference" aria-busy={busy}>
    <h3>Εκπαιδευτικές ειδοποιήσεις</h3>
    <p>Ξεχωριστή προτίμηση για νέο εκπαιδευτικό υλικό σε αυτή τη συσκευή. Η αποστολή θα λειτουργήσει όταν ενεργοποιηθεί από τον σύλλογο.</p>
    {#if enabled!==null}
      <button type="button" aria-pressed={enabled} disabled={busy} onclick={()=>void check(!enabled)}>
        {enabled?'Απενεργοποίηση εκπαιδευτικών ειδοποιήσεων':'Ενεργοποίηση εκπαιδευτικών ειδοποιήσεων'}
      </button>
    {/if}
    {#if error}<p role="status">Δεν επιβεβαιώθηκε η προτίμηση.</p><button type="button" onclick={()=>void check()}>Έλεγχος ρύθμισης</button>{/if}
  </section>
{/if}
<style>
  .preference{border-top:1px solid var(--lf-brand-edge);padding-top:12px;margin:12px 0;min-width:0}
  h3{font-size:17px}p{font-size:13px;line-height:1.55;overflow-wrap:anywhere}
  button{font:inherit;min-height:44px;max-width:100%;padding:10px;border:1px solid var(--lf-accent);border-radius:8px;background:var(--lf-elevated);color:inherit}
</style>
