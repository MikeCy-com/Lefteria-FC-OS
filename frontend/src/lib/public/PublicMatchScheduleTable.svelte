<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import { onDestroy } from 'svelte';
  import { monthGrid } from './fixture-month';
  import { fixtureHistoryHref, type FixturePage, type FixtureFilters } from './fixture-history';
  import { displayedFinalScore } from './home-match-showcase';
  import PublicSectionHeading from './PublicSectionHeading.svelte';
  import type { PublicFixture } from './types';
  import { fixtureStatus, greekDate } from './content';
  import { fixturePublicLink } from './public-urls';
  import Icon from './PublicIcon.svelte';
  import TeamCrest from './TeamCrest.svelte';

  let { fixtures=[],history,base,now=null,kickoffById=new Map<string,string|null>(),clubName='ΛΕΥΤΕΡΙΑ FC',clubLogo=null,view='schedule' }: {
    history: FixturePage; base: string;
    fixtures:PublicFixture[]; now?: number|null; kickoffById?: Map<string,string|null>; clubName?:string; clubLogo?:string|null; view?: 'schedule' | 'results'
  } = $props();
  let pending = $state<FixtureFilters | null>(null);
  const filters = $derived(pending ?? history.filters);
  let competition = $derived(filters.competition);
  let season = $derived(filters.season);
  let query = $derived(filters.query);
  const calendar = $derived(history.filters.calendar);
  const activeDay = $derived(history.filters.day);
  const grid = $derived(calendar && history.filters.month ? monthGrid(history.filters.month) : null);
  const labels = $derived(Array.from({ length: Math.min(history.pageCount, 3) }, (_, index) =>
    Math.max(1, Math.min(history.page - 1, history.pageCount - 2)) + index));
  const pageLink = (page: number) => fixtureHistoryHref(base, history.filters, page) + '#team-fixture-list';
  let timer: ReturnType<typeof setTimeout>;
  let version = 0;
  let failed = $state(false);
  onDestroy(() => { clearTimeout(timer); version++; });

  // Keep the search field focused while the server filters the entire
  // directory. A previous response may not overwrite a newer draft.
  function apply(change: Partial<FixtureFilters>, typing = false) {
    clearTimeout(timer);
    failed = false;
    const next = { ...filters, ...change };
    pending = next;
    const request = ++version;
    async function navigate() {
      try {
        const { goto } = await import('$app/navigation');
        if (request === version)
          await goto(fixtureHistoryHref(base, next), { reset: false, replace: typing });
      } catch {
        if (request === version) failed = true;
      } finally {
        if (request === version) pending = null;
      }
    }
    if (typing) timer = setTimeout(navigate, 300);
    else void navigate();
  }
  function filter(change: Partial<FixtureFilters>, typing = false) {
    apply({ month: '', day: '', ...change }, typing);
  }
  function reset() {
    filter({ competition: '', season: '', query: '', calendar: false, cupOnly: false });
  }
</script>
<section id="team-fixture-list" class="reference-fixture-schedule" tabindex="-1" aria-labelledby="public-fixture-schedule-title" data-testid="reference-fixture-schedule">
  <header class="reference-fixture-header">
    <PublicSectionHeading id="public-fixture-schedule-title" eyebrow={clubName}>
      <Icon name="calendar" size={24} />
      <span>{view === 'results' ? 'ΑΠΟΤΕΛΕΣΜΑΤΑ ΑΓΩΝΩΝ' : 'ΠΡΟΓΡΑΜΜΑ ΑΓΩΝΩΝ'}</span>
    </PublicSectionHeading>
    <div class="reference-fixture-filters">
      <div class="calendar-switch" role="group" aria-label="Προβολή αγώνων">
        <button type="button" aria-pressed={!calendar} onclick={() => filter({calendar:false})}>Λίστα</button>
        <button type="button" aria-pressed={calendar} disabled={!history.matched && !calendar} data-testid="fixture-calendar-mode" onclick={() => filter({calendar:true})}>Ημερολόγιο</button>
      </div>
      <label class="fixture-search">Ομάδα ή γήπεδο
        <input type="search" bind:value={query} data-testid="fixture-search" maxlength="120"
          oninput={event => filter({query:event.currentTarget.value}, true)}
          onkeydown={event => { if (event.key === 'Enter') filter({query:event.currentTarget.value}); }} placeholder="Αναζήτηση αγώνα" />
      </label>
      <ChoiceSearch title="Διοργάνωση">
        <label>Διοργάνωση <select onchange={event => filter({competition:event.currentTarget.value})} bind:value={competition} aria-label="Φίλτρο διοργάνωσης" data-testid="fixture-competition">
          <option value="">Όλες</option>
          {#if competition && !history.competitions.includes(competition)}<option value={competition}>Μη διαθέσιμη διοργάνωση</option>{/if}
          {#each history.competitions as item (item)}<option value={item}>{item}</option>{/each}
        </select></label>
      </ChoiceSearch>
      <ChoiceSearch title="Περίοδος">
        <label>Περίοδος <select onchange={event => filter({season:event.currentTarget.value})} bind:value={season} aria-label="Φίλτρο περιόδου" data-testid="fixture-season">
          <option value="">Όλες</option>
          {#if season && !history.seasons.includes(season)}<option value={season}>Μη διαθέσιμη περίοδος</option>{/if}
          {#each history.seasons as item (item)}<option value={item}>{item}</option>{/each}
        </select></label>
      </ChoiceSearch>
      <button type="button" class="reset-fixtures" data-testid="fixture-reset" disabled={!competition && !season && !query && !calendar && !filters.cupOnly}
        onclick={reset}>
        <Icon name="close" size={15}/>Καθαρισμός
      </button>
    </div>
  </header>
  {#if failed}<p role="alert">Η ανανέωση των αγώνων απέτυχε. Δοκιμάστε ξανά.</p>{/if}
  {#if calendar && grid}
    <section class="calendar" aria-label="Ημερολόγιο αγώνων" data-testid="fixture-calendar">
      <div class="month-nav">
        <div>
          <button type="button" aria-label="Προηγούμενος μήνας με αγώνες" disabled={!history.previousMonth} onclick={() => filter({month:history.previousMonth ?? ''})}>‹</button>
          <h3 aria-live="polite">{grid.label}</h3>
          <button type="button" aria-label="Επόμενος μήνας με αγώνες" disabled={!history.nextMonth} onclick={() => filter({month:history.nextMonth ?? ''})}>›</button>
        </div>
        <p>Επίλεξε μια φωτισμένη ημέρα για τους αγώνες της.</p>
        <button type="button" class="month-reset" disabled={!activeDay} onclick={() => apply({day:''})}>Όλος ο μήνας</button>
      </div>
      <div class="day-grid">
        {#each ['Δε','Τρ','Τε','Πε','Πα','Σα','Κυ'] as weekday}<strong aria-hidden="true">{weekday}</strong>{/each}
        {#each Array(grid.offset) as _}<span aria-hidden="true"></span>{/each}
        {#each grid.days as date, i (date)}
          {@const count = history.dayCounts[date]}
          {#if count}
            <button type="button" aria-label={greekDate(date) + ', ' + count + (count === 1 ? ' αγώνας' : ' αγώνες')}
              data-date={date} aria-pressed={activeDay === date} onclick={() => apply({day:activeDay === date ? '' : date})}>
              {i+1}
            </button>
          {:else}<span aria-hidden="true">{i+1}</span>{/if}
        {/each}
      </div>
    </section>
  {/if}
  <div class="reference-fixture-scroll" aria-busy={!!pending}>
    <!-- svelte-ignore a11y_no_redundant_roles (Preserve table semantics when CSS changes display on compact screens.) -->
    <table role="table">
      <caption class="sr-only">Δημοσιευμένοι αγώνες και αποτελέσματα {clubName}</caption>
      <thead><tr><th scope="col">ΗΜΕΡΟΜΗΝΙΑ</th><th scope="col">ΔΙΟΡΓΑΝΩΣΗ</th>
        <th scope="col">ΑΓΩΝΑΣ</th><th scope="col">ΓΗΠΕΔΟ</th><th scope="col">ΩΡΑ</th><th scope="col">ΚΑΤΑΣΤΑΣΗ</th></tr></thead>
      <!-- svelte-ignore a11y_no_redundant_roles (Keep rowgroup semantics with display:block.) -->
      <tbody role="rowgroup">
        {#each fixtures as fixture (fixture.id)}
          <!-- svelte-ignore a11y_no_redundant_roles (Keep row semantics with display:grid.) -->
          <tr class="fixture-schedule-row" role="row">
            <td class="fixture-date-col" role="cell"><time datetime={fixture.match_date}>{greekDate(fixture.match_date)}</time></td>
            <td class="fixture-competition-col" role="cell"><span class="fixture-chip">{fixture.competition || 'ΑΓΩΝΑΣ'}</span></td>
            <th scope="row" role="rowheader" class="fixture-pair-col">
              <a href={fixturePublicLink(fixture)} aria-label={`Πληροφορίες αγώνα ${fixture.home_team} με ${fixture.away_team}`}>
                <span class="fixture-club"><TeamCrest name={fixture.home_team} logo={fixture.home_team_logo} {clubName} {clubLogo}/>{fixture.home_team}</span>
                <span class="fixture-vs">{(['Completed','Live','Half Time'].includes(fixture.status) ? displayedFinalScore(fixture) : null) ?? (fixture.status === 'Completed' ? '—' : 'VS')}</span>
                <span class="fixture-club"><TeamCrest name={fixture.away_team} logo={fixture.away_team_logo} {clubName} {clubLogo}/>{fixture.away_team}</span>
              </a>
            </th>
            <td class="fixture-venue-col" role="cell"><span class="fixture-compact-icon" aria-hidden="true"><Icon name="pin" size={14}/></span>{fixture.venue || '—'}</td>
            <td class="fixture-time-col" role="cell"><span class="fixture-compact-icon" aria-hidden="true"><Icon name="clock" size={14}/></span>{fixture.match_time || '—'}</td>
            <td class="fixture-status-col" role="cell">
              <a class="fixture-status" href={fixturePublicLink(fixture)}>{fixtureStatus(fixture, now, kickoffById.get(fixture.id))}</a>
              {#if fixturePublicLink(fixture)}
                <a class="fixture-compact-detail" href={fixturePublicLink(fixture)}>Λεπτομέρειες <Icon name="arrow" size={16}/></a>
              {/if}
            </td>
          </tr>
        {:else}
          <tr><td colspan="6" class="fixture-empty">{query || competition || season || filters.cupOnly
            ? 'Δεν υπάρχουν δημοσιευμένοι αγώνες για τα επιλεγμένα φίλτρα.'
            : view === 'results' ? 'Δεν έχουν δημοσιευτεί αποτελέσματα.' : 'Δεν έχουν δημοσιευτεί αγώνες.'}</td></tr>
        {/each}
      </tbody>
    </table>
  </div>
  <div class="fixture-page-footer">
    <p class="fixture-counter" role="status" aria-live="polite" data-testid="fixture-counter">
      {#if pending}
        Ανανέωση αγώνων…
      {:else}
        {history.pageCount > 1 ? (history.offset + 1) + '–' + (history.offset + fixtures.length) + ' από ' : ''}{history.visible} {history.visible === 1 ? 'αγώνας' : 'αγώνες'}
        {#if calendar && history.visible !== history.matched}{' · ' + history.matched + ' σε όλους τους μήνες'}{/if}
        {#if history.matched !== history.total}{' · ' + history.total + ' συνολικά'}{/if}
      {/if}
    </p>
    {#if history.pageCount > 1}
      <nav class="fixture-pages" aria-label="Σελίδες αγώνων" data-testid="fixture-pagination">
        {#if history.page > 1}
          <a rel="prev" href={pageLink(history.page - 1)} aria-label="Προηγούμενη σελίδα">‹</a>
        {/if}
        {#if labels[0] > 1}<a class="fixture-boundary" href={pageLink(1)} aria-label="Πρώτη σελίδα">1</a>{/if}
        {#each labels as page (page)}
          <a href={pageLink(page)} aria-current={page === history.page ? 'page' : undefined}
            aria-label={'Σελίδα ' + page + ' από ' + history.pageCount}>{page}</a>
        {/each}
        {#if labels.at(-1) !== history.pageCount}
          <a class="fixture-boundary" href={pageLink(history.pageCount)} aria-label="Τελευταία σελίδα">{history.pageCount}</a>
        {/if}
        {#if history.page < history.pageCount}
          <a rel="next" href={pageLink(history.page + 1)} aria-label="Επόμενη σελίδα">›</a>
        {/if}
      </nav>
    {/if}
  </div>
</section>
<style>
  .reference-fixture-schedule{border-block:1px solid var(--lf-color-border,#595955);background:var(--lf-color-bg,#0b0d0e);color:var(--lf-color-text,#fafafa);margin:18px 0 0;min-width:0}
  .reference-fixture-header{min-height:56px;display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:12px;padding:14px 0;border-bottom:2px solid var(--lf-color-accent,#f6bb38)}
  .reference-fixture-schedule {container-type:inline-size;scroll-margin-top:calc(var(--public-header,64px) + 16px)}
  .reference-fixture-filters{display:flex;align-items:end;flex-wrap:wrap;gap:12px;min-width:0}
  .reference-fixture-filters label{display:grid;min-width:0;gap:6px;font-size:14px;color:var(--lf-color-muted)}
  .reference-fixture-filters select{max-width:220px;min-height:44px;min-width:120px;border:1px solid var(--lf-color-border);border-radius:var(--club-button-radius);background:var(--lf-color-surface);color:var(--lf-color-text);padding:6px 10px;font-size:16px}
  .reset-fixtures{display:flex;align-items:center;gap:6px;min-height:44px;font-weight:700;color:var(--lf-color-accent)}
  .reset-fixtures:disabled{color:var(--lf-color-muted);cursor:default}
  .reference-fixture-scroll{padding:7px 0 9px}
  table{border-collapse:collapse;width:100%;font-size:13px;text-align:left}
  thead{border-bottom:1px solid var(--lf-color-border,#666666)}
  thead th{padding:12px 8px;font:800 13px 'Fira Sans Extra Condensed',sans-serif;color:var(--lf-color-accent,#f6bb38);white-space:nowrap}
  tbody tr{border-bottom:1px solid var(--lf-color-border,#373838)}
  tbody tr:hover{background:color-mix(in srgb,var(--lf-color-accent,#f6bb38) 5.098%,transparent)}
  tbody :is(th,td){padding:12px 8px;vertical-align:middle;font-size:14px;overflow-wrap:anywhere}
  .fixture-chip{color:var(--lf-color-accent);font:700 14px var(--club-display);overflow-wrap:anywhere}
  .fixture-pair-col a{display:flex;align-items:center;justify-content:space-between;gap:10px;min-height:44px;text-decoration:none;color:var(--lf-color-text,#ffffff)}
  .fixture-club{display:inline-flex;align-items:center;gap:9px;min-width:0;flex:1;font:700 15px var(--club-display)}
  .fixture-club:last-child{justify-content:flex-end}
  .fixture-club :global(.public-team-crest){width:38px;height:38px;flex:none}
  .fixture-club :global(.public-team-initials){display:grid;place-items:center;font-size:13px;border:1px solid var(--lf-color-border);border-radius:50%}
  .fixture-vs{font:800 18px var(--club-display);min-width:46px;text-align:center;white-space:nowrap}
  .fixture-status{display:inline-flex;align-items:center;gap:7px;color:var(--lf-color-muted);font:700 14px var(--club-display);min-height:44px}
  .fixture-status[href]:is(:focus-visible,:hover) {color:var(--lf-color-accent)}
  .fixture-status::before{content:"";width:6px;height:6px;background:var(--lf-color-accent);border-radius:50%}
  .fixture-compact-detail{display:none}
  .fixture-compact-icon{display:none}
  .fixture-page-footer {display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:12px;padding-block:10px}
  .fixture-pages {display:flex;flex-wrap:wrap;align-items:center;gap:4px}
  .fixture-pages a {display:grid;place-items:center;min-height:44px;min-width:44px;padding-inline:6px;border:1px solid var(--lf-color-border);color:var(--lf-color-text);font-weight:700;font-variant-numeric:tabular-nums}
  .fixture-pages [aria-current] {background:var(--lf-color-accent);color:var(--lf-color-on-accent)}
  .fixture-pages a:is(:hover,:focus-visible) {outline:2px solid var(--lf-color-accent);outline-offset:1px}
  .fixture-pages [rel] {font-size:24px}
  @container (max-width:370px) { .fixture-pages .fixture-boundary {display:none} }
  .fixture-counter{margin:0;padding:6px 0 12px;font-size:14px;color:var(--lf-color-muted)}
  .fixture-empty{text-align:center;padding:25px!important;color:var(--lf-color-text,#d3d3d3)}
  @container (max-width:960px){
    .reference-fixture-filters{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));width:100%;row-gap:4px}
    .reference-fixture-filters select{min-width:0;max-width:100%;width:100%}
    .reset-fixtures{grid-column:1/-1;justify-self:end}
    .fixture-club {font-size:15px;flex-direction:column;text-align:center;overflow-wrap:anywhere}
    .fixture-club :global(.public-team-crest){width:44px;height:44px}
    .fixture-vs {font-size:21px;color:var(--lf-color-accent)}
    .reference-fixture-header{align-items:flex-start}
    table,tbody{display:block}
    thead{position:absolute;width:1px;height:1px;overflow:hidden;clip-path:inset(50%);white-space:nowrap}
    .fixture-schedule-row{display:grid;grid-template-columns:minmax(0,1.3fr) minmax(0,1fr);grid-template-areas:'date competition' 'clubs clubs' 'venue time' 'status status';gap:10px 12px;padding:16px 8px;overflow-wrap:anywhere}
    .fixture-schedule-row :is(td,th){display:block;padding:0;min-width:0}
    .fixture-date-col{grid-area:date}
    .fixture-competition-col{grid-area:competition;text-align:end}
    .fixture-pair-col{grid-area:clubs}
    .fixture-pair-col a{padding:8px 0;border-block:1px solid var(--lf-color-border,#373838)}
    .fixture-venue-col{grid-area:venue}
    .fixture-time-col{grid-area:time;text-align:end}
    .fixture-status-col{grid-area:status}
    .fixture-compact-icon{display:inline-flex;vertical-align:middle;margin-inline-end:5px;color:var(--lf-color-accent,#f6bb38)}
    .fixture-schedule-row .fixture-status-col{display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:8px}
    .fixture-compact-detail{display:inline-flex;align-items:center;gap:8px;min-height:44px;color:var(--lf-color-accent);font-weight:700}
    .fixture-empty{display:block}
  }
  @container (min-width:961px) {
    .fixture-pair-col a[href]::after{content:"↗";color:var(--lf-color-accent)}
    .fixture-pair-col a[href]:is(:focus-visible,:hover) {color:var(--lf-color-accent)}
  }
  .fixture-search input {width:100%;max-width:230px;min-width:0;min-height:44px;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);color:inherit;font:inherit;font-size:16px;padding:8px 10px}
  .calendar-switch,.month-nav div {display:flex;align-items:center}
  .calendar-switch button,.month-nav button {display:inline-flex;align-items:center;justify-content:center;min-height:44px;min-width:44px;padding:6px 12px;border:1px solid var(--lf-color-border);font-weight:700;color:inherit}
  .calendar-switch [aria-pressed=true],.day-grid button[aria-pressed=true] {background:var(--lf-color-accent);color:var(--lf-color-on-accent);border-color:var(--lf-color-accent)}
  .calendar {display:grid;grid-template-columns:minmax(235px,1fr) minmax(0,2fr);align-items:center;gap:clamp(16px,4cqw,60px);padding:24px 2%;background:var(--lf-color-surface);border-bottom:1px solid var(--lf-color-border)}
  .month-nav div {justify-content:space-between;gap:8px}
  .month-nav div button {font-size:26px;line-height:1}
  .month-nav h3 {margin:0;font:800 clamp(18px,2.1cqw,28px)/1.2 var(--club-display);text-align:center}
  .month-nav p {margin:12px 0;color:var(--lf-color-muted);font-size:14px}
  .month-nav button:disabled,.calendar-switch button:disabled {opacity:.55}
  .day-grid {display:grid;grid-template-columns:repeat(7,minmax(0,1fr));gap:4px;text-align:center;font-variant-numeric:tabular-nums}
  .day-grid strong {font-size:13px;margin:0 0 6px}
  .day-grid span,.day-grid button {display:grid;place-items:center;min-height:44px;color:var(--lf-color-muted)}
  .day-grid button {border:1px solid var(--lf-color-accent);color:var(--lf-color-accent);font-weight:800;background:var(--lf-color-bg)}
  .calendar button:enabled:hover,.calendar-switch button:enabled:hover {border-color:var(--lf-color-accent);text-decoration:underline}
  @container (max-width:960px) {
    .fixture-search,.calendar-switch {grid-column:1/-1}
    .fixture-search input {max-width:none}
    .calendar-switch button {flex:1}
    .reference-fixture-filters {row-gap:12px}
  }
  @container (max-width:670px) {
    .calendar {grid-template-columns:minmax(0,1fr);padding:16px 0}
    .month-nav {padding-inline:6px}
    .month-nav p {margin:8px 0}
    .day-grid {gap:2px}
    .day-grid button {padding:0}
  }
</style>
