<script lang="ts">
  import { onMount } from 'svelte';
  import { createApiClient } from '../api/client';
  import type { AdminAuthController } from './controller';
  import { canOperateFootVers } from './permissions';
  import AdminStatTile from './AdminStatTile.svelte';
  import AdminListControls from './AdminListControls.svelte';
  import {clearOnLeave,orderRecords,type ListOrder} from './records-table.ts';
  import { coverage, filterRevisions, readHistory, requestStatus, revisionLimit, statuses,
    type SubscriptionHistory } from './footvers-subscription-history';

  let {auth}:{auth:AdminAuthController}=$props();
  const api=createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const scope=new AbortController();
  const user=$derived($auth.status==='authenticated' ? $auth.session?.user : null);
  const actor=$derived(user?.role==='super_admin' && canOperateFootVers(user) ? user.id : null);
  const date=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  const euros=new Intl.NumberFormat('el-CY',{style:'currency',currency:'EUR'});
  const count=new Intl.NumberFormat('el-CY');
  const price=(cents:number)=>euros.format(cents/100);
  const pageSize=10;
  let data=$state.raw<SubscriptionHistory|null>(null);
  let denied=$state(false), busy=$state(false), error=$state('');
  let query=$state(''), status=$state('all'), activity=$state('all'), limit=$state(pageSize);
  const orders:ListOrder<SubscriptionHistory['history'][number]>[]=[
    {label:'Όνομα · Α–Ω',by:r=>r.name},
    {label:'Υψηλότερη τιμή',by:r=>r.amount_cents,descending:true},
    {label:'Περισσότερα εκκρεμή',by:r=>r.pending_count,descending:true},
    {label:'Περισσότεροι αντιλογισμοί',by:r=>r.reversed_count,descending:true},
    {label:'Μεγαλύτερο καθαρό ποσό',by:r=>r.net_cents,descending:true}
  ];
  let order=$state(-1);
  const filtered=$derived(query!=='' || status!=='all' || activity!=='all');
  const rows=$derived(orderRecords(filterRevisions(data?.history??[],query,status,activity),orders[order]));
  let recordsHeading=$state<HTMLHeadingElement>();
  const canShow=(kind:string)=>filterRevisions(data?.history??[],'','all',kind).length>0;
  function showRecent(kind:string){
    if(!actor||busy||denied||!canShow(kind))return;
    clearFilters();
    activity=kind;
    recordsHeading?.focus();
    recordsHeading?.scrollIntoView({block:'start'});
  }
  const methods=$derived([data?.card && 'Κάρτα',data?.bank_transfer && 'Τραπεζική μεταφορά'].filter(Boolean).join(' · '));

  function clearFilters() {
    query=''; status='all'; activity='all'; order=-1; limit=pageSize;
  }
  onMount(()=>clearOnLeave(clearFilters));

  async function load() {
    if (!actor || denied || busy || scope.signal.aborted) return;
    const owner=actor;
    busy=true; data=null; error=''; limit=pageSize;
    try {
      const result=await api.GET('/api/admin/footvers/finance/subscription-history',{
        params:{query:{organization_id:'lefteria_fc'}},credentials:'same-origin',cache:'no-store',
        redirect:'error',headers:{'X-Lefteria-Admin':'1'},
        signal:AbortSignal.any([scope.signal,AbortSignal.timeout(15_000)])
      });
      if (scope.signal.aborted || actor!==owner) return;
      const code=result.response.status;
      if (code===401 || code===403) {
        denied=true; clearFilters();
        if (code===401) auth.invalidateSession(); else void auth.bootstrap();
        return;
      }
      if (code===429) {
        error='Έγιναν πολλές προσπάθειες. Δοκίμασε ξανά σε λίγο.';
        return;
      }
      const history=result.response.ok && readHistory(result.data);
      if (!history) throw Error();
      data=history;
    } catch {
      if (!scope.signal.aborted && actor===owner)
        error='Δεν ήταν δυνατή η ανάκτηση του ιστορικού συνδρομών. Δοκίμασε ξανά.';
    } finally {busy=false;}
  }

  onMount(()=>{void load();return ()=>scope.abort();});
</script>

<section class="history" data-testid="footvers-subscription-history" aria-busy={busy}>
  <header class="admin-page-heading">
    <div>
      <p class="admin-eyebrow">FootVers · Dedicated</p>
      <h1>Ιστορικό συνδρομών</h1>
    </div>
    {#if actor && !denied}
      <div class="buttons">
        <button class="admin-secondary" type="button" disabled={busy || $auth.busy} onclick={()=>void load()}>
          {error ? 'Δοκιμή ξανά' : 'Ανανέωση'}
        </button>
        <a class="admin-primary" href="/admin/footvers?tab=subscriptions">Διαχείριση πλάνων</a>
      </div>
    {/if}
  </header>

  {#if denied}
    <p role="alert" class="admin-error">Δεν έχεις πρόσβαση στο ιστορικό συνδρομών.</p>
  {:else if busy}
    <p role="status">Φόρτωση ιστορικού…</p>
  {:else if error}
    <p role="alert" class="admin-error">{error}</p>
  {:else if data && actor}
    <section class="summary">
      <h2>Σύνολα όλων των εκδόσεων</h2>
      <div class="metrics">
        <AdminStatTile icon="clock" label="Εκκρεμή αιτήματα" value={count.format(data.pending_count)}
          highlight={data.pending_count>0} onclick={canShow('pending')?()=>showRecent('pending'):undefined}/>
        <AdminStatTile icon="file" label="Πληρωμές" hint="Μαζί με τους αντιλογισμούς" value={count.format(data.settled_count)}
          onclick={canShow('settled')?()=>showRecent('settled'):undefined}/>
        <AdminStatTile icon="ban" label="Αντιλογισμοί" value={count.format(data.reversed_count)}
          onclick={canShow('reversed')?()=>showRecent('reversed'):undefined}/>
        <AdminStatTile icon="scale" label="Ποσό μετά τους αντιλογισμούς" value={price(data.net_cents)}/>
      </div>
      <p>Τα σύνολα αφορούν μόνο αιτήματα για πλάνα Dedicated. Οι πληρωμές περιλαμβάνουν και περιόδους που έχουν λήξει.</p>
      {#if canShow('pending')||canShow('settled')}<p>Επίλεξε μια κάρτα με βέλος για να δεις τις σχετικές πρόσφατες εκδόσεις.</p>{/if}
    </section>

    <section class="admin-panel readiness">
      <div class="heading">
        <h2>Αιτήματα 24 ωρών</h2>
        <a href="/admin/footvers">Ρυθμίσεις πληρωμών</a>
      </div>
      <dl>
        <div>
          <dt>Νέα αιτήματα</dt>
          <dd class:blocked={!data.requests_enabled || !methods || data.payment_status!=='current'}>{requestStatus(data)}</dd>
        </div>
        <div><dt>Τρόποι πληρωμής</dt><dd>{methods || 'Κανένας ενεργός τρόπος'}</dd></div>
        <div><dt>Έλεγχος πληρωμών</dt><dd class:blocked={data.payment_status!=='current'}>{coverage[data.payment_status]}</dd></div>
      </dl>
      <details>
        <summary>Πότε ισχύει ένα αίτημα;</summary>
        <p>Χρειάζονται επιλέξιμο ενήλικο μέλος, δημοσιευμένο πλάνο, ενεργός τρόπος πληρωμής, επαληθευμένος εκδότης και πρόσφατος πλήρης έλεγχος πληρωμών.</p>
        <p>Η αρχική τιμή και διάρκεια ισχύουν για 24 ώρες από την υποβολή, ακόμη και αν το πλάνο αλλάξει, τεθεί σε παύση ή αρχειοθετηθεί. Το αίτημα δεν χρεώνει το μέλος και δεν ενεργοποιεί αυτόματη ανανέωση.</p>
      </details>
    </section>

    <section class="admin-panel records">
      <div class="heading">
        <h2 bind:this={recordsHeading} tabindex="-1">Εκδόσεις πλάνων</h2>
        <span>Έως {revisionLimit} πρόσφατες εκδόσεις · Ώρα Κύπρου</span>
      </div>
      {#if data.history.length}
        <AdminListControls label="Φίλτρα εκδόσεων" searchLabel="Όνομα πλάνου" max={48}
          bind:query bind:order {orders} {filtered} reset={clearFilters} change={()=>limit=pageSize}>
          <label>Κατάσταση έκδοσης
            <select bind:value={status} onchange={()=>limit=pageSize}>
              <option value="all">Όλες οι καταστάσεις</option>
              {#each Object.entries(statuses) as [key,label]}<option value={key}>{label}</option>{/each}
            </select>
          </label>
          <label>Κίνηση
            <select bind:value={activity} onchange={()=>limit=pageSize}>
              <option value="all">Όλες οι εκδόσεις</option>
              <option value="pending">Με εκκρεμή αιτήματα</option>
              <option value="settled">Με πληρωμές</option>
              <option value="reversed">Με αντιλογισμούς</option>
            </select>
          </label>
        </AdminListControls>
        <p role="status">
          {#if !rows.length}
            Δεν βρέθηκαν εκδόσεις με αυτά τα φίλτρα.
          {:else if rows.length===1}
            Βρέθηκε μία έκδοση.
          {:else}
            Εμφανίζονται {Math.min(rows.length,limit)} από {rows.length} {filtered ? 'αποτελέσματα' : 'εκδόσεις'}.
          {/if}
          {#if filtered}Τα φίλτρα δεν αλλάζουν τα σύνολα.{/if}
        </p>
        <ol aria-label="Εκδόσεις πλάνων">
          {#each rows.slice(0,limit) as row (row.plan_id+'/'+row.revision)}
            <li>
              <div class="identity">
                <strong>{row.name}</strong>
                <span class="tag" data-state={row.status}>{statuses[row.status]}</span>
                <small>Έκδοση {row.revision} · <time datetime={row.changed_at}>{date.format(new Date(row.changed_at))}</time></small>
              </div>
              <div class="terms">
                <strong>{price(row.amount_cents)}</strong>
                <small>για {row.duration_days===1 ? '1 ημέρα' : row.duration_days+' ημέρες'}</small>
              </div>
              <dl class="volume">
                <div><dt>Εκκρεμή</dt><dd>{count.format(row.pending_count)}</dd></div>
                <div><dt>Πληρωμές</dt><dd>{count.format(row.settled_count)}</dd></div>
                <div><dt>Αντιλογισμοί</dt><dd>{count.format(row.reversed_count)}</dd></div>
                <div><dt>Καθαρό ποσό</dt><dd>{price(row.net_cents)}</dd></div>
              </dl>
            </li>
          {/each}
        </ol>
        {#if rows.length>limit}
          <button type="button" class="admin-secondary" onclick={()=>limit+=pageSize}>Περισσότερες εκδόσεις</button>
        {/if}
      {:else}
        <p role="status">Δεν υπάρχει ακόμη ιστορικό. Αποθήκευσε ένα προσχέδιο για να εμφανιστεί εδώ η πρώτη έκδοση.</p>
        <a href="/admin/footvers?tab=subscriptions">Δημιουργία πλάνου</a>
      {/if}
    </section>
  {/if}
</section>

<style>
  .history{display:grid;min-width:0;gap:12px;overflow-wrap:anywhere;font-variant-numeric:tabular-nums}
  .history .admin-page-heading,.history h2,.history p,dl,dd,ol{margin:0}
  .history p,small,dt,.heading span{color:var(--admin-muted);font-size:.875rem}
  .history .admin-eyebrow,.volume div:last-child dd{color:var(--admin-gold)}
  .history .admin-error{color:var(--admin-error-ink)}
  .buttons,.heading,.identity{display:flex;align-items:center;gap:8px;flex-wrap:wrap}
  .heading{justify-content:space-between}
  .summary,.records,.readiness{display:grid;gap:10px;min-width:0}
  .history .records{margin-block-start:0}
  .records h2{scroll-margin-block-start:calc(var(--admin-header-height,64px) + 16px)}
  .metrics,.readiness dl,.volume,li{display:grid;gap:12px;min-width:0}
  .metrics{grid-template-columns:repeat(4,minmax(0,1fr))}
  .readiness dl{grid-template-columns:1.3fr 1fr 1fr}
  dd{font-weight:650}
  dd.blocked{color:var(--admin-warning-ink)}
  details{border-top:1px solid var(--admin-line)}
  summary{cursor:pointer;line-height:1.5;padding:10px 0;color:var(--admin-gold);font-weight:600;min-height:44px}
  details[open] summary{margin-bottom:8px}
  details p+p{margin-top:6px}
  ol{padding:0;list-style:none}
  li{padding:14px 0;border-top:1px solid var(--admin-line);align-items:center;
    grid-template-columns:minmax(0,1fr) minmax(6rem,auto) minmax(25rem,1.3fr)}
  .identity{gap:4px 8px}
  .identity small{width:100%}
  .tag{font-weight:600;font-size:.8125rem;padding:2px 8px;border-radius:var(--admin-radius);background:var(--admin-soft);color:var(--admin-muted)}
  .tag[data-state=published]{color:var(--admin-success-ink);background:var(--admin-success-fill)}
  .tag[data-state=paused]{color:var(--admin-warning-ink);background:var(--admin-warning-fill)}
  .tag[data-state=draft]{color:var(--admin-info-ink);background:var(--admin-info-fill)}
  .terms small{display:block}
  .volume{grid-template-columns:1fr 1fr 1fr 1.3fr;text-align:end}
  .volume dt{font-size:.8125rem}
  @media(max-width:1100px){
    li{grid-template-columns:minmax(0,1fr) auto}
    .terms{text-align:end}
    .volume{grid-column:1/-1;text-align:start}
    .volume div:last-child{text-align:end}
  }
  @media(max-width:860px){
    .metrics{grid-template-columns:repeat(2,minmax(0,1fr));gap:8px}
    .readiness dl{grid-template-columns:1fr 1fr}
    .readiness dl div:first-child{grid-column:1/-1}
  }
  @media(max-width:540px){
    .readiness dl{grid-template-columns:minmax(0,1fr)}
    .volume{grid-template-columns:repeat(2,minmax(0,1fr));gap:6px 12px}
    .volume div:nth-child(even){text-align:end}
    li{gap:10px}
    .buttons{width:100%}
    .buttons>*{flex:1 1 auto}
  }
</style>
