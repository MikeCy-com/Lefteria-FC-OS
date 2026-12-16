<script lang="ts">
  import {browser} from '$app/env';
  import {page} from '$app/state';
  import {onDestroy,tick,untrack} from 'svelte';
  import {buildEvaluationHistory,type EvaluationHistorySource} from './player-evaluation-history.ts';
  import PlayerEvaluationReadout from './PlayerEvaluationReadout.svelte';

  let {evaluations}:{evaluations:readonly EvaluationHistorySource[]}=$props();
  let query=$state(''),recordedDay=$state(''),selectedId=$state<string|null>(null);
  const history=$derived(buildEvaluationHistory(evaluations,query,recordedDay));
  const selected=$derived(history.visibleEntries.find(entry=>entry.id===selectedId)??history.visibleEntries[0]??null);
  let disposed=false,revealSequence=0;
  onDestroy(()=>{disposed=true;revealSequence++;});

  function clearFilters(){query='';recordedDay='';}
  function showFocusedRecord(event:FocusEvent){
    const button=event.target;
    if(!(button instanceof HTMLButtonElement)||button.parentElement?.parentElement!==event.currentTarget)return;
    button.scrollIntoView({block:'nearest',inline:'nearest',behavior:'instant'});
  }
  // Only already-authorized records can be revealed. This changes presentation,
  // never the surrounding evaluation draft, route or data request.
  export async function revealEvaluation(id:string):Promise<boolean>{
    if(!browser||disposed||!history.entries.some(entry=>entry.id===id))return false;
    const sequence=++revealSequence;
    clearFilters();selectedId=id;
    await tick();
    if(disposed||sequence!==revealSequence)return false;
    const target=document.getElementById('academy-evaluation-'+id);
    if(!target)return false;
    target.scrollIntoView({block:'start',inline:'nearest',behavior:'instant'});
    target.focus({preventScroll:true});
    return true;
  }
  $effect(()=>{
    const hash=page.url.hash;
    // Reconcile an initial fragment after this player's records are available.
    const records=evaluations;void records;
    untrack(()=>{
      if(!browser||!hash.startsWith('#academy-evaluation-'))return;
      try{void revealEvaluation(decodeURIComponent(hash.slice('#academy-evaluation-'.length)));}
      catch{/* A malformed fragment never grants a record lookup. */}
    });
  });
</script>

<section class="evaluation-history" aria-labelledby="evaluation-history-heading" data-testid="player-evaluation-history">
  <header class="history-heading">
    <div><h4 id="evaluation-history-heading">Ιστορικό αξιολογήσεων</h4>
      <p class="admin-muted">Ημερομηνίες και ώρες καταχώρισης Κύπρου.</p></div>
    <p class="history-count" data-testid="evaluation-history-count">{history.filteredCount} από {history.total} καταχωρίσεις</p>
  </header>
  {#if history.total===0}
    <p class="history-empty" data-testid="evaluation-history-empty">Δεν υπάρχουν διαθέσιμες καταχωρισμένες αξιολογήσεις για αυτόν τον αθλητή.</p>
  {:else}
    <div class="history-filters">
      <label>Αναζήτηση αξιολογήσεων
        <input type="search" maxlength="500" bind:value={query} placeholder="Τίτλος ή σημειώσεις" data-testid="evaluation-history-search"/>
      </label>
      <label>Ημερομηνία καταχώρισης
        <input type="date" bind:value={recordedDay} data-testid="evaluation-history-date"/>
      </label>
      <button type="button" class="admin-secondary" onclick={clearFilters} disabled={!query&&!recordedDay} data-testid="evaluation-history-clear">Καθαρισμός φίλτρων</button>
    </div>
    {#if !history.visibleEntries.length}
      <p class="history-empty" role="status" data-testid="evaluation-history-no-match">Δεν βρέθηκαν αξιολογήσεις με αυτά τα φίλτρα.</p>
    {:else}
      <div class="history-layout">
        <ol class="history-list" aria-label="Καταχωρισμένες αξιολογήσεις" onfocusin={showFocusedRecord} data-testid="evaluation-history-list">
          {#each history.visibleEntries as entry (entry.id)}
            <li>
              <button type="button" aria-pressed={selected?.id===entry.id} onclick={()=>selectedId=entry.id}
                data-testid={'evaluation-history-select-'+entry.id}>
                {#if entry.epoch!==null}<time datetime={entry.evaluation.created_at}>{entry.recordedLabel}</time>
                {:else}<span class="history-date">{entry.recordedLabel}</span>{/if}
                <strong>{entry.title}</strong>
                <span class="history-facts">Έκδοση {entry.evaluation.revision} · {entry.scoreCount} καταχωρισμένα κριτήρια</span>
              </button>
            </li>
          {/each}
        </ol>
        {#if selected}
          <article class="history-selected" id={'academy-evaluation-'+selected.id} tabindex="-1"
            aria-labelledby={'evaluation-history-title-'+selected.id} data-testid="evaluation-history-selected">
            <header>
              <h5 id={'evaluation-history-title-'+selected.id}>{selected.title}</h5>
              <p class="admin-muted">
                {#if selected.epoch!==null}<time datetime={selected.evaluation.created_at}>{selected.recordedLabel}</time>
                {:else}{selected.recordedLabel}{/if}
                · Έκδοση {selected.evaluation.revision}
              </p>
              <p class="history-recorded-count">{selected.scoreCount} καταχωρισμένα κριτήρια · Κλίμακα 0–100</p>
            </header>
            {#if selected.evaluation.notes}<p class="history-notes">{selected.evaluation.notes}</p>{/if}
            <PlayerEvaluationReadout evaluation={selected.evaluation} showMissing/>
          </article>
        {/if}
      </div>
    {/if}
  {/if}
</section>

<style>
  .evaluation-history{display:grid;gap:16px;min-width:0;padding-block:16px;border-block-start:1px solid var(--admin-line)}
  .history-heading{display:flex;align-items:start;justify-content:space-between;gap:12px;flex-wrap:wrap}
  .history-heading h4,.history-heading p,.history-selected h5,.history-selected p{margin:0}
  .history-heading h4{font:700 22px/1.2 var(--admin-display);color:var(--admin-text)}
  .history-heading .admin-muted{margin-top:4px;font-size:12px}
  .history-count{color:var(--admin-muted);font-size:13px;font-variant-numeric:tabular-nums}
  .history-filters{display:flex;flex-wrap:wrap;align-items:end;gap:12px;min-width:0}
  .history-filters label{display:grid;gap:6px;min-width:0;flex:1 1 220px}
  .history-filters label:nth-child(2){flex:0 1 210px}
  .history-filters input{min-width:0;max-width:100%}
  .history-filters button{flex:0 0 auto}
  .history-layout{display:grid;grid-template-columns:minmax(200px,280px) minmax(0,1fr);gap:20px;align-items:start;min-width:0}
  .history-list{list-style:none;padding:0;margin:0;display:grid;gap:0;min-width:0;max-height:28rem;overflow:auto;overscroll-behavior:contain}
  .history-list li{min-width:0}
  .history-list button{display:grid;gap:6px;width:100%;min-width:0;padding:12px;text-align:start;border:0;border-inline-start:2px solid transparent;border-block-end:1px solid var(--admin-line);border-radius:0;background:transparent;color:var(--admin-text);white-space:normal}
  .history-list button[aria-pressed=true]{border-inline-start-color:var(--admin-accent);background:var(--admin-tint)}
  .history-list button:focus-visible{outline-offset:-3px}
  .history-list time,.history-date{color:var(--admin-accent);font-size:12px;font-variant-numeric:tabular-nums}
  .history-list strong{display:-webkit-box;-webkit-line-clamp:2;line-clamp:2;-webkit-box-orient:vertical;overflow:hidden;font:700 17px/1.25 var(--admin-display);overflow-wrap:anywhere}
  .history-facts{font-size:12px;color:var(--admin-muted);font-weight:400}
  .history-selected{display:grid;gap:12px;min-width:0;padding-inline-start:20px;border-inline-start:1px solid var(--admin-line)}
  .history-selected header{display:grid;gap:6px;min-width:0;padding-bottom:12px;border-bottom:1px solid var(--admin-line)}
  .history-selected h5{font:700 24px/1.15 var(--admin-display);overflow-wrap:anywhere;color:var(--admin-text)}
  .history-selected .admin-muted,.history-recorded-count{font-size:12px}
  .history-recorded-count{color:var(--admin-muted)}
  .history-notes{white-space:pre-wrap;overflow-wrap:anywhere}
  .history-empty{margin:0;padding:16px 0;color:var(--admin-muted)}
  @media(max-width:900px){
    .history-layout{grid-template-columns:minmax(0,1fr);gap:16px}
    .history-list{max-height:18rem}
    .history-selected{padding-inline-start:0;padding-block-start:16px;border-inline-start:0;border-block-start:1px solid var(--admin-line)}
  }
  @media(max-width:480px){
    .history-filters label,.history-filters label:nth-child(2){flex-basis:100%}
    .history-filters button{width:100%}
  }
</style>
