<script lang="ts">
  import type { ClubHomePreview } from '../club-home.ts';
  import { publicAppHref } from '../navigation.ts';
  import { greekDate } from '../../public/content.ts';
  import PublicImage from '../../public/PublicImage.svelte';
  import MobileIcon from './MobileIcon.svelte';

  let { preview, loading }: { preview: ClubHomePreview | null; loading: boolean } = $props();
  const id = $props.id();
</script>

<div class="club-preview" data-testid="mobile-club-preview" aria-busy={loading}>
  <section class="next-match app-surface" aria-labelledby={id+'-match'}>
    <h2 id={id+'-match'}>Επόμενος αγώνας</h2>
    {#if preview?.next}
      <p class="match-meta"><time datetime={preview.next.date}>{greekDate(preview.next.date)}</time>
        {#if preview.next.status==='Live'}<span>Ζωντανά</span>{:else if preview.next.status==='Half Time'}<span>Ημίχρονο</span>{/if}
      </p>
      <p class="club-versus" data-testid="mobile-club-next-match">
        <strong>{preview.next.home}</strong><span>–</span><strong>{preview.next.away}</strong>
      </p>
    {:else if loading}
      <p role="status">Φόρτωση αγώνων…</p>
    {:else if preview}
      <p>Δεν έχει δημοσιευτεί επόμενος αγώνας.</p>
    {:else}
      <p>Το πρόγραμμα δεν είναι διαθέσιμο αυτή τη στιγμή.</p>
    {/if}
    <a class="preview-link" href={publicAppHref('fixtures')}>Πρόγραμμα αγώνων <MobileIcon name="arrow" size={17} /></a>
  </section>
  <section class="recent-news app-surface" aria-labelledby={id+'-news'}>
    <h2 id={id+'-news'}>Τελευταία νέα</h2>
    {#if preview?.recent.length}
      <ul>
        {#each preview.recent as story (story.id)}
          <li><a href={publicAppHref('news',{article:story.slug,organization_id:'lefteria_fc'})} data-testid="mobile-club-recent-story">
            {#if story.image}<PublicImage src={story.image} alt="" />{/if}
            <span><time datetime={story.date}>{greekDate(story.date)}</time><strong>{story.title}</strong></span>
            <MobileIcon name="arrow" size={17} />
          </a></li>
        {/each}
      </ul>
    {:else if loading}
      <p role="status">Φόρτωση νέων…</p>
    {:else if preview}
      <p>Δεν έχουν δημοσιευτεί ακόμη νέα.</p>
    {:else}
      <p>Τα νέα δεν είναι διαθέσιμα αυτή τη στιγμή.</p>
    {/if}
    <a class="preview-link news-archive" href={publicAppHref('news')}>Όλα τα νέα <MobileIcon name="arrow" size={17} /></a>
  </section>
</div>

<style>
  .club-preview { display:grid; grid-column:1/-1; grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr)); gap:clamp(15px,2.4vw,27px); }
  .club-preview section { display:grid; align-content:start; }
  .club-preview h2 { font-size:clamp(26px,3vw,34px); }
  .next-match { border-top:3px solid var(--lf-accent); background:linear-gradient(140deg,#2c2619,var(--lf-surface)); }
  .club-preview p { margin:0 0 11px; }
  .match-meta { display:flex; flex-wrap:wrap; justify-content:space-between; gap:7px; color:var(--lf-accent-bright); font-size:14px; }
  .club-versus { display:grid; grid-template-columns:minmax(0,1fr) auto minmax(0,1fr); align-items:center; gap:9px; color:var(--lf-paper); font:800 clamp(23px,3.8vw,40px)/1 var(--lf-heading); text-align:center; }
  .club-versus span { color:var(--lf-accent); }
  .recent-news ul { margin:0; padding:0; list-style:none; }
  .recent-news li a, .preview-link { display:flex; align-items:center; gap:9px; min-height:44px; padding:8px 0; border-top:1px solid var(--lf-line); color:var(--lf-text); text-decoration:none; }
  .recent-news li a { justify-content:space-between; }
  .recent-news li a :global(img) { flex:0 0 65px; width:65px; height:48px; object-fit:cover; }
  .recent-news li a > span { display:grid; gap:3px; flex:1; min-width:0; }
  .recent-news li time { color:var(--lf-muted); font-size:12px; }
  .preview-link, .recent-news li a :global(svg) { color:var(--lf-accent-bright); font-weight:700; }
  @media (max-width:1023px) { .news-archive { display:none; } }
  .preview-link:hover, .recent-news li a:hover { text-decoration:underline; }
</style>
