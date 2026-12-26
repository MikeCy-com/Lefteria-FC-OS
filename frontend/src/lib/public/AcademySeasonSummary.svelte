<script lang="ts">
  import type { AcademySeasonRecord } from './academy-season-record';
  import { greekDate } from './content';
  import PublicSectionHeading from './PublicSectionHeading.svelte';

  let { record, groupName, available }: { record: AcademySeasonRecord | null; groupName: string; available: boolean } = $props();
  const categories = [
    ['total', 'Σύνολο'], ['friendly', 'Φιλικά'], ['competitive', 'Επίσημα'], ['other', 'Άλλοι αγώνες']
  ] as const;
  const metrics = [
    ['played', 'Αγώνες'], ['wins', 'Νίκες'], ['draws', 'Ισοπαλίες'], ['losses', 'Ήττες'],
    ['goalsFor', 'Γκολ υπέρ'], ['goalsAgainst', 'Γκολ κατά']
  ] as const;
  const outcomes = { W: 'Νίκη', D: 'Ισοπαλία', L: 'Ήττα' };
  let selected = $state<keyof AcademySeasonRecord['records']>('total');
  const summary = $derived(record?.records[selected]);
  const incomplete = $derived(record && (record.partial || record.unassigned > 0 ||
    (selected !== 'total' && record.uncategorized > 0)));
</script>

<section class="public-section academy-season-record" aria-labelledby="season-record-heading" data-testid="group-season-record">
  <PublicSectionHeading id="season-record-heading" eyebrow={record ? 'Σεζόν ' + record.season : groupName} title="Απολογισμός αγώνων" />
  {#if !record || !summary}
    <p role="status">{available ? 'Δεν έχει επιβεβαιωθεί η τρέχουσα σεζόν της Ακαδημίας.' : 'Ο απολογισμός αγώνων δεν είναι προσωρινά διαθέσιμος.'}</p>
  {:else}
    <div class="record-filters" role="group" aria-label="Κατηγορία αγώνων">
      {#each categories as [category,label] (category)}
        <button type="button" aria-pressed={selected === category} aria-controls="season-record-totals" onclick={() => selected = category}>{label}</button>
      {/each}
    </div>
    <dl id="season-record-totals" class="record-metrics" aria-label={'Απολογισμός ' + groupName + ' · ' + record.season}>
      {#each metrics as [key,label] (key)}
        <div>
          <dt>{label}</dt>
          <dd data-stat={key}>{(summary.played === 0 && incomplete) ||
            (key !== 'played' && summary.unrecorded > 0 && summary.unrecorded === summary.played) ? '—' : summary[key]}</dd>
        </div>
      {/each}
    </dl>
    {#if summary.unrecorded}
      <p class="record-note" data-testid="season-unrecorded">Επιβεβαιωμένα αποτελέσματα: {summary.played - summary.unrecorded} από {summary.played}. Στους υπόλοιπους αγώνες λείπει το σκορ ή η ένδειξη εντός/εκτός έδρας.</p>
    {/if}
    {#if record.unassigned}
      <p class="record-note" data-testid="season-unassigned">Αγώνες του τμήματος χωρίς επιβεβαιωμένη σεζόν: {record.unassigned}. Δεν περιλαμβάνονται στον απολογισμό.</p>
    {/if}
    {#if record.uncategorized}
      <p class="record-note" data-testid="season-uncategorized">Αγώνες της σεζόν χωρίς δημοσιευμένη κατηγορία: {record.uncategorized}. Περιλαμβάνονται στο σύνολο.</p>
    {/if}
    {#if record.partial}
      <p class="record-note" data-testid="season-source-partial">Τα δημοσιευμένα στοιχεία της Ακαδημίας είναι ελλιπή. Ο απολογισμός καλύπτει τους διαθέσιμους αγώνες.</p>
    {/if}
    {#if summary.recent.length}
      <h3>Πρόσφατη φόρμα</h3>
      <ol class="recent-results">
        {#each summary.recent as match}
          <li>
            {#snippet result()}
              <span class="outcome" data-outcome={match.outcome}>{outcomes[match.outcome]}</span>
              <span class="teams">{match.home} – {match.away}</span>
              <strong class="score">{match.homeScore} – {match.awayScore}</strong>
              <time datetime={match.date}>{greekDate(match.date)}</time>
            {/snippet}
            {#if match.href}<a href={match.href}>{@render result()}</a>
            {:else}<div>{@render result()}</div>{/if}
          </li>
        {/each}
      </ol>
    {:else if !summary.played && !incomplete}
      <p class="record-note">Δεν υπάρχουν δημοσιευμένοι ολοκληρωμένοι αγώνες σε αυτή την κατηγορία.</p>
    {/if}
  {/if}
</section>

<style>
  .academy-season-record { color:var(--lf-color-text); background:var(--lf-color-bg); }
  .record-filters { display:flex; flex-wrap:wrap; gap:6px; margin:20px 0; }
  .record-filters button { min-height:44px; padding:6px 14px; font:inherit; color:inherit; border:1px solid var(--lf-color-border); background:transparent; cursor:pointer; }
  .record-filters button[aria-pressed="true"] { background:var(--lf-color-accent); color:var(--lf-color-on-accent,#111); border-color:var(--lf-color-accent); }
  .record-filters button:focus-visible,.recent-results a:focus-visible { outline:2px solid var(--lf-color-accent); outline-offset:2px; }
  .record-metrics { display:grid; grid-template-columns:repeat(6,minmax(0,1fr)); gap:12px; padding:16px 0; margin:0; border-block:1px solid var(--lf-color-border); }
  .record-metrics dt,.recent-results time,.record-note { color:var(--lf-color-muted); }
  .record-metrics dd { margin:4px 0 0; font:700 1.9rem/1 var(--club-font-display); font-variant-numeric:tabular-nums; }
  .record-note { margin:10px 0; }
  h3 { margin:24px 0 8px; }
  .recent-results { list-style:none; padding:0; margin:0; }
  .recent-results li { border-bottom:1px solid var(--lf-color-border); }
  .recent-results li > :is(a,div) { display:grid; grid-template-columns:5rem minmax(0,1fr) auto minmax(9rem,auto); align-items:center; gap:12px; min-height:48px; padding:8px 0; color:inherit; }
  .recent-results .teams { overflow-wrap:anywhere; }
  .recent-results a { text-decoration:none; }
  .recent-results a .teams { text-decoration:underline; text-underline-offset:3px; }
  .outcome { font-weight:700; }
  .score { white-space:nowrap; }
  .recent-results time { text-align:right; }
  @media (max-width:650px) {
    .record-filters {margin:12px 0;gap:8px}
    .record-filters button {flex:auto;padding-inline:8px}
    .record-metrics {grid-template-columns:repeat(2,minmax(0,1fr));gap:var(--lf-layout-card-gap,8px);padding:0;border:none}
    .record-metrics div {display:flex;justify-content:space-between;align-items:center;gap:8px;padding:10px;background:var(--lf-color-surface);border:1px solid var(--lf-color-border)}
    .record-metrics dt {line-height:1.2;overflow-wrap:anywhere}
    .record-metrics dd {margin:0;font-size:1.4rem}
    .recent-results li > :is(a,div) { grid-template-columns:4.4rem minmax(0,1fr) auto; gap:3px 8px; }
    .recent-results time { grid-column:2 / -1; text-align:left; font-size:.85em; }
  }
</style>
