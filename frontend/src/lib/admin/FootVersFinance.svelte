<script lang="ts">
  import ActionReview from './ActionReview.svelte';
  import { onMount } from 'svelte';
  import { beforeNavigate } from '$app/navigation';
  import { createApiClient } from '../api/client';
  import type { components } from '../api/schema';
  import type { AdminAuthController } from './controller';
  import AdminStatTile from './AdminStatTile.svelte';
  import AdminDashboardSummary from './AdminDashboardSummary.svelte';
  import AdminRecordsTable from './AdminRecordsTable.svelte';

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
  let error = $state(''), notice = $state('');
  const dirty = $derived(data && (data.card !== card || data.bank_transfer !== transfer));
  type Payment=Finance['payments'][number];
  const reversals=$derived(data?.payments.filter(row=>row.reversed).length??0);
  const paymentLabel=(row:Payment)=>row.reversed?'Αντιλογισμός':'Καταχωρίστηκε';
  function reset(){
    if(!data||busy)return;
    card=data.card;transfer=data.bank_transfer;notice='';
  }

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
    if (save) {
      if (!data || !dirty || !await reviewDialog.ask('Τρόποι πληρωμής FootVers',
        'Τραπεζική μεταφορά · '+(transfer?'Ενεργή':'Ανενεργή')+'\nΚάρτα · '+(card?'Ενεργή':'Ανενεργή')+
        '\n\nΗ αποθήκευση δεν ενεργοποιεί χρεώσεις.', 'Αποθήκευση τρόπων πληρωμής')) return;
      if (busy || denied || scope.signal.aborted || !data || !dirty || $auth.busy) return;
    }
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
  let reviewDialog: ActionReview;
</script>

<ActionReview bind:this={reviewDialog} disabled={busy||denied||$auth.busy||!dirty}
  context={JSON.stringify([$auth.session?.user.id,data?.revision,transfer,card])}/>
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
    <AdminDashboardSummary title="Στοιχεία FootVers">
      <AdminStatTile icon="users" label="Μέλη" value={data.members}/>
      <AdminStatTile icon="bag" label="Επιχειρήσεις" value={data.businesses}/>
      <AdminStatTile icon="calendar" label="Κοινοποιημένοι αγώνες" value={data.shared_matches}/>
      <AdminStatTile icon="star" label="Προφίλ με συνδρομή" value={data.paid_profiles}/>
    </AdminDashboardSummary>

    <section class="admin-panel">
      <h2>Τρόποι πληρωμής</h2>
      <p>Οι επιλογές αποθηκεύονται για το FootVers. Η σύνδεση με πάροχο και οι χρεώσεις παραμένουν ανενεργές.</p>
      <div class="methods">
        <label><input type="checkbox" disabled={busy} bind:checked={transfer} onchange={()=>notice=''}/>Τραπεζική μεταφορά</label>
        <label><input type="checkbox" disabled={busy} bind:checked={card} onchange={()=>notice=''}/>Κάρτα</label>
        <button type="button" class="admin-secondary" disabled={busy||!dirty} onclick={reset}>Αναίρεση</button>
        <button type="button" class="admin-primary" disabled={busy||!dirty} onclick={()=>void request(true)}>Αποθήκευση τρόπων πληρωμής</button>
      </div>
      {#if dirty}<p role="status">Οι αλλαγές δεν έχουν αποθηκευτεί.</p>{/if}
      {#if notice}<p class="admin-success" role="status">{notice}</p>{/if}
    </section>

    <section class="admin-panel">
      <h2>Πρόσφατες πληρωμές</h2>
      {#if data.payments.length}
        <p>Έως 100 πρόσφατες εγγραφές σε ευρώ. Οι ημερομηνίες εμφανίζονται σε ώρα Κύπρου.</p>
        <p class="totals">Στη λίστα · Καταχωρίσεις {data.payments.length-reversals} · Αντιλογισμοί {reversals}</p>
        <AdminRecordsTable title="Καταχωρίσεις λογιστηρίου" rows={data.payments} disabled={busy}
          searchLabel="Κωδικός αναφοράς" text={row=>row.reference}
          facets={[{label:'Κατηγορία',values:[...kinds],by:row=>row.kind},
            {label:'Τρόπος',values:[...methods],by:row=>row.method},
            {label:'Κατάσταση',values:[['recorded','Καταχωρίσεις'],['reversed','Αντιλογισμοί']],
              by:row=>row.reversed?'reversed':'recorded'}]}
          columns={[{label:'Αναφορά',by:row=>row.reference},{label:'Ημερομηνία',by:row=>Date.parse(row.paid_at)},
            {label:'Τρόπος',by:row=>methods.get(row.method)??''},{label:'Ποσό',by:row=>Number(row.amount_cents)}]}>
          {#snippet cell(row:Payment,index:number)}
            {#if index===0}<b>{kinds.get(row.kind)}</b><code>{row.reference}</code>
            {:else if index===1}<time datetime={row.paid_at}>{when.format(new Date(row.paid_at))}</time>
            {:else if index===2}{methods.get(row.method)}
            {:else}<b>{euros.format(Number(row.amount_cents)/100)}</b>
              <span class="state" class:reversed={row.reversed}>{paymentLabel(row)}</span>
            {/if}
          {/snippet}
        </AdminRecordsTable>
      {:else}
        <p role="status">Δεν υπάρχουν καταχωρισμένες πληρωμές.</p>
      {/if}
    </section>
  {/if}
</section>

<style>
  .finance{min-width:0;overflow-wrap:anywhere;display:grid;gap:1rem}
  .methods,.methods label{display:flex;align-items:center;gap:.5rem 1rem;flex-wrap:wrap}
  .methods label{min-height:44px;cursor:pointer;gap:.5rem}
  .methods input{accent-color:var(--admin-gold);width:1.2rem;height:1.2rem}
  .methods button{min-height:44px}
  .methods .admin-secondary{margin-inline-start:auto}
  .state,code{display:block;color:var(--admin-muted);font-size:.875rem;overflow-wrap:anywhere}
  code{user-select:all}
  .reversed{color:var(--admin-warning-ink)}
  .totals{color:var(--admin-text);font-weight:600}
  p{color:var(--admin-muted);margin:.5rem 0 1rem}
  .admin-success{color:var(--admin-success-ink)}
  @media(max-width:700px){
    .methods{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px}
    .methods label{grid-column:1/-1}
    .methods .admin-secondary{margin:0}
    .methods button{width:100%;min-width:0;padding-inline:6px;white-space:normal;overflow-wrap:anywhere}
  }
</style>
