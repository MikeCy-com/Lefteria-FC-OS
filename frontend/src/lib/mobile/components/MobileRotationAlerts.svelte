<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {MobileCalendarItem} from '../calendar.ts';
  import {hasDevicePushSupport} from '../web-push.ts';
  import {rotationSubscription,subscribeRotation} from '../rotation-alerts.ts';
  let {controller,item}:{controller:MobileAuthController;item:MobileCalendarItem}=$props();
  let busy=$state(true),active=$state(false),key=$state<string|null>(null),message=$state('');
  let alive=false;
  onMount(()=>{
    alive=true;
    async function load(){
      try{
        if(!hasDevicePushSupport()){message='Η συσκευή δεν υποστηρίζει ειδοποιήσεις σε κλειδωμένη οθόνη.';return;}
        const config=await controller.getDevicePushConfig();
        const subscription=await rotationSubscription(item.id);
        const enabled=subscription?await controller.rotationDeviceAlert(item,'status',subscription.endpoint):false;
        if(alive){key=config.enabled?config.public_key:null;active=enabled;if(!key)message='Οι ειδοποιήσεις συσκευής δεν είναι διαθέσιμες.';}
      }catch{if(alive)message='Δεν φορτώθηκαν οι ειδοποιήσεις του αγώνα.';}
      finally{if(alive)busy=false;}
    }
    void load();
    return()=>{alive=false;};
  });
  async function change(){
    if(busy)return;
    busy=true;message='';
    try{
      if(active){
        const device=await rotationSubscription(item.id);
        if(device){
          await controller.rotationDeviceAlert(item,'disable',device.endpoint);
          await device.unsubscribe();
        }
        if(alive)active=false;
      }else if(key){
        const saved=await subscribeRotation(item.id,key,(ep)=>controller.rotationDeviceAlert(item,'enable',ep),()=>alive);
        if(alive){active=saved;if(!saved)message='Χρειάζεται άδεια ειδοποιήσεων στη συσκευή.';}
      }
    }catch{if(alive)message='Η αλλαγή δεν επιβεβαιώθηκε. Έλεγξε τη σύνδεση και την ανάθεση στον αγώνα.';}
    finally{if(alive)busy=false;}
  }
</script>
<div class="rotation-alerts" data-testid="match-rotation-alerts">
  {#if key||active}
    <button type="button" aria-pressed={active} disabled={busy} onclick={()=>void change()}>
      {active?'Απενεργοποίηση ειδοποιήσεων αγώνα':'Ειδοποίηση στο κινητό για κάθε αλλαγή'}
    </button>
    <p>Η ειδοποίηση ανοίγει το χρονόμετρο και στην κλειδωμένη οθόνη εμφανίζει μόνο υπενθύμιση αλλαγής.</p>
  {/if}
  {#if message}<p role="status">{message}</p>{/if}
</div>
<style>
  .rotation-alerts button{min-height:44px}.rotation-alerts p{margin-block:.4rem;font-size:.9em}
</style>
