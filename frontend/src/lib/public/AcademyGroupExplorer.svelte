<script lang="ts" generics="Row">
  const searchId = $props.id();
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
    <div class="search-field">
      <label for={searchId}>{label}</label>
    <div class="search">
      <Icon name="search" size={18}/>
      <input id={searchId} type="search" bind:this={input} bind:value={term} aria-label={label} autocomplete="off"/>
      {#if term || selected}
        <button type="button" aria-label="Καθαρισμός" title="Καθαρισμός" onclick={clear}><Icon name="close" size={18}/></button>
      {/if}
    </div>
    </div>
    {#if options.length > 1}
      <label class="facet">{all}
      <select aria-label={all} value={selected} onchange={event => filter = event.currentTarget.value}>
        <option value="">{all}</option>
        {#each options as key}
          <option value={key}>{optionLabel ? optionLabel(key) : key}</option>
        {/each}
      </select>
      </label>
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
  .tools {display:flex;align-items:end;gap:12px;flex-wrap:wrap;margin:0 0 12px;padding-block:8px;border-block:1px solid var(--lf-color-border)}
  .search,select {display:flex;align-items:center;min-height:44px;max-width:100%;padding-inline:10px;border:1px solid var(--lf-color-border);border-radius:var(--club-card-radius);background:var(--lf-color-surface)}
  .search-field,.facet {display:grid;gap:6px;min-width:0;flex:1 1 270px;font-weight:650}
  .facet {flex:0 1 220px}
  .search {gap:10px;color:var(--lf-color-accent);min-width:0}
  select {width:100%;min-width:0;color-scheme:dark;cursor:pointer}
  input,select,button {font:inherit;font-size:16px;color:var(--lf-color-text)}
  input {flex:1;min-width:0;width:100%;height:44px;background:transparent;border:0;padding:0;outline:none}
  input:focus-visible,select:focus-visible,button:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:2px}
  span,p,input::placeholder {color:var(--lf-color-muted)}
  span {display:flex;align-items:center;min-height:44px;font-variant-numeric:tabular-nums;white-space:nowrap;margin-inline-start:auto}
  input::-webkit-search-cancel-button {appearance:none}
  button {display:grid;place-items:center;min-height:44px;min-width:44px;margin-right:-10px;padding:4px;border:0;color:var(--lf-color-accent);background:transparent;text-decoration:underline;text-underline-offset:4px;cursor:pointer}
  @media(max-width:600px){
    .search-field {flex-basis:100%}
    .facet {flex:1 1 145px;min-width:0}
    .tools {gap:6px 10px}
  }
  @media(scripting:none){.tools {display:none}}
</style>
