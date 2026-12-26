<script lang="ts">
  import type { ClubHomePreview } from '../club-home.ts';
  import { publicAppHref } from '../navigation.ts';
  import { greekDate } from '../../public/content.ts';
  import { CLUB_TIME_ZONE } from '../../public/fixture-clock.ts';
  import PublicImage from '../../public/PublicImage.svelte';
  import MobileIcon from './MobileIcon.svelte';

  let { preview }: { preview: ClubHomePreview } = $props();
  const id = $props.id();
  const matches = $derived([preview.next,preview.scheduled].filter(match => match !== undefined));
  const clock = new Intl.DateTimeFormat('el-GR',{timeZone:CLUB_TIME_ZONE,hour:'2-digit',minute:'2-digit',hourCycle:'h23'});
</script>

<div class="club-preview" data-testid="guest-club-summary">
  <section class="next-match app-surface" aria-labelledby={id+'-match'}>
    <h2 id={id+'-match'}>Αγώνες</h2>
    {#each matches as match}
      <a class="fixture" data-testid="mobile-club-next-match"
        href={match.slug ? publicAppHref('matches',{match:match.slug}) : publicAppHref('fixtures')}>
        <span class="match-meta">
          <strong class:live={match.status!=='Scheduled'}>
            {match.status==='Live'?'Ζωντανά':match.status==='Half Time'?'Ημίχρονο':'Επόμενος αγώνας'}
          </strong>
          <time datetime={match.date}>{greekDate(match.date)}{match.kickoff!==undefined?' · '+clock.format(match.kickoff):''}</time>
        </span>
        <span class="club-versus">
          <strong>{match.home}</strong>
          <b>{match.score??'–'}</b>
          <strong>{match.away}</strong>
        </span>
      </a>
    {:else}
      <p>Δεν έχει δημοσιευτεί επόμενος αγώνας.</p>
    {/each}
    <a class="preview-link" href={publicAppHref('fixtures')}>Πρόγραμμα αγώνων <MobileIcon name="arrow" size={17} /></a>
  </section>
  <section class="recent-news app-surface" aria-labelledby={id+'-news'}>
    <h2 id={id+'-news'}>Τελευταία νέα</h2>
    {#if preview.recent.length}
      <ul>
        {#each preview.recent as story (story.id)}
          <li><a href={publicAppHref('news',{article:story.slug,organization_id:'lefteria_fc'})} data-testid="mobile-club-recent-story">
            {#if story.image}<PublicImage src={story.image} alt="" />{/if}
            <span><time datetime={story.date}>{greekDate(story.date)}</time><strong>{story.title}</strong></span>
            <MobileIcon name="arrow" size={17} />
          </a></li>
        {/each}
      </ul>
    {:else}
      <p>Δεν έχουν δημοσιευτεί ακόμη νέα.</p>
    {/if}
    <a class="preview-link" href={publicAppHref('news')}>Όλα τα νέα <MobileIcon name="arrow" size={17} /></a>
  </section>
</div>

<style>
  .club-preview { display:grid; grid-column:1/-1; grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr)); gap:clamp(15px,2.4vw,27px); }
  .club-preview .app-surface { display:flex; flex-direction:column; border-top:3px solid var(--lf-accent); padding-bottom:6px; }
  .club-preview h2 { font-size:var(--lf-workspace-section); }
  .club-preview p { margin:0 0 16px; }
  .fixture { display:grid; border-top:1px solid var(--lf-line); padding:12px 0 18px; gap:14px; color:var(--lf-text); text-decoration:none; }
  .match-meta { display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:5px 10px; font-size:13px; color:var(--lf-muted); }
  .match-meta strong { color:var(--lf-accent-bright); }
  .match-meta .live { padding:2px 8px; background:var(--lf-accent); color:var(--lf-on-accent); }
  .club-versus { display:grid; grid-template-columns:minmax(0,1fr) auto minmax(0,1fr); align-items:center; gap:10px; font:800 clamp(18px,3vw,26px)/1.15 var(--lf-heading); }
  .club-versus strong:first-child { text-align:right; }
  .club-versus b { font-size:clamp(23px,3.8vw,32px); color:var(--lf-accent-bright); white-space:nowrap; }
  .preview-link { justify-content:space-between; margin-top:auto; }
  .recent-news ul { margin:0; padding:0; list-style:none; }
  .recent-news li a, .preview-link { display:flex; align-items:center; gap:9px; min-height:44px; padding:8px 0; border-top:1px solid var(--lf-line); color:var(--lf-text); text-decoration:none; }
  .recent-news li a { justify-content:space-between; }
  .recent-news li a :global(img) { flex:0 0 65px; width:65px; height:48px; object-fit:cover; }
  .recent-news li a > span { display:grid; gap:3px; flex:1; min-width:0; }
  .recent-news li time { color:var(--lf-muted); font-size:12px; }
  .preview-link, .recent-news li a :global(svg) { color:var(--lf-accent-bright); font-weight:700; }
  .preview-link:hover, .recent-news li a:hover, .fixture:hover .club-versus strong { text-decoration:underline; text-underline-offset:3px; }
</style>
