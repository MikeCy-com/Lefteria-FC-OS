<script lang="ts">
  import { type Snippet } from 'svelte';
  import type { CatalogCard, CatalogData } from '../server/public-catalog';
  import { catalogIndex } from './catalog-filter';
  import Icon from './PublicIcon.svelte';

  let { data, children, reset }: {
    data: CatalogData;
    children: Snippet<[CatalogCard[]]>;
    reset?: Snippet;
  } = $props();

  const labels = {
    events: ['Τίτλος ή τοποθεσία', 'Όλοι οι μήνες', 'εκδήλωση', 'εκδηλώσεις'],
    partners: ['Συνεργάτης ή όνομα', 'Όλες οι ειδικότητες', 'συνεργάτης', 'συνεργάτες'],
    sponsors: ['Αναζήτηση χορηγού', 'Όλες οι κατηγορίες', 'χορηγός', 'χορηγοί'],
    seasons: ['Αναζήτηση σεζόν ή ομάδας', '', 'σεζόν', 'σεζόν']
  };
  let input = $state<HTMLInputElement>();
  let query = $state('');
  let category = $state('');
  const copy = $derived(labels[data.kind]);
  const index = $derived(catalogIndex(data.kind, data.cards));
  const active = $derived(Boolean(query.trim() || category));
  // Keep the search on a fresh projection of the same list. A withdrawn
  // category must never leave the visitor stuck behind an invisible filter.
  $effect(() => {
    if (category && !index.options.some(([value]) => value === category)) category = '';
  });
  const cards = $derived(active ? index.filter(query, category) : data.cards);

  function clearSearch() {
    query = '';
    category = '';
    input?.focus();
  }
</script>

<div class="catalog-finder" data-testid="catalog-finder">
  {#if data.cards.length > 1 || active}
    <div class="tools" role="search" aria-label="Αναζήτηση στη λίστα">
      <label>{copy[0]}
        <span class="entry"><Icon name="search" size={19}/>
        <input bind:this={input} type="search" bind:value={query} aria-label={copy[0]}
          maxlength="120" onkeydown={e => { if (e.key === 'Escape' && active) { e.preventDefault(); clearSearch(); } }}/></span>
      </label>
      {#if index.options.length > 1 || category}
        <label class="category">{data.kind==='events'?'Μήνας':data.kind==='partners'?'Ειδικότητα':'Κατηγορία'}
        <select bind:value={category} aria-label={copy[1]}>
          <option value="">{copy[1]}</option>
          {#each index.options as [value, title] (value)}
            <option {value}>{title}</option>
          {/each}
        </select>
        </label>
      {/if}
    </div>
  {/if}
  <div class="summary">
    <span role="status" aria-atomic="true">
      <b>{cards.length}</b>{active ? ' από ' + data.cards.length : ''} {copy[!active && cards.length === 1 ? 2 : 3]}
    </span>
    {#if active}
      <button onclick={clearSearch} type="button" data-testid="clear-search"><Icon name="close" size={16}/>Καθαρισμός αναζήτησης</button>
    {:else}
      {@render reset?.()}
    {/if}
  </div>
  {#if active && data.cards.length && !cards.length}
    <div class="no-match">
      <Icon name="search" size={28}/>
      <h2>Δεν βρέθηκαν αποτελέσματα</h2>
      <p>Δοκίμασε άλλη λέξη ή καθάρισε την αναζήτηση για να δεις όλη τη λίστα.</p>
    </div>
  {/if}
</div>
{#if cards.length || !data.cards.length}
  {@render children(cards)}
{/if}

<style>
  .catalog-finder {max-width:var(--club-page-width);margin:16px auto;color:var(--lf-color-text)}
  .tools,.summary,.entry,button {display:flex;align-items:center;gap:10px}
  .tools {flex-wrap:wrap;align-items:end;gap:12px}
  .entry,select {min-width:0;border:1px solid var(--lf-color-border);background:var(--lf-color-surface);padding-inline:10px}
  label {display:grid;gap:6px;min-width:0;flex:1 1 270px;font-weight:650}
  .entry {color:var(--lf-color-accent)}
  .category {flex-grow:0}
  input,select,button {font:inherit;font-size:16px;color:var(--lf-color-text);min-height:44px}
  label input {min-width:0;flex:1;border:0;background:transparent;padding:0;outline:none}
  .entry:focus-within {border-color:var(--lf-color-accent)}
  label input:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:-2px}
  input::placeholder {color:var(--lf-color-muted);opacity:1}
  select {width:100%;cursor:pointer;color-scheme:dark}
  .summary {justify-content:space-between;flex-wrap:wrap;gap:0 12px;min-height:44px;color:var(--lf-color-muted)}
  .summary b,.no-match :global(svg) {color:var(--lf-color-accent)}
  button {padding:0;color:var(--lf-color-accent);background:none;border:none;cursor:pointer;font-weight:650}
  button:hover {text-decoration:underline}
  :is(button,select):focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:2px}
  .no-match {text-align:center;padding:32px 16px;border:1px dashed var(--lf-color-border)}
  .no-match :global(svg) {margin-inline:auto}
  .no-match h2 {margin:10px auto;font:700 24px/1.2 var(--club-display)}
  .no-match p {margin:0 auto;max-width:48ch;color:var(--lf-color-muted)}
  @media(scripting:none) { .tools {display:none} }
  @media(max-width:680px) {
    .tools {gap:8px}
    label {flex-basis:100%}
    button,.summary {font-size:14px}
  }
</style>
