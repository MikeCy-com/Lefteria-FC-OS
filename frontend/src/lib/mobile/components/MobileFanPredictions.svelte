<script lang="ts">
  import {onMount} from 'svelte';
  import type {MobileAuthController} from '../controller.ts';
  import type {PredictionFixture,PredictionBoard} from '../fan-predictions.ts';
  import MobileScoreGuess from './MobileScoreGuess.svelte';

  let {controller,fixtureId}:{controller:MobileAuthController;fixtureId?:string}=$props();
  let fixtures=$state<PredictionFixture[]|null>(null), board=$state<PredictionBoard|null>(null);
  let mode=$state<'fixtures'|'board'>('fixtures'), busy=$state(true), error=$state('');
  let revision=0;
  async function load(next=mode) {
    const current=++revision;
    mode=next;busy=true;error='';
    try {
      if (next==='fixtures') {
        const data=await controller.getFanPredictionFixtures(fixtureId);
        if (current===revision) fixtures=data;
      } else {
        const data=await controller.getFanPredictionBoard();
        if (current===revision) board=data;
      }
    } catch {
      if (current===revision) {fixtures=null;board=null;error='Δεν ήταν δυνατή η φόρτωση των προβλέψεων.';}
    } finally {
      if (current===revision) busy=false;
    }
  }
  onMount(()=>{void load();return ()=>{revision++;};});
  const rows=$derived((fixtures??[]).filter(row=>!fixtureId||row.fixture_id===fixtureId));
</script>

<section class="predictions" aria-label="Προβλέψεις σκορ" data-testid="fan-predictions">
  {#if !fixtureId}
    <header><h1>Προβλέψεις σκορ</h1></header>
    <nav aria-label="Ενότητες προβλέψεων">
      <button type="button" aria-pressed={mode==='fixtures'} onclick={()=>void load('fixtures')}>Αγώνες</button>
      <button type="button" aria-pressed={mode==='board'} onclick={()=>void load('board')}>Κατάταξη</button>
    </nav>
  {/if}
  {#if busy}<p role="status">Φόρτωση…</p>
  {:else if error}<p role="alert">{error}</p><button type="button" onclick={()=>void load()}>Δοκίμασε ξανά</button>
  {:else if mode==='board' && board}
    <p>5 πόντοι για το ακριβές σκορ. 2 πόντοι για τον σωστό νικητή ή την ισοπαλία.</p>
    {#if board.my_rank}<p class="rank">Η θέση σου · #{board.my_rank}</p>{/if}
    {#if board.leaderboard.length}
      <table><caption>Κατάταξη φιλάθλων</caption><thead><tr><th>Θέση</th><th>Φίλαθλος</th><th>Ακριβή σκορ</th><th>Πόντοι</th></tr></thead>
        <tbody>{#each board.leaderboard as row}<tr><td>{row.rank}</td><td>{row.name}</td><td>{row.exacts}</td><td>{row.points}</td></tr>{/each}</tbody>
      </table>
    {:else}<p>Δεν υπάρχουν ακόμη βαθμολογημένες προβλέψεις.</p>{/if}
  {:else}
    {#each rows as fixture (fixture.fixture_id)}<MobileScoreGuess {fixture} {controller}/>
    {:else}<p>{fixtureId?'Δεν υπάρχει ανοιχτή πρόβλεψη για αυτόν τον αγώνα.':'Δεν υπάρχουν αγώνες για πρόβλεψη αυτή τη στιγμή.'}</p>{/each}
  {/if}
</section>
<style>
  .predictions {display:grid;align-content:start;gap:14px;min-width:0;width:100%;max-width:48rem;margin-inline:auto}
  h1,p {margin:0}
  nav {display:flex;gap:8px;flex-wrap:wrap}
  button {width:fit-content;min-height:44px;border:1px solid var(--lf-line);border-radius:6px;padding:7px 16px;color:var(--lf-text);background:var(--lf-surface)}
  nav button[aria-pressed=true] {color:var(--lf-on-accent);background:var(--lf-accent);font-weight:700}
  .rank {color:var(--lf-accent);font-weight:700}
  table {width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums}
  th,td,caption {padding:8px 4px;text-align:start;overflow-wrap:anywhere}
  tr {border-bottom:1px solid var(--lf-line)}
</style>
