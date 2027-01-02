<script lang="ts">
  import {onMount} from 'svelte';
  import {createApiClient} from '../api/client.ts';
  import type {AdminAuthController} from './controller.ts';
  import type {ReleaseBoard} from './zev-release-status.ts';
  import {releaseRequest,releaseRequests,canRequestRelease,releaseRequestCommand,requestMatchesReport,requestMatchesResponse,
    cancellableReleaseRequest,blockingReleaseRequest,releaseActionLabels,requestStateLabels,type ReleaseRequests,type ReleaseRequest,type ReleaseAction,type RequestCommand}
    from './zev-release-requests.ts';

  let {auth,board,now,onRefresh}:{auth:AdminAuthController;board:ReleaseBoard|null;now:number;onRefresh:()=>void}=$props();
  let requests=$state.raw<ReleaseRequests|null>(null),busy=$state(false),error=$state(''),notice=$state('');
  let chosen=$state.raw<RequestCommand|null>(null),consent=$state(false);
  let active:AbortController|undefined;
  const actions=['deploy','pause','rollback'] as const;
  const descriptions={
    deploy:'Ζητά έλεγχο της ήδη υπογεγραμμένης εγκατάστασης στην απομονωμένη προεπισκόπηση.',
    pause:'Ζητά παύση μελλοντικών ενεργειών του controller, συμπεριλαμβανομένης της αυτόματης επαναφοράς. Δεν σταματά εφαρμογές ή ενέργεια που έχει ήδη ξεκινήσει.',
    rollback:'Ζητά έλεγχο της ήδη προεγκεκριμένης επαναφοράς μετά από επιβεβαιωμένες αποτυχίες. Δεν επαναφέρει δεδομένα.'
  } as const;
  const formatter=new Intl.DateTimeFormat('el-CY',{dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'});
  const hasPending=$derived(!!requests?.requests.some(r=>blockingReleaseRequest(r,now)));
  const selectionValid=$derived(!!chosen&&requestMatchesReport(chosen,board,now));
  const select=(action:ReleaseAction)=>{
    if(!requests?.enabled||hasPending||busy)return;
    chosen=releaseRequestCommand(board,action,crypto.randomUUID(),Date.now());consent=false;notice='';error='';
  };
  const clear=()=>{chosen=null;consent=false;};
  const label=(r:ReleaseRequest)=>['pending_review','reviewed'].includes(r.state)&&!cancellableReleaseRequest(r,now)?requestStateLabels.expired:
    requestStateLabels[r.state as keyof typeof requestStateLabels];
  const format=(t:string)=>formatter.format(new Date(t));
  function options(controller:AbortController){
    return {credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
      signal:AbortSignal.any([controller.signal,AbortSignal.timeout(12000)])};
  }
  function denied(status:number){
    if(status!==401&&status!==403)return false;
    requests=null;clear();
    if(status===401)auth.invalidateSession();else void auth.bootstrap();
    error='Η πρόσβαση χρειάζεται επαλήθευση.';return true;
  }
  async function refresh(){
    if(busy)return;
    const controller=new AbortController();active=controller;busy=true;error='';
    try{
      const api=createApiClient({baseUrl:location.origin});
      const result=await api.GET('/api/admin/zev/release-requests',options(controller));
      if(active!==controller||controller.signal.aborted)return;
      if(denied(result.response.status))return;
      const next=result.response.ok?releaseRequests(result.data):null;
      if(!next)throw Error();
      requests=next;
    }catch{if(active===controller&&!controller.signal.aborted){requests=null;error='Δεν επιβεβαιώθηκε το ιστορικό αιτημάτων.';}}
    finally{if(active===controller){active=undefined;busy=false;}}
  }
  async function submit(cancel?:ReleaseRequest){
    if(busy)return;
    const command=chosen;
    if(cancel){if(!cancellableReleaseRequest(cancel,Date.now()))return;}
    else if(!command||!consent||!requests?.enabled||hasPending||!requestMatchesReport(command,board,Date.now()))return;
    const controller=new AbortController();active=controller;busy=true;error='';notice='';
    try{
      const api=createApiClient({baseUrl:location.origin});
      const result=cancel?await api.POST('/api/admin/zev/release-requests/cancel',{...options(controller),body:{request_id:cancel.request_id}}):
        await api.POST('/api/admin/zev/release-requests',{...options(controller),body:command!});
      if(active!==controller||controller.signal.aborted)return;
      if(denied(result.response.status))return;
      const row=result.response.ok?releaseRequest(result.data):null;
      if(!row||!(cancel?row.request_id===cancel.request_id&&row.plan_sha256===cancel.plan_sha256&&row.action===cancel.action&&!['pending_review','reviewed'].includes(row.state):command&&requestMatchesResponse(command,row)))throw Error();
      // The response confirms only the durable request state, never host action.
      if(requests)requests={...requests,requests:[row,...requests.requests.filter(r=>r.request_id!==row.request_id)]
        .sort((a,b)=>Date.parse(b.requested_at)-Date.parse(a.requested_at)).slice(0,50)};
      notice=cancel?'Η κατάσταση του αιτήματος ενημερώθηκε: '+label(row):'Το αίτημα καταγράφηκε: '+label(row);
    }catch{if(active===controller&&!controller.signal.aborted){
      requests=null;error='Η ενέργεια δεν επιβεβαιώθηκε. Ανανέωσε το ιστορικό πριν δημιουργήσεις νέο αίτημα.';
    }}
    finally{if(active===controller){
      active=undefined;busy=false;clear();onRefresh();void refresh();
    }}
  }
  onMount(()=>{
    void refresh();
    return()=>{active?.abort();active=undefined;};
  });
</script>

<section class="requests" aria-labelledby="zev-release-requests" aria-busy={busy}>
  <header><div><h3 id="zev-release-requests">Αιτήματα ελεγχόμενης εκτέλεσης</h3>
    <p>Μόνο preview. Η αξιολόγηση δεν αρκεί για εκτέλεση: απαιτείται ξεχωριστή επιβεβαίωση στον host. Το αίτημα λήγει το αργότερο σε πέντε λεπτά.</p></div>
    <button class="admin-secondary" type="button" disabled={busy} onclick={()=>void refresh()}>Ανανέωση αιτημάτων</button></header>
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p role="status">{notice}</p>{/if}
  <p>Στιγμιότυπο τελευταίας ανάγνωσης. Ανανέωσε πριν από νέο αίτημα· οι χρόνοι λήξης εξακολουθούν να ελέγχονται.</p>
  {#if requests}
    {#if !requests.enabled}<p role="status">Η υποβολή αιτημάτων δεν έχει ενεργοποιηθεί. Τα υπάρχοντα αιτήματα παραμένουν διαθέσιμα για έλεγχο και ακύρωση.</p>{/if}
    <div class="actions">
      {#each actions as action}
        <button class="admin-secondary" type="button" disabled={busy||!requests.enabled||hasPending||!canRequestRelease(board,action,now)}
          onclick={()=>select(action)}>{releaseActionLabels[action]}</button>
      {/each}
    </div>
    {#if hasPending}<p role="status">Υπάρχει εκκρεμές αίτημα ή μη επιβεβαιωμένη εκτέλεση. Ακύρωσε μόνο αίτημα που δεν έχει δεσμευτεί ή ζήτησε ανεξάρτητο έλεγχο.</p>{/if}
    {#if chosen}
      <form class="confirm" onsubmit={event=>{event.preventDefault();void submit();}}>
        <h4>{releaseActionLabels[chosen.action as ReleaseAction]}</h4>
        <p>{descriptions[chosen.action as ReleaseAction]}</p>
        <dl><div><dt>Έκδοση</dt><dd>{chosen.release_id}</dd></div>
          <div><dt>Σχέδιο SHA-256</dt><dd>{chosen.plan_sha256}</dd></div>
          <div><dt>Αναφορά / revision</dt><dd>{chosen.report_sequence} / {chosen.revision}</dd></div></dl>
        {#if !selectionValid}<p class="admin-error" role="alert">Η αναφορά άλλαξε ή έληξε. Ακύρωσε την επιλογή και διάλεξε ξανά.</p>{/if}
        <label><input type="checkbox" bind:checked={consent} disabled={busy||!selectionValid}/> Επιβεβαιώνω το συγκεκριμένο αίτημα μόνο για το preview.</label>
        <div class="actions"><button class="admin-primary" type="submit" disabled={busy||!consent||!selectionValid||hasPending||!requests.enabled}>Υποβολή για έλεγχο</button>
          <button class="admin-secondary" type="button" disabled={busy} onclick={clear}>Άκυρο</button></div>
      </form>
    {/if}
    {#if requests.requests.length}
      <ol class="history">
        {#each requests.requests as r (r.request_id)}
          <li><div><strong>{releaseActionLabels[r.action]} · {label(r)}</strong>
            <small>Αίτημα: <code>{r.request_id}</code></small>
            <small>Σχέδιο {r.plan_sha256.slice(0,12)} · rev {r.revision} · λήξη {format(r.expires_at)}</small></div>
            {#if cancellableReleaseRequest(r,now)}<button class="admin-secondary" type="button" disabled={busy} onclick={()=>void submit(r)}>Ακύρωση</button>{/if}
          </li>
        {/each}
      </ol>
    {:else}<p>Δεν υπάρχουν δικά σου αιτήματα.</p>{/if}
  {:else}<p role="status">{busy?'Έλεγχος αιτημάτων…':'Δεν υπάρχει επιβεβαιωμένο ιστορικό αιτημάτων.'}</p>{/if}
</section>
<style>
  .requests{display:grid;gap:12px;border-top:1px solid var(--admin-line);padding-top:16px;min-width:0}
  header,.actions,.history li{display:flex;align-items:flex-start;justify-content:space-between;gap:10px;flex-wrap:wrap}
  .actions{justify-content:flex-start}
  h3,h4{margin:0 0 4px;font-size:1rem}
  p,small,dd{margin:0;color:var(--admin-muted);font-size:.82rem;line-height:1.55}
  .confirm{display:grid;gap:10px;border:1px solid var(--admin-line);border-radius:8px;padding:12px}
  .confirm label{display:flex;align-items:flex-start;gap:8px;font-size:.88rem}
  dl{display:grid;gap:6px;margin:0}dt{font-weight:600;font-size:.8rem}dd,code{overflow-wrap:anywhere}
  .history{list-style:none;padding:0;margin:0}.history li{padding:10px 0;border-top:1px solid var(--admin-line)}
  .history li div{display:grid;gap:3px;min-width:0}
</style>
