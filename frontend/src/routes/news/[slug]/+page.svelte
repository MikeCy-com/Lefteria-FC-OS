<script lang="ts">
  import { page } from '$app/state';
  import { isIndexablePublicOrigin } from '../../../lib/public/seo';
  import PublicNewsStructuredData from '../../../lib/public/PublicNewsStructuredData.svelte';
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import PublicImage from '../../../lib/public/PublicImage.svelte';
  import PublicDetailActions from '../../../lib/public/PublicDetailActions.svelte';
  import MarkdownContent from '../../../lib/public/MarkdownContent.svelte';
  import Unavailable from '../../../lib/public/Unavailable.svelte';
  import { articleLink, greekDate, newsLink } from '../../../lib/public/content';
  import { publicCanonicalHref, publicSocialImage } from '../../../lib/public/public-urls';
  import type { PublicArticle, PublicNewsScope, PublicPageData } from '../../../lib/public/types';
  let { data }: { data: PublicPageData & { newsScope: PublicNewsScope; article: PublicArticle | null; articleAvailable: boolean } } = $props();
  const canonicalPath = $derived(data.articleAvailable && data.article ? articleLink(data.article, data.newsScope) : undefined);
  // Only an available, published article may supply crawler/social metadata.
  const title = $derived(canonicalPath && data.article ? data.article.title : 'Νέα');
  const description = $derived(canonicalPath && data.article ? data.article.excerpt || 'Νέα της Λευτεριάς FC.' : 'Νέα της Λευτεριάς FC.');
  const socialImage = $derived(canonicalPath && data.article ? publicSocialImage(data.article.image_url) : null);
</script>
<svelte:head>
  <title>{title} | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content={description} />
  {#if canonicalPath}
    <meta property="og:type" content="article" />
    <meta property="og:title" content={title} />
    <meta property="og:description" content={description} />
    <meta property="og:url" content={publicCanonicalHref(canonicalPath)} />
    <meta name="twitter:card" content={socialImage ? 'summary_large_image' : 'summary'} />
    <meta name="twitter:title" content={title} />
    <meta name="twitter:description" content={description} />
    {#if socialImage}
      <meta property="og:image" content={socialImage} />
      <meta name="twitter:image" content={socialImage} />
    {/if}
  {:else}
    <meta name="robots" content="noindex,follow" />
  {/if}
</svelte:head>
<PublicNewsStructuredData article={data.articleAvailable ? data.article : null} scope={data.newsScope}
  indexable={isIndexablePublicOrigin(page.url)} />
<PublicShell site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups} {canonicalPath}>
  {#if data.articleAvailable && data.article}
    <article class="public-article club-editorial-story">
      <span class="reading-progress" aria-hidden="true"></span>
      <header class="editorial-story-heading">
        <a class="public-back" href={newsLink(data.newsScope)}>← Πίσω στα νέα</a>
        <div class="story-meta">
          {#if data.article.category}
            <a class="story-category" href={newsLink(data.newsScope,data.article.category)}>{data.article.category}</a>
          {/if}
          {#if data.article.created_at}<time datetime={data.article.created_at}>{greekDate(data.article.created_at)}</time>{/if}
        </div>
        <h1>{data.article.title}</h1>
        {#if data.article.excerpt}<p class="story-deck">{data.article.excerpt}</p>{/if}
      </header>
      {#if data.article.image_url}<PublicImage class="article-cover" src={data.article.image_url} alt="" eager />{/if}
      <div class="article-body"><MarkdownContent content={data.article.content} /></div>
      <PublicDetailActions back={newsLink(data.newsScope)} label="Όλα τα νέα" canonical={canonicalPath} />
    </article>
  {:else}
    <Unavailable />
  {/if}
</PublicShell>

<style>
  .club-editorial-story {
    max-width:min(var(--club-page-width),1120px);
    padding-inline:var(--club-page-padding);
    margin-inline:auto;
  }
  /* A progress line bound to this story alone. No scroll listeners and no
     motion for readers who opt out or browsers without view timelines. */
  .reading-progress { display:none; }
  @supports (animation-timeline: view()) and (animation-range: contain) {
    @media(prefers-reduced-motion:no-preference) {
      .club-editorial-story { view-timeline-name:--story; view-timeline-inset:var(--public-header) 0; }
      .reading-progress {
        display:block;position:fixed;inset:var(--public-header) 0 auto var(--public-rail);z-index:5;
        height:3px;pointer-events:none;background:var(--lf-color-accent);transform-origin:left;
        animation:read-story linear both;animation-timeline:--story;animation-range:contain;
      }
    }
  }
  @keyframes read-story { from {transform:scaleX(0)} to {transform:scaleX(1)} }
  .editorial-story-heading {
    padding-block:clamp(28px,6vw,78px) clamp(20px,4vw,48px);
    max-width:780px;
    margin-inline:auto;
  }
  .editorial-story-heading .public-back {
    display:inline-flex;align-items:center;margin-bottom:16px;min-height:44px;
  }
  .story-category {
    display:inline-flex;align-items:center;min-height:44px;
    color:var(--lf-color-accent);font-weight:700;overflow-wrap:anywhere;text-underline-offset:5px;
  }
  .story-meta {display:flex;align-items:center;gap:14px;flex-wrap:wrap;margin-bottom:8px;color:var(--lf-color-muted)}
  .editorial-story-heading h1 {
    font:800 clamp(38px,6vw,76px)/1 var(--club-display);
    letter-spacing:-.02em;
    text-wrap:balance;
  }
  .story-deck {
    margin-top:24px;max-width:65ch;color:var(--lf-color-muted);border-inline-start:3px solid var(--lf-color-accent);
    padding-inline-start:16px;font-size:clamp(1.0625rem,1.45vw,1.375rem);line-height:1.55;text-wrap:pretty;overflow-wrap:anywhere;
  }
  .club-editorial-story :global(.article-cover) {border-radius:var(--club-card-radius)}
  .club-editorial-story .article-body {
    max-width:780px;margin-inline:auto;padding:clamp(20px,3vw,34px) 0;
    border-top:1px solid var(--lf-color-border);font-size:clamp(17px,1.3vw,20px);
    line-height:1.75;overflow-wrap:anywhere
  }
  .club-editorial-story .article-body :global(h2) {margin:1.5em 0 .45em}
  .club-editorial-story .article-body :global(h2:first-child) {margin-top:0}
</style>
