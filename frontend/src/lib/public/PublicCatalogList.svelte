<script lang="ts">
  import PublicShell from './PublicShell.svelte';
  import PublicImage from './PublicImage.svelte';
  import PublicPartnersDirectory from './PublicPartnersDirectory.svelte';
  import Icon from './PublicIcon.svelte';
  import WebsitePageBlocks from './WebsitePageBlocks.svelte';
  import type {WebsiteBlock,WebsitePageLayout} from './website-pages';
  import { greekDate } from './content';
  import { catalogTitles, catalogScopeLabel, catalogListHref, partnerIntroduction, eventTypeLabel, eventDateTime, eventPrice } from './PublicCatalog';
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
  const title = $derived(partnerHeading ? partnerHeading.lead+' '+partnerHeading.accent : catalogTitles[data.kind]);
</script>
<svelte:head><title>{title} | ΛΕΥΤΕΡΙΑ FC</title><meta name="description" content={partnerHeading?.description ?? descriptions[data.kind]} /></svelte:head>
<PublicShell site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups}>
  {#if data.kind === 'partners'}
    <PublicPartnersDirectory {data} />
  {:else}
  <section class="catalog club-directory" data-kind={data.kind} data-testid={`public-${data.kind}-catalog`}>
    <header class="catalog-heading directory-heading">
      <div>
        {#if data.fixedScope}<p class="public-eyebrow">{data.fixedScope === 'academy' ? 'Ακαδημία' : 'Πρώτη ομάδα'}</p>{/if}
        <h1>{title}</h1><p>{descriptions[data.kind]}</p>
      </div>
    </header>
    {#if data.kind==='sponsors' && data.editorialBlocks?.length}
      <div class="catalog-cms-region" data-testid="sponsors-cms-region" aria-label="Δημοσιευμένες ενότητες χορηγών"><WebsitePageBlocks pageLayout={data.editorialLayout} blocks={data.editorialBlocks}/></div>
    {/if}
    {#if data.kind === 'events'}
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
          <a href={catalogListHref('events',data.scope,'past',data.eventType)} aria-current={data.when === 'past' ? 'page' : undefined} data-testid="filter-when-past">ΠΑΡΕΛΘΟΝΤΕΣ</a>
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
    {/if}
    {#snippet filterForm()}
      <form method="GET"
      action={data.kind === 'sponsors' && data.fixedScope === 'academy' ? '/sponsors/academy'
        : data.kind === 'sponsors' && data.fixedScope === 'first_team' ? '/sponsors/first-team'
        : `/${data.kind}`}
      class="catalog-filters" aria-label="Φίλτρα ενότητας">
      {#if data.fixedScope}
        <p class="catalog-locked-scope" data-testid="catalog-locked-organization">
          {data.fixedScope === 'academy' ? 'ΛΕΥΤΕΡΙΑ FC ΑΚΑΔΗΜΙΑ' : 'ΛΕΥΤΕΡΙΑ FC · ΠΡΩΤΗ ΟΜΑΔΑ'}
        </p>
      {:else}
        <label>Ενότητα<select name="scope" value={data.scope ?? 'all'}><option value="all">Όλος ο σύλλογος</option><option value="first_team">Πρώτη ομάδα</option><option value="academy">Ακαδημία</option></select></label>
      {/if}
      {#if data.kind === 'events'}<label>Πότε<select name="when" value={data.when}><option value="upcoming">Προσεχείς</option><option value="past">Παλαιότερες</option><option value="all">Όλες οι εκδηλώσεις</option></select></label><label>Τύπος<select name="type" value={data.eventType}><option value="all">Όλοι οι τύποι</option>{#each data.eventTypes as eventType}<option value={eventType}>{eventTypeLabel(eventType)}</option>{/each}</select></label>{/if}
        <button class="public-button" type="submit">Εφαρμογή φίλτρων</button>
      </form>
    {/snippet}
    {#if data.kind === 'events'}
      <details class="directory-combined-filters">
        <summary>Συνδυασμός φίλτρων</summary>
        {@render filterForm()}
      </details>
    {:else}
      {@render filterForm()}
    {/if}
    <div class="catalog-results-heading"><p>{data.scope === 'academy' ? 'ΑΚΑΔΗΜΙΑ' : data.scope === 'first_team' ? 'ΠΡΩΤΗ ΟΜΑΔΑ' : 'ΟΛΟΣ Ο ΣΥΛΛΟΓΟΣ'}</p><span>{data.cards.length} {data.cards.length === 1 ? 'καταχώριση' : 'καταχωρίσεις'}</span></div>
    {#if data.cards.length}<div class="catalog-grid">{#each data.cards as item (`${item.organization}:${item.id}`)}<a class="catalog-card" class:has-image={!!item.image} class:catalog-sponsor={data.kind === 'sponsors'} class:catalog-season={data.kind === 'seasons'} href={item.href}>
      {#if item.event && item.meta}
        <div class="event-date-rail">
          <Icon name="calendar" size={20} />
          <time datetime={item.meta}>{eventDateTime(item.meta)}</time>
          <span>Ώρα Κύπρου</span>
        </div>
      {/if}
      <div class="catalog-card-image">
        {#if item.image}<PublicImage src={item.image} alt="" />{:else}<Icon name={kindIcon[data.kind]} size={32} />{/if}
      </div>
      <div class="catalog-card-body">
        <p class="public-eyebrow">{item.scopeLabel || catalogScopeLabel(item.organization)}</p>
        {#if item.event?.is_featured}<span class="catalog-card-featured" data-testid="published-featured-event">Επιλεγμένη εκδήλωση</span>{/if}
        <h2>{item.title}</h2>
        <p class="directory-item-meta">{data.kind === 'events' ? eventTypeLabel(item.label) : item.label}{item.meta && data.kind !== 'events' ? ` · ${greekDate(item.meta)}` : ''}</p>
        {#if item.summary}<p class="catalog-card-summary">{item.summary}</p>{/if}
        {#if item.event}<dl class="event-card-facts">
        {#if item.event.location}<div><dt>Τοποθεσία</dt><dd>{item.event.location}</dd></div>{/if}
        {#if item.event.price_eur !== null}<div><dt>Είσοδος</dt><dd>{eventPrice(item.event.price_eur)}</dd></div>{/if}
        {#if item.event.capacity != null}<div data-testid="published-event-capacity"><dt>Θέσεις συνολικά</dt><dd>{item.event.capacity}</dd></div>{/if}
        {#if item.event.status === 'cancelled' || item.event.status === 'completed'}<div><dt>Κατάσταση</dt><dd>{item.event.status === 'cancelled' ? 'Ακυρώθηκε' : 'Ολοκληρώθηκε'}</dd></div>{/if}
      </dl>{/if}<span class="catalog-card-action">{data.kind === 'seasons' ? 'Προβολή σεζόν' : data.kind === 'events' ? 'Πληροφορίες εκδήλωσης' : 'Προβολή προφίλ'} <Icon name="external" size={16} /></span></div>
    </a>{/each}</div>{:else}<div class="catalog-empty"><h2>ΔΕΝ ΥΠΑΡΧΟΥΝ ΚΑΤΑΧΩΡΙΣΕΙΣ</h2><p>{data.kind === 'events' ? 'Δεν έχουν δημοσιευτεί εκδηλώσεις για τα επιλεγμένα φίλτρα.' : 'Δεν έχουν δημοσιευτεί καταχωρίσεις σε αυτή την ενότητα.'}</p>{#if !data.fixedScope && (data.scope || data.kind === 'events')}<a href={`/${data.kind}${data.kind === 'events' ? '?when=all' : ''}`}>Προβολή όλων ↗</a>{/if}</div>{/if}
  </section>
  {/if}
</PublicShell>

<style>
  :global(.public-site[data-experience="club"]) .club-directory .directory-heading {
    display:block;
    margin-bottom:var(--lf-layout-section-gap,24px);
    padding:clamp(22px,4vw,48px) 0;
    border-block-start:3px solid var(--lf-color-accent);
    border-block-end:1px solid var(--lf-color-border);
    background:transparent;
  }
  .directory-heading>div { min-width:0; }
  .directory-heading h1 { margin:0; line-height:1; text-wrap:balance; }
  .directory-heading p { max-width:52ch; margin-block:12px 0; }
  .directory-heading p:not(.public-eyebrow), .directory-item-meta { color:var(--lf-color-muted); }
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
  .club-directory .catalog-card-body { padding:clamp(16px,2.4vw,28px); }
  .club-directory .catalog-card-action {
    display:inline-flex;align-items:center;gap:8px;
    margin-top:auto;padding-top:12px;color:var(--lf-color-link);
  }
  .club-directory[data-kind="events"] .catalog-grid { display:grid;grid-template-columns:minmax(0,1fr); }
  .club-directory[data-kind="events"] .catalog-card {
    display:grid;grid-template-columns:minmax(0,9rem) minmax(0,1fr);
  }
  .club-directory[data-kind="events"] .catalog-card.has-image {
    grid-template-columns:minmax(0,9rem) minmax(0,1fr) minmax(0,.7fr);
  }
  .club-directory[data-kind="events"] .catalog-card-body { grid-column:2;grid-row:1; }
  .club-directory[data-kind="events"] .catalog-card-image {
    grid-column:3;grid-row:1;height:100%;min-height:170px;aspect-ratio:auto;
  }
  .club-directory[data-kind="events"] .catalog-card:not(.has-image) .catalog-card-image { display:none; }
  .event-date-rail { display:flex;flex-direction:column;justify-content:center;gap:9px;padding:15px;
    color:var(--lf-color-accent);border-inline-end:1px solid var(--lf-color-border);background:var(--lf-color-bg); }
  .event-date-rail time { color:var(--lf-color-text);font-weight:700;line-height:1.35; }
  .event-date-rail span { color:var(--lf-color-muted);font-size:.77rem; }
  .club-directory[data-kind="sponsors"] .catalog-grid { grid-template-columns:repeat(auto-fit,minmax(min(210px,100%),1fr)); }
  .club-directory[data-kind="sponsors"] .catalog-card-image { min-height:104px;aspect-ratio:2.6;padding:14px; }
  .club-directory[data-kind="sponsors"] .catalog-card-image :global(img) { object-fit:contain; }
  .club-directory[data-kind="partners"] .catalog-grid { grid-template-columns:repeat(auto-fit,minmax(min(340px,100%),1fr)); }
  .club-directory[data-kind="partners"] .catalog-card { display:grid;grid-template-columns:minmax(76px,.35fr) minmax(0,1fr); }
  .club-directory[data-kind="partners"] .catalog-card-image { height:100%;aspect-ratio:auto; }
  .club-directory[data-kind="seasons"] .catalog-grid { grid-template-columns:minmax(0,1fr); }
  .club-directory[data-kind="seasons"] .catalog-card { display:grid;grid-template-columns:minmax(46px,6rem) minmax(0,1fr); }
  .club-directory[data-kind="seasons"] .catalog-card-image { height:100%;aspect-ratio:auto;border-inline-end:1px solid var(--lf-color-border); }
  .club-directory .catalog-card-image > :global(svg) { color:var(--lf-color-accent); margin:auto; }
  @media(max-width:620px) {
    .club-directory[data-kind="events"] .catalog-card,
    .club-directory[data-kind="events"] .catalog-card.has-image { grid-template-columns:minmax(0,1fr); }
    .club-directory[data-kind="events"] .catalog-card-body,.club-directory[data-kind="events"] .catalog-card-image { grid-area:auto; }
    .club-directory[data-kind="events"] .catalog-card-image { min-height:110px;max-height:190px; }
    .event-date-rail { flex-direction:row;align-items:center;justify-content:flex-start;flex-wrap:wrap;border-inline-end:0;border-bottom:1px solid var(--lf-color-border); }
  }
  .catalog-locked-scope {padding:10px 14px;border:1px solid var(--lf-color-accent,#a88935);color:var(--public-gold);font-weight:800;min-height:44px;display:flex;align-items:center;}
  .event-card-facts { display:grid; gap:10px; margin:18px 0; padding:16px 0; border-block:1px solid var(--lf-color-accent,#65522d); font-size:13px; }
  .event-card-facts>div { display:grid; grid-template-columns:80px minmax(0,1fr); gap:10px; }
  .event-card-facts dt { color:var(--public-gold); font-weight:600; }
  .event-card-facts dd { margin:0; color:var(--lf-color-text,#eeeeee); overflow-wrap:anywhere; }

  .catalog-card-featured { font:700 .8rem/1.3 'Fira Sans',sans-serif;color:var(--lf-color-accent); }
  .event-card-facts>div{min-width:0}
  .event-card-facts dd{overflow-wrap:anywhere}
  .event-chip-filters{display:grid;gap:7px;border-block:1px solid var(--lf-color-border);padding-block:10px;}
  .event-chip-row{display:flex;align-items:center;flex-wrap:wrap;gap:4px 8px}
  .event-chip-heading{min-width:88px;color:var(--lf-color-muted,#a9a9a9);letter-spacing:.07em;font-weight:800;font-size:12px}
  .event-chip-row a{border-bottom:2px solid transparent;padding:8px 13px;min-height:44px;display:inline-flex;align-items:center;justify-content:center;color:var(--lf-color-text);text-decoration:none;font-size:13px;font-weight:700}
  .event-chip-row a:hover,.event-chip-row a:focus-visible{border-color:var(--public-gold);color:var(--public-gold)}
  .event-chip-row a:focus-visible{outline:3px solid var(--public-gold);outline-offset:2px}
  .event-chip-row a[aria-current="page"]{border-color:var(--public-gold);color:var(--public-gold)}
  .directory-combined-filters { border-bottom:1px solid var(--lf-color-border); }
  .directory-combined-filters summary { padding:12px 4px;min-height:44px;color:var(--lf-color-link);cursor:pointer; }
  @media(max-width:650px){.event-chip-row{gap:7px}.event-chip-heading{width:100%;min-width:unset}.event-chip-row a{font-size:12px;padding:9px 12px}}
</style>
