<script lang="ts">
  import {onDestroy} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import {lockPageScroll} from '../public/dialog-scroll.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import {probeHealth, type ProbeResult} from './health-status.ts';

  let {onOpen}:{onOpen:()=>void}=$props();
  let dialog:HTMLDialogElement;
  let trigger:HTMLButtonElement;
  let release:(()=>void)|undefined;
  let request:AbortController|undefined;
  let results=$state<ProbeResult[]>([]);
  let checked=$state('');
  let offline=$state(false);
  const successful=$derived(results.length===2 && results.every(probe=>probe.status==='ok'));
  const time=new Intl.DateTimeFormat('el-GR',{timeStyle:'medium',timeZone:'Asia/Nicosia'});
  const labels={ok:'Σε λειτουργία',unavailable:'Μη διαθέσιμη τώρα',unknown:'Χωρίς επιβεβαίωση'};

  async function check(){
    if(!dialog?.open)return;
    request?.abort();
    results=[];
    checked='';
    offline=!navigator.onLine;
    if(offline)return;
    const controller=new AbortController();
    request=controller;
    const client=createApiClient({baseUrl:location.origin});
    const rows=await probeHealth(signal=>client.GET('/api/admin/health',{signal}),controller.signal);
    if(controller.signal.aborted)return;
    results=rows;
    checked=time.format(new Date());
  }
  function show(){
    if(dialog.open)return;
    onOpen();
    dialog.showModal();
    release=lockPageScroll(document);
    void check();
  }
  function releaseDialog(){
    request?.abort();
    release?.();
    release=undefined;
  }
  onDestroy(releaseDialog);
</script>

<svelte:window ononline={check} onoffline={check}/>
<button type="button" class="health-trigger" aria-haspopup="dialog" aria-label="Υγεία συστήματος"
  title="Υγεία συστήματος" data-testid="admin-health-trigger" bind:this={trigger} onclick={show}>
  <svg width="21" height="21" aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor"
    stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M2 12h5l3-9 4 18 3-9h5"/></svg>
  <span>Υγεία συστήματος</span>
</button>
<dialog bind:this={dialog} aria-labelledby="health-title" data-testid="admin-health-center"
  onclose={()=>{releaseDialog();trigger.focus();}}>
  <header>
    <h2 id="health-title">Υγεία συστήματος</h2>
    <button class="dismiss" type="button" aria-label="Κλείσιμο" onclick={()=>dialog.close()}><PublicIcon name="close" size={20}/></button>
  </header>
  <div role="status" aria-live="polite">
    {#if offline}
      <p>Η συσκευή είναι εκτός σύνδεσης. Ο έλεγχος θα επαναληφθεί μόλις συνδεθείς.</p>
    {:else if !checked}
      <p>Έλεγχος υπηρεσιών…</p>
    {:else}
      <p class:success={successful}>{successful?'Οι έλεγχοι ολοκληρώθηκαν επιτυχώς.':'Δεν επιβεβαιώθηκε η λειτουργία όλων των υπηρεσιών.'}</p>
      {#each results as result}
        <section>
          <div>
            <strong>{result.kind==='live'?'Διακομιστής εφαρμογής':'Ετοιμότητα υπηρεσίας'}</strong>
            <small>{result.kind==='live'?'Απόκριση API':'Βάση δεδομένων, σχήμα και δικαιώματα'}</small>
          </div>
          <div class="status" class:success={result.status==='ok'}>{labels[result.status]}
            {#if result.ms!==null}<small>{result.ms} ms</small>{/if}
          </div>
        </section>
      {/each}
    {/if}
  </div>
  <footer>
    <small>{checked?'Έλεγχος στις '+checked+' · Κύπρος':''}</small>
    <button class="admin-secondary" type="button" disabled={!checked&&!offline} onclick={check}>Επανέλεγχος</button>
  </footer>
</dialog>

<style>
  .health-trigger,.dismiss { display:inline-flex; align-items:center; justify-content:center; min-width:44px; min-height:44px; padding:0; gap:7px; color:var(--admin-muted); border:0; background:transparent; font:550 .8125rem var(--admin-type); }
  .health-trigger:hover,.dismiss:hover { color:var(--admin-gold); background:var(--admin-soft); }
  dialog { width:min(30rem,calc(100vw - 24px)); max-height:calc(100dvh - 24px); margin:auto; padding:0 20px; border:1px solid var(--admin-line); border-radius:var(--admin-radius); background:var(--admin-surface); color:var(--admin-text); }
  dialog::backdrop { background:#000a; }
  header,section,footer { display:flex; align-items:center; justify-content:space-between; gap:12px; padding-block:14px; }
  h2,p { margin:0; }
  section,footer { border-top:1px solid var(--admin-line); flex-wrap:wrap; }
  p,.status { font-size:.875rem; color:var(--admin-warning-ink); }
  p { padding-bottom:18px; }
  .success { color:var(--admin-success-ink); }
  small { display:block; font-size:.8125rem; color:var(--admin-muted); }
  @media(min-width:1200px) { .health-trigger { padding-inline:10px; } }
  @media(max-width:1199px) { .health-trigger span { display:none; } }
</style>
