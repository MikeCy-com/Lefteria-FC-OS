<script lang="ts">
  import type { PublicArticle } from './types';
  import NewsCards from './NewsCards.svelte';
  import Icon from './PublicIcon.svelte';
  import Unavailable from './Unavailable.svelte';
  let { articles, available }: { articles: PublicArticle[]; available: boolean } = $props();
  let filter = $state<string | null>(null);
  const categories = $derived([...new Set(articles.map(article => article.category).filter(Boolean))]);
  const rows = $derived((filter === null ? articles : articles.filter(article => article.category === filter)).slice(0,3));
</script>
<section class="public-news-section club-home-news" aria-labelledby="club-news-heading" data-testid="public-home-news">
  <div class="public-section-heading">
    <div><p class="public-eyebrow" data-section-eyebrow>ΕΠΙΚΑΙΡΟΤΗΤΑ</p><h2 id="club-news-heading" data-section-title>Νέα <span class="title-accent">&amp; ανακοινώσεις</span></h2></div>
    <a href="/news" data-testid="public-news-all">Όλα τα νέα <Icon name="external" size={17} /></a>
  </div>
  {#if categories.length}
    <div class="public-news-filters" role="group" aria-label="Κατηγορία νέων">
      {#each [{value: null, label: 'Όλα'}, ...categories.map(category => ({value: category, label: category}))] as {value, label}, index (value)}
        <button type="button" aria-pressed={filter === value} onclick={() => { filter = value; }} data-testid={`public-news-filter-${index}`}>{label}</button>
      {/each}
    </div>
  {/if}
  {#if available}<NewsCards articles={rows} quote />{:else}<Unavailable />{/if}
</section>
