<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller';
  import type {AlertStatus} from './world';

  let {controller}:{controller:MobileAuthController}=$props();
  let current=$state<AlertStatus|null>(null);
  let messages=$state(false),meetups=$state(false),working=$state(true);
  let error=$state(''),notice=$state(''),supported=$state(false),blocked=$state(false);
  let live=true;
  const changed=$derived(messages!==current?.messages || meetups!==current?.meetups);

  function display(status:AlertStatus){
    if(!status.revision || typeof status.messages!=='boolean' || typeof status.meetups!=='boolean' ||
       status.subscribed!==(status.messages||status.meetups))throw Error();
    current=status;
    messages=status.messages;
    meetups=status.meetups;
  }

  async function sync(){
    working=true;error='';notice='';
    try{
      supported=window.isSecureContext && 'Notification' in window && 'PushManager' in window && 'serviceWorker' in navigator;
      blocked=supported && Notification.permission==='denied';
      const status=await controller.world.alerts();
      if(live)display(status);
    }catch{
      current=null;
      error='Η κατάσταση της συσκευής δεν επιβεβαιώθηκε.';
    }finally{working=false;}
  }

  async function registration(){
    const worker=await navigator.serviceWorker.getRegistration('/');
    if(!worker?.active || worker.active.scriptURL!==location.origin+'/footvers-worker.js' ||
       worker.scope!==location.origin+'/')throw Error();
    return worker;
  }

  async function save(){
    if(working || !current?.available || !current.public_key || !supported || !(messages||meetups))return;
    const choice={messages,meetups,revision:current.revision};
    const actor=controller.getState().user?.id;
    const raw=current.public_key.replaceAll('-','+').replaceAll('_','/');
    error='';notice='';working=true;
    try{
      const permission=Notification.permission==='default' ? await Notification.requestPermission() : Notification.permission;
      if(!live)return;
      if(permission!=='granted'){
        blocked=permission==='denied';
        error='Δεν δόθηκε άδεια ειδοποιήσεων. Οι επιλογές σου δεν άλλαξαν.';
        return;
      }
      const worker=await registration();
      const existing=await worker.pushManager.getSubscription();
      if(!live || !actor || controller.getState().user?.id!==actor)return;
      const key=Uint8Array.from(atob(raw.padEnd(Math.ceil(raw.length/4)*4,'=')),char=>char.charCodeAt(0));
      const subscription=existing??await worker.pushManager.subscribe({userVisibleOnly:true,applicationServerKey:key});
      if(!live || controller.getState().user?.id!==actor)return;
      const result=await controller.world.subscribe({...choice,endpoint:subscription.endpoint});
      if(!live)return;
      if(!result.subscribed || result.messages!==choice.messages || result.meetups!==choice.meetups)throw Error();
      display(result);
      notice='Οι επιλογές αποθηκεύτηκαν για αυτή τη συσκευή.';
    }catch{
      // Another tab may have changed the revision or saved the same browser
      // endpoint. Never retry a write or unsubscribe that endpoint on conflict.
      if(!live)return;
      await sync();
      if(current)error='Η αποθήκευση δεν επιβεβαιώθηκε. Έλεγξε τις τρέχουσες επιλογές και δοκίμασε ξανά.';
    }finally{working=false;}
  }

  async function disable(){
    if(working)return;
    error='';notice='';working=true;
    try{
      // The server cancels pending delivery even when permission is denied,
      // this browser lacks PushManager or the operator has paused delivery.
      const result=await controller.world.unsubscribe();
      if(result.subscribed)throw Error();
      display(result);
      notice='Οι ειδοποιήσεις διακόπηκαν για αυτή τη σύνδεση.';
    }catch{
      error='Η διακοπή δεν επιβεβαιώθηκε. Έλεγξε τη σύνδεση και δοκίμασε ξανά.';
    }finally{working=false;}
  }

  onMount(()=>{void sync();return ()=>{live=false;};});
</script>

<article class="preferences" aria-busy={working}>
  <h2>Ειδοποιήσεις FootVers</h2>
  <p>Διάλεξε πότε θα ειδοποιείσαι σε αυτή τη συσκευή. Η ειδοποίηση δεν εμφανίζει ονόματα, κείμενο μηνύματος ή θέση.</p>
  {#if error}<p role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if working}<p role="status">Ενημέρωση ρυθμίσεων…</p>{/if}
  {#if current}
    <fieldset disabled={working || !supported || !current.available || blocked}>
      <legend>Πότε θέλεις να λαμβάνεις ειδοποίηση;</legend>
      <label class="inline"><input type="checkbox" bind:checked={messages}/>Νέα προσωπικά μηνύματα</label>
      <label class="inline"><input type="checkbox" bind:checked={meetups}/>Προσκλήσεις σε συνάντηση</label>
    </fieldset>
    {#if !current.available}
      <p>Η υπηρεσία αποστολής δεν είναι ενεργή.</p>
    {:else if !supported}
      <p>Δεν υποστηρίζονται ειδοποιήσεις σε αυτή την προβολή.</p>
    {:else if blocked}
      <p>Οι ειδοποιήσεις είναι αποκλεισμένες. Έλεγξε την άδεια στις ρυθμίσεις της συσκευής.</p>
    {:else if current.public_key}
      {#if messages || meetups}
        <button class="primary" type="button" disabled={working} onclick={()=>void save()}>
          {current.subscribed ? changed ? 'Αποθήκευση αλλαγών' : 'Επανασύνδεση συσκευής' : 'Ενεργοποίηση στη συσκευή'}
        </button>
      {:else if !current.subscribed}<p>Οι ειδοποιήσεις είναι κλειστές.</p>{/if}
    {/if}
  {/if}
  {#if current?.subscribed || !current && !working}
    <button class="secondary" type="button" disabled={working} onclick={()=>void disable()}>Διακοπή όλων των ειδοποιήσεων</button>
  {/if}
  {#if !current || blocked || error}
    <button class="secondary" type="button" disabled={working} onclick={()=>void sync()}>Έλεγχος ρυθμίσεων</button>
  {/if}
</article>

<style>
  .preferences{min-width:0;overflow-wrap:anywhere;padding-block:.75rem;color:var(--lf-text)}
  h2{margin:0;font:700 1.3rem/1.2 var(--lf-heading)}
  p{color:var(--lf-muted);line-height:1.5;margin:.625rem 0}
  p[role]{color:var(--lf-text)}
  fieldset{margin:.75rem 0;padding:0;min-width:0;border:0}
  legend{font-weight:700;padding:0}
  label.inline{display:flex;align-items:center;gap:.625rem;min-height:44px;cursor:pointer}
  input{width:1.2rem;height:1.2rem;accent-color:var(--lf-accent);flex:none}
  button{border:1px solid var(--lf-line);border-radius:var(--lf-radius);min-height:44px;
    color:var(--lf-text);background:var(--lf-surface);cursor:pointer;padding:.625rem .875rem;
    font:650 .91rem/1.25 var(--lf-body);margin:.375rem .25rem .25rem 0}
  .primary{background:var(--lf-accent);color:var(--lf-on-accent)}
  button:disabled{opacity:.55;cursor:default}
  :focus-visible{outline:2px solid var(--lf-accent);outline-offset:2px}
</style>
