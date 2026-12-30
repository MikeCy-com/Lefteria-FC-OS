<script lang="ts">
  import ChoiceSearch from '../../ui/ChoiceSearch.svelte';
  import type { Snippet } from 'svelte';
  import { merchandiseFilter, ticketFilter, type ShopProduct, type ShopTab, type ShopTicket } from '../../public/shop';
  import MobileIcon from './MobileIcon.svelte';

  let { catalog, children }: {
    catalog: { tab: ShopTab; products: ShopProduct[]; tickets: ShopTicket[] };
    children: Snippet<[ShopProduct[], ShopTicket[], string]>;
  } = $props();

  let query = $state(''), category = $state(''), size = $state(''), team = $state(''), sort = $state('');
  let available = $state(false);
  const products = $derived(merchandiseFilter(catalog.products, new URLSearchParams({
    q:query, category, size, team, sort, stock:available ? 'available' : ''
  })));
  const tickets = $derived(ticketFilter(catalog.tickets, new URLSearchParams({
    team, type:category, availability:available ? 'available' : ''
  })));
  const merch = $derived(catalog.tab === 'merchandise');
  const current = $derived(merch ? products : tickets);
  const categories = $derived(merch ? products.categories : tickets.types);
  const total = $derived(merch ? catalog.products.length : catalog.tickets.length);
  const active = $derived(Boolean(query.trim() || category || team || size || sort || available));
  const ownerName = (value:string) => value === 'lefteria_fc_academy' ? 'Ακαδημία' : 'Πρώτη ομάδα';
  const typeName = (value:string) => value === 'match' ? 'Εισιτήριο αγώνα' : value === 'seasonal' ? 'Εισιτήριο διαρκείας' : value;
  $effect(() => {
    if (category && !categories.includes(category)) category = '';
    if (team && !current.teams.includes(team)) team = '';
    if (size && !products.sizes.includes(size)) size = '';
  });
  function reset() {
    query = category = team = size = sort = '';
    available = false;
  }
</script>

{#if total > 1 || active}
  <details class="shop-finder">
    <summary>
      <MobileIcon name="search" size={18}/>{merch ? 'Αναζήτηση προϊόντων' : 'Φίλτρα εισιτηρίων'}
      <span>{current.items.length} / {total}</span><MobileIcon name="chevron" size={18}/>
    </summary>
    <div class="fields">
      {#if merch}
        <label class="product-search">Αναζήτηση
          <input type="search" placeholder="Όνομα ή κατηγορία" autocomplete="off" maxlength="80" bind:value={query}/>
        </label>
      {/if}
      {#if current.teams.length > 1 || team}
        <ChoiceSearch title="Ομάδα">
          <label>Ομάδα<select bind:value={team}>
            <option value="">Όλες</option>
            {#each current.teams as value (value)}<option {value}>{ownerName(value)}</option>{/each}
          </select></label>
        </ChoiceSearch>
      {/if}
      {#if categories.length > 1 || category}
        <ChoiceSearch title="Κατηγορία">
          <label>{merch ? 'Κατηγορία' : 'Είδος εισιτηρίου'}
            <select bind:value={category}>
              <option value="">Όλα</option>
              {#each categories as value (value)}<option {value}>{merch ? value : typeName(value)}</option>{/each}
            </select>
          </label>
        </ChoiceSearch>
      {/if}
      {#if merch && products.sizes.length}
        <ChoiceSearch title="Μέγεθος">
          <label>Μέγεθος<select bind:value={size}>
            <option value="">Όλα</option>
            {#each products.sizes as value (value)}<option {value}>{value}</option>{/each}
          </select></label>
        </ChoiceSearch>
      {/if}
      {#if merch}
        <label>Σειρά<select bind:value={sort}>
          <option value="">Προεπιλογή</option>
          <option value="low">Χαμηλότερη τιμή</option>
          <option value="high">Υψηλότερη τιμή</option>
        </select></label>
      {/if}
      <label class="availability"><input type="checkbox" bind:checked={available}/>Μόνο διαθέσιμα</label>
    </div>
  </details>
  {#if active}
    <div class="results">
      <span role="status">{current.items.length ? current.items.length + ' από ' + total : 'Δεν βρέθηκαν αποτελέσματα.'}</span>
      <button type="button" onclick={reset}><MobileIcon name="close" size={17}/>Καθαρισμός</button>
    </div>
  {/if}
{/if}
{#if current.items.length || !total}{@render children(products.items, tickets.items, products.size)}{/if}

<style>
  .shop-finder {border-block:1px solid var(--lf-line);min-width:0;}
  summary,.results,button,.availability {display:flex;align-items:center;gap:8px;min-height:44px;}
  summary {list-style:none;padding:8px 0;cursor:pointer;font:700 1.125rem/1.2 var(--lf-heading);}
  summary::-webkit-details-marker {display:none;}
  summary span {margin-inline-start:auto;white-space:nowrap;color:var(--lf-accent);font-variant-numeric:tabular-nums;}
  details[open] summary :global(svg:last-child) {transform:rotate(90deg);}
  .fields {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,140px),1fr));gap:12px;padding-block:12px;}
  .fields label:not(.availability) {display:grid;gap:4px;min-width:0;}
  label {font-size:.875rem;}
  .availability {align-self:end;cursor:pointer;}
  .availability input {width:20px;height:20px;flex:none;accent-color:var(--lf-accent);}
  select,input[type=search] {
    min-height:44px;min-width:0;width:100%;padding:8px;background:var(--lf-surface);color:var(--lf-text);
    border:1px solid var(--lf-line);border-radius:var(--lf-radius);font-size:1rem;
  }
  .results {flex-wrap:wrap;justify-content:space-between;font-size:.9375rem;color:var(--lf-muted);}
  button {padding:8px 4px;cursor:pointer;color:var(--lf-accent);background:none;border:0;font:inherit;font-weight:700;}
  :is(input,button,summary,select):focus-visible {outline:2px solid var(--lf-accent);outline-offset:2px;}
  @media(max-width:767px) {.product-search {grid-column:1/-1;}}
</style>
