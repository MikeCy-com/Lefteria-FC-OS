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
  function closePrediction(closed:PredictionFixture) {
    // Ignore a late response from a previous list and keep other cards' drafts.
    if (fixtures?.includes(closed)) closed.locked=true;
  }
</script>

<section class="predictions" aria-label="Προβλέψεις σκορ" data-testid="fan-predictions">
  {#if !fixtureId}
    <header class="app-workspace-heading"><h1>Προβλέψεις σκορ</h1></header>
    <nav aria-label="Ενότητες προβλέψεων">
      <button type="button" aria-pressed={mode==='fixtures'} onclick={()=>void load('fixtures')}>Αγώνες</button>
      <button type="button" aria-pressed={mode==='board'} onclick={()=>void load('board')}>Κατάταξη</button>
    </nav>
  {/if}
  {#if busy}<p role="status">Φόρτωση…</p>
  {:else if error}<p role="alert">{error}</p><button type="button" onclick={()=>void load()}>Δοκίμασε ξανά</button>
  {:else if mode==='board' && board}
    <div class="scoring">
      <p><strong>5</strong> πόντοι για το ακριβές σκορ</p>
      <p><strong>2</strong> πόντοι για τον σωστό νικητή ή την ισοπαλία</p>
    </div>
    {#if board.my_rank}<p class="rank">Η θέση σου · #{board.my_rank}</p>{/if}
    {#if board.leaderboard.length}
      <table><caption>Κατάταξη φιλάθλων</caption><thead><tr><th scope="col">Θέση</th><th scope="col">Φίλαθλος</th><th scope="col">Ακριβή σκορ</th><th scope="col">Πόντοι</th></tr></thead>
        <tbody>{#each board.leaderboard as row}<tr><td>{row.rank}</td><td>{row.name}</td><td>{row.exacts}</td><td>{row.points}</td></tr>{/each}</tbody>
      </table>
    {:else}<p>Δεν υπάρχουν ακόμη βαθμολογημένες προβλέψεις.</p>{/if}
  {:else}
    {#if !fixtureId && rows.length}
      <p class="availability" role="status">Ανοιχτές προβλέψεις · {rows.filter(row=>!row.locked).length} από {rows.length}</p>
    {/if}
    <div class="fixtures">
    {#each rows as fixture (fixture.fixture_id)}<MobileScoreGuess {fixture} {controller} onLocked={closePrediction}/>
    {:else}<p>{fixtureId?'Δεν υπάρχει ανοιχτή πρόβλεψη για αυτόν τον αγώνα.':'Δεν υπάρχουν αγώνες για πρόβλεψη αυτή τη στιγμή.'}</p>{/each}
    </div>
  {/if}
</section>
<style>
  .predictions,.fixtures{display:grid;align-content:start;gap:14px;min-width:0;width:100%;margin-inline:auto}
  .fixtures{grid-template-columns:repeat(auto-fit,minmax(min(100%,25rem),1fr));align-items:start}
  h1,p{margin:0}
  nav,.scoring{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px}
  button{min-height:44px;border:1px solid var(--lf-line);border-radius:2px;padding:8px 12px;color:var(--lf-text);background:var(--lf-surface);cursor:pointer}
  nav button[aria-pressed=true]{color:var(--lf-on-accent);background:var(--lf-accent);font-weight:700}
  .scoring p{display:flex;align-items:center;gap:12px;padding:12px;background:var(--lf-surface);border:1px solid var(--lf-line)}
  .scoring strong{font:700 28px var(--lf-heading);color:var(--lf-accent)}
  .availability{color:var(--lf-muted);font-size:14px}
  .rank{color:var(--lf-accent);font:700 22px var(--lf-heading)}
  table{width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums;background:var(--lf-surface)}
  th,td,caption{padding:14px;text-align:start;overflow-wrap:anywhere}
  caption{font:700 20px var(--lf-heading);border-inline-start:3px solid var(--lf-accent);background:var(--lf-elevated)}
  th{font-size:14px;color:var(--lf-muted)}
  tr{border-bottom:1px solid var(--lf-line)}
  td:first-child,td:last-child{font-weight:700;color:var(--lf-gold-light)}
  :is(td,th):nth-child(n+3){text-align:end}
  @media(max-width:600px){
    .scoring{grid-template-columns:1fr}
    .scoring p{padding:6px 12px;font-size:14px}
    th,td{padding:12px 6px;font-size:14px}
    th:first-child,th:last-child{white-space:nowrap}
    th:nth-child(3){width:4rem}
  }
</style>
