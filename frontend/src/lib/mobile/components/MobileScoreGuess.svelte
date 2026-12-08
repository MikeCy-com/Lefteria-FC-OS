<script lang="ts">
  import {untrack} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {validScore, type PredictionFixture} from '../fan-predictions.ts';
  import {greekDate} from '../../public/content.ts';

  let {fixture,controller}:{fixture:PredictionFixture;controller:MobileAuthController}=$props();
  const initial=untrack(()=>fixture);
  let saved=$state(initial.my_prediction), home=$state<number|undefined>(initial.my_prediction?.home_score ?? 0);
  let away=$state<number|undefined>(initial.my_prediction?.away_score ?? 0), locked=$state(initial.locked);
  let busy=$state(false), message=$state(''), error=$state('');
  const heading=$props.id();
  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (locked || busy || !validScore(home) || !validScore(away)) return;
    const guess={home_score:home,away_score:away};
    busy=true;error='';message='';
    try {
      await controller.saveFanPrediction(fixture.fixture_id,guess);
      saved=guess;message='Η πρόβλεψή σου αποθηκεύτηκε.';
    } catch (cause) {
      if (cause && typeof cause==='object' && 'status' in cause && cause.status===409) {
        home=saved?.home_score;away=saved?.away_score;
        locked=true;error='Οι προβλέψεις για αυτόν τον αγώνα έκλεισαν.';
      } else { error='Η αποθήκευση δεν επιβεβαιώθηκε. Δοκίμασε ξανά.'; }
    } finally {busy=false;}
  }
</script>
<form class="guess" onsubmit={submit} oninput={()=>{message='';error='';}} aria-labelledby={heading} data-testid="fan-score-guess">
  <header><small>{greekDate(fixture.match_date)} {fixture.match_time?.slice(0,5) ?? ''}</small>
    <h2 id={heading}>{locked ? 'Οι προβλέψεις έκλεισαν' : 'Πρόβλεψε το σκορ'}</h2></header>
  {#if !locked || saved}
    <div class="scores">
      <label>{fixture.home_team}<input type="number" inputmode="numeric" step="1" min="0" max="20"
        bind:value={home} required disabled={busy || locked} aria-label={'Γκολ · '+fixture.home_team}/></label>
      <span aria-hidden="true">–</span>
      <label>{fixture.away_team}<input type="number" inputmode="numeric" step="1" min="0" max="20"
        bind:value={away} required disabled={busy || locked} aria-label={'Γκολ · '+fixture.away_team}/></label>
    </div>
  {:else}<p>{fixture.home_team} – {fixture.away_team}</p><p>Δεν υπέβαλες πρόβλεψη.</p>{/if}
  {#if !locked}<button type="submit" disabled={busy || !validScore(home) || !validScore(away)}>{busy?'Αποθήκευση…':saved?'Ενημέρωση πρόβλεψης':'Υποβολή πρόβλεψης'}</button>{/if}
  {#if error}<p role="alert">{error}</p>{/if}{#if message}<p role="status">{message}</p>{/if}
</form>
<style>
  .guess {display:grid;gap:14px;min-width:0;padding:16px;border:1px solid var(--lf-line);border-top:2px solid var(--lf-accent);border-radius:12px;background:var(--lf-surface)}
  small {color:var(--lf-muted)}
  h2,p {margin:0}
  h2 {margin-top:4px;font:700 23px/1.1 var(--lf-heading)}
  .scores {display:grid;grid-template-columns:minmax(0,1fr) auto minmax(0,1fr);align-items:end;gap:12px;text-align:center}
  .scores>span {padding-bottom:12px}
  label {display:grid;justify-items:center;gap:6px;overflow-wrap:anywhere}
  input {width:4rem;max-width:100%;min-height:44px;text-align:center;border:1px solid var(--lf-line);border-radius:5px;background:var(--lf-bg);color:var(--lf-text);font:700 23px var(--lf-heading)}
  button {min-height:44px;padding:9px 16px;border:0;border-radius:6px;background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700}
</style>
