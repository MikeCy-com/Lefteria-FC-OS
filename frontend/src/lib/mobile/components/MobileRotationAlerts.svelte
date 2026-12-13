<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MobileCalendarItem} from '../calendar.ts';
  import {hasDevicePushSupport} from '../web-push.ts';
  import {rotationSubscription,subscribeRotation} from '../rotation-alerts.ts';
  import MobileIcon from './MobileIcon.svelte';
  let {controller,item}:{controller:MobileAuthController;item:MobileCalendarItem}=$props();
  let busy=$state(false),active=$state(false),key=$state<string|null>(null),message=$state(''),retry=$state(false);
  let current=()=>false;
  onMount(()=>{
    const owner=controller,id=owner.getState().user?.id,match=item.id;
    current=()=>{
      const state=owner.getState();
      return owner===controller&&item.id===match&&state.status==='authenticated'&&
        state.user?.role==='coach'&&state.user.id===id&&state.user.current_role_available;
    };
    const invalidate=()=>{current=()=>false;};
    const stop=owner.subscribe(()=>{if(!current())invalidate();});
    void load();
    return()=>{invalidate();stop();};
  });
  async function load(){
    if(!current()||busy)return;
    busy=true;retry=false;message='';
    try{
      if(!hasDevicePushSupport()){message='Η συσκευή δεν υποστηρίζει ειδοποιήσεις σε κλειδωμένη οθόνη.';return;}
      const config=await controller.getDevicePushConfig();
      if(!current())return;
      const subscription=await rotationSubscription(item.id);
      if(!current())return;
      const enabled=subscription?await controller.rotationDeviceAlert(item,'status',subscription.endpoint):false;
      if(!current())return;
      key=config.enabled?config.public_key:null;active=enabled;
      if(!key)message='Οι ειδοποιήσεις συσκευής δεν είναι διαθέσιμες.';
    }catch{
      if(current()){retry=true;message='Δεν φορτώθηκαν οι ειδοποιήσεις του αγώνα.';}
    }finally{if(current())busy=false;}
  }
  async function change(){
    if(!current()||busy||retry)return;
    busy=true;message='';
    try{
      if(active){
        const device=await rotationSubscription(item.id);
        if(!current())return;
        if(device){
          const enabled=await controller.rotationDeviceAlert(item,'disable',device.endpoint);
          if(!current())return;
          if(enabled||!await device.unsubscribe())throw new Error();
        }
        if(current())active=false;
      }else if(key){
        const saved=await subscribeRotation(item.id,key,ep=>controller.rotationDeviceAlert(item,'enable',ep),()=>current());
        if(current()){
          active=saved;
          if(!saved)message='Η ενεργοποίηση δεν ολοκληρώθηκε. Έλεγξε την άδεια ειδοποιήσεων της συσκευής.';
        }
      }
    }catch{
      if(current()){retry=true;message='Η αλλαγή δεν επιβεβαιώθηκε. Έλεγξε τη σύνδεση και την ανάθεση στον αγώνα.';}
    }finally{if(current())busy=false;}
  }
</script>

<div class="rotation-alerts" data-testid="match-rotation-alerts">
  {#if retry}
    <button type="button" disabled={busy} onclick={()=>void load()}><MobileIcon name="refresh" size={18}/> Έλεγχος ειδοποιήσεων</button>
  {:else if key||active}
    <button type="button" aria-pressed={active} disabled={busy} onclick={()=>void change()}>
      <MobileIcon name="bell" size={18}/>
      {active?'Απενεργοποίηση ειδοποιήσεων αγώνα':'Ειδοποίηση στο κινητό για κάθε αλλαγή'}
    </button>
    <p>Η ειδοποίηση ανοίγει το χρονόμετρο. Στην κλειδωμένη οθόνη εμφανίζεται μόνο υπενθύμιση αλλαγής.</p>
  {/if}
  {#if busy}<p role="status">Έλεγχος ειδοποιήσεων…</p>
  {:else if message}<p role="status">{message}</p>{/if}
</div>
<style>
  .rotation-alerts{display:grid;gap:6px;min-width:0}
  button{display:flex;align-items:center;text-align:left;gap:8px;cursor:pointer;min-height:44px;background:var(--lf-bg);color:var(--lf-text);border:1px solid var(--lf-line);border-radius:var(--lf-radius);padding:8px 10px;font:700 16px/1.25 var(--lf-heading)}
  button[aria-pressed=true]{color:var(--lf-accent);border-color:var(--lf-brand-edge)}
  button :global(svg){flex:none}
  p{margin:0;color:var(--lf-muted);font-size:14px;line-height:1.45}
</style>
