<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import ZevReleaseRequestsPanel from './ZevReleaseRequestsPanel.svelte';
  import {zevReleaseBoard,releaseReportFresh,releaseHealthFresh,releaseStates,type ReleaseBoard} from './zev-release-status.ts';
  let {auth}:{auth:AdminAuthController}=$props();
  let board=$state.raw<ReleaseBoard|null>(null),busy=$state(false),error=$state(''),now=$state(Date.now());
  let active:AbortController|undefined;
  const formatter=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'medium',timeZone:'Asia/Nicosia'});
  const format=(value:string)=>formatter.format(new Date(value));
  const latest=$derived(board?.latest??null);
  const fresh=$derived(!!(latest&&board?.fresh&&releaseReportFresh(latest,now)));
  const liveHealth=$derived(releaseHealthFresh(board,now));
  const label=(state:string)=>releaseStates[state as keyof typeof releaseStates]??'Μη επιβεβαιωμένο';
  const services=[{key:'api',label:'Backend API'},{key:'web',label:'Web εφαρμογή'},
    {key:'readiness',label:'Ετοιμότητα API'},{key:'critical_smoke',label:'Κρίσιμοι έλεγχοι'}] as const;
  const healthLabels={healthy:'Επιβεβαιώθηκε',failed:'Αποτυχία',unknown:'Μη επιβεβαιωμένο'} as const;
  async function refresh(){
    if(busy)return;
    const controller=new AbortController();active=controller;busy=true;error='';
    const live=()=>active===controller&&!controller.signal.aborted;
    try{
      const api=createApiClient({baseUrl:location.origin});
      const result=await api.GET('/api/admin/zev/release-status',{credentials:'same-origin',cache:'no-store',redirect:'error',
        signal:AbortSignal.any([controller.signal,AbortSignal.timeout(12000)])});
      if(!live())return;
      if(result.response.status===401||result.response.status===403){
        board=null;
        if(result.response.status===401)auth.invalidateSession();else void auth.bootstrap();
        error='Η πρόσβαση χρειάζεται επαλήθευση.';return;
      }
      const next=result.response.ok?zevReleaseBoard(result.data):null;
      if(!next)throw Error();
      if(board?.latest&&next.latest&&next.latest.sequence<board.latest.sequence)throw Error();
      board=next;now=Date.now();
    }catch{if(live()){board=null;error='Δεν επιβεβαιώθηκε η κατάσταση εκδόσεων.';}}
    finally{if(active===controller){active=undefined;busy=false;}}
  }
  onMount(()=>{
    void refresh();
    // Keep approval/freshness deadlines moving without repeated API activity.
    const timer=setInterval(()=>{now=Date.now();},30000);
    return()=>{clearInterval(timer);active?.abort();active=undefined;};
  });
</script>

<section class="admin-panel release" aria-labelledby="zev-release-title" aria-busy={busy} data-testid="zev-release-panel">
  <header>
    <div><p class="eyebrow">ZEV ENGINEERING · PREVIEW</p><h2 id="zev-release-title">Κέντρο ελέγχου εκδόσεων</h2>
      <p>Υπογεγραμμένες αναφορές του ανεξάρτητου controller, χωρίς πρόσβαση του ZEV στον Docker host.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void refresh()}>Ανανέωση</button>
  </header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  <p>Στιγμιότυπο τελευταίας ανάγνωσης. Πάτησε «Ανανέωση» για νέα στοιχεία· η λήξη των αναφορών ελέγχεται τοπικά.</p>
  {#if !board}
    <p role="status">{busy?'Έλεγχος αναφορών…':'Δεν υπάρχει επιβεβαιωμένη αναφορά.'}</p>
  {:else if !board.configured}
    <p role="status">Ο ανεξάρτητος publisher αναφορών δεν έχει ενεργοποιηθεί στο API.</p>
  {:else if !latest}
    <p role="status">Δεν έχει ληφθεί υπογεγραμμένη αναφορά.</p>
  {:else}
    <div class="summary" class:stale={!fresh} role="status">
      <div><small>Κατάσταση καταγραφής</small><strong>{label(latest.state)}</strong></div>
      <div><small>Τελευταία αναφορά · Κύπρος</small><strong>{format(latest.reported_at)}</strong></div>
      <div><small>Φρεσκάδα</small><strong>{fresh?'Πρόσφατη υπογεγραμμένη αναφορά':'Ιστορική · μη επιβεβαιωμένη τώρα'}</strong></div>
    </div>
    <div class="metrics">
      {#each services as service (service.key)}
        {@const state=liveHealth?latest.observation?.health[service.key]:undefined}
        <article class:good={state==='healthy'} class:bad={state==='failed'}>
          <small>{service.label}</small>
          <strong>{state?healthLabels[state as keyof typeof healthLabels]:'Μη επιβεβαιωμένο'}</strong>
        </article>
      {/each}
    </div>
    {#if liveHealth&&latest.observation}
      <p>Μετρήθηκε το commit <code>{latest.observation.source_sha.slice(0,12)}</code> · {format(latest.observation.observed_at)}</p>
    {/if}
    <dl class="facts">
      <div><dt>Υποψήφια έκδοση</dt><dd><code>{latest.source_sha}</code></dd></div>
      <div><dt>Προηγούμενη έκδοση</dt><dd><code>{latest.previous_sha}</code></dd></div>
      <div><dt>Αναθεώρηση journal</dt><dd>{latest.revision??'—'}</dd></div>
      <div><dt>Άδεια εγκατάστασης έως</dt><dd>{format(latest.approval_expires_at)}</dd></div>
      <div><dt>Διακόπτης εκτέλεσης host</dt><dd>{fresh?(latest.execution_enabled?'Αναφέρθηκε ενεργός':'Αναφέρθηκε κλειστός'):'Μη επιβεβαιωμένος'}</dd></div>
      <div><dt>Αυτόματη επαναφορά</dt><dd>{latest.auto_rollback?'Προεγκεκριμένη':'Μη προεγκεκριμένη'} · {latest.rollback_attempted?'Απόπειρα καταγράφηκε':'Χωρίς απόπειρα'}</dd></div>
      <div><dt>Παράθυρο επαναφοράς έως</dt><dd>{format(latest.rollback_until)}</dd></div>
      <div><dt>Παραγωγή</dt><dd>Δεν εξουσιοδοτείται</dd></div>
    </dl>
    <details>
      <summary>Ιστορικό αλλαγών κατάστασης ({board.history.length})</summary>
      <ol class="history">
        {#each board.history as event (event.sequence)}
          <li><div><strong>{label(event.state)}</strong><small>Commit {event.source_sha.slice(0,12)} · rev {event.revision??'—'}</small></div>
            <time datetime={event.reported_at}>{format(event.reported_at)}</time></li>
        {/each}
      </ol>
    </details>
  {/if}
  <ZevReleaseRequestsPanel {auth} {board} {now} onRefresh={()=>void refresh()}/>
  <p class="boundary">Η αναφορά κατάστασης είναι μόνο ανάγνωση. Τα αιτήματα καταγράφουν συγκατάθεση για ανεξάρτητο έλεγχο· δεν αποτελούν εκτέλεση ή εξουσιοδότηση παραγωγής.</p>
</section>
<style>
  .release{display:grid;gap:14px;min-width:0}
  header{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}
  h2{margin:4px 0;font:650 1.15rem/1.35 var(--admin-type)}
  p,dd,small,time{color:var(--admin-muted);font-size:.82rem;line-height:1.55;margin:0}
  .eyebrow{color:var(--admin-gold);font-size:.72rem;letter-spacing:.08em;font-weight:650}
  .summary,.metrics,.facts{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,170px),1fr));gap:10px;margin:0}
  .summary{border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:12px;background:var(--admin-soft)}
  .summary.stale{border-style:dashed}
  .summary div,.metrics article,.facts div{display:grid;gap:4px;align-content:start;min-width:0}
  .metrics article,.facts div{border:1px solid var(--admin-line);border-radius:8px;padding:12px}
  .metrics article.good strong{color:var(--admin-success-ink)}
  .metrics article.bad strong{color:var(--admin-danger-ink,#b91c1c)}
  dt{font-weight:600;font-size:.83rem}code{overflow-wrap:anywhere;font-size:.75rem}
  summary{cursor:pointer;font-weight:600;padding-block:8px}
  .history{display:grid;list-style:none;padding:0;margin:0;gap:0}
  .history li{display:flex;justify-content:space-between;gap:12px;flex-wrap:wrap;border-top:1px solid var(--admin-line);padding:10px 0}
  .history li div{display:grid;gap:3px}
  .boundary{border-top:1px solid var(--admin-line);padding-top:10px}
</style>
