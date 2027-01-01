<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import {cycleHistory,cycleStates,cycleStages,type CycleHistory} from './zev-cycle-history.ts';
  let {auth}:{auth:AdminAuthController}=$props();
  let board=$state.raw<CycleHistory|null>(null),busy=$state(false),error=$state(''),filter=$state('all');
  let active:AbortController|undefined;
  const formatter=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'medium',timeZone:'Asia/Nicosia'});
  const format=(t:string)=>formatter.format(new Date(t));
  const rows=$derived((board?.reports??[]).filter(r=>filter==='all'||r.state===filter));
  const distinct=$derived(new Set((board?.reports??[]).map(r=>r.cycle_id)).size);
  const title=(state:string)=>cycleStates[state as keyof typeof cycleStates]??'Μη επιβεβαιωμένο';
  const reasons:Record<string,string>={
    cycle_exact_merged_pulls_required:'Εκκρεμεί η συγχώνευση των ακριβών PRs.',
    cycle_review_missing:'Λείπει η ανεξάρτητη αξιολόγηση.',
    cycle_review_not_exact:'Η αξιολόγηση δεν αντιστοιχεί στο τελικό commit.',
    cycle_exact_pull_ci_not_passed:'Δεν επιβεβαιώθηκε το CI του ακριβούς PR.',
    cycle_exact_main_release_not_verified:'Δεν επιβεβαιώθηκαν το main, το CI ή το πακέτο έκδοσης.',
    cycle_exact_tested_blob_not_preserved:'Ο δοκιμασμένος κώδικας δεν διατηρήθηκε.',
    cycle_release_not_prepared:'Η έκδοση δεν έχει προετοιμαστεί.',
    cycle_monitor_unavailable:'Δεν υπάρχει πρόσφατη υπογεγραμμένη μέτρηση.',
    cycle_runtime_not_confirmed:'Δεν έχει επαληθευτεί η λειτουργία.',
    cycle_candidate_not_certified:'Η νέα έκδοση δεν πιστοποιήθηκε.',
    cycle_evidence_changed:'Τα στοιχεία άλλαξαν κατά την επιθεώρηση.'
  };
  async function refresh(){
    if(busy)return;
    const controller=new AbortController();active=controller;busy=true;error='';
    try{
      const api=createApiClient({baseUrl:location.origin});
      const result=await api.GET('/api/admin/zev/cycle-history',{credentials:'same-origin',cache:'no-store',redirect:'error',
        signal:AbortSignal.any([controller.signal,AbortSignal.timeout(12000)])});
      if(active!==controller||controller.signal.aborted)return;
      if(result.response.status===401||result.response.status===403){
        board=null;
        if(result.response.status===401)auth.invalidateSession();else void auth.bootstrap();
        error='Η πρόσβαση χρειάζεται επαλήθευση.';return;
      }
      const next=result.response.ok?cycleHistory(result.data):null;
      if(!next)throw Error();
      board=next;
    }catch{if(active===controller&&!controller.signal.aborted){board=null;error='Δεν επιβεβαιώθηκε το υπογεγραμμένο ιστορικό.';}}
    finally{if(active===controller){active=undefined;busy=false;}}
  }
  onMount(()=>{
    void refresh();
    const timer=setInterval(()=>{if(!document.hidden&&!busy)void refresh();},60000);
    return()=>{clearInterval(timer);active?.abort();active=undefined;};
  });
</script>

<section class="admin-panel cycle-history" aria-labelledby="zev-cycle-history-title" aria-busy={busy} data-testid="zev-cycle-history">
  <header><div><p class="eyebrow">ZEV ENGINEERING · EVIDENCE HISTORY</p>
    <h2 id="zev-cycle-history-title">Ιστορικό αυτόνομης ανάπτυξης</h2>
    <p>Ανεξάρτητα υπογεγραμμένες επιθεωρήσεις, από τη διόρθωση κώδικα έως την επαλήθευση του preview.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void refresh()}>Ανανέωση</button>
  </header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if !board}<p role="status">{busy?'Έλεγχος ιστορικού…':'Δεν υπάρχει επιβεβαιωμένο ιστορικό.'}</p>
  {:else if !board.configured}<p role="status">Ο ανεξάρτητος verifier ιστορικού δεν έχει ενεργοποιηθεί.</p>
  {:else if !board.reports.length}<p role="status">Δεν έχουν δημοσιευτεί υπογεγραμμένες επιθεωρήσεις για τους κύκλους σου.</p>
  {:else}
    <div class="summary">
      <div><small>Αναφορές (έως 50)</small><strong>{board.reports.length}</strong></div>
      <div><small>Διαφορετικοί κύκλοι</small><strong>{distinct}</strong></div>
      <div><small>Τελευταίος έλεγχος · Κύπρος</small><strong>{format(board.reports[0].checked_at)}</strong></div>
    </div>
    <label class="filter">Κατάσταση αναφοράς <select bind:value={filter}>
      <option value="all">Όλες</option>
      {#each Object.entries(cycleStates) as [key,label]}<option value={key}>{label}</option>{/each}
    </select></label>
    {#if !rows.length}<p>Δεν υπάρχουν αναφορές με αυτή την κατάσταση.</p>{/if}
    {#each rows as r (r.report_id)}
      <details class="report">
        <summary><span><strong>{title(r.state)}</strong><small>PR #{r.source_pull_number} · Διόρθωση #{r.draft_pull_number} · rev {r.revision}</small></span>
          <time datetime={r.checked_at}>{format(r.checked_at)}</time></summary>
        <p>Ιστορική επιθεώρηση — όχι ένδειξη τρέχουσας διαθεσιμότητας.</p>
        {#if r.reason}<p>{reasons[r.reason]??'Απαιτείται έλεγχος των αποδεικτικών.'} <code>{r.reason}</code></p>{/if}
        <ol class="stages">
          {#each cycleStages as stage}
            <li><span class:confirmed={r.stages.includes(stage.id)}>{r.stages.includes(stage.id)?'✓':'○'}</span>{stage.label}</li>
          {/each}
          <li><span class:confirmed={r.state==='verified_preview'}>{r.state==='verified_preview'?'✓':'○'}</span>Επιβεβαίωση νέας έκδοσης στο preview</li>
        </ol>
        {#if r.state==='recovered_previous'}<p>Επιβεβαιώθηκε η προηγούμενη έκδοση, όχι η νέα.</p>{/if}
        <dl class="facts">
          <div><dt>Κύκλος</dt><dd><code>{r.cycle_id}</code></dd></div>
          <div><dt>Ακριβές commit υποψήφιας έκδοσης</dt><dd><code>{r.candidate_sha??'—'}</code></dd></div>
          <div><dt>SHA-256 αποδεικτικού build</dt><dd><code>{r.attestation_sha256}</code></dd></div>
          <div><dt>Χρόνος μέτρησης λειτουργίας</dt><dd>{r.observed_at?format(r.observed_at):'—'}</dd></div>
        </dl>
      </details>
    {/each}
  {/if}
  <p class="boundary">Μόνο ανάγνωση. Η επιθεώρηση δεν εξουσιοδοτεί merge, deployment ή παραγωγή. Αφορά μόνο συνήθεις διορθώσεις με διατηρημένο merge history.</p>
</section>
<style>
  .cycle-history{display:grid;gap:12px;min-width:0}
  header,summary{display:flex;justify-content:space-between;align-items:flex-start;gap:10px;flex-wrap:wrap}
  h2{margin:4px 0;font:650 1.15rem/1.35 var(--admin-type)}
  p,dd,small,time{color:var(--admin-muted);font-size:.82rem;line-height:1.55;margin:0}
  .eyebrow{color:var(--admin-gold);font-size:.72rem;letter-spacing:.08em;font-weight:650}
  .summary,.facts{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,165px),1fr));gap:10px;margin:0}
  .summary div,.facts div{display:grid;gap:4px;min-width:0;padding:10px;border:1px solid var(--admin-line);border-radius:8px}
  .filter{display:flex;align-items:center;gap:8px;flex-wrap:wrap;font-size:.85rem}
  .report{border:1px solid var(--admin-line);border-radius:8px;padding:12px;min-width:0}
  summary{cursor:pointer}summary span{display:grid;gap:3px}summary time{font-size:.75rem}
  .report[open] summary{margin-bottom:10px}
  .stages{display:grid;gap:5px;padding:0;list-style:none;font-size:.84rem;margin:10px 0}
  .stages li{display:flex;gap:8px;align-items:flex-start}.stages span{color:var(--admin-muted);flex:none}.stages .confirmed{color:var(--admin-success-ink)}
  dt{font-size:.8rem;font-weight:600}code{overflow-wrap:anywhere;font-size:.75rem}
  .boundary{border-top:1px solid var(--admin-line);padding-top:10px}
</style>
