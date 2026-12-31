<script lang="ts">
  import {untrack} from 'svelte';
  import {useAdminInbox} from './admin-inbox.svelte.ts';
  import {inboxSummaries,inboxOwner} from './admin-inbox.ts';
  let {onOpen}:{onOpen?:()=>void}=$props();
  const inbox=useAdminInbox();
  const key=$derived(inbox.identity());
  const snapshot=$derived($inbox.key===key?$inbox:null);
  const summaries=$derived(inboxSummaries(snapshot?.groups??[]));
  const count=$derived(summaries.reduce((n,group)=>n+group.count,0));
  const limited=$derived(summaries.some(group=>group.limited));
  const failed=$derived(snapshot?.status==='error'||snapshot?.status==='denied'||summaries.some(group=>group.unavailable||group.partial));
  const partial=$derived(limited||failed);
  let view=$state('all');
  const visible=$derived(summaries.filter(group=>view==='all'||(view==='pending'?
    group.count>0:group.unavailable||group.partial||group.limited||group.unassigned)));
  const label=$derived(count?'Ειδοποιήσεις · '+(partial?'τουλάχιστον ':'')+count+(count===1?' εκκρεμότητα':' εκκρεμότητες'):failed?'Ειδοποιήσεις · μη διαθέσιμα στοιχεία':'Ειδοποιήσεις');
  let popup=$state<HTMLDialogElement>();
  let opened=$state(false);
  const id=$props.id();
  $effect(()=>{
    void key;
    untrack(()=>{popup?.close();opened=false;inbox.sync();});
  });
  function open(){
    if(!popup||popup.open||!key)return;
    view='all';
    onOpen?.();
    popup.showModal();
    opened=true;
    void inbox.load();
  }
</script>
{#if key}
  <button type="button" class="bell" aria-label={label} title={label} aria-haspopup="dialog"
    aria-expanded={opened} onclick={open} data-testid="admin-inbox-bell">
    <svg aria-hidden="true" width="21" height="21" viewBox="0 0 24 24" fill="none" stroke="currentColor"
      stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
      <path d="M5 10a7 7 0 0 1 14 0c0 5 2 6 2 7H3c0-1 2-2 2-7M10 21h4"/>
    </svg>
    {#if count||failed}
      <span aria-hidden="true" data-testid="admin-inbox-badge">{count>99?'99+':count?count+(partial?'+':''):'!'}</span>
    {/if}
  </button>
  <dialog class="inbox-popup" bind:this={popup} aria-labelledby={id+'-title'} data-testid="admin-inbox-popup"
    onclose={()=>opened=false} onclick={event=>{if(event.target===popup)popup?.close();}}>
    <div>
      <header><h2 id={id+'-title'}>Ειδοποιήσεις</h2>
        <button type="button" aria-label="Κλείσιμο ειδοποιήσεων" onclick={()=>popup?.close()}>×</button>
      </header>
      {#if snapshot?.status==='ready'}
        <label>Προβολή ειδοποιήσεων
          <select bind:value={view}>
            <option value="all">Όλες οι πηγές</option>
            <option value="pending">Με εκκρεμότητες</option>
            <option value="check">Χρειάζονται έλεγχο</option>
          </select>
        </label>
        <p role="status">Πηγές · {visible.length} από {summaries.length}</p>
        {#each visible as group (group.id)}
          <a href={group.denied?undefined:group.href} onclick={()=>popup?.close()}>
            <span>{group.source==='contact'?'Ενεργά μηνύματα ιστοσελίδας':'Παραγγελίες POS'}
              {#if group.owner}<small>{inboxOwner(group.owner)}</small>{/if}
              {#if group.partial}<small>Μερικά στοιχεία δεν είναι διαθέσιμα.</small>{/if}
            </span>
            <strong>{group.denied?'Χωρίς πρόσβαση':group.unavailable?'Μη διαθέσιμο':group.unassigned?'Χωρίς σημείο':group.count?group.count+(group.limited||group.partial?'+':''):group.partial?'—':group.limited?'Πρόσφατες μόνο':'0'}</strong>
          </a>
        {:else}<p>Δεν υπάρχουν πηγές σε αυτή την προβολή.</p>{/each}
        {#if failed&&view==='pending'}<p>Ορισμένα στοιχεία λείπουν. Δες τις πηγές που χρειάζονται έλεγχο.</p>{/if}
        {#if limited}<p>Ο έλεγχος καλύπτει έως 50 πρόσφατες εγγραφές ανά οργανισμό ή σημείο POS.</p>{/if}
      {:else if failed}
        <p role="alert">{snapshot?.status==='denied'?'Η πρόσβαση άλλαξε.':'Οι ειδοποιήσεις δεν είναι διαθέσιμες.'}</p>
      {:else}<p role="status">Έλεγχος εκκρεμοτήτων…</p>{/if}
      <button type="button" class="admin-secondary" disabled={snapshot?.status==='loading'} onclick={()=>void inbox.load(true)}>Ανανέωση ειδοποιήσεων</button>
    </div>
  </dialog>
{/if}
<style>
  .bell,.inbox-popup header button { position:relative; flex:none; display:grid; place-items:center; width:44px; height:44px; border:0; border-radius:var(--admin-radius); background:transparent; color:var(--admin-text); cursor:pointer; }
  .bell:hover,.bell[aria-expanded=true],.inbox-popup header button:hover { background:var(--admin-soft); color:var(--admin-accent); }
  .bell span { position:absolute; inset:0 0 auto auto; min-width:18px; padding:2px 4px; background:var(--admin-gold); color:var(--admin-ink); border-radius:12px; font-size:.7rem; font-weight:700; line-height:1.2; }
  .inbox-popup { position:fixed; inset:64px 10px auto auto; width:min(360px,calc(100vw - 20px)); max-width:none; max-height:calc(100dvh - 80px); margin:0; padding:0; border:1px solid var(--admin-line); border-radius:var(--admin-radius); background:var(--admin-surface); color:var(--admin-text); }
  .inbox-popup::backdrop { background:transparent; }
  .inbox-popup>div { padding:8px 16px 16px; }
  .inbox-popup header,.inbox-popup a { display:flex; justify-content:space-between; gap:12px; align-items:center; }
  .inbox-popup h2 { margin:0; font:700 1.25rem/1.2 var(--admin-display); }
  .inbox-popup a { min-height:50px; border-top:1px solid var(--admin-line); padding:10px 0; text-decoration:none; color:inherit; font-size:.9rem; }
  .inbox-popup a:hover,.inbox-popup strong { color:var(--admin-accent); }
  .inbox-popup p,.inbox-popup small { display:block; color:var(--admin-muted); font-size:.82rem; line-height:1.45; }
  .inbox-popup button { margin-top:8px; }
  .inbox-popup label { display:grid;gap:6px;margin-block:8px;font-size:.875rem; }
  .inbox-popup select { width:100%;min-height:44px;background:var(--admin-soft);color:var(--admin-text);border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:8px; }
  .inbox-popup select:focus-visible { outline:2px solid var(--admin-accent);outline-offset:2px; }
  .inbox-popup header button { font-size:1.5rem; margin:0; }
</style>
