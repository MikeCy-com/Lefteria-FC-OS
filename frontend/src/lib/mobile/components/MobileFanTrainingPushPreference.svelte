<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {hasDevicePushSupport,educationalPushSubscription,educationalPushHash,enableEducationalPush} from '../web-push.ts';
  let {controller}:{controller:MobileAuthController}=$props();
  let key=$state<string|null>(null),enabled=$state<boolean|null>(null),hasDevice=$state(false),busy=$state(false),error=$state(false);
  let alive=false,epoch=0,session:ReturnType<MobileAuthController['passingGameSession']>=null;
  function hidden():boolean{return document.visibilityState==='hidden';}
  function clear(){epoch++;key=null;enabled=null;hasDevice=false;busy=false;error=false;}
  async function check(){
    const capability=session;
    if(!alive||busy||hidden()||!capability?.isCurrent()||!hasDevicePushSupport())return;
    const id=++epoch;busy=true;key=null;enabled=null;hasDevice=false;error=false;
    const current=()=>alive&&id===epoch&&!hidden()&&capability.isCurrent();
    try{
      const device=await educationalPushSubscription();
      if(!current())return;
      hasDevice=!!device;
      const config=await capability.fanMaterialPushConfig();
      if(!current())return;
      key=config;
      if(!device){enabled=config?false:null;return;}
      const hash=await educationalPushHash(device.endpoint);
      if(!current())return;
      const result=await capability.fanMaterialPushDevice(hash,null,null);
      if(current())enabled=result;
    }catch{if(current())error=true;}
    finally{if(current())busy=false;}
  }
  async function change(wanted:boolean){
    const capability=session,publicKey=key;
    if(!alive||busy||hidden()||!capability?.isCurrent()||(wanted&&!publicKey))return;
    const id=++epoch;busy=true;error=false;
    const current=()=>alive&&id===epoch&&!hidden()&&capability.isCurrent();
    try{
      if(wanted&&publicKey){
        const saved=await enableEducationalPush(publicKey,async endpoint=>{
          const hash=await educationalPushHash(endpoint);
          return current()&&await capability.fanMaterialPushDevice(hash,true,endpoint)===true;
        },current);
        if(!current())return;
        if(!saved)throw new Error('Unconfirmed opt-in');
        enabled=true;hasDevice=true;
      }else{
        const device=await educationalPushSubscription();
        if(!current())return;
        if(!device)throw new Error('Missing local device');
        const hash=await educationalPushHash(device.endpoint);
        if(!current())return;
        const saved=await capability.fanMaterialPushDevice(hash,false,null);
        if(!current())return;
        if(saved!==false)throw new Error('Unconfirmed opt-out');
        enabled=false;
        // Server withdrawal has already cleared the endpoint. Browser
        // removal is best effort; never recreate a subscription here.
        try{await device.unsubscribe();}catch{/* server has disabled delivery */}
        if(current())hasDevice=!!await educationalPushSubscription();
      }
    }catch{if(current()){enabled=null;error=true;}}
    finally{if(current())busy=false;}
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
{#if key||hasDevice||error}
  <section class="preference" data-testid="training-fan-push-preference" aria-busy={busy}>
    <h3>Εκπαιδευτικές ειδοποιήσεις</h3>
    <p>Προαιρετική ρύθμιση μόνο για τη συγκεκριμένη συσκευή. Η αποστολή θα λειτουργήσει όταν ενεργοποιηθεί από τον σύλλογο.</p>
    {#if enabled===true}<p role="status">Καταχωρίστηκε η συγκατάθεσή σου.</p>{/if}
    {#if key&&enabled!==true}
      <button type="button" disabled={busy} onclick={()=>void change(true)}>Ενεργοποίηση εκπαιδευτικών ειδοποιήσεων</button>
    {/if}
    {#if hasDevice}
      <button type="button" disabled={busy} onclick={()=>void change(false)}>Απενεργοποίηση εκπαιδευτικών ειδοποιήσεων</button>
    {/if}
    {#if error}<p role="status">Δεν επιβεβαιώθηκε η ρύθμιση.</p><button type="button" disabled={busy} onclick={()=>void check()}>Έλεγχος ρύθμισης</button>{/if}
  </section>
{/if}
<style>
  .preference{border-top:1px solid var(--lf-brand-edge);padding-top:12px;margin:12px 0;min-width:0}
  h3{font-size:17px}p{font-size:13px;line-height:1.55;overflow-wrap:anywhere}
  button{font:inherit;min-height:44px;max-width:100%;padding:10px;border:1px solid var(--lf-accent);border-radius:8px;background:var(--lf-elevated);color:inherit}
</style>
