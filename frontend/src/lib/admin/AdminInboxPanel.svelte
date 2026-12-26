<script lang="ts">
  import {onMount,untrack} from 'svelte';
  import {useAdminInbox} from './admin-inbox.svelte.ts';
  import {inboxSummaries,inboxOwner,type InboxSummary} from './admin-inbox.ts';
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

{#snippet tile(group:InboxSummary)}
  {@const contact=group.source==='contact'}
  <span class="admin-stat-value">
    <span class="admin-stat-icon">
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
      <strong>{group.limited||group.partial?group.count?group.count+'+':'—':group.count}</strong>
    {/if}
    <svg class="admin-stat-arrow" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor"
      stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
      {#if group.unavailable}
        <path d="M20 5v6h-6M20 11a8 8 0 1 0-1.6 6"/>
      {:else}
        <path d="M5 12h14m-6-6 6 6-6 6"/>
      {/if}
    </svg>
  </span>
  <span class="admin-stat-label">{contact?'Μηνύματα ιστοσελίδας':'Παραγγελίες POS'}</span>
  {#if group.owner}<small class="admin-stat-hint">{inboxOwner(group.owner)}</small>{/if}
  {#if group.unavailable}
    <small class="admin-stat-hint failure">{group.denied?'Χωρίς πρόσβαση':'Μη διαθέσιμο'} · Δοκιμή ξανά</small>
  {:else if group.unassigned}
    <small class="admin-stat-hint">Χωρίς σημείο POS</small>
  {:else if group.limited}
    <small class="admin-stat-hint">{contact?'Στα τελευταία 50 μηνύματα ανά παραλήπτη':'Στις τελευταίες 50 πωλήσεις ανά σημείο'}</small>
  {/if}
  {#if group.partial}<small class="admin-stat-hint failure">Μερικά στοιχεία δεν είναι διαθέσιμα.</small>{/if}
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
        {#each inboxSummaries(snapshot.groups) as group (group.id)}
          {@const testId='admin-inbox-'+group.id}
          {#if group.unavailable}
            <button class="admin-stat-tile quiet" data-testid={testId} type="button" onclick={()=>void inbox.load(true)}>
              {@render tile(group)}
            </button>
          {:else}
            <a class="admin-stat-tile" class:quiet={!group.count} data-testid={testId} href={group.href}>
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
  .inbox h2 { margin:0 0 8px; font:700 var(--club-section-size)/1.2 var(--admin-display); }
  .sources { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:10px; }
  .admin-stat-tile:first-child:nth-last-child(odd) { grid-column:1/-1; }
  .inbox .failure { color:var(--admin-warning-ink); }
  @container(max-width:400px) {
    .sources { gap:8px; }
    .inbox .admin-stat-tile { padding:9px; font-size:.875rem; }
    .inbox .admin-stat-value { gap:7px; }
  }
  @container(max-width:17rem) { .sources { grid-template-columns:1fr; } }
</style>
