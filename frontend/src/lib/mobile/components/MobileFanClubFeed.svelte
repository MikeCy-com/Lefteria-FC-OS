<script lang="ts">
  import { onMount } from 'svelte';
  import { page } from '$app/state';
  import { greekDate } from '../../public/content.ts';
  import PublicImage from '../../public/PublicImage.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import { publicAppHref } from '../navigation.ts';
  import type { ClubHomePreview } from '../club-home.ts';
  import { FAN_PUBLICATION_LABELS, publicationKey, type FanPublication, type FanPublicationKind, type FanPublishingFeed } from '../fan-club-publications.ts';

  let { headingId, preview }: { headingId: string; preview: ClubHomePreview | null } = $props();
  let feed = $state<FanPublishingFeed | null>(null);
  let failed = $state(false);
  let loading = $state(true);
  let limit = $state(8);
  let pending: AbortController | null = null;
  const filters = Object.entries(FAN_PUBLICATION_LABELS) as [FanPublicationKind,string][];
  const filter = $derived(filters.find(([kind]) => kind === page.url.searchParams.get('channel'))?.[0] ?? null);
  const selectedKey = $derived(page.url.searchParams.get('publication'));
  const selected = $derived(feed?.items.find(item => publicationKey(item) === selectedKey));
  const filtered = $derived((feed?.items ?? []).filter(item => !filter || item.kind === filter));

  function feedHref(channel: FanPublicationKind | null, publication?: string) {
    const params = new URLSearchParams({ tab:'home' });
    if (channel) params.set('channel', channel);
    if (publication) params.set('publication', publication);
    return '/app?' + params;
  }
  function detailHref(item: FanPublication) {
    return item.kind === 'story' ? publicAppHref('news', { article:item.id, organization_id:item.owner })
      : feedHref(filter, publicationKey(item));
  }
  const ownerName = (item: FanPublication) => item.owner === 'lefteria_fc' ? 'Πρώτη ομάδα' : 'Ακαδημία';

  async function loadFeed() {
    pending?.abort();
    const request = new AbortController();
    pending = request;
    loading = true;
    failed = false;
    try {
      const result = await fetch('/app/fan-feed.json', { credentials:'omit', cache:'no-store', signal:request.signal });
      if (!result.ok) throw new Error('Publications unavailable');
      const data: FanPublishingFeed = await result.json();
      if (!request.signal.aborted) feed = data;
    } catch {
      if (!request.signal.aborted) failed = true;
    } finally {
      if (!request.signal.aborted) loading = false;
    }
  }
  onMount(() => {
    void loadFeed();
    return () => pending?.abort();
  });
</script>

<div class="fan-feed" data-testid="mobile-club-preview">
  {#if selectedKey}
    <a class="back" href={feedHref(filter)}><MobileIcon name="back" size={18}/> Πίσω στη ροή</a>
    {#if selected}
      <article class="publication-detail" data-testid="fan-publication-detail">
        <p class="byline">{ownerName(selected)} · {FAN_PUBLICATION_LABELS[selected.kind]}</p>
        <h1 id={headingId}>{selected.title}</h1>
        {#if selected.image}<div class="detail-media"><PublicImage src={selected.image} alt={selected.title} eager/></div>{/if}
        {#if selected.date}<time datetime={selected.date}>{greekDate(selected.date)}</time>{/if}
        {#if selected.summary}<p class="body">{selected.summary}</p>{/if}
        {#if selected.kind==='product'}<a class="action" href={publicAppHref('shop',{catalog:'merchandise'})}>Επίσημο κατάστημα <MobileIcon name="arrow" size={17}/></a>{/if}
        {#if selected.website}<a class="action" href={selected.website} target="_blank" rel="noopener noreferrer">Ιστότοπος χορηγού <MobileIcon name="arrow" size={17}/></a>{/if}
      </article>
    {:else}
      <h1 id={headingId}>Δημοσίευση</h1>
      {#if loading}<p role="status">Φόρτωση δημοσίευσης…</p>
      {:else if failed || feed?.partial}<p role="status">Η δημοσίευση δεν είναι διαθέσιμη αυτή τη στιγμή.</p><button onclick={() => void loadFeed()}>Δοκίμασε ξανά</button>
      {:else}<p>Η δημοσίευση δεν βρέθηκε.</p>{/if}
    {/if}
  {:else}
    <header class="feed-heading"><h1 id={headingId}>Η ροή του συλλόγου</h1></header>
    <nav class="channels" aria-label="Δημοσιεύσεις συλλόγου">
      <a href="/app?tab=home&channel=members">Κερκίδα</a>
      <a href="/app?tab=home&channel=mine">Οι αναρτήσεις μου</a>
      <a href={feedHref(null)} aria-current={!filter?'page':undefined} onclick={() => limit=8}>Όλα</a>
      {#each filters as [kind,label] (kind)}
        <a href={feedHref(kind)} aria-current={filter===kind?'page':undefined} onclick={() => limit=8}>{label}</a>
      {/each}
    </nav>
    {#if !filter && preview?.next}
      <a class="fixture" href={publicAppHref('fixtures')} data-testid="mobile-club-next-match">
        <span><small>{preview.next.status==='Live'?'Ζωντανά':preview.next.status==='Half Time'?'Ημίχρονο':'Επόμενος αγώνας'} · {greekDate(preview.next.date)}</small>
        <strong>{preview.next.home} – {preview.next.away}</strong></span><MobileIcon name="arrow" size={19}/>
      </a>
    {/if}
    {#if loading && !feed}<p role="status">Φόρτωση δημοσιεύσεων…</p>
    {:else if failed}<p role="status">Οι δημοσιεύσεις δεν είναι διαθέσιμες αυτή τη στιγμή.</p><button onclick={() => void loadFeed()}>Δοκίμασε ξανά</button>
    {:else}
      {#if feed?.partial}<p role="status">Ορισμένες δημοσιεύσεις δεν είναι διαθέσιμες αυτή τη στιγμή.</p><button onclick={() => void loadFeed()} disabled={loading}>Ανανέωση</button>{/if}
      <div class="stream">
        {#each filtered.slice(0,limit) as item,index (publicationKey(item))}
          <article class="publication" data-kind={item.kind}>
            <div class="byline"><span>{ownerName(item)}</span><span>{FAN_PUBLICATION_LABELS[item.kind]}</span></div>
            <a href={detailHref(item)} data-testid="fan-publication-link">
              {#if item.image}<div class="frame"><PublicImage src={item.image} alt="" eager={index===0}/></div>{/if}
              <div class="caption"><div>
                {#if item.date}<time datetime={item.date}>{greekDate(item.date)}</time>{/if}
                <h2>{item.title}</h2>
              </div><MobileIcon name="arrow" size={21}/></div>
            </a>
          </article>
        {:else}{#if !feed?.partial}<p>Δεν υπάρχουν δημοσιεύσεις σε αυτή την ενότητα.</p>{/if}{/each}
      </div>
      {#if filtered.length>limit}<button class="more" onclick={() => limit+=8}>Περισσότερες δημοσιεύσεις</button>{/if}
      {#if filter==='story'}<a class="action" href={publicAppHref('news')}>Αρχείο ειδήσεων <MobileIcon name="arrow" size={17}/></a>{/if}
    {/if}
  {/if}
</div>

<style>
  .fan-feed { grid-column:1/-1; width:min(100%,48rem); min-width:0; justify-self:center; color:var(--lf-text); }
  .feed-heading, .publication-detail { padding-top:8px; }
  h1 { margin:0 0 12px; font:800 clamp(30px,5vw,46px)/1.04 var(--lf-heading); }
  .channels { display:flex; gap:16px; overflow-x:auto; min-width:0; border-bottom:1px solid var(--lf-line); }
  a { color:inherit; text-decoration:none; }
  .channels a, .back, .action { display:inline-flex; align-items:center; gap:8px; min-height:44px; }
  .channels a { flex:none; border-bottom:2px solid transparent; color:var(--lf-muted); font-weight:600; }
  .channels a[aria-current] { border-color:var(--lf-accent); color:var(--lf-text); }
  .fixture, .caption { display:flex; align-items:center; justify-content:space-between; gap:16px; }
  .fixture { min-height:58px; margin:14px 0; padding:10px 12px; border-inline-start:3px solid var(--lf-accent); background:var(--lf-surface); }
  .fixture span { display:grid; gap:2px; }
  .fixture small, time { color:var(--lf-muted); font-size:12px; }
  .stream { display:grid; gap:24px; }
  .publication { min-width:0; border-bottom:1px solid var(--lf-line); }
  .publication a { display:block; }
  .byline { display:flex; justify-content:space-between; gap:12px; padding:10px 0; color:var(--lf-muted); font-size:13px; font-weight:600; }
  .byline span:last-child, .caption :global(svg), .fixture :global(svg), .back, .action { color:var(--lf-accent-bright); }
  .frame { width:100%; height:clamp(250px,56svh,620px); overflow:hidden; background:var(--lf-surface); }
  .frame :global(img), .detail-media :global(img) { display:block; width:100%; height:100%; object-fit:contain; }
  .publication[data-kind='story'] .frame :global(img) { object-fit:cover; }
  .caption { padding:12px 0 18px; }
  .caption :global(svg), .fixture :global(svg) { flex-shrink:0; }
  h2 { margin:3px 0; font:800 clamp(24px,4vw,36px)/1.08 var(--lf-heading); overflow-wrap:anywhere; }
  .detail-media { margin:16px 0; max-height:72svh; }
  .detail-media :global(img) { max-height:72svh; width:auto; max-width:100%; margin:auto; }
  .body { white-space:pre-line; overflow-wrap:anywhere; line-height:1.55; }
  .more, button { margin:10px 0; min-height:44px; padding:8px 12px; border:1px solid var(--lf-line); background:var(--lf-surface); color:var(--lf-text); cursor:pointer; }
  .more { width:100%; }
  @media (prefers-reduced-motion:no-preference) {
    .caption :global(svg) { transition:transform 150ms ease; }
    .publication a:hover .caption :global(svg), .publication a:focus-visible .caption :global(svg) { transform:translateX(3px); }
  }
</style>
