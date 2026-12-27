<script lang="ts">
  import NativeRouteSections from './NativeRouteSections.svelte';
  import PublicShell from './PublicShell.svelte';
  import CatalogFinder from './CatalogFinder.svelte';
  import PublicEventCard from './PublicEventCard.svelte';
  import PublicPartnersDirectory from './PublicPartnersDirectory.svelte';
  import PublicSponsorsDirectory from './PublicSponsorsDirectory.svelte';
  import Icon from './PublicIcon.svelte';
  import WebsitePageBlocks from './WebsitePageBlocks.svelte';
  import type {WebsiteBlock,WebsitePageLayout} from './website-pages';
  import { greekDate } from './content';
  import { catalogTitles, catalogScopeLabel, catalogListHref, partnerIntroduction, eventTypeLabel } from './PublicCatalog';
  import type { CatalogData } from '../server/public-catalog';
  let { data }: { data: CatalogData & {editorialBlocks?:WebsiteBlock[];editorialLayout?:WebsitePageLayout|null} } = $props();
  const descriptions = {
    events: 'Ημερομηνίες, τοποθεσίες και πληροφορίες συμμετοχής για τις εκδηλώσεις του συλλόγου.',
    partners: 'Οι συνεργαζόμενοι οργανισμοί της πρώτης ομάδας και της Ακαδημίας.',
    sponsors: 'Οι επίσημοι χορηγοί της πρώτης ομάδας και της Ακαδημίας.',
    seasons: 'Αποτελέσματα, βαθμολογίες και στατιστικά από τις προηγούμενες σεζόν.'
  };
  const kindIcon = {events:'calendar',partners:'users',sponsors:'shield',seasons:'trophy'} as const;
  const partnerHeading = $derived(data.kind === 'partners' ? partnerIntroduction(data.scope) : null);
  const filtered = $derived(Boolean(data.scope) || (data.kind === 'events' && (data.eventType !== 'all' || data.when !== 'upcoming')));
  const title = $derived(partnerHeading ? partnerHeading.lead+' '+partnerHeading.accent : catalogTitles[data.kind]);
</script>
<svelte:head><title>{title} | ΛΕΥΤΕΡΙΑ FC</title><meta name="description" content={partnerHeading?.description ?? descriptions[data.kind]} /></svelte:head>
<PublicShell inlineSections={data.kind==='events'} site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups}>
  {#if data.kind === 'partners'}
    <PublicPartnersDirectory {data} />
  {:else if data.kind==='sponsors'}
    <PublicSponsorsDirectory {data}>
      {#snippet editorial()}
        {#if data.editorialBlocks?.length}
          <div class="catalog-cms-region" data-testid="sponsors-cms-region" aria-label="Δημοσιευμένες ενότητες χορηγών"><WebsitePageBlocks pageLayout={data.editorialLayout} blocks={data.editorialBlocks} editorial/></div>
        {/if}
      {/snippet}
    </PublicSponsorsDirectory>
  {:else}
  <section class="catalog club-directory" data-kind={data.kind} data-testid={`public-${data.kind}-catalog`}>
    <header class="catalog-heading directory-heading">
      <div>
        {#if data.fixedScope}<p class="public-eyebrow">{data.fixedScope === 'academy' ? 'Ακαδημία' : 'Πρώτη ομάδα'}</p>{/if}
        <span class="directory-label"><Icon name={kindIcon[data.kind]} size={20}/>{data.kind === 'events' ? 'ΗΜΕΡΟΛΟΓΙΟ' : 'ΑΡΧΕΙΟ'}</span>
        <h1>{title}</h1><p>{descriptions[data.kind]}</p>
      </div>
    </header>
    {#snippet filterForm()}
      <form method="GET"
      action={`/${data.kind}`}
      class="catalog-filters" aria-label="Φίλτρα ενότητας">
        <label>Ενότητα<select name="scope" value={data.scope ?? 'all'}><option value="all">Όλος ο σύλλογος</option><option value="first_team">Πρώτη ομάδα</option><option value="academy">Ακαδημία</option></select></label>
      {#if data.kind === 'events'}<label>Πότε<select name="when" value={data.when}><option value="upcoming">Προσεχείς</option><option value="past">Παλαιότερες</option><option value="all">Όλες οι εκδηλώσεις</option></select></label><label>Τύπος<select name="type" value={data.eventType}><option value="all">Όλοι οι τύποι</option>{#each data.eventTypes as eventType}<option value={eventType}>{eventTypeLabel(eventType)}</option>{/each}</select></label>{/if}
        <button class="public-button" type="submit">Εφαρμογή φίλτρων</button>
      </form>
    {/snippet}
  <NativeRouteSections region={data.kind==='events'?'canonical-events-sections':null} owner={data.organization}>
    {#if data.kind === 'events'}
      <details class="event-options" data-testid="event-options">
        <summary>
          <strong>Φίλτρα</strong>
          <span>{data.scope === 'academy' ? 'Ακαδημία' : data.scope ? 'Πρώτη ομάδα' : 'Όλος ο σύλλογος'} · {data.when === 'past' ? 'Παλαιότερες' : data.when === 'all' ? 'Όλες' : 'Προσεχείς'}{data.eventType === 'all' ? '' : ' · ' + eventTypeLabel(data.eventType)}</span>
          <Icon name="chevron" size={18}/>
        </summary>
        <nav class="event-chip-filters" aria-label="Φίλτρα εκδηλώσεων" data-testid="events-original-chip-filters">
          <div class="event-chip-row" data-testid="filter-scope">
            <span class="event-chip-heading">ΟΜΑΔΑ</span>
            <a href={catalogListHref('events',null,data.when,data.eventType)} aria-current={data.scope === null ? 'page' : undefined} data-testid="filter-scope-all">ΟΛΑ</a>
            <a href={catalogListHref('events','first_team',data.when,data.eventType)} aria-current={data.scope === 'first_team' ? 'page' : undefined} data-testid="filter-scope-first-team">ΠΡΩΤΗ ΟΜΑΔΑ</a>
            <a href={catalogListHref('events','academy',data.when,data.eventType)} aria-current={data.scope === 'academy' ? 'page' : undefined} data-testid="filter-scope-academy">ΑΚΑΔΗΜΙΑ</a>
          </div>
          <div class="event-chip-row" data-testid="filter-when">
            <span class="event-chip-heading">ΧΡΟΝΟΣ</span>
            <a href={catalogListHref('events',data.scope,'upcoming',data.eventType)} aria-current={data.when === 'upcoming' ? 'page' : undefined} data-testid="filter-when-upcoming">ΠΡΟΣΕΧΕΙΣ</a>
            <a href={catalogListHref('events',data.scope,'past',data.eventType)} aria-current={data.when === 'past' ? 'page' : undefined} data-testid="filter-when-past">ΠΑΛΑΙΟΤΕΡΕΣ</a>
            <a href={catalogListHref('events',data.scope,'all',data.eventType)} aria-current={data.when === 'all' ? 'page' : undefined} data-testid="filter-when-all">ΟΛΕΣ</a>
          </div>
          {#if data.eventTypes.length}
            <div class="event-chip-row" data-testid="filter-type">
              <span class="event-chip-heading">ΤΥΠΟΣ</span>
              <a href={catalogListHref('events',data.scope,data.when,'all')} aria-current={data.eventType === 'all' ? 'page' : undefined} data-testid="filter-type-all">ΟΛΟΙ</a>
              {#each data.eventTypes as value (value)}
                <a href={catalogListHref('events',data.scope,data.when,value)} aria-current={data.eventType === value ? 'page' : undefined} data-testid={'filter-type-'+value}>{eventTypeLabel(value)}</a>
              {/each}
            </div>
          {/if}
        </nav>
        <details class="directory-combined-filters">
          <summary>Συνδυασμός φίλτρων</summary>
          {@render filterForm()}
        </details>
      </details>
    {:else}
      <nav class="archive-scope" aria-label="Αρχείο ανά ομάδα">
        <a href={catalogListHref('seasons', null)} aria-current={data.scope === null ? 'page' : undefined}>Όλες οι σεζόν</a>
        <a href={catalogListHref('seasons','first_team')} aria-current={data.scope === 'first_team' ? 'page' : undefined}>Πρώτη ομάδα</a>
        <a href={catalogListHref('seasons','academy')} aria-current={data.scope === 'academy' ? 'page' : undefined}>Ακαδημία</a>
      </nav>
    {/if}
    {#key [data.kind, data.scope, data.when, data.eventType].join('/')}
      <CatalogFinder {data}>
        {#snippet reset()}
          {#if filtered}
            <a class="directory-reset" href={catalogListHref(data.kind, null, 'upcoming')} data-testid="directory-reset">
              <Icon name="close" size={16}/>Καθαρισμός φίλτρων
            </a>
          {/if}
        {/snippet}
        {#snippet children(cards)}
          {#if data.cards.length}
            <div class="catalog-grid">
              {#each cards as item (`${item.organization}:${item.id}`)}
                {#if item.event}
                  <PublicEventCard {item} event={item.event} />
                {:else}
                  <a class="catalog-card catalog-season" href={item.href}>
                    <div class="season-identity">
                      <p class="public-eyebrow">{item.scopeLabel || catalogScopeLabel(item.organization)}</p>
                      <h2>{item.title}</h2>
                      {#if item.label && !['First Team', 'Academy'].includes(item.label)}<span>{item.label}</span>{/if}
                    </div>
                    {#if item.archive}
                      <dl>
                        <div><dt>Αγώνες</dt><dd>{item.archive.fixtures}</dd></div>
                        <div><dt>Παίκτες</dt><dd>{item.archive.players}</dd></div>
                      </dl>
                    {/if}
                    <div class="season-open">
                      {#if item.meta}<small>Αρχειοθέτηση · {greekDate(item.meta)}</small>{/if}
                      <span>Προβολή σεζόν <Icon name="arrow" size={16}/></span>
                    </div>
                  </a>
                {/if}
              {/each}
            </div>
          {:else}<div class="catalog-empty"><h2>ΔΕΝ ΥΠΑΡΧΟΥΝ ΚΑΤΑΧΩΡΙΣΕΙΣ</h2><p>{data.kind === 'events' ? 'Δεν έχουν δημοσιευτεί εκδηλώσεις για τα επιλεγμένα φίλτρα.' : 'Δεν έχουν δημοσιευτεί καταχωρίσεις σε αυτή την ενότητα.'}</p>{#if !data.fixedScope && (data.scope || data.kind === 'events')}<a href={`/${data.kind}${data.kind === 'events' ? '?when=all' : ''}`}>Προβολή όλων ↗</a>{/if}</div>{/if}
        {/snippet}
      </CatalogFinder>
    {/key}
  </NativeRouteSections>
  </section>
  {/if}
</PublicShell>

<style>
  :global(.public-site[data-experience="club"]) .club-directory .directory-heading {
    display:block;
    max-width:none;
    margin-bottom:var(--lf-layout-section-gap,16px);
    padding:clamp(24px,3vw,48px) 0;
    border-block-start:3px solid var(--lf-color-accent);
    border-block-end:1px solid var(--lf-color-border);
  }
  .directory-label {display:flex;align-items:center;gap:8px;font:700 14px var(--club-display);letter-spacing:.06em;color:var(--lf-color-accent);margin-bottom:10px}
  .event-options > summary,.directory-reset,.archive-scope,.archive-scope a {display:flex;align-items:center;gap:8px;min-height:44px}
  .event-options > summary {cursor:pointer;list-style:none;padding:8px 12px;background:var(--lf-color-surface);border:1px solid var(--lf-color-border)}
  .event-options > summary::-webkit-details-marker {display:none}
  .event-options > summary strong {color:var(--lf-color-accent);margin-right:6px}
  .event-options > summary span {color:var(--lf-color-text);overflow-wrap:anywhere}
  .event-options > summary :global(svg) {margin-left:auto;flex:none;color:var(--lf-color-accent);transform:rotate(90deg)}
  .event-options[open] > summary :global(svg) {transform:rotate(-90deg)}
  .event-options > summary:is(:focus-visible,:hover) {border-color:var(--lf-color-accent)}
  .directory-reset {color:var(--lf-color-accent);text-decoration:none;font-weight:600}
  .archive-scope {max-width:620px;flex-wrap:wrap;gap:4px}
  .archive-scope a {flex:1 1 auto;padding:10px;justify-content:center;text-decoration:none;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);font-weight:700}
  .archive-scope a[aria-current] {color:var(--lf-color-on-accent);background:var(--lf-color-accent);border-color:transparent}
  .archive-scope a:hover {border-color:var(--lf-color-accent)}
  .directory-reset:focus-visible,.archive-scope a:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  .directory-heading>div { min-width:0; }
  .directory-heading h1 { margin:0; line-height:1; text-wrap:balance; }
  .directory-heading p { max-width:52ch; margin-block:12px 0; }
  .directory-heading p:not(.public-eyebrow) { color:var(--lf-color-muted); }
  :global(.public-site[data-experience="club"]) .club-directory .catalog-grid {
    gap:var(--club-card-gap);
  }
  :global(.public-site[data-experience="club"]) .club-directory .catalog-card {
    min-width:0;
    overflow:hidden;
    border:1px solid var(--lf-color-border);
    border-radius:var(--lf-layout-card-radius,0);
    background:var(--lf-color-surface);
  }
  .club-directory .catalog-card:hover { border-color:var(--lf-color-accent); }
  .club-directory[data-kind="events"] .catalog-grid { display: grid; grid-template-columns: minmax(0, 1fr); }
  @media (min-width: 640px) { .club-directory[data-kind="events"] .catalog-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
  @media (min-width: 1024px) { .club-directory[data-kind="events"] .catalog-grid { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
  @media (min-width: 1280px) { .club-directory[data-kind="events"] .catalog-grid { grid-template-columns: repeat(4, minmax(0, 1fr)); } }
  .club-directory[data-kind="seasons"] .catalog-grid {
    position:relative;grid-template-columns:minmax(0,1fr);padding-inline-start:24px;
    background:linear-gradient(var(--lf-color-border),var(--lf-color-border)) 6px center/1px 100% no-repeat;
  }
  .club-directory[data-kind="seasons"] .catalog-grid .catalog-season {position:relative;overflow:visible}
  .catalog-season::before {
    content:'';position:absolute;inset:calc(50% - 6px) auto auto -24px;
    width:12px;height:12px;border:3px solid var(--lf-color-accent);background:var(--lf-color-bg);
    box-sizing:border-box;border-radius:50%;
  }
  .catalog-season:is(:hover,:focus-visible)::before {background:var(--lf-color-accent)}
  .catalog-season :is(.season-identity,.season-open,dl) {min-width:0;overflow-wrap:anywhere}
  .club-directory[data-kind="seasons"] .catalog-season {
    display:grid;grid-template-columns:1fr 1fr auto;align-items:center;gap:20px;
    padding:clamp(16px,2.4vw,28px);color:var(--lf-color-text);text-decoration:none;overflow-wrap:anywhere;
  }
  .club-directory[data-kind="seasons"] .catalog-season:is(:hover,:focus-visible) {border-color:var(--lf-color-accent)}
  .season-identity p,.season-identity h2,.catalog-season dl,.catalog-season dd {margin:0}
  .season-identity h2 {font:800 clamp(30px,3vw,44px)/1.08 var(--club-display);margin-top:5px}
  .catalog-season dl {display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px}
  .catalog-season dl div {display:flex;flex-direction:column-reverse;gap:3px;padding-left:14px;border-left:1px solid var(--lf-color-border)}
  .catalog-season dd {font:700 26px/1 var(--club-display);font-variant-numeric:tabular-nums}
  .catalog-season dt,.season-open small {color:var(--lf-color-muted);font-size:14px}
  .season-open {display:grid;justify-items:end;gap:6px}
  .season-open span {display:flex;align-items:center;gap:6px;font-weight:700;color:var(--lf-color-accent)}
  @media(max-width:850px) {
    .club-directory[data-kind="seasons"] .catalog-season {grid-template-columns:repeat(2,minmax(0,1fr));gap:16px 8px}
    @media(max-width:480px) {
      .club-directory[data-kind="seasons"] .catalog-season {grid-template-columns:minmax(0,1fr)}
    }
    .season-open {grid-column:1/-1;display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;border-top:1px solid var(--lf-color-border);padding-top:12px}
    .catalog-season dl {gap:4px}
    .catalog-season dl div {padding-left:8px}
  }
  .club-directory .event-chip-filters {display:grid;gap:6px;padding:12px clamp(12px,2vw,24px);background:var(--lf-color-surface);border:1px solid var(--lf-color-border);border-radius:0}
  .event-chip-row + .event-chip-row {border-top:1px solid var(--lf-color-border);padding-top:6px}
  .event-chip-row{display:flex;align-items:center;flex-wrap:wrap;gap:4px 8px}
  .event-chip-heading{min-width:88px;color:var(--lf-color-muted,#a9a9a9);letter-spacing:.07em;font-weight:800;font-size:12px}
  .event-chip-row a{border-bottom:2px solid transparent;padding:8px 12px;min-height:44px;display:inline-flex;align-items:center;justify-content:center;color:var(--lf-color-text);text-decoration:none;font-size:15px;font-weight:700;overflow-wrap:anywhere}
  .event-chip-row a:hover,.event-chip-row a:focus-visible{border-color:var(--public-gold);color:var(--public-gold)}
  .event-chip-row a:focus-visible{outline:3px solid var(--public-gold);outline-offset:2px}
  .club-directory .event-chip-row a[aria-current="page"]{border-color:var(--lf-color-accent);background:var(--lf-color-accent);color:var(--lf-color-on-accent)}
  .directory-combined-filters { border-bottom:1px solid var(--lf-color-border); }
  .directory-combined-filters summary { padding:12px 4px;min-height:44px;color:var(--lf-color-link);cursor:pointer; }
  @media(max-width:650px){
    :global(.public-site[data-experience="club"]) .club-directory .directory-heading {padding-block:16px;margin-bottom:16px}
    .event-options > summary {padding:10px;font-size:15px}
    .event-chip-row{gap:4px}
    .event-chip-heading{width:100%;min-width:unset}
    .event-chip-row a{font-size:14px;padding:6px;flex:auto}
    .archive-scope a{font-size:15px;padding-inline:4px;flex:1 1 0;text-align:center}
  }
</style>
