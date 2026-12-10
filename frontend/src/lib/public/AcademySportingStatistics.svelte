<script lang="ts">
  import type { AcademySportingProfile, AcademyOfficialTotals } from './academy-sporting-profile';
  import PublicIcon from './PublicIcon.svelte';
  let { profile }: { profile: AcademySportingProfile } = $props();

  const format = new Intl.NumberFormat('el-CY', { maximumFractionDigits: 1 });
  const panels = $derived([
    ...(profile.current_season ? [{ key: 'season', title: 'Σεζόν ' + profile.current_season.name,
      totals: profile.current_season.statistics }] : []),
    { key: 'verified', title: 'Σύνολο επαληθευμένων αγώνων', totals: profile.all_verified }
  ]);

  function metrics(totals: AcademyOfficialTotals) {
    return [
      { label: 'Συμμετοχές', value: totals.appearances },
      { label: 'Λεπτά συμμετοχής', value: totals.minutes_played },
      { label: 'Γκολ', value: totals.goals },
      { label: 'Ασίστ', value: totals.assists },
      { label: 'Μέσος χρόνος συμμετοχής (λεπτά)', value: totals.average_minutes }
    ];
  }
</script>

<div class="academy-record" data-testid="academy-sporting-profile">
  <p class="coverage">Επιβεβαιωμένα στοιχεία από δημοσιευμένους επίσημους αγώνες του νέου συστήματος. Δεν περιλαμβάνεται το μη επαληθευμένο ιστορικό.</p>
  {#each panels as panel (panel.key)}
    <section class="record-panel" aria-labelledby={'academy-record-' + panel.key} data-testid={'academy-record-' + panel.key}>
      <header>
        <h3 id={'academy-record-' + panel.key}>{panel.title}</h3>
        <p>{format.format(panel.totals.verified_matches)} από {format.format(panel.totals.observed_matches)} καταγεγραμμένους αγώνες με επιβεβαιωμένα ατομικά στοιχεία</p>
      </header>
      {#if panel.totals.verified_matches === 0}
        <p class="status">Δεν υπάρχουν ακόμη επιβεβαιωμένα ατομικά στατιστικά για αυτή την περίοδο.</p>
      {:else}
        {#if panel.totals.statistics_incomplete}<p class="status">Τα στοιχεία είναι μερικά· εκκρεμεί επιβεβαίωση για ορισμένους αγώνες.</p>{/if}
        <dl class="record-metrics" aria-label="Αγωνιστικά στατιστικά">
          {#each metrics(panel.totals) as metric (metric.label)}
            <div>
              <dt>{metric.label}</dt>
              <dd>{#if metric.value === null}<span class="metric-unavailable">Μη διαθέσιμο</span>{:else}{format.format(metric.value)}{/if}</dd>
            </div>
          {/each}
        </dl>
      {/if}
      {#if panel.totals.player_of_the_game !== null || panel.totals.hat_tricks !== null}
        <h4>Σημαντικές διακρίσεις</h4>
        <dl class="record-awards">
          {#if panel.totals.player_of_the_game !== null}
            <div data-testid="academy-mvp-count">
              <dt><span class="award-icon"><PublicIcon name="trophy" size={26}/></span>Παίκτης του Αγώνα</dt><dd>{format.format(panel.totals.player_of_the_game)}</dd>
            </div>
          {/if}
          {#if panel.totals.hat_tricks !== null}
            <div data-testid="academy-hat-tricks-count">
              <dt><span class="award-icon"><PublicIcon name="target" size={26}/></span>Hat-trick</dt><dd>{format.format(panel.totals.hat_tricks)}</dd>
            </div>
          {/if}
        </dl>
        {#if panel.totals.closed_award_matches > 0}
          <p class="award-note">Οι διακρίσεις Παίκτης του Αγώνα προέρχονται από ολοκληρωμένες ψηφοφορίες. Σε ισοψηφία, η διάκριση μπορεί να απονεμηθεί σε περισσότερους παίκτες.</p>
        {/if}
      {/if}
    </section>
  {/each}
</div>

<style>
  .academy-record { display: grid; gap: clamp(20px,3vw,32px); min-width: 0; }
  .coverage, .status, .award-note, header p { color: var(--lf-color-muted); line-height: 1.55; margin: 0; overflow-wrap: anywhere; }
  .coverage { max-width: 75ch; font-size: .9rem; }
  .record-panel { min-width: 0; display: grid; gap: 16px; padding-block-start: 20px; border-block-start: 1px solid var(--lf-color-border); }
  header { display: grid; gap: 5px; }
  h3,h4 { margin: 0; color: var(--lf-color-text); font-family: var(--club-display); font-weight: 700; overflow-wrap: anywhere; }
  h3 { font-size: clamp(1.35rem,2.4vw,1.9rem); }
  h4 { margin-block-start: 4px; font-size: 1.15rem; }
  header p,.award-note { font-size: .84rem; }
  .record-metrics,.record-awards { display: grid; gap: 10px; margin: 0; }
  .record-metrics { grid-template-columns: repeat(auto-fit,minmax(min(150px,100%),1fr)); }
  .record-metrics > div { min-width: 0; display: flex; flex-direction: column-reverse; justify-content: flex-end; gap: 9px; padding: 14px; background: var(--lf-color-surface); border-block-start: 2px solid var(--public-gold); }
  dt { color: var(--lf-color-muted); font-weight: 600; font-size: .86rem; line-height: 1.35; overflow-wrap: anywhere; }
  dd { color: var(--lf-color-text); font: 800 clamp(1.5rem,3vw,2.5rem)/1.1 var(--club-display); margin: 0; font-variant-numeric: tabular-nums; overflow-wrap: anywhere; }
  .record-awards { grid-template-columns: repeat(auto-fit,minmax(min(210px,100%),1fr)); }
  .record-awards > div { display: grid; grid-template-columns: minmax(0,1fr) auto; align-items: center; gap: 10px; min-width: 0; padding: 12px 14px; border: 1px solid var(--lf-color-border); }
  .record-awards dt { display: flex; align-items: center; gap: 10px; }
  .award-icon { flex: 0 0 auto; }
  .metric-unavailable { font-size: .85rem; font-weight: 600; }
  .award-icon,.record-awards dd { color: var(--public-gold); }
  @media(max-width:600px) {
    .record-metrics { grid-template-columns: repeat(2,minmax(0,1fr)); }
    .record-metrics > div { padding: 11px; }
    .record-awards { grid-template-columns: minmax(0,1fr); }
  }
</style>
