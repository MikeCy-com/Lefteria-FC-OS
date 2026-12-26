<script lang="ts">
  import type { PublicArticle } from './types';
  import NewsCards from './NewsCards.svelte';
  import Icon from './PublicIcon.svelte';
  import Unavailable from './Unavailable.svelte';
  let { articles, available }: { articles: PublicArticle[]; available: boolean } = $props();
  let filter = $state<string | null>(null);
  const categories = $derived([...new Set(articles.map(article => article.category).filter(Boolean))]);
  let page = $state(0);
  const pageSize = 3;
  const stories = $derived(filter === null ? articles : articles.filter(article => article.category === filter));
  const last = $derived(Math.max(0, Math.ceil(stories.length / pageSize) - 1));
  const current = $derived(Math.min(page, last));
  const start = $derived(current * pageSize);
  const rows = $derived(stories.slice(start, start + pageSize));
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
    {#if available && last > 0}
      <div class="story-pager" role="group" aria-label="Περιήγηση στα πρόσφατα νέα">
        <button type="button" aria-label="Προηγούμενα άρθρα" disabled={current === 0} onclick={() => page = current - 1}><Icon name="back" size={18}/></button>
        <span role="status" aria-atomic="true">{start + 1}–{start + rows.length} από {stories.length}</span>
        <button type="button" aria-label="Επόμενα άρθρα" disabled={current === last} onclick={() => page = current + 1}><Icon name="arrow" size={18}/></button>
      </div>
    {/if}
  </div>
  {#if available}<NewsCards articles={rows} quote />{:else}<Unavailable />{/if}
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
