<script lang="ts" generics="Row">
  import type { Snippet } from 'svelte';
  import { searchKey } from './fixture-month';
  import Icon from './PublicIcon.svelte';

  let { items, label, all, matches, category, optionLabel, children }: {
    items: Row[];
    label: string;
    all: string;
    matches: (item: Row, query: string) => boolean;
    category: (item: Row) => string;
    optionLabel?: (key: string) => string;
    children: Snippet<[Row[]]>;
  } = $props();

  let term = $state('');
  let filter = $state('');
  let input = $state<HTMLInputElement>();
  const options = $derived([...new Set(items.map(category).filter(Boolean))]);
  const query = $derived(searchKey(term));
  const selected = $derived(options.includes(filter) ? filter : '');
  const rows = $derived(items.filter(item =>
    (!selected || category(item) === selected) && (!query || matches(item, query))));

  function clear() {
    term = filter = '';
    input?.focus();
  }
</script>

{#if items.length > 1}
  <div class="tools" data-testid="group-filters">
    <div class="search">
      <Icon name="search" size={18}/>
      <input type="search" bind:this={input} bind:value={term} aria-label={label} placeholder={label} autocomplete="off"/>
      {#if term || selected}
        <button type="button" aria-label="Καθαρισμός" title="Καθαρισμός" onclick={clear}><Icon name="close" size={18}/></button>
      {/if}
    </div>
    {#if options.length > 1}
      <select aria-label={all} value={selected} onchange={event => filter = event.currentTarget.value}>
        <option value="">{all}</option>
        {#each options as key}
          <option value={key}>{optionLabel ? optionLabel(key) : key}</option>
        {/each}
      </select>
    {/if}
    <span role="status">{rows.length} από {items.length}</span>
  </div>
{/if}
{#if rows.length}
  {@render children(rows)}
{:else}
  <p>Δεν βρέθηκαν αποτελέσματα. Δοκίμασε άλλη αναζήτηση ή καθάρισε τα φίλτρα.</p>
{/if}

<style>
  .tools {display:flex;align-items:center;gap:8px 14px;flex-wrap:wrap;margin:0 0 18px;padding-block:12px;border-block:1px solid var(--lf-color-border)}
  .search,select {display:flex;align-items:center;min-height:46px;max-width:100%;padding-inline:12px;border:1px solid var(--lf-color-border);border-radius:var(--club-card-radius);background:var(--lf-color-surface)}
  .search {flex:1 1 270px;gap:10px;color:var(--lf-color-accent);min-width:0}
  select {flex:0 1 220px;color-scheme:dark;cursor:pointer}
  input,select,button {font:inherit;font-size:16px;color:var(--lf-color-text)}
  input {flex:1;min-width:0;width:100%;height:44px;background:transparent;border:0;padding:0;outline:none}
  input:focus-visible,select:focus-visible,button:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:2px}
  span,p,input::placeholder {color:var(--lf-color-muted)}
  span {font-variant-numeric:tabular-nums;white-space:nowrap;margin-inline-start:auto}
  input::-webkit-search-cancel-button {appearance:none}
  button {display:grid;place-items:center;min-height:44px;min-width:44px;margin-right:-10px;padding:4px;border:0;color:var(--lf-color-accent);background:transparent;text-decoration:underline;text-underline-offset:4px;cursor:pointer}
  @media(max-width:600px){
    .search {flex-basis:100%}
    select {flex:1 1 145px;min-width:0}
    .tools {gap:6px 10px}
  }
  @media(scripting:none){.tools {display:none}}
</style>
