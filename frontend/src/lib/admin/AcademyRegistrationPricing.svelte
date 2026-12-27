<script lang="ts">
  import { onDestroy } from 'svelte';
  import { createApiClient } from '../api/client.ts';
  import type { components } from '../api/schema';

  type Pricing = components['schemas']['AcademyPricingView'];
  type Change = components['schemas']['AcademyPricingChange'];
  const api = createApiClient({baseUrl:''});
  const route = '/api/admin/academy/registration-pricing';
  const items = ['Εγγραφή', 'Επίσημη στολή', 'Υποχρεωτική εκτύπωση'];
  let expanded = $state(false);
  let current = $state.raw<Pricing | null>(null);
  let monthly = $state<number[]>([]);
  let extras = $state<number[]>([]);
  let busy = $state(false);
  let conflict = $state(false);
  let message = $state('');
  let error = $state('');
  let confirmed = $state(false);
  let active: AbortController | null = null;
  let previous: { key:string; id:string } | null = null;

  const values = $derived([...monthly, ...extras]);
  const valid = $derived(values.length === 8 &&
    values.every(amount => Number.isSafeInteger(amount) && amount >= 0 && amount <= 100000));
  const exceptional = $derived(valid && (values.includes(0) ||
    monthly.some((amount,index) => index > 0 && amount < monthly[index-1])));
  const changed = $derived(!!current && valid && (
    current.quotes.some((row,index) => row.monthly_eur !== monthly[index]) ||
    current.quotes[0].registration_fee_eur !== extras[0] ||
    current.quotes[0].kit_fee_eur !== extras[1] || current.quotes[0].printing_fee_eur !== extras[2]));

  function install(view:Pricing) {
    if (!view?.version || !Array.isArray(view.quotes) || view.quotes.length !== 5 ||
        !view.quotes.every((row,i) => row.players === i+1 && row.version &&
          [row.monthly_eur,row.registration_fee_eur,row.kit_fee_eur,row.printing_fee_eur,
            row.initial_total_eur].every(value => Number.isSafeInteger(value)))) throw Error();
    const first = view.quotes[0];
    current = view;
    monthly = view.quotes.map(row => Number(row.monthly_eur));
    extras = [first.registration_fee_eur,first.kit_fee_eur,first.printing_fee_eur].map(Number);
    previous = null;
    conflict = false;
    confirmed = false;
  }

  async function request(publish = false) {
    if (busy || (publish && (!current || !changed || !confirmed || conflict))) return;
    let body:Change | undefined;
    if (publish && current) {
      const fields = {expected_version:current.version,monthly:[...monthly],
        registration:extras[0],kit:extras[1],printing:extras[2],confirm_exception:exceptional};
      const key = JSON.stringify(fields);
      if (previous?.key !== key) previous = {key,id:crypto.randomUUID()};
      body = {...fields,request_id:previous.id};
    }
    busy = true;
    message = error = '';
    const controller = new AbortController();
    active = controller;
    const options = {credentials:'same-origin',cache:'no-store',redirect:'error',
      signal:AbortSignal.any([controller.signal,AbortSignal.timeout(12000)])} as const;
    try {
      const {response,data} = body
        ? await api.POST(route,{...options,headers:{'X-Lefteria-Admin':'1'},body})
        : await api.GET(route,options);
      if (active !== controller) return;
      if (response.status === 401 || response.status === 403) {
        current = null;
        error = 'Δεν έχετε πρόσβαση στις τιμές εγγραφής. Ελέγξτε τη σύνδεσή σας.';
      } else if (response.status === 409) {
        conflict = true;
        error = 'Οι τιμές άλλαξαν. Φορτώστε τις τρέχουσες τιμές πριν από νέα επεξεργασία.';
      } else if (response.status === 422) {
        error = 'Ελέγξτε τα ποσά και την επιβεβαίωση των ειδικών χρεώσεων.';
      } else if (response.ok && data) {
        install(data);
        if (publish) message = 'Η δημοσίευση επιβεβαιώθηκε. Εμφανίζονται οι τρέχουσες τιμές.';
      } else throw Error();
    } catch {
      if (active === controller) error = publish
        ? 'Δεν επιβεβαιώθηκε η δημοσίευση. Δοκιμάστε ξανά ή φορτώστε τις τρέχουσες τιμές.'
        : 'Οι τιμές δεν είναι διαθέσιμες αυτή τη στιγμή.';
    } finally {
      if (active === controller) { busy = false; active = null; }
    }
  }

  onDestroy(() => { active?.abort(); active = null; });
</script>

<section class="pricing" data-testid="academy-registration-pricing">
  <button type="button" class="admin-secondary" aria-expanded={expanded} disabled={busy}
    onclick={() => { expanded = !expanded; if (expanded) void request(); }}>
    {expanded ? 'Κλείσιμο τιμών' : 'Τιμές δημόσιας εγγραφής'}
  </button>
  {#if expanded}
    <div class="editor" aria-busy={busy}>
      <h2>Χρεώσεις νέων αιτήσεων</h2>
      <p>Οι τιμές ισχύουν για όλη την Ακαδημία. Οι υποβληθείσες αιτήσεις και τα παραστατικά τους παραμένουν ως έχουν.</p>
      {#if busy}<p role="status">Παρακαλώ περιμένετε…</p>{/if}
      {#if error}<p class="admin-error" role="alert">{error}</p>{/if}
      {#if message}<p role="status">{message}</p>{/if}
      {#if current}
        <form onsubmit={(event) => { event.preventDefault(); void request(true); }}>
          <fieldset disabled={busy || conflict}>
            <legend>Μηνιαία συνδρομή οικογένειας (€)</legend>
            <div class="prices">
              {#each monthly as _, index}
                <label>{index+1} {index === 0 ? 'παίκτης' : 'παίκτες'}
                  <input type="number" inputmode="numeric" min="0" max="100000" step="1" required
                    bind:value={monthly[index]} oninput={() => {confirmed=false;message='';}} />
                  <small>Αρχικό σύνολο τώρα €{current.quotes[index].initial_total_eur}</small>
                </label>
              {/each}
            </div>
          </fieldset>
          <fieldset disabled={busy || conflict}>
            <legend>Εφάπαξ χρεώσεις ανά παίκτη (€)</legend>
            <div class="prices">
              {#each items as item, index}
                <label>{item}
                  <input type="number" inputmode="numeric" min="0" max="100000" step="1" required
                    bind:value={extras[index]} oninput={() => {confirmed=false;message='';}} />
                </label>
              {/each}
            </div>
          </fieldset>
          {#if !valid}<p class="admin-error">Συμπληρώστε κάθε ποσό σε ακέραια ευρώ, από 0 έως 100.000.</p>{/if}
          {#if changed}
            <label class="confirmation">
              <input type="checkbox" required disabled={busy || conflict} bind:checked={confirmed}/>
              {exceptional
                ? 'Επιβεβαιώνω τη μηδενική χρέωση ή τη μειωμένη συνδρομή για περισσότερους παίκτες και την άμεση δημοσίευση.'
                : 'Έλεγξα τις νέες χρεώσεις και επιβεβαιώνω την άμεση δημοσίευσή τους.'}
            </label>
          {/if}
          <button type="submit" class="admin-primary" disabled={busy || !changed || !confirmed || conflict}>Δημοσίευση τιμών</button>
        </form>
      {/if}
      {#if error}
        <button type="button" class="admin-secondary" disabled={busy} onclick={() => void request()}>Φόρτωση τρεχουσών τιμών</button>
      {/if}
    </div>
  {/if}
</section>

<style>
  .pricing {margin:1rem 0}
  .editor {margin-top:.75rem;border:1px solid var(--admin-line);background:var(--admin-surface);padding:clamp(.75rem,2vw,1.5rem)}
  .editor h2 {margin-top:0}
  .editor p {max-width:76ch;line-height:1.55}
  fieldset {border:0;margin:0 0 1rem;padding:0;min-width:0}
  legend {font-weight:600;margin-bottom:.75rem}
  .prices {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,10rem),1fr));gap:.75rem}
  .prices label {display:grid;gap:.35rem;align-content:start}
  .prices input {width:100%;min-width:0;min-height:44px}
  .prices small {color:var(--admin-muted)}
  .confirmation {display:flex;align-items:center;gap:.6rem;min-height:44px;margin-bottom:.75rem}
  .confirmation input {flex:none}
  .editor form {margin-bottom:.75rem}
</style>
