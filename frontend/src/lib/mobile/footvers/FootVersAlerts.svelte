<script lang="ts">
  import {untrack} from 'svelte';
  import type {MobileAuthController} from '../controller';
  import type {AlertStatus} from './world';

  type Choices=Pick<AlertStatus,'messages'|'meetups'>;
  type Session=()=>boolean;

  let {controller}:{controller:MobileAuthController}=$props();
  let current=$state<AlertStatus|null>(null);
  let draft=$state<Choices|null>(null);
  let uncertain=$state<'save'|'stop'|null>(null);
  let working=$state(true),error=$state(''),notice=$state('');
  let supported=$state(false),blocked=$state(false);
  let session=$state<Session|null>(null);
  const choices=$derived(draft??current);

  function describe(value:Choices){
    if(value.messages)return value.meetups?'Μηνύματα και προσκλήσεις':'Μόνο μηνύματα';
    return value.meetups?'Μόνο προσκλήσεις':'Όλες κλειστές';
  }

  function discard(){
    draft=null;
    uncertain=null;
    notice='';
    if(current)error='';
  }

  function reset(){
    session=null;
    current=null;
    discard();
    error='';
    working=false;
  }

  // A new guard also invalidates old promises when the same fan returns.
  $effect(()=>{
    const owner=controller;
    const stop=untrack(()=>owner.subscribe(()=>{
      if(session?.())return;
      reset();
      const valid=owner.world.alertSession();
      if(!valid)return;
      session=()=>owner===controller && valid();
      void sync();
    }));
    return ()=>{stop();reset();};
  });

  function active(scope:Session){
    return session===scope && scope();
  }

  function verify(status:AlertStatus){
    if(!status.revision || typeof status.available!=='boolean' || typeof status.messages!=='boolean' ||
       typeof status.meetups!=='boolean' || status.subscribed!==(status.messages||status.meetups))throw Error();
    return status;
  }

  async function sync(){
    const scope=session;
    if(!scope || !active(scope) || working)return;
    working=true;error='';notice='';
    try{
      supported=window.isSecureContext && 'Notification' in window && 'PushManager' in window && 'serviceWorker' in navigator;
      blocked=supported && Notification.permission==='denied';
      const status=await controller.world.alerts();
      // Readback establishes the saved state only. It cannot confirm a lost response.
      if(active(scope))current=verify(status);
    }catch(cause){
      if(!active(scope))return;
      current=null;
      if(cause && typeof cause==='object' && 'status' in cause && cause.status===403)discard();
      error='Δεν γνωρίζουμε ποιες ειδοποιήσεις είναι ενεργές. Έλεγξε ξανά τις ρυθμίσεις.';
    }finally{if(active(scope))working=false;}
  }

  function edit(key:keyof Choices,value:boolean){
    if(working || !session?.() || !current || !choices)return;
    draft={messages:choices.messages,meetups:choices.meetups,[key]:value};
    notice='';error='';
  }

  async function registration(){
    const worker=await navigator.serviceWorker.getRegistration('/');
    if(!worker?.active || worker.active.scriptURL!==location.origin+'/footvers-worker.js' ||
       worker.scope!==location.origin+'/')throw Error();
    return worker;
  }

  async function save(){
    const scope=session;
    if(!scope || !active(scope) || working || !current?.available || !current.public_key ||
       !supported || blocked || !choices || !(choices.messages||choices.meetups))return;
    const proposal={messages:choices.messages,meetups:choices.meetups};
    const revision=current.revision;
    const raw=current.public_key.replaceAll('-','+').replaceAll('_','/');
    error='';notice='';working=true;
    try{
      const permission=Notification.permission==='default' ? await Notification.requestPermission() : Notification.permission;
      if(!active(scope))return;
      if(permission!=='granted'){
        blocked=permission==='denied';
        error='Δεν δόθηκε άδεια ειδοποιήσεων. Δεν στάλθηκε αλλαγή.';
        return;
      }
      const worker=await registration();
      if(!active(scope))return;
      const existing=await worker.pushManager.getSubscription();
      if(!active(scope))return;
      const key=Uint8Array.from(atob(raw.padEnd(Math.ceil(raw.length/4)*4,'=')),char=>char.charCodeAt(0));
      const subscription=existing??await worker.pushManager.subscribe({userVisibleOnly:true,applicationServerKey:key});
      if(!active(scope))return;
      const result=await controller.world.subscribe({...proposal,revision,endpoint:subscription.endpoint});
      if(!active(scope))return;
      if(!result.subscribed || result.messages!==proposal.messages || result.meetups!==proposal.meetups)throw Error();
      current=verify(result);
      discard();
      notice='Οι επιλογές αποθηκεύτηκαν για αυτή τη συσκευή.';
    }catch{
      if(!active(scope))return;
      draft=proposal;
      uncertain='save';
      current=null;
      working=false;
      await sync();
    }finally{if(active(scope))working=false;}
  }

  async function disable(){
    const scope=session;
    if(!scope || !active(scope) || working)return;
    // Stop supersedes any previous opt-in proposal, even if the request fails.
    draft={messages:false,meetups:false};
    uncertain=null;
    error='';notice='';working=true;
    try{
      const result=await controller.world.unsubscribe();
      if(!active(scope))return;
      if(result.subscribed)throw Error();
      current=verify(result);
      discard();
      notice='Οι ειδοποιήσεις διακόπηκαν για αυτή τη σύνδεση.';
    }catch{
      if(!active(scope))return;
      uncertain='stop';
      current=null;
      working=false;
      await sync();
    }finally{if(active(scope))working=false;}
  }
</script>

<article class="preferences" aria-busy={working}>
  <h2>Ειδοποιήσεις FootVers</h2>
  <p>Διάλεξε πότε θα ειδοποιείσαι σε αυτή τη συσκευή. Η ειδοποίηση δεν εμφανίζει ονόματα, κείμενο μηνύματος ή θέση.</p>
  {#if error}<p role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  {#if working}<p role="status">Ενημέρωση ρυθμίσεων…</p>
  {:else if !session}<p>Απαιτείται ενεργή σύνδεση.</p>{/if}
  {#if uncertain}
    <p role="alert">{uncertain==='stop'?'Η διακοπή δεν επιβεβαιώθηκε.':'Η αποθήκευση δεν επιβεβαιώθηκε.'}
      {current?'Σύγκρινε τις επιλογές πριν αποφασίσεις.':'Οι επιλογές σου μένουν εδώ όσο η οθόνη είναι ανοιχτή.'}</p>
  {/if}
  {#if current}<p><strong>Αποθηκευμένες ρυθμίσεις</strong> · {describe(current)}</p>{/if}
  {#if choices}
    <fieldset disabled={working || !supported || !current?.available || blocked}>
      <legend>{draft?'Οι επιλογές σου προς επιβεβαίωση':'Πότε θέλεις να λαμβάνεις ειδοποίηση;'}</legend>
      <label class="inline"><input type="checkbox" checked={choices.messages}
        onchange={event=>edit('messages',event.currentTarget.checked)}/>Νέα προσωπικά μηνύματα</label>
      <label class="inline"><input type="checkbox" checked={choices.meetups}
        onchange={event=>edit('meetups',event.currentTarget.checked)}/>Προσκλήσεις σε συνάντηση</label>
    </fieldset>
  {/if}
  {#if current && choices}
    {#if !current.available || !current.public_key}
      <p>Η υπηρεσία αποστολής δεν είναι ενεργή.</p>
    {:else if !supported}
      <p>Δεν υποστηρίζονται ειδοποιήσεις σε αυτή την προβολή.</p>
    {:else if blocked}
      <p>Οι ειδοποιήσεις είναι αποκλεισμένες. Έλεγξε την άδεια στις ρυθμίσεις της συσκευής.</p>
    {:else if choices.messages || choices.meetups}
      <button class="primary" type="button" disabled={working} onclick={()=>void save()}>
        {uncertain?'Επιβεβαίωση και νέα αποθήκευση':current.subscribed ? draft ? 'Αποθήκευση αλλαγών' : 'Επανασύνδεση συσκευής' : 'Ενεργοποίηση στη συσκευή'}
      </button>
    {/if}
  {/if}
  {#if session && (current?.subscribed || !current || uncertain)}
    <button class="secondary" type="button" disabled={working} onclick={()=>void disable()}>Διακοπή όλων των ειδοποιήσεων</button>
  {/if}
  {#if draft}
    <button class="secondary" type="button" disabled={working} onclick={discard}>Απόρριψη αλλαγών</button>
  {/if}
  {#if session && (!current || blocked || error || uncertain || !current.available)}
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
