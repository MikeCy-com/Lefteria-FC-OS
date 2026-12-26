<script lang="ts">
  import ContextHint from '../../ui/ContextHint.svelte';
  import {onMount} from 'svelte';
  import MobileIcon from './MobileIcon.svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {hasDevicePushSupport,browserPushSubscription,
    enableBrowserPush,disableBrowserPush,
    type DevicePushConfig} from '../web-push.ts';
  let {controller}:{controller:MobileAuthController}=$props();
  let supported=$state(false);
  let settings=$state<DevicePushConfig|null>(null);
  let subscribed=$state(false);
  let busy=$state(true),countStale=$state(false);
  let error=$state<string|null>(null);
  let success=$state<string|null>(null);
  let current=()=>false;
  onMount(()=>{
    // Permission prompts and service-worker registration can outlive this inbox.
    const owner=controller,{user,organization}=owner.getState();
    const id=user?.id,role=user?.role,organizationId=organization?.organization_id;
    current=()=>{
      const state=owner.getState();
      return owner===controller&&state.status==='authenticated'&&!!state.user?.current_role_available&&
        state.user.id===id&&state.user.role===role&&
        (role!=='management'||state.organization?.organization_id===organizationId);
    };
    const invalidate=()=>{current=()=>false;};
    const stop=owner.subscribe(()=>{if(!current())invalidate();});
    supported=hasDevicePushSupport();void refresh();
    return()=>{invalidate();stop();};
  });
  function canChange(){return current()&&!controller.getState().busy;}
  async function persist(write:()=>Promise<boolean>){
    if(!canChange())return false;
    const accepted=await write();
    return canChange()&&accepted;
  }
  async function refresh(){
    if(!current())return;
    busy=true;error=null;success=null;
    try{
      const config=await controller.getDevicePushConfig();
      if(!current())return;
      const device=await browserPushSubscription(()=>current());
      if(!current())return;
      settings=config;countStale=false;
      subscribed=!!device;
    }catch{
      if(current())error='Δεν φορτώθηκαν οι ρυθμίσεις ειδοποιήσεων συσκευής.';
    }finally{if(current())busy=false;}
  }
  async function enable(){
    if(busy||!canChange()||!supported||!settings?.enabled||!settings.public_key)return;
    busy=true;error=null;success=null;
    try{
      const result=await enableBrowserPush(settings.public_key,
        (endpoint,p256dh,auth)=>persist(()=>controller.subscribeDevicePush(endpoint,p256dh,auth)),canChange);
      if(!canChange())return;
      if(result){
        subscribed=true;countStale=true;
        success='Η συσκευή ενεργοποιήθηκε για νέες ανακοινώσεις.';
      }
    }catch(e){
      if(current())error=e instanceof Error?e.message:'Η ενεργοποίηση απέτυχε.';
    }finally{if(current())busy=false;}
  }
  async function disable(){
    if(busy||!canChange()||!subscribed)return;
    busy=true;error=null;success=null;
    try{
      const result=await disableBrowserPush(endpoint=>
        persist(()=>controller.unsubscribeDevicePush(endpoint)),canChange);
      if(!canChange())return;
      if(!result)throw new Error('Το πρόγραμμα περιήγησης δεν επιβεβαίωσε την απενεργοποίηση.');
      subscribed=false;countStale=true;success='Απενεργοποιήθηκαν οι ειδοποιήσεις αυτής της συσκευής.';
    }catch(e){if(current())error=e instanceof Error?e.message:'Η απενεργοποίηση απέτυχε.';}
    finally{if(current())busy=false;}
  }
</script>

<section class="push-controls" aria-labelledby="device-push-heading" aria-busy={busy}
  data-testid="web-push-controls">
  <header>
    <MobileIcon name="bell" size={22}/>
    <h2 id="device-push-heading">Ειδοποιήσεις συσκευής</h2>
    <ContextHint label="Τι εμφανίζεται στην ειδοποίηση" text="Ακόμη και με κλειστή εφαρμογή, λαμβάνεις μια γενική ειδοποίηση χωρίς ονόματα ή κείμενο. Με ένα πάτημα ανοίγεις τις ανακοινώσεις."/>
  </header>
  <div class="content">
    {#if !supported&&!busy}
      <p class="note" role="status">Αυτό το πρόγραμμα περιήγησης δεν υποστηρίζει ειδοποιήσεις συσκευής.
        Σε iPhone/iPad μπορεί να χρειάζεται προσθήκη της εφαρμογής στην αρχική οθόνη.</p>
    {:else if settings&&!settings.enabled}
      <p class="note" role="status">Οι ειδοποιήσεις συσκευής δεν είναι ακόμα ενεργοποιημένες για τον σύλλογο.
        Οι ειδοποιήσεις μέσα στην εφαρμογή λειτουργούν κανονικά.</p>
    {:else if settings?.enabled&&supported}
      <dl>
        <div>
          <dt>Στο πρόγραμμα περιήγησης</dt>
          <dd class:registered={subscribed}>{subscribed?'Υπάρχει εγγραφή':'Χωρίς εγγραφή'}</dd>
        </div>
        {#if !countStale}
          <div>
            <dt>Ενεργές συσκευές στον λογαριασμό</dt>
            <dd>{settings.active_devices}</dd>
          </div>
        {/if}
      </dl>
      <p class="note">Χρειάζεται άδεια στο πρόγραμμα περιήγησης και ενεργή η επιλογή «Ενημερώσεις συλλόγου» στο προφίλ.</p>
      <div class="actions">
        {#if subscribed}
          <button type="button" disabled={busy} onclick={()=>void disable()}>Απενεργοποίηση συσκευής</button>
        {:else}
          <button type="button" class="primary" disabled={busy} onclick={()=>void enable()}>Ενεργοποίηση ειδοποιήσεων</button>
        {/if}
        {#if countStale&&!error}
          <button type="button" disabled={busy} onclick={()=>void refresh()}>Έλεγχος συσκευών</button>
        {/if}
      </div>
    {/if}
    {#if busy}<p role="status">Έλεγχος συσκευής…</p>{/if}
    {#if error}
      <p role="alert">{error}</p>
      {#if supported}<button type="button" data-testid="device-push-retry" disabled={busy} onclick={()=>void refresh()}>
        <MobileIcon name="refresh" size={16}/>Επανέλεγχος συσκευής
      </button>{/if}
    {/if}
    {#if success}<p class="registered" role="status">{success}</p>{/if}
  </div>
</section>
<style>
  .push-controls { min-width:0; margin-top:18px; border:1px solid var(--lf-line); background:var(--lf-bg); color:var(--lf-text); container-type:inline-size; overflow-wrap:anywhere; }
  header,.actions,button { display:flex; align-items:center; gap:10px; }
  header { gap:6px; padding:10px 14px; border-left:var(--lf-title-mark) solid var(--lf-accent); background:var(--lf-surface); }
  header :global(svg),.registered { color:var(--lf-accent); }
  h2 { margin:0; min-width:0; font:700 var(--lf-workspace-section)/1.2 var(--lf-heading); }
  .content { display:grid; gap:14px; padding:14px; }
  p,dl,dd { margin:0; }
  p { color:var(--lf-muted); font:400 15px/1.45 var(--lf-body); }
  dl { display:grid; gap:8px; grid-template-columns:repeat(auto-fit,minmax(min(100%,125px),1fr)); }
  dl div { display:flex; flex-direction:column; justify-content:space-between; gap:6px; padding:10px; background:var(--lf-surface); border:1px solid var(--lf-line); }
  dt { color:var(--lf-muted); font:400 14px/1.35 var(--lf-body); }
  dd { font:700 18px/1.15 var(--lf-heading); }
  .note { padding-inline-start:10px; border-left:2px solid var(--lf-line); }
  .actions { flex-wrap:wrap; }
  button { flex:auto; justify-content:center; min-height:44px; padding:10px; border:1px solid var(--lf-brand-edge); color:var(--lf-text); background:var(--lf-surface); font:700 16px/1.2 var(--lf-heading); cursor:pointer; }
  .primary { color:var(--lf-on-accent); background:var(--lf-accent); }
  [role="alert"] { color:#ffd2c7; }
  button:hover { border-color:var(--lf-accent); }
  button:disabled { opacity:.55; cursor:default; }
  button:focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  @container (max-width:286px){
    .content { padding:10px; gap:10px; }
    dl { grid-template-columns:repeat(2,minmax(0,1fr)); }
    dl div { padding:8px; }
    dd { font-size:16px; }
  }
  @container (min-width:600px) {
    .content { grid-template-columns:minmax(0,1.1fr) minmax(0,1fr); align-items:start; gap:18px; padding:20px; }
    .content > :is(button,[role]) { grid-column:1/-1; }
  }
</style>
