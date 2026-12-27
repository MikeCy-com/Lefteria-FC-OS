<script lang="ts">
  import type { PublicArticle } from './types';
  import NewsCards from './NewsCards.svelte';
  import Icon from './PublicIcon.svelte';
  import Unavailable from './Unavailable.svelte';
  let { articles, available, counts, total }: {
    articles: PublicArticle[]; available: boolean; total: number;
    counts?: {name:string; count:string|number}[] | null
  } = $props();
  let filter = $state<string | null>(null);
  const categories = $derived(counts?.map(row => row.name) ?? [...new Set(articles.map(article => article.category).filter(Boolean))]);
  let page = $state(0);
  let retry = $state(0);
  let result = $state<{items:PublicArticle[];total:number}|null>(null);
  let failed = $state(false);
  const pageSize = 3;
  const initial = $derived(page === 0 && filter === null);
  const rows = $derived(initial ? articles : result?.items ?? []);
  const size = $derived(initial ? total : result?.total ?? 0);
  const start = $derived(page * pageSize);
  $effect(() => {
    void retry;
    void articles; // Re-read the selected page when the public snapshot changes.
    failed = false;
    result = null;
    if (initial || !available) return;
    const controller = new AbortController();
    const category = filter;
    const params = new URLSearchParams({ offset:String(start), limit:String(pageSize), summaries:'true' });
    if (category) params.set('category',category);
    const timer = window.setTimeout(() => controller.abort('timeout'), 8000);
    void fetch('/api/public/news?' + params, { credentials:'omit', cache:'no-store', redirect:'error', signal:controller.signal })
      .then(async response => {
        if (!response.ok) throw new Error();
        const value = await response.json();
        if (controller.signal.aborted) return;
        if (!Array.isArray(value.items) || value.items.length > pageSize || Number(value.offset)!==start ||
            !Number.isSafeInteger(Number(value.total)) || Number(value.total)<0 ||
            !value.items.every((article:PublicArticle) => article && typeof article.id==='string' &&
              ['lefteria_fc','lefteria_fc_academy'].includes(article.organization_id) && (!category || article.category === category)))
          throw new Error();
        if (start && start >= Number(value.total)) { page = 0; return; }
        result = { items:value.items, total:Number(value.total) };
      }).catch(() => {
        if (!controller.signal.aborted || controller.signal.reason === 'timeout') failed = true;
      }).finally(() => window.clearTimeout(timer));
    return () => { window.clearTimeout(timer); controller.abort(); };
  });
</script>
<section class="public-news-section club-home-news" aria-labelledby="club-news-heading" data-testid="public-home-news">
  <div class="public-section-heading">
    <div><p class="public-eyebrow" data-section-eyebrow>ΕΠΙΚΑΙΡΟΤΗΤΑ</p><h2 id="club-news-heading" data-section-title>Νέα <span class="title-accent">&amp; ανακοινώσεις</span></h2></div>
    <a href="/news" data-testid="public-news-all">Όλα τα νέα <Icon name="external" size={17} /></a>
  </div>
  <div class="story-tools">
    {#if available && categories.length}
      <div class="public-news-filters" role="group" aria-label="Κατηγορία νέων">
        {#each [{value: null, label: 'Όλα'}, ...categories.map(category => ({value: category, label: category}))] as {value, label}, index (value)}
          <button type="button" aria-pressed={filter === value} onclick={() => { filter = value; page = 0; }} data-testid={`public-news-filter-${index}`}>{label}</button>
        {/each}
      </div>
    {/if}
    {#if available && size > pageSize}
      <div class="story-pager" role="group" aria-label="Περιήγηση στα πρόσφατα νέα">
        <button type="button" aria-label="Προηγούμενα άρθρα" disabled={page === 0} onclick={() => page--}><Icon name="back" size={18}/></button>
        <span role="status" aria-atomic="true">{start + 1}–{start + rows.length} από {size}</span>
        <button type="button" aria-label="Επόμενα άρθρα" disabled={start + pageSize >= size || start + pageSize > 20000} onclick={() => page++}><Icon name="arrow" size={18}/></button>
      </div>
    {/if}
  </div>
  {#if !available}<Unavailable />
  {:else if failed}
    <p role="status">Δεν ήταν δυνατή η φόρτωση των νέων. <button type="button" onclick={() => retry++}>Δοκιμή ξανά</button></p>
  {:else if !initial && result === null}
    <p role="status">Φόρτωση νέων…</p>
  {:else}
    <NewsCards articles={rows} quote />
  {/if}
</section>

<style>
  .story-tools, .story-pager {display:flex;align-items:center;gap:12px}
  .story-tools {flex-wrap:wrap;justify-content:space-between}
  .story-tools:not(:empty) {margin-block-end:20px}
  .story-tools .public-news-filters {display:flex;min-width:0;flex-wrap:wrap;margin:0;padding:0}
  .story-tools .public-news-filters button {min-height:44px;white-space:normal;overflow-wrap:anywhere;max-width:100%}
  .story-pager {margin-inline-start:auto;font-weight:700;font-variant-numeric:tabular-nums}
  .story-pager button {
    display:grid;place-items:center;min-height:44px;min-width:44px;cursor:pointer;
    color:var(--lf-color-text);background:var(--lf-color-surface);border:1px solid var(--lf-color-border)
  }
  .story-pager button:disabled {opacity:.46;cursor:default}
  .story-pager button:enabled:hover {color:var(--lf-color-on-accent);background:var(--lf-color-accent)}
  .story-tools button:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  @media(max-width:600px) {
    .story-pager {width:100%;justify-content:space-between}
  }
</style>
