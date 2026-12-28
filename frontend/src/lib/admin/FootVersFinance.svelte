<script lang="ts">
  import { onMount } from 'svelte';
  import { beforeNavigate } from '$app/navigation';
  import { createApiClient } from '../api/client';
  import type { components } from '../api/schema';
  import type { AdminAuthController } from './controller';
  import AdminStatTile from './AdminStatTile.svelte';

  type Finance = components['schemas']['FootVersFinance'];
  let { auth }: { auth: AdminAuthController } = $props();
  const api = createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const scope = new AbortController();
  const when = new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  const euros = new Intl.NumberFormat('el-CY',{currency:'EUR',style:'currency'});
  const kinds = new Map([['ad','Διαφήμιση'],['ad_balance','Πίστωση διαφημίσεων'],['listing','Θέση στον χάρτη'],['dedicated','Ενισχυμένο προφίλ']]);
  const methods = new Map([['card','Κάρτα'],['bank_transfer','Τραπεζική μεταφορά'],['unknown','Δεν αναφέρεται']]);
  let data = $state.raw<Finance | null>(null);
  let card = $state(false), transfer = $state(false), busy = $state(false), denied = $state(false);
  let error = $state(''), notice = $state(''), query = $state(''), kind = $state('all');
  const dirty = $derived(data && (data.card !== card || data.bank_transfer !== transfer));
  const rows = $derived(data?.payments.filter(row => (kind === 'all' || row.kind === kind) &&
    row.reference.toLowerCase().includes(query.trim().toLowerCase())) ?? []);

  function valid(value: Finance) {
    return Number.isSafeInteger(value.revision) && Number(value.revision)>0 &&
      typeof value.bank_transfer==='boolean' && typeof value.card==='boolean' &&
      [value.members,value.businesses,value.shared_matches,value.paid_profiles].every(n=>Number.isSafeInteger(n)&&Number(n)>=0) &&
      Array.isArray(value.payments) && value.payments.length<=100 && value.payments.every(row=>
        row && typeof row.reference==='string' && row.reference.length>0 && kinds.has(row.kind) &&
        Number.isSafeInteger(row.amount_cents) && Number(row.amount_cents)>0 && typeof row.reversed==='boolean' &&
        methods.has(row.method) && Number.isFinite(Date.parse(row.paid_at)));
  }

  async function request(save = false) {
    if (busy || denied || scope.signal.aborted) return;
    if (save && (!data || !dirty || !confirm('Να αποθηκευτούν οι τρόποι πληρωμής του FootVers;'))) return;
    if (!save && dirty && !confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές;')) return;
    const change = save && data ? {revision:data.revision,bank_transfer:transfer,card} : null;
    const options = {
      params:{query:{organization_id:'lefteria_fc'}},credentials:'same-origin' as const,
      redirect:'error' as const,cache:'no-store' as const,headers:{'X-Lefteria-Admin':'1'},
      signal:AbortSignal.any([scope.signal,AbortSignal.timeout(15_000)])
    };
    busy=true; error=''; notice='';
    if(!change) data=null;
    try {
      const result = change
        ? await api.PUT('/api/admin/footvers/finance',{...options,body:change})
        : await api.GET('/api/admin/footvers/finance',options);
      if (scope.signal.aborted) return;
      const {status} = result.response;
      if (status===401 || status===403) {
        data=null; denied=true;
        if(status===401) auth.invalidateSession(); else void auth.bootstrap();
        return;
      }
      if(status===409) {
        data=null; error='Οι ρυθμίσεις άλλαξαν. Ανανέωσε τα στοιχεία πριν κάνεις νέα αλλαγή.';
        return;
      }
      const next = result.data;
      if (!result.response.ok || !next || !valid(next) || (change &&
        (Number(next.revision)<=Number(change.revision) || next.card!==change.card || next.bank_transfer!==change.bank_transfer)))
        throw Error();
      data=next; transfer=next.bank_transfer; card=next.card;
      if (change) notice='Οι επιλογές αποθηκεύτηκαν.';
    } catch {
      data=null;
      error=change?'Η αποθήκευση δεν επιβεβαιώθηκε. Ανανέωσε τα στοιχεία πριν δοκιμάσεις ξανά.':
        'Τα οικονομικά στοιχεία δεν είναι διαθέσιμα. Δοκίμασε ξανά.';
    } finally {busy=false;}
  }

  beforeNavigate(({cancel})=>{
    if(dirty && !confirm('Έχεις μη αποθηκευμένες αλλαγές. Θέλεις να φύγεις;')) cancel();
  });
  onMount(()=>{void request();return ()=>scope.abort();});
</script>

<section class="finance" data-testid="footvers-finance" aria-busy={busy}>
  <header class="admin-page-heading">
    <h1>FootVers · Στατιστικά & πληρωμές</h1>
    {#if !denied}
      <button type="button" class="admin-secondary" disabled={busy} onclick={()=>void request()}>Ανανέωση</button>
    {/if}
  </header>
  {#if denied}<p class="admin-error" role="alert">Δεν έχεις πρόσβαση στα οικονομικά του FootVers.</p>{/if}
  {#if busy}<p role="status">Ενημέρωση στοιχείων…</p>{/if}
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if data}
    <div class="summary">
      <AdminStatTile icon="users" label="Μέλη" value={data.members}/>
      <AdminStatTile icon="bag" label="Επιχειρήσεις" value={data.businesses}/>
      <AdminStatTile icon="calendar" label="Κοινοποιημένοι αγώνες" value={data.shared_matches}/>
      <AdminStatTile icon="star" label="Προφίλ με συνδρομή" value={data.paid_profiles}/>
    </div>

    <section class="admin-panel">
      <h2>Τρόποι πληρωμής</h2>
      <p>Οι επιλογές αποθηκεύονται για το FootVers. Η σύνδεση με πάροχο και οι χρεώσεις παραμένουν ανενεργές.</p>
      <div class="methods">
        <label><input type="checkbox" disabled={busy} bind:checked={transfer} onchange={()=>notice=''}/>Τραπεζική μεταφορά</label>
        <label><input type="checkbox" disabled={busy} bind:checked={card} onchange={()=>notice=''}/>Κάρτα</label>
        <button type="button" class="admin-primary" disabled={busy||!dirty} onclick={()=>void request(true)}>Αποθήκευση</button>
      </div>
      {#if notice}<p class="admin-success" role="status">{notice}</p>{/if}
    </section>

    <section class="admin-panel">
      <h2>Πρόσφατες πληρωμές</h2>
      {#if data.payments.length}
        <p>Έως 100 πρόσφατες εγγραφές σε ευρώ. Οι ημερομηνίες εμφανίζονται σε ώρα Κύπρου.</p>
        <div class="filters">
          <label>Κωδικός αναφοράς<input type="search" bind:value={query} autocomplete="off" maxlength="128"/></label>
          <label>Κατηγορία<select bind:value={kind}>
            <option value="all">Όλες</option>
            {#each [...kinds] as [value,label]}<option {value}>{label}</option>{/each}
          </select></label>
        </div>
        <ul aria-label="Καταχωρίσεις λογιστηρίου">
          {#each rows as row}
            <li>
              <div><b>{kinds.get(row.kind)}</b><time datetime={row.paid_at}>{when.format(new Date(row.paid_at))}</time></div>
              <div>{methods.get(row.method)}<code>{row.reference}</code></div>
              <div class="amount"><b>{euros.format(Number(row.amount_cents)/100)}</b>
                <span class:reversed={row.reversed}>{row.reversed?'Αντιλογισμός':'Καταχωρίστηκε'}</span>
              </div>
            </li>
          {/each}
        </ul>
        {#if !rows.length}<p role="status">Δεν βρέθηκαν πληρωμές με αυτά τα φίλτρα.</p>{/if}
      {:else}
        <p role="status">Δεν υπάρχουν καταχωρισμένες πληρωμές.</p>
      {/if}
    </section>
  {/if}
</section>

<style>
  .finance{min-width:0;overflow-wrap:anywhere;display:grid;gap:1rem}
  .summary{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,13rem),1fr));gap:.75rem}
  .methods,.filters,.methods label{display:flex;align-items:center;gap:.5rem 1rem;flex-wrap:wrap}
  .methods label{min-height:44px;cursor:pointer;gap:.5rem}
  .methods input{accent-color:var(--admin-gold);width:1.2rem;height:1.2rem}
  .methods button{margin-inline-start:auto}
  .filters label{flex:1 1 14rem;min-width:0;display:grid;gap:.3rem}
  ul{padding:0;list-style:none;margin:1rem 0 0}
  li{padding:.85rem 0;display:grid;align-items:center;grid-template-columns:1fr 1fr auto;gap:.5rem;border-top:1px solid var(--admin-line)}
  .amount{text-align:right;font-variant-numeric:tabular-nums}
  li b{font-size:1rem}
  .amount span, time,code{display:block;color:var(--admin-muted);font-size:.875rem}
  code{user-select:all}
  .amount .reversed{color:var(--admin-warning-ink)}
  p{color:var(--admin-muted);margin:.5rem 0 1rem}
  .admin-success{color:var(--admin-success-ink)}
  @media(max-width:600px){
    li{grid-template-columns:minmax(0,1fr) auto}
    .amount{grid-column:2;grid-row:1/3}
    .methods button{width:100%}
  }
  @media(max-width:350px){li{display:block}.amount{text-align:start}}
</style>
