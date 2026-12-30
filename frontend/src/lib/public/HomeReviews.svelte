<script lang="ts">
  import ExpandableText from '../ui/ExpandableText.svelte';
  import { reviewRoleLabel, reviewSummary } from './home-reviews';
  import type { PublicReview } from './types';

  let { reviews = [], stats }: { reviews?: readonly PublicReview[]; stats?: ReturnType<typeof reviewSummary> } = $props();
  const summary = $derived(stats ?? reviewSummary(reviews));
  const shown = $derived(reviews.slice(0, 3));
  const averageLabel = $derived(summary
    ? new Intl.NumberFormat('el-GR', { maximumFractionDigits: 2 }).format(summary.average)
    : '');
</script>

{#if summary}
  <section class="home-reviews" data-testid="reviews-strip" aria-labelledby="home-reviews-heading">
    <div class="home-reviews-heading">
      <div>
        <p class="public-eyebrow" data-section-eyebrow>ΚΡΙΤΙΚΕΣ</p>
        <h2 id="home-reviews-heading" data-section-title>Τι λένε για εμάς</h2>
      </div>
      <div class="home-reviews-summary" data-testid="home-reviews-summary">
        <p class="home-reviews-stars" aria-hidden="true">{'★'.repeat(summary.stars)}{'☆'.repeat(5 - summary.stars)}</p>
        <p><strong>{averageLabel}</strong> / 5 · {summary.count} {summary.count === 1 ? 'κριτική' : 'κριτικές'}</p>
        <p class="sr-only">Μέση βαθμολογία {averageLabel} από 5, από {summary.count} {summary.count === 1 ? 'δημοσιευμένη κριτική' : 'δημοσιευμένες κριτικές'}</p>
      </div>
    </div>
    <div class="home-reviews-grid">
      {#each shown as review (review.id)}
        <blockquote class="home-review-card" data-testid={`review-card-${review.id}`}>
          <p class="home-review-stars" aria-hidden="true">{'★'.repeat(Number(review.rating))}{'☆'.repeat(5 - Number(review.rating))}</p>
          <p class="sr-only">Βαθμολογία {review.rating} από 5</p>
          {#if review.title}<h3>{review.title}</h3>{/if}
          <p class="home-review-body"><ExpandableText text={review.body} context={review.author_name}/></p>
          <footer>
            <span>{review.author_name}</span>
            {#if reviewRoleLabel(review.author_role)}
              <span> · {reviewRoleLabel(review.author_role)}</span>
            {/if}
          </footer>
        </blockquote>
      {/each}
    </div>
  </section>
{/if}

<style>
  .home-reviews {
    padding: 56px var(--home-gutter, 28px);
    border-block: 1px solid var(--lf-color-border, #1e1e1e);
    background: var(--lf-color-bg, #080808);
  }
  .home-reviews-heading {
    display: flex;
    flex-wrap: wrap;
    align-items: flex-end;
    justify-content: space-between;
    gap: 16px 24px;
    max-width: 1120px;
    margin: 0 auto 28px;
  }
  .home-reviews-heading h2 {
    margin: 0;
    font: 900 clamp(32px, 3vw, 44px)/1 'Fira Sans Extra Condensed', sans-serif;
    letter-spacing: 0;
  }
  .home-reviews-summary { text-align: right; }
  .home-reviews-summary p { margin: 0; color: var(--lf-color-muted, #bdbdbd); }
  .home-reviews-summary strong { color: var(--lf-color-text, #ffffff); }
  .home-reviews-stars, .home-review-stars {
    margin: 0 0 4px;
    color: var(--lf-color-accent, #f6bb38);
    letter-spacing: 2px;
  }
  .home-reviews-grid {
    display: grid;
    grid-template-columns: repeat(3, minmax(0, 1fr));
    gap: 16px;
    max-width: 1120px;
    margin: 0 auto;
  }
  .home-review-card {
    min-width: 0;
    margin: 0;
    padding: 20px;
    background: var(--lf-color-surface, #0a0a0a);
    border: 1px solid var(--lf-color-border, #1e1e1e);
    border-radius: 8px;
  }
  .home-review-card h3 { margin: 0 0 6px; font-size: 14px; }
  .home-review-body {
    margin: 0;
    color: var(--lf-color-muted, #bdbdbd);
    font-size: 14px;
    line-height: 1.5;
  }
  .home-review-card footer {
    margin-top: 12px;
    padding-top: 12px;
    border-top: 1px solid var(--lf-color-border, #1e1e1e);
    color: var(--lf-color-muted, #8a8a8a);
    font-size: 12px;
  }
  .home-review-card footer span:first-child { color: var(--lf-color-text, #d4d4d4); }
  .sr-only {
    position: absolute;
    width: 1px;
    height: 1px;
    padding: 0;
    margin: -1px;
    overflow: hidden;
    clip: rect(0, 0, 0, 0);
    white-space: nowrap;
    border: 0;
  }
  @media (max-width: 767px) {
    .home-reviews { padding-block: 40px; }
    .home-reviews-summary { text-align: left; }
    .home-reviews-grid { grid-template-columns: 1fr; }
  }
</style>
