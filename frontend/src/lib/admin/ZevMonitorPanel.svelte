<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import {zevMonitorBoard,monitorCanConfigure,monitorStates,type ZevBoard,type ZevJob} from './zev-monitor.ts';

  let {auth}:{auth:AdminAuthController}=$props();
  let board=$state.raw<ZevBoard|null>(null);
  let enabled=$state(false),minutes=$state<number|undefined>(15);
  let busy=$state(false),error=$state(''),notice=$state(''),pendingRequest=$state<string|null>(null);
  let active:AbortController|undefined;
  const dirty=$derived(!!board&&(enabled!==board.monitor.enabled||minutes!==board.monitor.interval_minutes));
  const canSave=$derived(minutes!==undefined&&monitorCanConfigure(board,enabled,minutes));
  const date=new Intl.DateTimeFormat('el-CY',{dateStyle:'short',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const format=(value:string|null)=>value?date.format(new Date(value)):'—';
  const stateLabel=(value:string|null)=>value?monitorStates[value]??'Μη επιβεβαιωμένο':'Δεν έχει καταγραφεί';
  const observed=(value:boolean|null)=>value===true?'Παρόν':value===false?'Λείπει':'—';
  const latest=$derived(board?.monitor.jobs.find(j=>j.state==='completed'));

  function populate(next:ZevBoard){
    board=next;enabled=next.monitor.enabled;minutes=next.monitor.interval_minutes;
  }

  type Action='read'|'configure'|'pause'|'enqueue'|'cancel';
  async function sync(action:Action='read',target?:ZevJob){
    if(busy)return;
    const before=board;
    if(action!=='read'&&!before)return;
    if(action==='read'&&dirty)return;
    if(action==='configure'&&!canSave)return;
    if(action==='pause'&&!before?.monitor.enabled)return;
    if(action==='cancel'&&(!target||target.state!=='queued'||target.source!=='operator'||
      !before?.monitor.jobs.some(j=>j.id===target.id&&j.state==='queued')))return;

    const controller=new AbortController();active=controller;busy=true;error='';notice='';
    const live=()=>active===controller&&!controller.signal.aborted;
    const api=createApiClient({baseUrl:location.origin});
    const options={credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([controller.signal,AbortSignal.timeout(15000)])};
    const command={...options,headers:{'X-Lefteria-Admin':'1'}};
    const configuration=before?{
      expected_revision:before.monitor.revision,
      enabled:action==='pause'?false:enabled,
      interval_minutes:action==='pause'?before.monitor.interval_minutes:(minutes??before.monitor.interval_minutes)
    }:null;
    let requestId=pendingRequest;
    try{
      if(action==='enqueue'&&!requestId){requestId=crypto.randomUUID();pendingRequest=requestId;}
      const result=(action==='configure'||action==='pause')&&configuration
        ?await api.PUT('/api/admin/zev/monitor/settings',{...command,body:configuration})
        :action==='enqueue'&&requestId
        ?await api.POST('/api/admin/zev/monitor/jobs',{...command,body:{request_id:requestId}})
        :action==='cancel'&&target
        ?await api.POST('/api/admin/zev/monitor/jobs/{id}/cancel',{...command,params:{path:{id:target.id}}})
        :await api.GET('/api/admin/zev/monitor',options);
      if(!live())return;
      const status=result.response.status;
      if(status===401||status===403){
        board=null;pendingRequest=null;
        if(status===401)auth.invalidateSession();else void auth.bootstrap();
        error='Η πρόσβαση ή τα δικαιώματα της υπηρεσίας χρειάζονται επαλήθευση.';
        return;
      }
      if(status===409){
        board=null;
        error='Η ρύθμιση ή η ουρά δεν επιβεβαιώθηκε. Ανανέωσε πριν επαναλάβεις την ενέργεια.';
        return;
      }
      const next=result.response.ok?zevMonitorBoard(result.data):null;
      if(!next)throw Error();
      if((action==='configure'||action==='pause')&&configuration&&
        (next.monitor.enabled!==configuration.enabled||next.monitor.interval_minutes!==configuration.interval_minutes||
         next.monitor.revision!==configuration.expected_revision+1))throw Error();
      if(action==='enqueue'&&(!requestId||!next.monitor.jobs.some(j=>j.id===requestId)))throw Error();
      if(action==='cancel'&&target&&next.monitor.jobs.some(j=>j.id===target.id&&j.state==='queued'))throw Error();
      populate(next);
      if(pendingRequest&&next.monitor.jobs.some(j=>j.id===pendingRequest))pendingRequest=null;
      if(action==='configure')notice='Οι ρυθμίσεις επιβεβαιώθηκαν.';
      if(action==='pause')notice='Η παύση του προγράμματος επιβεβαιώθηκε.';
      if(action==='enqueue')notice='Η εργασία καταγράφηκε στο μόνιμο ιστορικό.';
      if(action==='cancel'){
        const row=next.monitor.jobs.find(j=>j.id===target?.id);
        notice=row?.state==='cancelled'?'Η ακύρωση επιβεβαιώθηκε.':'Η εργασία δεν βρίσκεται πλέον στην ουρά.';
      }
    }catch{
      if(!live())return;
      board=null;
      error=action==='read'?'Δεν επιβεβαιώθηκε η κατάσταση του ZEV.':
        'Δεν επιβεβαιώθηκε η ενέργεια. Ανανέωσε πρώτα τα στοιχεία.';
    }finally{
      if(active===controller){active=undefined;busy=false;}
    }
  }

  onMount(()=>{
    void sync();
    const timer=setInterval(()=>{if(!document.hidden&&!dirty&&!busy)void sync();},30000);
    return()=>{clearInterval(timer);active?.abort();active=undefined;};
  });
</script>

<section class="admin-panel monitor" aria-labelledby="zev-monitor-title" aria-busy={busy} data-testid="zev-monitor-panel">
  <header class="heading">
    <div>
      <p class="eyebrow">ZEV CORE</p>
      <h2 id="zev-monitor-title">Αυτόνομες εργασίες & ιστορικό</h2>
      <p>Μόνιμη ουρά εργασιών του server. Ο πρώτος διαθέσιμος έλεγχος παρατηρεί την παρουσία επιλεγμένων αντικειμένων της βάσης των τριών projects.</p>
    </div>
    <button class="admin-secondary" type="button" disabled={busy||dirty} onclick={()=>void sync()}>Ανανέωση</button>
  </header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="notice" role="status">{notice}</p>{/if}
  {#if !board}
    <p role="status">{busy?'Έλεγχος μόνιμης ουράς…':'Δεν υπάρχει επιβεβαιωμένη σύνδεση με το ZEV Core.'}</p>
  {:else}
    <div class="metrics">
      <div><small>Υπηρεσία στον host</small><strong>{board.worker_configured?'Ρυθμισμένη':'Μη ενεργοποιημένη'}</strong></div>
      <div><small>Πρόγραμμα</small><strong>{board.monitor.enabled?'Ενεργό':'Σε παύση'}</strong></div>
      <div><small>Εκκρεμείς εργασίες</small><strong>{board.monitor.queued_count} / 32</strong></div>
      <div><small>Μόνιμο ιστορικό</small><strong>{board.monitor.total_count.toLocaleString('el-CY')} / 25.000</strong></div>
    </div>
    <div class="details">
      <p>Τελευταία καταγεγραμμένη εκτέλεση: <strong>{format(board.monitor.last_tick_at)}</strong> · {stateLabel(board.monitor.last_tick_state)}</p>
      <p>Επόμενος προγραμματισμένος έλεγχος: <strong>{format(board.monitor.next_due_at)}</strong> · Κύπρος</p>
      <p>Ο χρόνος εκτέλεσης δεν αποτελεί επιβεβαίωση διαθεσιμότητας του VPS.</p>
    </div>
    <form class="settings" onsubmit={event=>{event.preventDefault();void sync('configure');}}>
      <label class="switch"><input type="checkbox" bind:checked={enabled} disabled={busy||(!board.worker_configured&&!enabled)}/> Προγραμματισμένοι έλεγχοι</label>
      <label class="interval">Κάθε <input type="number" min="5" max="60" step="1" bind:value={minutes} disabled={busy}/> λεπτά</label>
      <div class="actions">
        <button class="admin-primary" type="submit" disabled={busy||!canSave}>Αποθήκευση</button>
        {#if board.monitor.enabled}<button class="admin-secondary pause" type="button" disabled={busy} onclick={()=>void sync('pause')}>Παύση τώρα</button>{/if}
        {#if dirty}<button class="admin-secondary" type="button" disabled={busy} onclick={()=>{if(board)populate(board);}}>Απόρριψη αλλαγών</button>{/if}
      </div>
    </form>
    {#if !board.worker_configured}<p class="muted">Ο worker χρειάζεται ξεχωριστή, εγκεκριμένη ρύθμιση του server πριν ενεργοποιηθεί το πρόγραμμα. Μπορείς να καταχωρίσεις και να ακυρώσεις εργασίες.</p>{/if}
    {#if latest}
      <div class="latest">
        <div><h3>Τελευταία ολοκληρωμένη παρατήρηση</h3><p>{format(latest.finished_at)} · έλεγχος schema</p></div>
        <dl>
          <div><dt>ΛΕΥΤΕΡΙΑ FC OS</dt><dd>{observed(latest.club_schema)}</dd></div>
          <div><dt>PlayerX</dt><dd>{observed(latest.playerx_schema)}</dd></div>
          <div><dt>FootVers</dt><dd>{observed(latest.footvers_schema)}</dd></div>
        </dl>
      </div>
    {/if}
    <div class="heading history">
      <div><h3>Ουρά & πρόσφατες εργασίες</h3><p>Όλες οι εκκρεμείς εργασίες πρώτα, έως 50 εγγραφές.</p></div>
      <button class="admin-primary" type="button" disabled={busy||dirty||(!pendingRequest&&(board.monitor.queued_count>=32||board.monitor.total_count>=25000))}
        onclick={()=>void sync('enqueue')}>{pendingRequest?'Επανάληψη καταχώρισης':'Νέος έλεγχος'}</button>
    </div>
    {#if !board.monitor.jobs.length}<p class="muted">Δεν υπάρχουν ακόμη καταγεγραμμένες εργασίες.</p>{/if}
    <div class="jobs">
      {#each board.monitor.jobs as job (job.id)}
        <article class="job">
          <div><strong>Έλεγχος υποδομής</strong><small>{job.source==='operator'?'Χειροκίνητος':'Προγραμματισμένος'} · {format(job.requested_at)}</small></div>
          <div class="job-state"><strong>{stateLabel(job.state)}</strong><small>{job.finished_at?format(job.finished_at):'Λήξη '+format(job.expires_at)}</small></div>
          {#if job.state==='completed'}
            <div class="job-result" aria-label="Αποτελέσματα schema">OS: {observed(job.club_schema)} · PlayerX: {observed(job.playerx_schema)} · FootVers: {observed(job.footvers_schema)}</div>
          {/if}
          {#if job.source==='operator'&&job.state==='queued'}
            <button type="button" class="admin-secondary" disabled={busy||dirty} onclick={()=>void sync('cancel',job)}>Ακύρωση</button>
          {/if}
        </article>
      {/each}
    </div>
  {/if}
</section>
<style>
  .monitor{display:grid;gap:14px;min-width:0}
  .heading{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;flex-wrap:wrap}
  h2,h3,p,dl,dd{margin:0}h2{font:650 1.15rem/1.35 var(--admin-type)}h3{font:650 1rem/1.35 var(--admin-type)}
  p,small{color:var(--admin-muted);font-size:.875rem;line-height:1.55}
  .eyebrow{font-size:.7rem;letter-spacing:.13em;color:var(--admin-gold);font-weight:650}
  .metrics{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:10px}
  .metrics>div{display:grid;gap:5px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:12px;min-width:0}
  .metrics strong{font-size:.95rem;overflow-wrap:anywhere}
  .details{display:grid;gap:4px}
  .settings{display:flex;gap:14px;flex-wrap:wrap;align-items:center;padding:12px 0;border-block:1px solid var(--admin-line)}
  .switch,.interval,.actions{display:flex;gap:8px;align-items:center;flex-wrap:wrap}
  .interval input{width:5rem;min-height:44px}
  .switch input{width:20px;height:20px;accent-color:var(--admin-gold)}
  .actions{margin-inline-start:auto}
  .pause{border-color:var(--admin-gold)}
  .notice{color:var(--admin-success-ink)}
  .muted{font-size:.825rem}
  .latest{display:grid;gap:10px;padding:14px;border:1px solid var(--admin-line);border-radius:var(--admin-radius)}
  .latest dl{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:8px}
  .latest dt{font-size:.8rem;color:var(--admin-muted)}
  .latest dd{font-weight:650}
  .history{margin-top:4px}
  .jobs{display:grid;gap:4px}
  .job{display:grid;grid-template-columns:minmax(0,1.3fr) minmax(0,1fr) minmax(0,1.4fr) auto;gap:10px;align-items:center;
    padding:10px 0;border-top:1px solid var(--admin-line)}
  .job>div{min-width:0}
  .job small{display:block;font-size:.75rem}
  .job-result{font-size:.8rem;line-height:1.5;color:var(--admin-muted)}
  @media(max-width:850px){.metrics{grid-template-columns:repeat(2,minmax(0,1fr))}.job{grid-template-columns:repeat(2,minmax(0,1fr))}}
  @media(max-width:440px){.latest dl{grid-template-columns:minmax(0,1fr)}.actions{margin-inline-start:0}.job{grid-template-columns:minmax(0,1fr)}}
</style>
