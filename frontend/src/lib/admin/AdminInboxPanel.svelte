<script lang="ts">
  import {onMount,untrack} from 'svelte';
  import {useAdminInbox} from './admin-inbox.svelte.ts';
  import {inboxDestination,inboxOwner,type InboxGroup} from './admin-inbox.ts';
  let {revision=0} : {revision?:number}=$props();
  const inbox=useAdminInbox();
  const key=$derived(inbox.identity());
  const snapshot=$derived($inbox.key===key?$inbox:null);
  const id=$props.id();
  $effect(()=>{
    const actor=key,force=revision>0;
    if(actor)untrack(()=>{void inbox.load(force);});
  });
  onMount(()=>{
    // Focus and visibility can both fire on return. The shared store coalesces
    // in-flight reads and reuses a verified snapshot for up to 30 seconds.
    const refresh=()=>{if(key&&!document.hidden)void inbox.load();};
    window.addEventListener('focus',refresh);
    document.addEventListener('visibilitychange',refresh);
    return ()=>{
      window.removeEventListener('focus',refresh);
      document.removeEventListener('visibilitychange',refresh);
    };
  });
</script>

{#snippet tile(group:InboxGroup)}
  {@const contact=group.source==='contact'}
  <span class="metric">
    <span class="icon">
      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor"
        stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
        {#if contact}
          <rect x="3" y="5" width="18" height="14" rx="2"/><path d="m4 7 8 6 8-6"/>
        {:else}
          <path d="M5 8h14l1.5 13h-17L5 8ZM9 10V6a3 3 0 0 1 6 0v4"/>
        {/if}
      </svg>
    </span>
    {#if !group.unavailable&&!group.unassigned}
      <strong>{group.entries.length}{group.limited&&group.entries.length?'+':''}</strong>
    {/if}
    <svg class="arrow" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor"
      stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
      {#if group.unavailable}
        <path d="M20 5v6h-6M20 11a8 8 0 1 0-1.6 6"/>
      {:else}
        <path d="M5 12h14m-6-6 6 6-6 6"/>
      {/if}
    </svg>
  </span>
  <span class="label">{contact?'Μηνύματα ιστοσελίδας':'Παραγγελίες POS'}</span>
  <small>{inboxOwner(group.owner)}</small>
  {#if group.unavailable}
    <small class="failure">{group.denied?'Χωρίς πρόσβαση':'Μη διαθέσιμο'} · Δοκιμή ξανά</small>
  {:else if group.unassigned}
    <small>Χωρίς σημείο POS</small>
  {:else if group.limited}
    <small>{contact?'Στα τελευταία 50 μηνύματα':'Στις τελευταίες 50 πωλήσεις ανά σημείο'}</small>
  {/if}
{/snippet}

{#if key}
  <section class="inbox" aria-labelledby={id+'-heading'} data-testid="admin-inbox-panel">
    <h2 id={id+'-heading'}>Εκκρεμότητες</h2>
    {#if !snapshot||snapshot.status==='loading'||snapshot.status==='idle'}
      <p role="status">Έλεγχος εκκρεμοτήτων…</p>
    {:else if snapshot.status==='denied'||snapshot.status==='error'}
      <p role="alert">{snapshot.status==='denied'?'Η πρόσβαση στις εκκρεμότητες άλλαξε.':'Οι εκκρεμότητες δεν είναι διαθέσιμες.'}</p>
      <button type="button" class="admin-secondary" onclick={()=>void inbox.load(true)}>Δοκιμή ξανά</button>
    {:else}
      <div class="sources">
        {#each snapshot.groups as group (group.source+group.owner)}
          {@const testId='admin-inbox-'+group.source+'-'+group.owner}
          {#if group.unavailable}
            <button class="tile" data-testid={testId} type="button" onclick={()=>void inbox.load(true)}>
              {@render tile(group)}
            </button>
          {:else}
            <a class="tile" class:pending={group.entries.length>0} data-testid={testId}
              href={group.entries[0]?.href??inboxDestination(group)}>
              {@render tile(group)}
            </a>
          {/if}
        {/each}
      </div>
    {/if}
  </section>
{/if}

<style>
  .inbox { container-type:inline-size; min-width:0; }
  .inbox h2 { margin:0 0 10px; font:700 1.4rem/1.2 var(--admin-display); }
  .sources { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:10px; }
  .inbox .tile {
    display:flex; flex-direction:column; gap:2px; min-width:0; padding:14px;
    background:var(--admin-surface); border:1px solid var(--admin-line); border-radius:var(--admin-radius);
    text-align:start; text-decoration:none; overflow-wrap:anywhere; cursor:pointer;
    color:var(--admin-text); font:600 1rem/1.3 var(--admin-type);
  }
  .tile:only-child { grid-column:1/-1; }
  .metric { display:flex; gap:10px; align-items:center; margin-bottom:6px; color:var(--admin-muted); }
  .metric strong { font:700 1.55rem/1 var(--admin-display); font-variant-numeric:tabular-nums; }
  .icon { display:grid; place-items:center; width:32px; height:32px; border-radius:var(--admin-radius); background:var(--admin-soft); }
  .arrow { flex:none; margin-inline-start:auto; }
  .pending .icon { background:var(--admin-tint); }
  .pending .icon,.pending strong { color:var(--admin-gold); }
  .tile small { color:var(--admin-muted); font:400 .875rem/1.35 var(--admin-type); }
  .tile .failure { color:var(--admin-warning-ink); }
  .inbox .tile:is(:hover,:focus-visible) { border-color:var(--admin-accent-border); background:var(--admin-soft); }
  .tile:is(:hover,:focus-visible) .arrow { color:var(--admin-gold); }
  .tile:focus-visible { outline:2px solid var(--admin-accent); outline-offset:2px; }
  @container(max-width:400px) {
    .sources { gap:8px; }
    .inbox .tile { padding:10px; font-size:.9375rem; }
    .metric { gap:7px; }
  }
  @container(max-width:17rem) { .sources { grid-template-columns:1fr; } }
</style>
