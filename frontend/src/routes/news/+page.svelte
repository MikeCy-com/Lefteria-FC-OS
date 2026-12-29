<script lang="ts">
  import NativeRouteSections from '../../lib/public/NativeRouteSections.svelte';
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import NewsCards from '../../lib/public/NewsCards.svelte';
  import PublicImage from '../../lib/public/PublicImage.svelte';
  import PublicIcon from '../../lib/public/PublicIcon.svelte';
  import WebsitePageBlocks from '../../lib/public/WebsitePageBlocks.svelte';
  import type {WebsiteBlock,WebsitePageLayout} from '../../lib/public/website-pages';
  import Unavailable from '../../lib/public/Unavailable.svelte';
  import { articleLink, greekDate, newsLink } from '../../lib/public/content';
  import type { PublicNews, PublicNewsScope, PublicPageData } from '../../lib/public/types';
  let { data }: { data: PublicPageData & { newsScope: PublicNewsScope; news: PublicNews | null; newsAvailable: boolean; page: number; category: string; editorialBlocks:WebsiteBlock[];editorialLayout:WebsitePageLayout|null } } = $props();
  let compact = $state(false);
  const articles = $derived(data.news?.items ?? []);
  // Follow the same public categories as the homepage, in the published order.
  // Older responses only supply the articles on this page.
  const categories = $derived.by(() => {
    const choices = new Map<string, number | null>();
    for (const row of data.news?.categories ?? []) {
      if (!row?.name?.trim() || row.name.length > 200) continue;
      const count = Number(row.count);
      choices.set(row.name, Number.isSafeInteger(count) && count >= 0 ? count : null);
    }
    if (!choices.size) {
      for (const {category} of articles) if (category?.trim() && category.length <= 200) choices.set(category, null);
    }
    if (data.category && !choices.has(data.category)) choices.set(data.category, null);
    return Array.from(choices);
  });
  const featuredArticle = $derived(data.page === 1 && !data.category
    ? articles.find((article) => article.is_featured)
    : undefined);
  const remainingArticles = $derived(featuredArticle
    ? articles.filter((article) => article !== featuredArticle)
    : articles);
</script>
<svelte:head>
  <title>Νέα, αγώνες και ανακοινώσεις | Λευτεριά FC</title>
  <meta name="description" content="Διαβάστε τα τελευταία δημοσιευμένα νέα και τις ανακοινώσεις της πρώτης ομάδας και της Ακαδημίας Λευτεριά FC." />
  <meta property="og:title" content="Νέα, αγώνες και ανακοινώσεις | Λευτεριά FC" />
  <meta property="og:description" content="Διαβάστε τα τελευταία δημοσιευμένα νέα και τις ανακοινώσεις της πρώτης ομάδας και της Ακαδημίας Λευτεριά FC." />
  <meta property="og:type" content="website" />
  <meta property="og:site_name" content="Λευτεριά FC" />
  <meta property="og:locale" content="el_CY" />
  <meta property="og:url" content="https://lefteriafc.cy/news" />
  <meta property="og:image" content="https://lefteriafc.cy/club/logo512.png" />
  <meta name="twitter:card" content="summary" />
  <meta name="twitter:title" content="Νέα, αγώνες και ανακοινώσεις | Λευτεριά FC" />
  <meta name="twitter:description" content="Διαβάστε τα τελευταία δημοσιευμένα νέα και τις ανακοινώσεις της πρώτης ομάδας και της Ακαδημίας Λευτεριά FC." />
  <meta name="twitter:image" content="https://lefteriafc.cy/club/logo512.png" />
</svelte:head>
<PublicShell inlineSections site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups}>
  <section class="public-page-heading news-index-heading">
    <h1>Νέα <span>&amp; ανακοινώσεις</span></h1>
    <div class="news-index-filters">
      <nav class="news-scope" aria-label="Νέα ανά οργανισμό">
        <a href={newsLink(null, data.category)} aria-current={data.newsScope === null ? 'page' : undefined}>Όλα τα νέα</a>
        <a href={newsLink('lefteria_fc', data.category)} aria-current={data.newsScope === 'lefteria_fc' ? 'page' : undefined}>Πρώτη ομάδα</a>
        <a href={newsLink('lefteria_fc_academy', data.category)} aria-current={data.newsScope === 'lefteria_fc_academy' ? 'page' : undefined}>Ακαδημία</a>
      </nav>
      {#if categories.length}
      <nav class="news-categories" aria-label="Κατηγορίες ειδήσεων">
        <a href={newsLink(data.newsScope)} aria-current={!data.category ? 'page' : undefined}>Όλες οι κατηγορίες</a>
        {#each categories as [category, count] (category)}
          <a href={newsLink(data.newsScope, category)} aria-current={data.category === category ? 'page' : undefined}>
            {category}{#if count !== null}<small> ({count})</small>{/if}
          </a>
        {/each}
      </nav>
      {/if}
      {#if data.category || data.newsScope || data.page > 1}
        <a class="news-reset" href={newsLink(null)}><PublicIcon name="close" size={16}/>Καθαρισμός φίλτρων</a>
      {/if}
    </div>
  </section>
  <NativeRouteSections region="canonical-news-sections" owner={data.organization}>
    {#snippet editorial()}
    {#if data.editorialBlocks?.length}<section class="public-section news-cms-region" aria-label="Δημοσιευμένες ενότητες νέων" data-testid="news-cms-region"><WebsitePageBlocks pageLayout={data.editorialLayout} blocks={data.editorialBlocks ?? []} editorial/></section>{/if}
    {/snippet}
  {#if !data.newsAvailable}
    <Unavailable />
  {:else}
    <section class="public-section news-index-content" aria-label="Δημοσιευμένα νέα">
      {#if featuredArticle}
        <article class="news-feature" data-testid="public-news-feature">
          <a href={articleLink(featuredArticle, data.newsScope)} data-testid={`news-${featuredArticle.id}`}>
            {#if featuredArticle.image_url}
              <div class="news-feature-image"><PublicImage src={featuredArticle.image_url} eager /></div>
            {/if}
            <div class="news-feature-copy">
              <p class="news-feature-label">Προτεινόμενο</p>
              <h2>{featuredArticle.title}</h2>
              <div class="news-feature-meta">
                {#if featuredArticle.category}<span>{featuredArticle.category}</span>{/if}
                {#if featuredArticle.created_at}
                  <time datetime={featuredArticle.created_at}>{greekDate(featuredArticle.created_at)}</time>
                {/if}
              </div>
              {#if featuredArticle.excerpt}<p class="news-feature-excerpt">{featuredArticle.excerpt}</p>{/if}
              <span class="news-feature-read">Διάβασε περισσότερα <PublicIcon name="arrow" size={16} /></span>
            </div>
          </a>
        </article>
      {/if}
      {#if remainingArticles.length}
        <div class="edition-bar">
          <div>
            <p data-section-eyebrow>{data.newsScope === 'lefteria_fc_academy' ? 'Ακαδημία' : data.newsScope === 'lefteria_fc' ? 'Πρώτη ομάδα' : 'Από τον σύλλογο'}</p>
            <h2 class="news-list-title" data-section-title>{data.category || 'Τελευταία νέα'}</h2>
          </div>
          <button type="button" aria-pressed={compact} onclick={()=>compact=!compact} data-testid="news-compact">
            <PublicIcon name="menu" size={17}/>Σύνοψη
          </button>
        </div>
        <div class="edition-list" class:compact>
          <NewsCards articles={remainingArticles} newsScope={data.newsScope} />
        </div>
      {:else if !featuredArticle}
        <p class="public-empty" data-testid="public-news-empty">Δεν υπάρχουν δημοσιευμένα νέα.</p>
      {/if}
      {#if data.page > 1 || (data.news && data.page * 12 < Number(data.news.total))}
        <nav class="public-pagination" aria-label="Σελίδες ειδήσεων">
          {#if data.page > 1}<a href={newsLink(data.newsScope, data.category, data.page - 1)}>← Προηγούμενη</a>{/if}
          <span aria-current="page">Σελίδα {data.page}{#if data.news && Number(data.news.total) > 0 && data.page <= Math.ceil(Number(data.news.total) / 12)} από {Math.ceil(Number(data.news.total) / 12)}{/if}</span>
          {#if data.news && data.page * 12 < Number(data.news.total)}<a href={newsLink(data.newsScope, data.category, data.page + 1)}>Επόμενη →</a>{/if}
        </nav>
      {/if}
    </section>
  {/if}
  </NativeRouteSections>
</PublicShell>

<style>
  :global(.public-site[data-experience="club"]) .news-index-heading { padding-block-end: 14px; }
  .news-index-filters { min-width: 0; margin-top: clamp(14px, 2vw, 26px); }
  .news-index-filters nav { display: flex; flex-wrap: wrap; gap: 0 clamp(8px, 1.6vw, 22px); }
  .news-index-filters a {
    display: inline-flex;
    align-items: center;
    min-height: 44px;
    max-width: 100%;
    padding: 8px 6px;
    border-bottom: 2px solid transparent;
    text-decoration: none;
    font-weight: 600;
    overflow-wrap: anywhere;
  }
  .news-index-filters a:hover, .news-index-filters a[aria-current] {
    color: var(--public-gold);
    border-bottom-color: var(--public-gold);
  }
  .news-scope {
    border-bottom: 1px solid var(--lf-color-border, #383838);
    font-size: clamp(0.9rem, 1.4vw, 1.125rem);
  }
  .news-categories { font-size: 0.875rem; }
  .news-index-content { padding-block-start: clamp(24px, 3.5vw, 48px); }
  .news-index-content :global(.public-news-grid) { gap: var(--club-card-gap); }
  .news-feature > a {
    display: grid;
    min-width: 0;
    align-items: stretch;
    border: 1px solid var(--lf-color-border, #383838);
    border-block-start: 3px solid var(--public-gold);
    border-radius: var(--lf-layout-card-radius, 0);
    overflow: hidden;
    background: var(--lf-color-surface, #171717);
    color: var(--lf-color-text, #ffffff);
    text-decoration: none;
  }
  .news-feature > a:hover { border-color: var(--public-gold); }
  .news-feature > a:focus-visible {
    outline: 2px solid var(--public-gold);
    outline-offset: 3px;
  }
  .news-feature-image {
    position: relative;
    min-height: clamp(190px, 29vw, 360px);
    overflow: hidden;
    background: var(--lf-color-bg, #080808);
  }
  .news-feature-image :global(img) {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    object-fit: cover;
  }
  .news-feature-image :global(img[data-fallback="true"]) {
    padding: 20px;
    object-fit: contain;
  }
  .news-feature-copy {
    display: grid;
    align-content: center;
    min-width: 0;
    gap: clamp(10px, 1.6vw, 18px);
    padding: clamp(19px, 4vw, 54px);
    overflow-wrap: anywhere;
  }
  .news-feature-label, .news-feature-read { color: var(--public-gold); font-weight: 700; }
  .news-feature-label { width: fit-content; letter-spacing: .065em; text-transform: uppercase; }
  .public-section .news-feature h2 {
    margin: 0;
    font-size: clamp(1.65rem, 3.25vw, 3rem);
    line-height: 1.07;
  }
  .news-feature-meta {
    display: flex;
    flex-wrap: wrap;
    gap: 4px 14px;
    color: var(--lf-color-muted, #b0b0b0);
    font-size: 0.875rem;
  }
  .news-feature-excerpt { color: var(--lf-color-muted, #b0b0b0); line-height: 1.65; }
  .news-feature-read { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; }
  .news-index-heading h1 span {color:var(--public-gold)}
  .news-index-filters .news-scope {gap:4px;border:0}
  .news-index-filters .news-scope a {
    flex:1 1 auto;justify-content:center;min-height:48px;
    color:var(--lf-color-text);background:var(--lf-color-surface);border:1px solid var(--lf-color-border)
  }
  .news-index-filters .news-scope a[aria-current] {
    background:var(--lf-color-accent);color:var(--lf-color-on-accent);border-color:transparent
  }
  .news-index-filters .news-scope a:hover {border-color:var(--lf-color-accent)}
  .news-index-filters .news-categories {margin-top:8px;gap:4px 12px}
  .news-categories a {gap:4px;min-width:0}
  .news-categories small {font-size:.875rem;font-variant-numeric:tabular-nums;color:var(--lf-color-muted)}
  .news-categories [aria-current] small {color:inherit}
  .news-feature h2 {text-wrap:balance}
  @media(prefers-reduced-motion:no-preference) and (hover:hover) {
    .news-feature-image :global(img:not([data-fallback="true"])) {transition:transform .4s ease}
    .news-feature a:is(:hover,:focus-visible) .news-feature-image :global(img:not([data-fallback="true"])) {transform:scale(1.035)}
  }
  .news-index-filters .news-reset {gap:5px;color:var(--lf-color-muted);font-size:15px}
  .news-feature > a:not(:has(.news-feature-image)) {
    background:linear-gradient(110deg,var(--lf-color-surface) 60%,transparent),
      repeating-linear-gradient(110deg,var(--lf-color-surface) 0 20px,var(--lf-color-bg) 20px 34px)
  }
  .news-feature-copy {overflow-wrap:anywhere;min-width:0}
  .edition-bar {display:flex;align-items:end;flex-wrap:wrap;justify-content:space-between;gap:12px;margin-bottom:16px}
  .news-feature + .edition-bar {margin-top:clamp(28px,4vw,52px)}
  .edition-bar > div {min-width:0;overflow-wrap:anywhere}
  .news-index-content .news-list-title {margin:4px 0 0}
  .edition-bar button {
    display:inline-flex;align-items:center;gap:8px;min-height:44px;padding:8px 14px;
    background:var(--lf-color-surface);border:1px solid var(--lf-color-border);color:var(--lf-color-text);
    cursor:pointer;font-weight:700;font-size:15px
  }
  .edition-bar button:is([aria-pressed=true],:hover) {border-color:var(--lf-color-accent);color:var(--lf-color-accent)}
  .edition-bar button:focus-visible,.news-index-filters a:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  .edition-list.compact :global(.public-news-grid) {grid-template-columns:1fr;gap:0}
  .edition-list.compact :global(.public-news-card) {display:block;border:0;border-bottom:1px solid var(--lf-color-border);border-radius:0}
  .edition-list.compact :global(.public-news-body) {display:grid;align-items:center;gap:8px;padding:16px}
  .edition-list.compact :global(.public-news-body h3) {margin:0}
  .edition-list.compact :global(.public-news-image),
  .edition-list.compact :global(.public-news-body p),
  .edition-list.compact :global(.public-news-read) {display:none}
  @media(min-width:768px) {
    .news-index-filters .news-scope {max-width:570px}
    .edition-list.compact :global(.public-news-body) {grid-template-columns:minmax(210px,25%) 1fr}
  }
  @media (min-width: 768px) {
    .news-feature > a:has(.news-feature-image) { grid-template-columns: minmax(0, 1.13fr) minmax(0, .87fr); }
    .news-feature-image { grid-area: 1 / 1; }
    .news-feature-image + .news-feature-copy { grid-area: 1 / 2; }
    .news-index-content :global(.public-news-grid) { grid-template-columns: repeat(2, minmax(0, 1fr)); }
  }
  @media (min-width: 1120px) {
    .news-index-content :global(.public-news-grid) { grid-template-columns: repeat(3, minmax(0, 1fr)); }
  }
  @media (prefers-reduced-motion: no-preference) {
    .news-feature > a { transition: border-color 160ms ease; }
    .news-feature-image :global(img:not([data-fallback="true"])) { transition: transform 230ms ease; }
    .news-feature > a:is(:hover, :focus-visible) .news-feature-image :global(img:not([data-fallback="true"])) {
      transform: scale(1.025);
    }
  }
</style>
