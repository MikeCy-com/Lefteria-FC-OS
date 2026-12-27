<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller';
  import type {AlertStatus} from './world';

  let {controller}:{controller:MobileAuthController}=$props();
  let current=$state<AlertStatus|null>(null),working=$state(true),error=$state(''),notice=$state(''),supported=$state(false);
  let live=true;
  const sync=async()=>{
    working=true;error='';
    try{
      supported=window.isSecureContext && 'Notification' in window && 'PushManager' in window && 'serviceWorker' in navigator;
      current=await controller.world.alerts();
    }catch{error='Η κατάσταση της συσκευής δεν επιβεβαιώθηκε.';}
    finally{working=false;}
  };
  async function registration(){
    const worker=await navigator.serviceWorker.getRegistration('/');
    if(!worker?.active||worker.active.scriptURL!==location.origin+'/footvers-worker.js')
      throw Error('Η υπηρεσία FootVers δεν είναι έτοιμη. Ανανέωσε την εφαρμογή.');
    return worker;
  }
  async function enable(){
    if(working || !current?.available || !current.public_key||!supported)return;
    error='';notice='';working=true;
    let created:PushSubscription|null=null;
    try{
      const permission=await Notification.requestPermission();
      if(permission!=='granted'||!live)throw Error('Δεν δόθηκε άδεια ειδοποιήσεων.');
      const worker=await registration();
      const raw=current.public_key.replaceAll('-','+').replaceAll('_','/');
      const key=Uint8Array.from(atob(raw.padEnd(Math.ceil(raw.length/4)*4,'=')),char=>char.charCodeAt(0));
      const existing=await worker.pushManager.getSubscription();
      if(!existing)created=await worker.pushManager.subscribe({userVisibleOnly:true,applicationServerKey:key});
      const subscription=existing??created;
      if(!live||!subscription)throw Error('Η συσκευή δεν καταχωρίστηκε.');
      const result=await controller.world.subscribe(subscription.endpoint);
      if(!result.subscribed)throw Error('Δεν επιβεβαιώθηκε η ενεργοποίηση.');
      current=result;notice='Οι ειδοποιήσεις ενεργοποιήθηκαν.';
    }catch{
      if(created)await created.unsubscribe().catch(()=>false);
      error='Δεν επιβεβαιώθηκε η ενεργοποίηση. Έλεγξε την άδεια της εφαρμογής και δοκίμασε ξανά.';
    }finally{working=false;}
  }
  async function disable(){
    if(working)return;
    error='';notice='';working=true;
    try{
      current=await controller.world.unsubscribe();
      if(current.subscribed)throw Error();
      notice='Οι ειδοποιήσεις διακόπηκαν για τη σύνδεσή σου.';
      if(supported){
        const worker=await registration();
        await (await worker.pushManager.getSubscription())?.unsubscribe();
      }
    }catch{error='Δεν επιβεβαιώθηκε η διακοπή σε όλα τα βήματα. Έλεγξε την άδεια στη συσκευή και δοκίμασε ξανά.';}
    finally{working=false;}
  }
  onMount(()=>{void sync();return ()=>{live=false;};});
</script>

<article>
  <h2>Ειδοποιήσεις FootVers</h2>
  <p>Για νέα μηνύματα και προσκλήσεις σε συνάντηση. Η ειδοποίηση δεν περιέχει ονόματα, κείμενο μηνύματος ή θέση.</p>
  {#if error}<p role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if working}<p role="status">Έλεγχος συσκευής…</p>
  {:else if current?.subscribed}
    <button class="secondary" onclick={()=>void disable()}>Διακοπή ειδοποιήσεων</button>
  {:else if !current}<button class="secondary" onclick={()=>void sync()}>Δοκίμασε ξανά</button>
  {:else if !current.available}<p>Η υπηρεσία αποστολής δεν είναι ενεργή.</p>
  {:else if !supported}<p>Δεν υποστηρίζονται ειδοποιήσεις σε αυτή την προβολή.</p>
  {:else}<button class="primary" onclick={()=>void enable()}>Ενεργοποίηση στη συσκευή</button>{/if}
</article>
