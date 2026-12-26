<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {PredictionFixture} from '../fan-predictions.ts';

  let {controller,fixtureId}:{controller:MobileAuthController;fixtureId:string}=$props();
  let receipt=$state<PredictionFixture|null>(null), loading=$state(true), failed=$state(false);
  let active=false;
  const title=$props.id();

  async function load() {
    loading=true;failed=false;
    try {
      const [fixture]=await controller.getFanPredictionFixtures(fixtureId);
      if (active) receipt=fixture?.fixture_id===fixtureId && fixture.locked && fixture.my_prediction ? fixture : null;
    } catch {
      if (active) failed=true;
    } finally {
      if (active) loading=false;
    }
  }
  onMount(()=>{active=true;void load();return ()=>{active=false;};});
</script>

{#if loading}
  <p role="status">Φόρτωση πρόβλεψης…</p>
{:else if failed}
  <div class="receipt" data-testid="fan-match-prediction-error">
    <p role="alert">Δεν ήταν δυνατή η φόρτωση της πρόβλεψής σου.</p>
    <button type="button" onclick={()=>void load()}>Δοκίμασε ξανά</button>
  </div>
{:else if receipt?.my_prediction}
  <section class="receipt" data-testid="fan-match-saved-prediction" aria-labelledby={title}>
    <header>
      <h2 id={title}>Η πρόβλεψή σου</h2>
      <small>Αποθηκευμένη · Κλειδωμένη</small>
    </header>
    <p class="score"><span>{receipt.home_team}</span><strong>{receipt.my_prediction.home_score} – {receipt.my_prediction.away_score}</strong><span>{receipt.away_team}</span></p>
  </section>
{/if}
<style>
  .receipt {display:grid;gap:12px;min-width:0;padding:14px;border:1px solid var(--lf-line);border-radius:var(--lf-radius);background:var(--lf-surface)}
  header{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:6px}
  small{color:var(--lf-muted)}
  h2,p {margin:0}
  h2 {font:700 22px/1.15 var(--lf-heading)}
  .score {display:grid;grid-template-columns:minmax(0,1fr) auto minmax(0,1fr);align-items:center;text-align:center;gap:8px;overflow-wrap:anywhere;font-weight:600}
  .score strong {background:var(--lf-accent-wash);color:var(--lf-accent-bright);padding:8px 12px;white-space:nowrap;font:700 25px/1.1 var(--lf-heading);font-variant-numeric:tabular-nums}
  button {width:fit-content;min-height:44px;padding:0 10px;border:1px solid var(--lf-line);border-radius:6px;background:var(--lf-bg);color:var(--lf-text)}
</style>
