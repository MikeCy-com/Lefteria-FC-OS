<script lang="ts">
  import {untrack} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import {validScore, type PredictionFixture} from '../fan-predictions.ts';
  import {greekDate} from '../../public/content.ts';

  let {fixture,controller,onLocked}:{fixture:PredictionFixture;controller:MobileAuthController;onLocked?:(closed:PredictionFixture)=>void}=$props();
  const initial=untrack(()=>fixture);
  type Side = 'home' | 'away';
  let saved=$state(initial.my_prediction), locked=$state(initial.locked);
  let goals=$state<Record<Side,number|undefined>>({
    home:initial.my_prediction?.home_score ?? 0, away:initial.my_prediction?.away_score ?? 0
  });
  let busy=$state(false), message=$state(''), error=$state('');
  const heading=$props.id();
  const changed=$derived(!locked && (goals.home!==(saved?.home_score??0) || goals.away!==(saved?.away_score??0)));
  function restore(){
    goals={home:saved?.home_score??0,away:saved?.away_score??0};
    clearFeedback();
    document.getElementById(heading+'-home')?.focus();
  }

  function clearFeedback() {
    error='';
    message='';
  }
  function adjust(side:Side,delta:number) {
    if (locked || busy) return;
    goals[side]=Math.max(0,Math.min(20,Math.trunc(goals[side] ?? 0)+delta));
    clearFeedback();
  }
  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (locked || busy || !validScore(goals.home) || !validScore(goals.away)) return;
    const guess={home_score:goals.home,away_score:goals.away};
    busy=true;clearFeedback();
    try {
      await controller.saveFanPrediction(fixture.fixture_id,guess);
      saved=guess;message='Η πρόβλεψή σου αποθηκεύτηκε.';
    } catch (cause) {
      if (cause && typeof cause==='object' && 'status' in cause && cause.status===409) {
        goals.home=saved?.home_score;goals.away=saved?.away_score;
        locked=true;error='Οι προβλέψεις για αυτόν τον αγώνα έκλεισαν.';
        onLocked?.(fixture);
      } else { error='Η αποθήκευση δεν επιβεβαιώθηκε. Δοκίμασε ξανά.'; }
    } finally {busy=false;}
  }
</script>

{#snippet score(side:Side,team:string)}
  <div class="team">
    <label for={heading+'-'+side}>{team}</label>
    <div class="stepper">
      <button type="button" aria-label={'Μείωση γκολ · '+team} disabled={busy || locked || (goals[side] ?? 0)<=0} onclick={()=>adjust(side,-1)}>−</button>
      <input id={heading+'-'+side} type="number" inputmode="numeric" step="1" min="0" max="20" required
        bind:value={goals[side]} disabled={busy || locked} aria-label={'Γκολ · '+team}/>
      <button type="button" aria-label={'Αύξηση γκολ · '+team} disabled={busy || locked || (goals[side] ?? 0)>=20} onclick={()=>adjust(side,1)}>+</button>
    </div>
  </div>
{/snippet}

<form class="guess" class:locked onsubmit={submit} oninput={clearFeedback} aria-labelledby={heading} data-testid="fan-score-guess">
  <header>
    <div class="fixture-info">
      <time datetime={fixture.match_date}>{greekDate(fixture.match_date)} {fixture.match_time?.slice(0,5) ?? ''}</time>
      {#if fixture.competition}<span>{fixture.competition}</span>{/if}
    </div>
    <h2 id={heading}>{locked ? 'Οι προβλέψεις έκλεισαν' : 'Πρόβλεψε το σκορ'}</h2>
    {#if fixture.venue}<small>{fixture.venue}</small>{/if}
  </header>
  {#if !locked || saved}
    <div class="scores">
      {@render score('home',fixture.home_team)}
      {@render score('away',fixture.away_team)}
    </div>
  {:else}<p>{fixture.home_team} – {fixture.away_team}</p><p>Δεν υπέβαλες πρόβλεψη.</p>{/if}
  {#if saved}<p class="receipt" data-testid="fan-score-receipt">Αποθηκευμένη πρόβλεψη · <strong>{saved.home_score} – {saved.away_score}</strong></p>{/if}
  {#if changed}
    <div class="unsaved"><span role="status">Οι αλλαγές δεν έχουν αποθηκευτεί.</span>
      <button type="button" disabled={busy} onclick={restore}>Επαναφορά</button>
    </div>
  {/if}
  {#if !locked}<button class="submit" type="submit" disabled={busy || !validScore(goals.home) || !validScore(goals.away)}>{busy?'Αποθήκευση…':saved?'Ενημέρωση πρόβλεψης':'Υποβολή πρόβλεψης'}</button>{/if}
  {#if error}<p role="alert">{error}</p>{/if}{#if message}<p role="status">{message}</p>{/if}
</form>
<style>
  .guess {container-type:inline-size;display:grid;gap:14px;min-width:0;padding:16px;border:1px solid var(--lf-line);border-top:2px solid var(--lf-accent);border-radius:2px;background:var(--lf-surface);overflow-wrap:anywhere}
  .locked{border-top-color:var(--lf-line)}
  .fixture-info,.unsaved,.receipt{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap;font-size:14px}
  .fixture-info{color:var(--lf-gold-light);font-weight:700}
  .fixture-info span,small,.receipt{color:var(--lf-muted)}
  small{display:block;font-size:14px;margin-top:4px}
  .receipt strong{font:700 20px var(--lf-heading)}
  .unsaved{color:var(--lf-gold-light)}
  .unsaved button{background:transparent;min-height:44px;border:1px solid var(--lf-line);padding:6px 12px;color:var(--lf-text)}
  button{cursor:pointer}
  .scores{padding-block:14px;border-block:1px solid var(--lf-line)}
  label{font:700 19px/1.2 var(--lf-heading)}
  h2,p {margin:0}
  h2 {margin-top:4px;font:700 23px/1.1 var(--lf-heading)}
  .scores {display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px;text-align:center}
  .team {display:grid;align-content:end;justify-items:center;gap:6px}
  label {overflow-wrap:anywhere}
  .stepper {display:grid;grid-template-columns:44px 3rem 44px;align-items:center}
  input,.stepper button {box-sizing:border-box;width:100%;height:44px;border:1px solid var(--lf-line);border-radius:2px;background:var(--lf-bg);color:var(--lf-text);text-align:center;font:700 23px var(--lf-heading)}
  input {appearance:textfield;padding:0 2px;font-variant-numeric:tabular-nums}
  input::-webkit-inner-spin-button,input::-webkit-outer-spin-button {-webkit-appearance:none;margin:0}
  .stepper button {background:var(--lf-elevated);color:var(--lf-accent)}
  .stepper button:disabled {opacity:.45}
  .receipt strong {color:var(--lf-text);white-space:nowrap}
  .submit {min-height:44px;padding:9px 16px;border:0;border-radius:2px;background:var(--lf-accent);color:var(--lf-on-accent);font-weight:700}
  @container (max-width:19rem) {
    .scores {grid-template-columns:1fr;text-align:start}
    .team {grid-template-columns:minmax(0,1fr) auto;align-items:center;justify-items:start}
  }
</style>
