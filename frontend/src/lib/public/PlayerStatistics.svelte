<script lang="ts">
  import { recordedNumber } from './team-tables';
  import type { SectionStatistics } from './sections-types';
  let { statistics }: { statistics: SectionStatistics | null | undefined } = $props();
  const format = new Intl.NumberFormat('el-CY', { maximumFractionDigits: 2 });
  function average(value: string | number | null | undefined, appearances: string | number | null | undefined) {
    if (value == null || appearances == null || value === '' || appearances === '') return null;
    const total = recordedNumber(value);
    const matches = recordedNumber(appearances);
    return total !== null && matches !== null && matches > 0 ? format.format(total / matches) : null;
  }
  const groups = $derived([
    { title: 'Συμμετοχή', items: [
      ['Συμμετοχές', statistics?.appearances], ['Λεπτά', statistics?.minutes_played],
      ['Λεπτά ανά αγώνα', average(statistics?.minutes_played, statistics?.appearances)]
    ] },
    { title: 'Επίθεση', items: [
      ['Γκολ', statistics?.goals], ['Ασίστ', statistics?.assists],
      ['Γκολ ανά αγώνα', average(statistics?.goals, statistics?.appearances)],
      ['Ασίστ ανά αγώνα', average(statistics?.assists, statistics?.appearances)]
    ] },
    { title: 'Άμυνα και κάρτες', items: [
      ['Ανέπαφη εστία', statistics?.clean_sheets],
      ['Κίτρινες κάρτες', statistics?.yellow_cards], ['Κόκκινες κάρτες', statistics?.red_cards]
    ] }
  ].map(group => ({ ...group, items: group.items.filter(([, value]) =>
    value !== null && value !== undefined && value !== '') })).filter(group => group.items.length));
</script>
{#if groups.length}
  <div class="record-grid">
    {#each groups as group (group.title)}
      <section>
        <h3>{group.title}</h3>
        <dl aria-label={group.title}>
          {#each group.items as [label, value]}
            <div><dt>{label}</dt><dd>{value}</dd></div>
          {/each}
        </dl>
      </section>
    {/each}
  </div>
{:else}
  <p class="statistics-note">Δεν έχουν δημοσιευτεί στατιστικά για τον παίκτη.</p>
{/if}

<style>
  .record-grid {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,260px),1fr));gap:16px}
  section {min-width:0;padding:16px 20px;background:var(--lf-color-surface);border-top:2px solid var(--lf-color-accent)}
  h3 {margin:0 0 12px;font:700 22px/1.2 var(--club-display)}
  dl,dd {margin:0}
  dl div {display:flex;align-items:baseline;justify-content:space-between;gap:12px;padding:8px 0;border-top:1px solid var(--lf-color-border)}
  dt {color:var(--lf-color-muted)}
  dd {font:700 23px/1.1 var(--club-display);font-variant-numeric:tabular-nums;color:var(--lf-color-accent);overflow-wrap:anywhere}
</style>
