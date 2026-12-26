<script lang="ts">
  import { getContext, onMount } from 'svelte';
  import RecordActions from '../../../lib/public/RecordActions.svelte';
  import { browser } from '$app/env';
  import { page } from '$app/state';
  import { goto } from '$app/navigation';
  import { resolveWorkspaceSection } from '../../../lib/admin/workspace-sections.ts';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import { scopedAdminOrganization } from '../../../lib/admin/admin-organization.ts';
  import AdminTrainingFees from '../../../lib/admin/AdminTrainingFees.svelte';
  import AdminPlayerLifecyclePanel from '../../../lib/admin/AdminPlayerLifecyclePanel.svelte';
  import AdminSupplierBills from '../../../lib/admin/AdminSupplierBills.svelte';
  import AdminSupplierPaymentReview from '../../../lib/admin/AdminSupplierPaymentReview.svelte';
  import AdminFinanceOverview from '../../../lib/admin/AdminFinanceOverview.svelte';

  type Owner = 'lefteria_fc' | 'lefteria_fc_academy';
  type Status = { configured: boolean; environment: 'sandbox'; payment_links: boolean;
    subscriptions: boolean; employee_card_payouts: boolean; refunds: boolean; live_transactions: boolean };
  type ProviderEvent = { event_type: string; payment_state: string; error_code: number;
    reported_amount_cents: number | null; reported_currency: string | null;
    recorded_at: string };
  type Payment = { id: string; purpose: string; amount_cents: number;
    currency: 'EUR'; status: string; checkout_url: string | null;
    payer_email: string; created_at: string; last_provider_event: ProviderEvent | null };
  const auth = getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const organizations = $derived(
    $auth.status === 'authenticated' && $auth.session &&
    hasAdminPermission($auth.session.user.permissions, 'finance:read')
      ? $auth.session.user.organizations.filter((org): org is typeof org & { id: Owner } =>
          org.id === 'lefteria_fc' || org.id === 'lefteria_fc_academy') : []
  );
  let owner = $state<Owner | null>(null);
  let status = $state<Status | null>(null);
  let payments = $state<Payment[]>([]);
  let loading = $state(false);
  let failed = $state(false);
  let reload = $state(0);
  let purpose = $state('');
  let amount = $state('');
  let email = $state('');
  let first = $state('');
  let last = $state('');
  let writing = $state(false);
  let writeError = $state('');
  let lastLink = $state<string | null>(null);
  let requestId = $state<string | null>(null);
  // Reports and sandbox payment operations have different authorization gates.
  const orgWideAccess = $derived($auth.session?.user.role === 'super_admin' ||
    $auth.session?.user.role === 'accountant');
  const providerAccess = $derived($auth.session?.user.role === 'super_admin');
  const canWrite = $derived(providerAccess &&$auth.status === 'authenticated' && $auth.session &&
    hasAdminPermission($auth.session.user.permissions, 'finance:write') &&
    !!owner && organizations.some(org => org.id === owner));
  type Section='finance-overview'|'academy-fees'|'finance-supplier-bills'|'finance-supplier-payments'|'finance-provider';
  const sections=$derived<Section[]>(orgWideAccess&&owner?[
    'finance-overview','finance-supplier-bills','finance-supplier-payments',
    ...(providerAccess&&owner==='lefteria_fc_academy'?['academy-fees' as const]:[]),
    ...(providerAccess?['finance-provider' as const]:[])
  ]:['finance-provider']);
  let sectionHash=$state(browser?window.location.hash:'');
  onMount(()=>{
    const sync=()=>{sectionHash=window.location.hash;};
    sync();
    window.addEventListener('hashchange',sync);
    window.addEventListener('popstate',sync);
    return()=>{
      window.removeEventListener('hashchange',sync);
      window.removeEventListener('popstate',sync);
    };
  });
  $effect(()=>{
    // Also track route-driven navigation from the main sidebar.
    void page.url.href;
    if(browser)sectionHash=window.location.hash;
  });
  const activeSection=$derived(resolveWorkspaceSection(sectionHash,sections,
    owner==='lefteria_fc_academy'&&providerAccess&&page.url.searchParams.get('player_id')?'academy-fees':'finance-overview',
    {'academy-departure-review':'academy-fees'}));
  function selectSection(event:MouseEvent,section:Section){
    if(event.button!==0||event.ctrlKey||event.metaKey||event.altKey||event.shiftKey)return;
    event.preventDefault();
    if(!sections.includes(section))return;
    // Native fragment history does not remount editors or discard drafts.
    window.location.hash=section;
    sectionHash=window.location.hash;
  }
  const money = (cents: number) => new Intl.NumberFormat('el-CY',
    { style: 'currency', currency: 'EUR' }).format(cents / 100);

  function trustedLink(value: unknown): value is string {
    if (typeof value !== 'string' || value.length > 2048) return false;
    try {
      const uri = new URL(value);
      return uri.protocol === 'https:' && !uri.username && !uri.password &&
        (uri.hostname === 'sandbox.payabl.com' || uri.hostname === 'pay4.sandbox.payabl.com');
    } catch { return false; }
  }
  function verifiedProviderEvent(value: unknown): value is ProviderEvent | null {
    if (value === null) return true;
    if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
    const event = value as Record<string,unknown>;
    return typeof event.event_type === 'string' &&
      ['capture','order','refund','cft','reversal'].includes(event.event_type) &&
      typeof event.payment_state === 'string' && /^(?:|[a-z_]{1,32})$/.test(event.payment_state) &&
      Number.isSafeInteger(event.error_code) &&
      (event.reported_amount_cents === null || (Number.isSafeInteger(event.reported_amount_cents) &&
        (event.reported_amount_cents as number) >= 0 && (event.reported_amount_cents as number) <= 100000000)) &&
      (event.reported_currency === null || (typeof event.reported_currency === 'string' &&
        /^[A-Z]{3}$/.test(event.reported_currency))) &&
      typeof event.recorded_at === 'string' && !Number.isNaN(Date.parse(event.recorded_at));
  }
  function verifiedPayment(value: unknown): value is Payment {
    if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
    const row = value as Record<string, unknown>;
    return typeof row.id === 'string' && /^[0-9a-f-]{36}$/i.test(row.id) &&
      typeof row.purpose === 'string' && typeof row.payer_email === 'string' &&
      typeof row.amount_cents === 'number' && Number.isSafeInteger(row.amount_cents) &&
      row.amount_cents > 0 && row.amount_cents <= 100000000 &&
      row.currency === 'EUR' && typeof row.status === 'string' &&
      ['initiating','ready','awaiting_settlement','paid','failed','review_required'].includes(row.status) &&
      typeof row.created_at === 'string' &&
      (row.checkout_url === null || trustedLink(row.checkout_url)) &&
      verifiedProviderEvent(row.last_provider_event);
  }

  $effect(() => {
    if (browser && $auth.status === 'anonymous') void goto('/admin/login', { replace: true });
  });
  $effect(() => {
    const requested = page.url.searchParams.get('organization_id');
    const authorized = organizations.find(org => org.id === requested);
    const selected = authorized?.id ?? scopedAdminOrganization($auth.session?.user ?? null, organizations.map(org => org.id));
    if (owner !== selected) owner = selected;
  });
  $effect(() => {
    void owner;
    // A checkout URL from another organization must never be reused.
    lastLink = null;
    requestId = null;
  });
  $effect(() => {
    const selected = owner;
    const account = $auth.session?.user.id;
    const grants = organizations.map(org => org.id).join('|');
    const permissions = $auth.session?.user.permissions.join('|');
    const refresh = reload;
    void account; void grants; void permissions; void refresh;
    status = null; payments = []; failed = false; loading = false;
    // Keep the last checkout link visible across ledger refreshes.
    // A newly selected organization must still clear it separately.
    writeError = '';
    if (!browser || !selected || !providerAccess || $auth.status !== 'authenticated') return;
    const controller = new AbortController();
    loading = true;
    void (async () => {
      try {
        const query = '?organization_id=' + encodeURIComponent(selected);
        const [s,p] = await Promise.all([
          fetch('/api/admin/finance/payabl/status' + query,
            { credentials:'same-origin',cache:'no-store',signal:controller.signal }),
          fetch('/api/admin/finance/payabl/payment-requests' + query,
            { credentials:'same-origin',cache:'no-store',signal:controller.signal })
        ]);
        if (controller.signal.aborted) return;
        if (s.status === 401 || p.status === 401) { auth.invalidateSession(); return; }
        if (s.status === 403 || p.status === 403) { void auth.bootstrap(); throw Error('Access changed'); }
        if (!s.ok || !p.ok) throw Error('Finance service unavailable');
        const info: unknown = await s.json();
        const ledger: unknown = await p.json();
        if (!info || typeof info !== 'object' || (info as Status).environment !== 'sandbox' ||
            typeof (info as Status).configured !== 'boolean' ||
            (info as Status).live_transactions !== false ||
            !ledger || typeof ledger !== 'object' ||
            (ledger as {organization_id?:unknown}).organization_id !== selected ||
            !Array.isArray((ledger as {payments?:unknown}).payments) ||
            !(ledger as {payments:unknown[]}).payments.every(verifiedPayment))
          throw Error('Unverified Payabl response');
        if (!controller.signal.aborted && owner === selected) {
          status = info as Status;
          payments = (ledger as {payments:Payment[]}).payments;
        }
      } catch {
        if (!controller.signal.aborted) failed = true;
      } finally { if (!controller.signal.aborted) loading = false; }
    })();
    return () => controller.abort();
  });

  function parseCents(value: string): number | null {
    if (!/^\d{1,6}([.,]\d{1,2})?$/.test(value)) return null;
    const [whole, fraction=''] = value.replace(',', '.').split('.');
    const cents = Number(whole) * 100 + Number(fraction.padEnd(2,'0'));
    return Number.isSafeInteger(cents) && cents >= 1 && cents <= 100000000 ? cents : null;
  }

  async function createLink(event: SubmitEvent) {
    event.preventDefault();
    if (!browser || !canWrite || !owner || !status?.configured || writing) return;
    const selected = owner;
    const userId = $auth.session?.user.id;
    const cents = parseCents(amount);
    if (cents === null || purpose.trim() !== purpose || purpose.length < 3 ||
        purpose.length > 140 || !/^[\x20-\x7e]+$/.test(purpose) ||
        email.length > 50 || !/^[\x20-\x7e]+$/.test(email) || !email.includes('@') ||
        first.length > 50 || last.length > 50 ||
        !/^[\x20-\x7e]+$/.test(first) || !/^[\x20-\x7e]+$/.test(last)) {
      writeError = 'Ελέγξτε το ποσό και χρησιμοποιήστε δοκιμαστικά στοιχεία με λατινικούς χαρακτήρες.';
      return;
    }
    requestId ??= crypto.randomUUID();
    const originalRequestId = requestId;
    writing = true; writeError = ''; lastLink = null;
    try {
      const response = await fetch('/api/admin/finance/payabl/payment-requests?organization_id=' +
        encodeURIComponent(selected), {
        method:'POST',credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify({client_request_id:originalRequestId,amount_cents:cents,
          currency:'EUR',purpose,payer_email:email,
          payer_first_name:first,payer_last_name:last})
      });
      if (owner !== selected || $auth.session?.user.id !== userId) return;
      if (response.status === 401) { auth.invalidateSession(); return; }
      if (response.status === 403) { void auth.bootstrap(); return; }
      if (!response.ok) throw Error('Το αίτημα δεν ολοκληρώθηκε. Μην επαναλάβετε με άλλο αναγνωριστικό πριν από έλεγχο.');
      const output: unknown = await response.json();
      if (!output || typeof output !== 'object') throw Error('Δεν επαληθεύτηκε η απάντηση.');
      const result = output as Record<string,unknown>;
      if (result.status !== 'ready' || !trustedLink(result.checkout_url))
        throw Error('Δεν υπάρχει διαθέσιμος επαληθευμένος σύνδεσμος. Ελέγξτε την κατάσταση.');
      lastLink = result.checkout_url;
      requestId = null;
      // Do not call this a settled payment. Only the provider callback can do that.
      reload += 1;
    } catch(error) {
      if (owner === selected) writeError =
        error instanceof Error ? error.message : 'Ο πάροχος δεν απάντησε.';
    } finally { writing = false; }
  }
</script>

<svelte:head><title>Οικονομικά & λογιστήριο | Λευτεριά FC</title></svelte:head>

{#if $auth.status === 'authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="finance" busy={$auth.busy} onLogout={() => void auth.logout()}>
    <div class="admin-workspace-intro" data-testid="payabl-admin-sandbox">
      <p class="admin-eyebrow">ΔΙΑΧΕΙΡΙΣΗ · ΟΙΚΟΝΟΜΙΚΑ</p>
      <h1>Οικονομικά & λογιστήριο</h1>
      {#if $auth.session.user.role==='super_admin'||$auth.session.user.role==='accountant'}
        <a class="admin-secondary" href="/admin/settings/pos-vat"
          data-testid="finance-vat-settings-link">Ρυθμίσεις ΦΠΑ προϊόντων <span aria-hidden="true">→</span></a>
      {/if}
      <p class="admin-muted">Ξεχωριστά οικονομικά Πρώτης Ομάδας και Ακαδημίας. Τα ιστορικά
        στοιχεία προέρχονται από επαληθευμένα μητρώα, ενώ το Payabl παραμένει sandbox.</p>
    </div>
    {#if organizations.length}
      <section class="finance-context">
        <span class="admin-organization-context-label" data-testid="payabl-owner">{organizations.find(org => org.id === owner)?.name ?? 'Δεν υπάρχει εξουσιοδοτημένος οργανισμός'}</span>
        {#if organizations.length > 1}
          <nav class="finance-organization-tabs admin-workspace-tabs" aria-label="Οικονομικά ανά οργανισμό">
            {#each organizations as org (org.id)}
              <a href={'/admin/finance?organization_id='+encodeURIComponent(org.id)}
                aria-current={owner === org.id ? 'page' : undefined}>
                {org.id === 'lefteria_fc' ? 'Πρώτη Ομάδα' : 'Ακαδημία'}
              </a>
            {/each}
          </nav>
        {/if}
      </section>
      {#if orgWideAccess&&owner}
        <nav class="finance-tasks admin-workspace-tabs" aria-label="Εργασίες οικονομικών" data-testid="finance-workspace-navigation">
          {#if providerAccess&&owner==='lefteria_fc_academy'}<a href="#academy-fees" aria-current={activeSection==='academy-fees'?'page':undefined} onclick={event=>selectSection(event,'academy-fees')}>Χρεώσεις αθλητών & παραστατικά</a>{/if}
          <a href="#finance-overview" aria-current={activeSection==='finance-overview'?'page':undefined} onclick={event=>selectSection(event,'finance-overview')}>Οικονομική επισκόπηση</a>
          <a href="#finance-supplier-bills" aria-current={activeSection==='finance-supplier-bills'?'page':undefined} onclick={event=>selectSection(event,'finance-supplier-bills')}>Τιμολόγια προμηθευτών</a>
          <a href="#finance-supplier-payments" aria-current={activeSection==='finance-supplier-payments'?'page':undefined} onclick={event=>selectSection(event,'finance-supplier-payments')}>Εξοφλήσεις & έλεγχος</a>
          {#if providerAccess}<a href="#finance-provider" aria-current={activeSection==='finance-provider'?'page':undefined} onclick={event=>selectSection(event,'finance-provider')}>Payabl · sandbox</a>{/if}
        </nav>
        {#if providerAccess&&owner==='lefteria_fc_academy'}
          <div id="academy-fees" data-workspace-panel hidden={activeSection!=='academy-fees'} data-testid="academy-core-finance">
            {#if canWrite&&page.url.searchParams.get('player_id')}
              {#key page.url.searchParams.get('player_id')+'|'+$auth.session.user.id}
                <AdminPlayerLifecyclePanel playerId={page.url.searchParams.get('player_id')??''} actorId={$auth.session.user.id}/>
              {/key}
            {/if}
            <AdminTrainingFees {owner} configured={status?.configured===true&&status.payment_links===true}
              canWrite={!!canWrite} sessionId={$auth.session.user.id}
              focusPlayerId={page.url.searchParams.get('player_id') ?? ''} />
          </div>
        {/if}
        <div id="finance-overview" data-workspace-panel hidden={activeSection!=='finance-overview'}><AdminFinanceOverview {owner} sessionId={$auth.session.user.id}/></div>
        <div id="finance-supplier-bills" data-workspace-panel hidden={activeSection!=='finance-supplier-bills'}><AdminSupplierBills {owner} sessionId={$auth.session.user.id}
          canWrite={hasAdminPermission($auth.session.user.permissions, 'finance:write')}/></div>
        <div id="finance-supplier-payments" data-workspace-panel hidden={activeSection!=='finance-supplier-payments'}><AdminSupplierPaymentReview {owner} sessionId={$auth.session.user.id}
          canWrite={hasAdminPermission($auth.session.user.permissions, 'finance:write')}
          canReview={$auth.session.user.role === 'super_admin'}/></div>
      {/if}
      <div id="finance-provider" data-workspace-panel hidden={orgWideAccess&&(providerAccess?activeSection!=='finance-provider':activeSection!=='finance-overview')}>
      {#if !providerAccess}
        <section class="admin-panel" data-testid="finance-scoped-access">
          {#if $auth.session.user.role === 'accountant'}
            <h2>Πρόσβαση λογιστή</h2>
            <p>Η συνολική αναφορά είναι διαθέσιμη μόνο για τους οργανισμούς που σας έχουν ανατεθεί.
              Η χειροκίνητη καταχώριση τιμολογίων προμηθευτών είναι διαθέσιμη παραπάνω.
              Οι αιτήσεις χειροκίνητης εξόφλησης υποβάλλονται για ανεξάρτητο έλεγχο παραπάνω.
              Η πραγματική τραπεζική συμφωνία, η έκδοση εισπράξεων και η διπλογραφία παραμένουν υπό ανάπτυξη.</p>
          {:else}
            <h2>Οικονομικά ανατεθειμένων τοποθεσιών</h2>
            <p>Οι διαχειριστές πόλης ή τοποθεσίας δεν έχουν πρόσβαση στα συνολικά
              οικονομικά της Ακαδημίας ή σε ξένες τοποθεσίες.</p>
            {#if owner === 'lefteria_fc_academy'}
              <a href="/admin/territories?organization_id=lefteria_fc_academy">
                Προβολή επαληθευμένων οικονομικών ανά τοποθεσία</a>
            {/if}
          {/if}
        </section>
      {:else if loading}
        <section class="admin-panel" role="status">Ανάκτηση ασφαλών στοιχείων πληρωμών…</section>
      {:else if failed}
        <section class="admin-panel" role="alert">
          Τα στοιχεία πληρωμών δεν είναι διαθέσιμα. Δεν εμφανίζονται υποθέσεις για εξοφλήσεις.
          <button type="button" class="admin-secondary" onclick={() => reload++}>Ανανέωση</button>
        </section>
      {:else if status}
        <section class="admin-panel">
          <h2>Σύνδεση παρόχου</h2>
          <p>{status.configured ? 'Sandbox ενεργό · δοκιμαστικοί σύνδεσμοι μόνο.' :
            'Δεν έχουν ρυθμιστεί δοκιμαστικά διαπιστευτήρια payabl. από τον διαχειριστή συστήματος.'}</p>
          <p class="admin-muted">Συνδρομές, επιστροφές και πληρωμές προσωπικού: απαιτούν επιπλέον έγκριση παρόχου και ολοκλήρωση της ασφαλούς διαδικασίας.</p>
        </section>
        {#if canWrite && status.configured}
          <section class="admin-panel">
            <h2>Νέο δοκιμαστικό αίτημα</h2>
            <form onsubmit={createLink} class="payabl-form">
              <label for="payment-purpose">Αιτιολογία</label>
              <input id="payment-purpose" required maxlength="140" bind:value={purpose} placeholder="Academy fee test" />
              <label for="payment-amount">Ποσό EUR</label>
              <input id="payment-amount" required inputmode="decimal" bind:value={amount} placeholder="15.00" />
              <label for="payment-email">Δοκιμαστικό email</label>
              <input id="payment-email" type="email" required maxlength="50" bind:value={email} placeholder="test@example.com" />
              <label for="payment-first">Όνομα (λατινικά)</label>
              <input id="payment-first" required maxlength="50" bind:value={first} placeholder="Test" />
              <label for="payment-last">Επώνυμο (λατινικά)</label>
              <input id="payment-last" required maxlength="50" bind:value={last} placeholder="Customer" />
              <button type="submit" disabled={writing}>{writing ? 'Επικοινωνία με sandbox…' : 'Δημιουργία δοκιμαστικού συνδέσμου'}</button>
            </form>
            {#if writeError}<p role="alert">{writeError}</p>{/if}
            {#if lastLink}<p>Ο σύνδεσμος δημιουργήθηκε αλλά δεν έχει εξοφληθεί.
              <a href={lastLink} rel="noreferrer noopener" target="_blank">Άνοιγμα δοκιμαστικού checkout</a></p>{/if}
          </section>
        {/if}
        <section class="admin-panel" data-testid="payabl-payment-ledger">
          <h2>Ιστορικό αιτημάτων · {owner}</h2>
          {#if payments.length === 0}
            <p>Δεν έχουν καταγραφεί αιτήματα για αυτόν τον οργανισμό.</p>
          {:else}
            <ul class="payabl-list">
              {#each payments as payment (payment.id)}
                <li>
                  <strong>{payment.purpose}</strong>
                  <span>{money(payment.amount_cents)} · {payment.status === 'paid' ? 'Επαληθευμένη πληρωμή' :
                    payment.status === 'ready' ? 'Έτοιμο προς πληρωμή' :
                    payment.status === 'review_required' ? 'Απαιτείται συμφωνία συναλλαγής' :
                    payment.status === 'awaiting_settlement' ? 'Αναμονή εκκαθάρισης· όχι εξοφλημένο' :
                    'Σε εξέλιξη'}</span>
                  {#if payment.last_provider_event}
                    <small class="payabl-event" data-testid="payabl-latest-event">
                      Τελευταία καταγεγραμμένη ειδοποίηση: {payment.last_provider_event.event_type}
                      {#if payment.last_provider_event.payment_state}
                        · Κατάσταση παρόχου: {payment.last_provider_event.payment_state}
                      {/if}
                      · {new Intl.DateTimeFormat('el-CY', { dateStyle:'medium', timeStyle:'short',
                        timeZone:'Asia/Nicosia' }).format(new Date(payment.last_provider_event.recorded_at))}
                      {#if payment.status === 'review_required'}
                        · Απαιτείται ανεξάρτητη επιβεβαίωση στο payabl.
                      {/if}
                    </small>
                  {/if}
                  {#if trustedLink(payment.checkout_url) && payment.status === 'ready'}
                    <RecordActions label={'Ενέργειες πληρωμής: '+payment.purpose} context={JSON.stringify([$auth.session?.user.id,owner,payment.id,payment.status,$auth.session?.user.permissions])}>
                      {#snippet more()}
                        <a href={payment.checkout_url} target="_blank" rel="noreferrer noopener">Δοκιμαστικός σύνδεσμος</a>
                      {/snippet}
                    </RecordActions>
                  {/if}
                </li>
              {/each}
            </ul>
          {/if}
          <button type="button" class="admin-secondary" onclick={() => reload++}>Επαλήθευση εκ νέου</button>
        </section>
      {/if}
      </div>
    {:else}
      <section class="admin-panel" role="alert">Δεν υπάρχει δικαίωμα ανάγνωσης οικονομικών για ενεργό οργανισμό.</section>
    {/if}
  </AdminFrame>
{/if}

<style>
  #academy-fees,#finance-overview,#finance-supplier-bills,#finance-supplier-payments,#finance-provider{scroll-margin-top:96px}
  .admin-workspace-intro{display:grid;grid-template-columns:1fr auto;align-items:center;gap:4px 12px}
  .admin-workspace-intro :is(h1,p){margin:0}
  .admin-workspace-intro a{grid-column:2;grid-row:1/3}
  .admin-workspace-intro .admin-muted{grid-column:1/-1;font-size:.875rem}
  .finance-context{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:10px}
  .finance-context .finance-organization-tabs{margin:0;padding:0;border:0;background:none}
  .finance-tasks a{flex:auto;text-align:center}
  @media(max-width:780px){
    .admin-workspace-intro{grid-template-columns:minmax(0,1fr)}
    .admin-workspace-intro a{grid-area:auto;order:1;justify-self:start;margin-top:6px}
    .finance-tasks.admin-workspace-tabs{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));align-items:stretch}
    .finance-tasks a:last-child:nth-child(odd){grid-column:1/-1}
  }
  .payabl-form{display:grid;grid-template-columns:1fr;gap:.65rem;max-width:32rem}
  .payabl-form button{padding:.8rem}
  .payabl-list{list-style:none;margin:1rem 0;padding:0;display:grid;gap:.7rem}
  .payabl-list li{display:flex;gap:.6rem;flex-wrap:wrap;align-items:center;padding:.9rem;border:1px solid currentColor;border-radius:.5rem}
  .payabl-list span{margin-left:auto}
  .payabl-list .payabl-event{flex-basis:100%;opacity:.8;font-size:.85rem}
</style>
