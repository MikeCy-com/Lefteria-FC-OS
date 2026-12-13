<script lang="ts">
  import PublicImage from './PublicImage.svelte';
  import Icon from './PublicIcon.svelte';
  import { articleLink, greekDate } from './content';
  import type { PublicArticle, PublicNewsScope } from './types';
  let { articles, newsScope = null, quote = false }: {
    articles: PublicArticle[]; newsScope?: PublicNewsScope; quote?: boolean
  } = $props();
</script>
<div class="public-news-grid" class:public-news-list={!quote}>
  {#each articles as article (article.id)}<a href={articleLink(article,newsScope)} class="public-news-card" data-testid={`news-${article.id}`}>
    {#if article.image_url}
      <div class="public-news-image"><PublicImage src={article.image_url} alt="" /></div>
    {:else if quote}
      <div class="public-news-image news-wordmark" aria-hidden="true">
        <span>{article.organization_id === 'lefteria_fc_academy' ? 'ΑΚΑΔΗΜΙΑ' : 'ΛΕΥΤΕΡΙΑ FC'}</span>
      </div>
    {/if}
    <div class="public-news-body"><div><span class="public-news-category">{article.category}</span>{#if article.created_at}<time datetime={article.created_at}>{greekDate(article.created_at)}</time>{/if}</div>
      <h3>{article.title}</h3>{#if article.excerpt}<p>{article.excerpt}</p>{/if}<span class="public-news-read">Διάβασε περισσότερα <Icon name="arrow" size={16} /></span>
    </div>
  </a>{/each}
  {#if !articles.length}<p class="public-empty" data-testid="public-news-empty">Δεν υπάρχουν δημοσιευμένα νέα.</p>{/if}
  {#if quote}<aside class="public-news-quote"><span aria-hidden="true">“</span><blockquote>Τα μεγάλα όνειρα ξεκινούν από μικρούς ποδοσφαιριστές.</blockquote><p>ΛΕΥΤΕΡΙΑ FC</p></aside>{/if}
</div>

<style>
  .public-news-image.news-wordmark {
    background:
      linear-gradient(110deg,var(--lf-color-bg),color-mix(in srgb,var(--lf-color-bg) 47%,transparent)),
      url('/club/harbour.svg') center bottom / cover;
  }
  .public-news-image.news-wordmark span {
    font:italic 800 clamp(24px,2.1vw,38px)/1.2 var(--club-display);
    color:var(--lf-color-text);
    border-bottom:3px solid var(--lf-color-accent);
  }
  .public-news-card:nth-child(even) .news-wordmark {
    background:repeating-linear-gradient(115deg,var(--lf-color-surface) 0 16px,var(--lf-color-bg) 16px 32px)
  }
  .public-news-card:nth-child(even) .news-wordmark span {
    display:flex;align-items:center;gap:8px;
    color:var(--lf-color-accent);border:0;
  }
  .public-news-card:nth-child(even) .news-wordmark span::before {
    content:"";width:48px;aspect-ratio:1;background:url('/club/logo512.png') center / contain no-repeat;
  }
</style>
