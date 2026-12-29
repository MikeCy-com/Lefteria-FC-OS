<script lang="ts">
  import { onMount, tick } from 'svelte';
  import { beforeNavigate } from '$app/navigation';
  import { createApiClient } from '../api/client';
  import type { components } from '../api/schema';
  import { money } from '../mobile/footvers/world';
  import { continuous, deadline, responseClock, type WorldClock } from '../mobile/footvers/world-clock';
  import { canOperateFootVers } from './permissions';
  import type { AdminAuthController } from './controller';
  import { validInvoiceReference } from './footvers-business-review';
  import { impressionPrice, validAdvertisingPage, type AdvertisingPage } from './footvers-advertising';

  type Change = components['schemas']['FootVersSetAdPrice'] | components['schemas']['FootVersVerifyDeposit'];
  let { auth, onDenied }: {auth:AdminAuthController; onDenied:()=>void} = $props();
  const api=createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const scope=new AbortController();
  const options=()=>({
    credentials:'same-origin' as const,cache:'no-store' as const,redirect:'error' as const,
    headers:{'X-Lefteria-Admin':'1'},signal:AbortSignal.any([scope.signal,AbortSignal.timeout(15_000)])
  });
  const calendar=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'medium'});
  const when=(value:string)=>calendar.format(new Date(value));
  const user=$derived($auth.status==='authenticated' ? $auth.session?.user : null);
  const actor=$derived(user && canOperateFootVers(user) ? user.id : null);

  let data=$state.raw<AdvertisingPage|null>(null), clock=$state.raw<WorldClock|null>(null);
  let cursors=$state.raw<string[]>([]), busy=$state(false), current=$state(false);
  let error=$state(''), notice=$state(''), editing=$state(false), draft=$state('');
  let selected=$state(''), reference=$state('');
  let rateInput=$state<HTMLInputElement>(), invoiceInput=$state<HTMLInputElement>();
  let heading=$state<HTMLHeadingElement>();
  const rate=$derived(impressionPrice(draft));
  const dirty=$derived(editing && rate!==data?.unit_cost_cents);
  const invoiceValid=$derived(validInvoiceReference(reference));
  const received=$derived(data?.requests.filter(row=>row.status==='received').length??0);
  const hold=$derived(data?.payment_status==='paused'?'Το λογιστήριο έχει διακόψει την επιβεβαίωση πληρωμών.':
    data?.payment_status==='incomplete'?'Οι κινήσεις και οι επιστροφές δεν συμφωνούν με το λογιστήριο.':
    'Χρειάζεται νέα επιβεβαίωση από το λογιστήριο.');

  // A stale or suspended tab cannot extend the server's verification window.
  function validUntil() {
    return clock && data?.paid_delivery_until
      ? Math.min(clock.sent+300_000,deadline(clock,Date.parse(data.paid_delivery_until))) : -Infinity;
  }
  function canVerify() {
    const now=performance.now();
    return data?.payment_status==='current' && clock!==null && continuous(clock,now) && now<validUntil();
  }
  function expire() {
    if (!current || canVerify()) return;
    current=false; selected=''; reference='';
  }
  $effect(()=>{
    if (!current) return;
    const timer=setTimeout(expire,Math.max(1,Math.ceil(validUntil()-performance.now())));
    window.addEventListener('focus',expire);
    window.addEventListener('pageshow',expire);
    document.addEventListener('visibilitychange',expire);
    return ()=>{
      clearTimeout(timer);
      window.removeEventListener('focus',expire);
      window.removeEventListener('pageshow',expire);
      document.removeEventListener('visibilitychange',expire);
    };
  });

  function reset() {
    selected=''; reference=''; editing=false; draft='';
  }
  function leaveDraft() {
    return (!dirty && !reference) || confirm('Θα χαθούν οι αλλαγές που δεν αποθήκευσες. Να συνεχίσεις;');
  }
  async function editPrice() {
    if (busy || !data || !leaveDraft()) return;
    reset(); notice=''; error='';
    draft=(Number(data.unit_cost_cents)/100).toFixed(2).replace('.',',');
    editing=true;
    await tick(); rateInput?.focus();
  }
  async function openReceipt(id:string) {
    expire();
    if (busy || !current || !data?.requests.some(r=>r.request_id===id && r.status==='received') || !leaveDraft()) return;
    reset(); notice=''; error=''; selected=id;
    await tick(); invoiceInput?.focus();
  }
  function save() {
    if (!data || busy || !editing || !dirty || rate===null) return;
    if (!confirm('Να αλλάξει η τιμή ανά εμφάνιση από '+money(data.unit_cost_cents)+' σε '+money(rate)+';\n'+
      'Οι 1.000 εμφανίσεις θα κοστίζουν '+money(rate*1000)+'. Η αλλαγή ισχύει μόνο για νέες υποβολές.')) return;
    void load([],{revision:data.revision,unit_cost_cents:rate});
  }
  function verify() {
    const row=data?.requests.find(r=>r.request_id===selected);
    expire();
    if (!current || !row || row.status!=='received' || !invoiceValid || busy) return;
    if (!confirm('Να επαληθευτεί το παραστατικό για πίστωση '+money(row.amount_cents)+' στη σελίδα «'+
      row.business_name+'»;\nΑίτημα '+row.request_id+'\nΗ επαλήθευση δεν χρεώνει λογαριασμό και δεν ξεκινά διαφήμιση.')) return;
    // Confirmation may have been open past the deadline. Build the command
    // only from the current immutable request, never from an editable amount.
    expire();
    if (!current || selected!==row.request_id) return;
    void load([],{business_id:row.business_id,request_id:row.request_id,amount_cents:row.amount_cents,
      invoice_reference:reference.trim()});
  }

  function denied(status:number) {
    data=null; clock=null; current=false; reset(); onDenied();
    if (status===401) auth.invalidateSession(); else void auth.bootstrap();
  }
  async function load(trail:string[],change?:Change) {
    const account=actor;
    if (!account || $auth.busy || busy || scope.signal.aborted || (!change && !leaveDraft())) return;
    if (change && 'invoice_reference' in change && (!current || !canVerify())) {expire();return;}
    const stale=()=>scope.signal.aborted || actor!==account;
    const restoring=data!==null;
    busy=true; error=''; notice=''; reset(); data=null; current=false; clock=null;
    try {
      // Only a read may follow an ambiguous write. Never replay a verification.
      if (change) {
        try {
          const result='invoice_reference' in change
            ? await api.POST('/api/admin/footvers/advertising/verify',{...options(),body:change})
            : await api.PUT('/api/admin/footvers/advertising',{...options(),body:change});
          if (stale()) return;
          const status=result.response.status;
          if (status===401) {denied(status);return;}
          if (status===403) {
            error='invoice_reference' in change
              ? 'Δεν επιτρέπεται η επαλήθευση αυτού του αιτήματος. Για δική σου σελίδα απαιτείται άλλος διαχειριστής.'
              : 'Δεν επιτρέπεται η αλλαγή της τιμής.';
            await auth.bootstrap();
            if (stale()) return;
          } else if (status===409) {
            error='invoice_reference' in change
              ? 'Το αίτημα άλλαξε ή το παραστατικό δεν αντιστοιχεί στο ποσό. Έλεγξε ξανά με το λογιστήριο.'
              : 'Η τιμή άλλαξε από άλλον διαχειριστή. Έλεγξε την τρέχουσα τιμή.';
          } else if (status===429) {
            error='Έγιναν πολλές προσπάθειες. Ανανέωσε τη λίστα αργότερα.';
            return;
          } else if (!result.response.ok || result.data?.updated!==true) throw Error();
          else notice='invoice_reference' in change ? 'Η πίστωση της σελίδας καταχωρίστηκε.' : 'Η τιμή για νέες υποβολές αποθηκεύτηκε.';
        } catch {
          if (stale()) return;
          error='Η αλλαγή δεν επιβεβαιώθηκε. Έλεγξε τα τελευταία στοιχεία πριν δοκιμάσεις ξανά.';
        }
      }
      const sent=performance.now(), wall=Date.now();
      const result=await api.GET('/api/admin/footvers/advertising',{
        ...options(),params:{query:trail.length?{before:trail.at(-1)}:{}}
      });
      if (stale()) return;
      const status=result.response.status;
      if (status===401 || status===403) {denied(status);return;}
      if (!result.response.ok || !result.data || !validAdvertisingPage(result.data,trail)) throw Error();
      const page=result.data;
      if (change && notice && 'unit_cost_cents' in change && (page.unit_cost_cents!==change.unit_cost_cents ||
        Number(page.revision)<=Number(change.revision))) notice='Η τρέχουσα τιμή άλλαξε. Έλεγξέ την ξανά.';
      if (change && notice && 'request_id' in change && page.requests.some(row=>row.request_id===change.request_id)) {
        notice=''; error='Η κατάσταση του αιτήματος δεν επιβεβαιώθηκε. Ανανέωσε τη λίστα.';
        return;
      }
      data=page; cursors=trail;
      clock=responseClock(sent,wall,result.response.headers.get('Date'));
      current=canVerify();
    } catch {
      if (!stale()) error=(error+' Δεν φορτώθηκαν τα πιο πρόσφατα στοιχεία. Δοκίμασε ανανέωση.').trim();
    } finally {
      busy=false;
      if (restoring && !stale()) heading?.focus();
    }
  }

  beforeNavigate(({cancel})=>{if(actor && !leaveDraft()) cancel();});
  onMount(()=>{void load([]);return ()=>scope.abort();});
</script>

<section class="advertising" aria-busy={busy} data-testid="footvers-advertising">
  <header>
    <h2 tabindex="-1" bind:this={heading}>Τιμή ανά εμφάνιση</h2>
    <button class="admin-secondary" type="button" disabled={busy || $auth.busy} onclick={()=>void load([])}>Ανανέωση</button>
  </header>
  {#if busy}<p role="status">Ενημέρωση στοιχείων…</p>{/if}
  {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
  {#if notice}<p class="admin-success" role="status">{notice}</p>{/if}
  {#if data}
    <section class="admin-panel price">
      <div class="figures">
        <div><small>Ανά επιβεβαιωμένη εμφάνιση</small><strong>{money(data.unit_cost_cents)}</strong></div>
        <div><small>Για 1.000 εμφανίσεις</small><strong>{money(Number(data.unit_cost_cents)*1000)}</strong></div>
        {#if !editing}<button type="button" class="admin-secondary" onclick={()=>void editPrice()}>Αλλαγή τιμής</button>{/if}
      </div>
      <p>Η τιμή ισχύει για νέες διαφημίσεις και προωθήσεις αναρτήσεων. Οι ήδη υποβληθείσες κρατούν την αρχική τιμή ακόμη κι αν αλλάξει το όριο δαπάνης.</p>
      <small>Τελευταία αλλαγή · <time datetime={data.changed_at}>{when(data.changed_at)}</time> · Ώρα Κύπρου</small>
      {#if editing}
        <form onsubmit={event=>{event.preventDefault();save();}}>
          <label>Νέα τιμή ανά εμφάνιση σε ευρώ
            <input bind:this={rateInput} inputmode="decimal" bind:value={draft} required maxlength="9"
              autocomplete="off" aria-invalid={rate===null} aria-describedby="price-help" />
          </label>
          <div id="price-help" aria-live="polite">
            {#if rate===null}
              <p class="warning">Δώσε ποσό από 0,01 έως 100.000 ευρώ με έως δύο δεκαδικά ψηφία.</p>
            {:else}
              <p>Με αυτή την τιμή, 1.000 επιβεβαιωμένες εμφανίσεις κοστίζουν <b>{money(rate*1000)}</b>.</p>
            {/if}
          </div>
          <p>Οι επιχειρήσεις με παλαιότερη εκτίμηση θα χρειαστούν νέα προεπισκόπηση πριν από την υποβολή.</p>
          <div class="actions">
            <button type="submit" class="admin-primary" disabled={busy || $auth.busy || !dirty || rate===null}>Αποθήκευση τιμής</button>
            <button type="button" class="admin-secondary" onclick={reset}>Άκυρο</button>
          </div>
        </form>
      {/if}
    </section>

    <header>
      <h2>Αιτήματα πίστωσης</h2>
      <span>Για επαλήθευση · {received} από {data.requests.length} στη σελίδα</span>
    </header>
    <p>Η πίστωση χρησιμοποιείται για διαφημίσεις και προωθήσεις μόνο στη σελίδα της επιχείρησης. Για δική σου σελίδα χρειάζεται έλεγχος από άλλον διαχειριστή.</p>
    <div class="checkpoint" class:held={!current} role="status">
      {#if current && data.paid_delivery_until}
        Η επιβεβαίωση του λογιστηρίου ισχύει έως
        <time datetime={data.paid_delivery_until}>{when(data.paid_delivery_until)}</time> · Ώρα Κύπρου
      {:else}
        {hold} Η επαλήθευση πιστώσεων είναι σε παύση. Ανανέωσε τα στοιχεία πριν συνεχίσεις.
      {/if}
    </div>

    {#each data.requests as row (row.request_id)}
      {@const ready=row.status==='received'}
      {@const refund=row.status==='refund_pending'}
      <article class="admin-panel" aria-label={'Αίτημα πίστωσης · '+row.business_name}>
        <header>
          <h3>{row.business_name}</h3>
          <span class="badge" class:ready class:warning={refund}>
            {refund?'Εκκρεμεί επιστροφή':ready?'Προς επαλήθευση':'Αναμονή πληρωμής'}
          </span>
        </header>
        <div class="summary">
          <strong>{money(row.amount_cents)}</strong>
          <span>{row.method==='bank_transfer'?'Τραπεζική μεταφορά':'Κάρτα'}</span>
        </div>
        <dl>
          <div><dt>Αίτημα · Ώρα Κύπρου</dt><dd><time datetime={row.requested_at}>{when(row.requested_at)}</time></dd></div>
          {#if row.paid_at}
            <div><dt>Πληρωμή · Ώρα Κύπρου</dt><dd><time datetime={row.paid_at}>{when(row.paid_at)}</time></dd></div>
          {/if}
          <div><dt>Κωδικός αιτήματος</dt><dd><code>{row.request_id}</code></dd></div>
          <div><dt>Κωδικός σελίδας</dt><dd><code>{row.business_id}</code></dd></div>
        </dl>
        {#if refund}
          <p class="warning">Η πληρωμή έφτασε αφού η επιχείρηση ακύρωσε το αίτημα. Το ποσό δεν μπορεί να πιστωθεί στη σελίδα. Το λογιστήριο πρέπει να ελέγξει την πληρωμή και να διεκπεραιώσει την επιστροφή εκτός FootVers.</p>
        {:else if ready && current && selected===row.request_id}
          <form onsubmit={event=>{event.preventDefault();verify();}}>
            <label>Κωδικός παραστατικού
              <input bind:this={invoiceInput} bind:value={reference} required maxlength="64" autocomplete="off"
                autocapitalize="characters" spellcheck="false" placeholder="INV-…" aria-describedby="reference-help"
                aria-invalid={reference.length>0 && !invoiceValid}/>
            </label>
            <p id="reference-help">Έλεγξε ότι το παραστατικό αφορά αυτή τη σελίδα και το ποσό των <b>{money(row.amount_cents)}</b>.
              Ο κωδικός αρχίζει με INV- και ακολουθούν 3 έως 60 κεφαλαία λατινικά γράμματα, αριθμοί ή παύλες.</p>
            <div class="actions">
              <button type="submit" class="admin-primary" disabled={!invoiceValid || busy || $auth.busy}>Επαλήθευση και πίστωση</button>
              <button type="button" class="admin-secondary" onclick={reset}>Άκυρο</button>
            </div>
          </form>
        {:else if ready}
          <button type="button" class="admin-primary" disabled={!current || busy || $auth.busy}
            aria-label={'Έλεγχος παραστατικού για '+row.business_name} onclick={()=>void openReceipt(row.request_id)}>Έλεγχος παραστατικού</button>
        {/if}
      </article>
    {:else}
      <p class="admin-panel" role="status">Δεν υπάρχουν εκκρεμή αιτήματα σε αυτή τη σελίδα.</p>
    {/each}
    {#if cursors.length || data.next_before}
      <nav aria-label="Σελίδες αιτημάτων πίστωσης">
        <button type="button" disabled={busy || cursors.length===0} onclick={()=>void load(cursors.slice(0,-1))}>Προηγούμενα</button>
        <span>Σελίδα {cursors.length+1}</span>
        <button type="button" disabled={busy || !data.next_before}
          onclick={()=>{if (data?.next_before) void load([...cursors,data.next_before]);}}>Επόμενα</button>
      </nav>
    {/if}
  {/if}
</section>

<style>
  .advertising{display:grid;min-width:0;gap:1rem;overflow-wrap:anywhere}
  header,.actions,.summary,nav,.figures{display:flex;align-items:center;gap:.75rem 1rem;flex-wrap:wrap}
  header,nav{justify-content:space-between}
  h2,h3,p,dd{margin:0}
  h2,h3{font-family:var(--admin-display)}
  h2{font-size:1.45rem}
  h3{font-size:1.25rem}
  p,small,dt,header>span,.summary span{color:var(--admin-muted);line-height:1.5}
  small,dt,header>span{font-size:.875rem}
  .price{display:grid;gap:.75rem;border-inline-start:3px solid var(--admin-gold)}
  .figures div{flex:1 1 11rem}
  .figures strong,.summary strong{font:750 1.5rem/1.2 var(--admin-display);font-variant-numeric:tabular-nums}
  .figures strong{display:block;margin-top:.25rem;font-size:1.75rem}
  .figures div:first-child strong{color:var(--admin-gold)}
  .checkpoint,form{padding:1rem;border-radius:var(--admin-radius);background:var(--admin-soft)}
  .checkpoint{line-height:1.5;border-inline-start:3px solid var(--admin-success-ink)}
  .checkpoint.held{border-color:var(--admin-warning-ink)}
  .warning,.checkpoint.held{color:var(--admin-warning-ink)}
  .badge{padding:.25rem .6rem;border-radius:var(--admin-radius);background:var(--admin-soft)}
  .badge.ready{background:var(--admin-tint);color:var(--admin-gold)}
  .summary{margin-top:.75rem}
  dl{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:.75rem 1.5rem;margin:.75rem 0 0;padding-top:.75rem;border-top:1px solid var(--admin-line)}
  code{user-select:all;font-size:.875rem}
  article>button,article>form,article>p.warning{margin-top:1rem}
  form,label{display:grid;min-width:0;gap:.75rem}
  label{max-width:28rem;gap:.35rem}
  input{min-width:0;min-height:44px;background:var(--admin-rail);color:var(--admin-text);border:1px solid var(--admin-border);border-radius:var(--admin-radius);padding:.5rem}
  .admin-success{color:var(--admin-success-ink)}
  @media(max-width:680px){
    dl{grid-template-columns:1fr}
    .actions button,.figures button,article>button{flex:1 1 auto;width:100%}
  }
</style>
