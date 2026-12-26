<script lang="ts">
  import {onMount,untrack} from 'svelte';
  import {useAdminInbox} from './admin-inbox.svelte.ts';
  import {inboxDate,inboxDestination,inboxOwner,type InboxEntry} from './admin-inbox.ts';
  let {revision=0} : {revision?:number}=$props();
  const inbox=useAdminInbox();
  const key=$derived(inbox.identity());
  const snapshot=$derived($inbox.key===key?$inbox:null);
  let expanded=$state<Record<string,boolean>>({});
  const id=$props.id();
  $effect(()=>{
    const actor=key,force=revision>0;
    expanded={};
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

{#snippet row(entry:InboxEntry)}
  <li>
    {#if entry.message}
      <details>
        <summary><span><strong>{entry.title}</strong><small>{entry.description}</small></span>
          <time datetime={entry.date}>{inboxDate(entry.date)}</time>
        </summary>
        <p>{entry.message.email}</p>
        <p class="message">{entry.message.body}</p>
        <a href={entry.href}>Άνοιγμα στα εισερχόμενα ›</a>
      </details>
    {:else}
      <a class="sale" href={entry.href}>
        <span><strong>{entry.title}</strong><small>{entry.description}</small></span>
        <time datetime={entry.date}>{inboxDate(entry.date)} ›</time>
      </a>
    {/if}
  </li>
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
          {@const contact=group.source==='contact'}
          <section class="source" data-testid={'admin-inbox-'+group.source+'-'+group.owner}>
            <header>
              <h3>{contact?'Μηνύματα ιστοσελίδας':'Παραγγελίες POS'} <small>{inboxOwner(group.owner)}</small></h3>
              {#if !group.unavailable&&group.entries.length}<strong>{group.entries.length}{group.limited?'+':''}</strong>{/if}
            </header>
            {#if group.unavailable}
              <p role="alert">{group.denied?'Δεν έχετε πρόσβαση σε αυτά τα στοιχεία.':'Δεν ήταν δυνατή η επαλήθευση.'}</p>
              <button type="button" class="admin-secondary" onclick={()=>void inbox.load(true)}>Δοκιμή ξανά</button>
            {:else if group.unassigned}
              <p>Δεν έχετε ανατεθειμένο σημείο POS.</p>
            {:else}
              {#if group.entries.length}
                <ul>{#each group.entries.slice(0,3) as entry (entry.id)}{@render row(entry)}{/each}</ul>
                {#if group.entries.length>3}
                  <details class="additional" bind:open={expanded[group.source+group.owner]}>
                    <summary>Προβολή όλων ({group.entries.length})</summary>
                    {#if expanded[group.source+group.owner]}
                      <ul>{#each group.entries.slice(3) as entry (entry.id)}{@render row(entry)}{/each}</ul>
                    {/if}
                  </details>
                {/if}
              {:else}
                <p>{group.limited?'Δεν βρέθηκαν εκκρεμότητες στα πρόσφατα στοιχεία.':contact?'Κανένα ενεργό μήνυμα.':'Καμία εκκρεμής πληρωμή POS.'}</p>
              {/if}
              {#if group.limited}
                <small>{contact?'Έλεγχος των 50 πιο πρόσφατων μηνυμάτων.':'Έλεγχος έως 50 πρόσφατων πωλήσεων ανά σημείο POS.'}</small>
              {/if}
            {/if}
            {#if !group.denied}<a class="open" href={inboxDestination(group)}>{contact?'Όλα τα μηνύματα':'Σημεία πώλησης'} ›</a>{/if}
          </section>
        {/each}
      </div>
    {/if}
  </section>
{/if}

<style>
  .inbox,.sources,.source,.source li,.source details,.source span { min-width:0; overflow-wrap:anywhere; }
  .inbox h2,.inbox h3,.inbox p,.inbox ul { margin:0; }
  .inbox h2 { font:700 1.4rem/1.2 var(--admin-display); margin-bottom:10px; }
  .sources { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,14rem),1fr)); gap:12px 22px; }
  .source { container-type:inline-size; border-top:1px solid var(--admin-line); padding-top:10px; }
  .source header,.sale,li summary { display:flex; align-items:center; justify-content:space-between; gap:8px; }
  .source header { margin-bottom:8px; }
  .source h3 { font:600 1.12rem/1.3 var(--admin-display); }
  .source header strong,.open,.source details a,.additional>summary { color:var(--admin-accent); }
  .source ul { list-style:none; padding:0; }
  .source li { border-top:1px solid var(--admin-line); }
  .source small,.source time,.source p { color:var(--admin-muted); font-size:.82rem; font-weight:400; line-height:1.45; }
  .source small { display:block; font-size:.82rem; }
  .source time { flex:none; font-size:.78rem; }
  .sale,.source summary,.source details a,.open { min-height:44px; cursor:pointer; padding:6px 0; font-size:.87rem; }
  .sale,li summary { color:var(--admin-text); text-decoration:none; }
  .sale:hover strong,li summary:hover strong { color:var(--admin-accent); }
  li summary::after { content:'+'; color:var(--admin-accent); }
  li summary time { margin-inline-start:auto; }
  li details[open] summary::after { content:'−'; }
  .source details a,.open { display:inline-flex; align-items:center; }
  .message { white-space:pre-wrap; padding-top:8px; }
  .source summary:focus-visible { outline:2px solid var(--admin-accent); outline-offset:2px; }
  @container(max-width:330px){ .sale,li summary { flex-wrap:wrap; gap:3px 8px; } li summary time { margin-inline-start:0; } }
</style>
