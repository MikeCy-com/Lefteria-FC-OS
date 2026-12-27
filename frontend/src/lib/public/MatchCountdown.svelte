<script lang="ts">
  import { fixtureCountdown, type FixtureClockFields } from './fixture-clock';
  let { fixture, now }: { fixture: FixtureClockFields; now: number | null } = $props();
  // Each surface already follows its own server snapshot. Never start a second
  // clock or infer a kick-off from the visitor's time zone.
  const remaining = $derived(fixture.status === 'Scheduled' && now !== null ? fixtureCountdown(fixture, now) : null);
  const units = ['Ημέρες', 'Ώρες', 'Λεπτά', 'Δευτ.'];
</script>

{#if remaining}
  <div class="kickoff-clock" role="timer" aria-label="Αντίστροφη μέτρηση μέχρι τη σέντρα" aria-live="off">
    <span class="clock-title">Μέχρι τη σέντρα</span>
    <div class="clock-parts">
      {#each remaining as number, index}
        <span><b>{String(number).padStart(2, '0')}</b>{units[index]}</span>
      {/each}
    </div>
  </div>
{/if}

<style>
  .kickoff-clock {
    display:flex;flex-wrap:wrap;justify-content:center;align-items:center;gap:12px 24px;
    padding:16px 8px;border-block-start:1px solid var(--lf-color-border,var(--lf-line));
    font-family:var(--club-display,var(--lf-heading));text-align:center;
  }
  .clock-title {font-size:1.125rem;font-weight:700;line-height:1.1;}
  .clock-parts {display:grid;grid-template-columns:repeat(4,minmax(0,1fr));width:min(100%,18rem);}
  .clock-parts span {
    display:grid;gap:4px;line-height:1.15;font-size:.875rem;overflow-wrap:anywhere;
    color:var(--lf-color-muted,var(--lf-muted));
  }
  .clock-parts span+span {border-inline-start:1px solid var(--lf-color-border,var(--lf-line));}
  b {color:var(--lf-color-accent,var(--lf-accent));font-size:clamp(1.5rem,2.4vw,2rem);font-variant-numeric:tabular-nums;}
</style>
