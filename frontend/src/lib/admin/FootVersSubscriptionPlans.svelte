<script lang="ts">
  import ActionReview from './ActionReview.svelte';
  import { onMount, tick } from 'svelte';
  import { beforeNavigate } from '$app/navigation';
  import { createApiClient } from '../api/client';
  import type { AdminAuthController } from './controller';
  import { canOperateFootVers } from './permissions';
  import AdminFilteredList from './AdminFilteredList.svelte';
  import IconAction from '../public/IconAction.svelte';
  import RecordActions from '../public/RecordActions.svelte';
  import { checkFields, planFields, planLimit, readPlans, savePlan, transitionPlan,
    type Plan, type PlanChange } from './footvers-subscription-plans';

  let { auth }:{auth:AdminAuthController} = $props();
  const api = createApiClient({baseUrl:typeof window==='undefined'?'':window.location.origin});
  const scope = new AbortController();
  const user = $derived($auth.status==='authenticated' ? $auth.session?.user : null);
  const actor = $derived(user?.role==='super_admin' && canOperateFootVers(user) ? user.id : null);
  const euros = new Intl.NumberFormat('el-CY',{currency:'EUR',style:'currency'});
  const dates = new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',dateStyle:'medium',timeStyle:'short'});
  const status = {draft:'Προσχέδιο',published:'Δημοσιευμένο',paused:'Σε παύση'};
  const pendingTerms = 'Τα εκκρεμή αιτήματα διατηρούν την αρχική τιμή και διάρκεια μέχρι τη λήξη τους, 24 ώρες μετά την υποβολή.';
  const confirmation = {
    create:'Να αποθηκευτεί το νέο προσχέδιο;',
    edit:'Να αποθηκευτούν οι αλλαγές στο πλάνο;',
    publish:'Να εμφανιστεί το πλάνο σε όλα τα συνδεδεμένα μέλη του FootVers; Μόνο επιλέξιμοι ενήλικες μπορούν να δηλώσουν ενδιαφέρον ή να υποβάλουν αίτημα όταν αυτό είναι διαθέσιμο. Δεν ενεργοποιείται συνδρομή ή χρέωση.',
    pause:'Να αποσυρθεί το πλάνο από την εφαρμογή; Όλες οι δηλώσεις ενδιαφέροντος για το πλάνο θα διαγραφούν οριστικά. '+pendingTerms,
    archive:'Να αρχειοθετηθεί το πλάνο; Θα αφαιρεθεί από τον κατάλογο και δεν θα μπορείς να το δημοσιεύσεις ξανά. '+pendingTerms
  };
  const actionLabels = {
    create:'Αποθήκευση προσχεδίου', edit:'Αποθήκευση αλλαγών', publish:'Δημοσίευση πλάνου',
    pause:'Παύση δημοσίευσης', archive:'Αρχειοθέτηση πλάνου'
  };
  const success = {
    create:'Το προσχέδιο αποθηκεύτηκε. Από τις περισσότερες ενέργειες μπορείς να το δημοσιεύσεις.',
    edit:'Οι αλλαγές αποθηκεύτηκαν. Το πλάνο παραμένει κρυφό.',
    publish:'Το πλάνο δημοσιεύτηκε στα μέλη του FootVers.',
    pause:'Το πλάνο τέθηκε σε παύση και οι δηλώσεις ενδιαφέροντος διαγράφηκαν.',
    archive:'Το πλάνο αρχειοθετήθηκε.'
  };
  const term = (days:number) => days===1 ? '1 ημέρα' : days+' ημέρες';
  const price = (cents:number) => euros.format(cents/100);
  let plans = $state.raw<Plan[]|null>(null);
  let busy = $state(false), denied = $state(false), error = $state(''), notice = $state('');
  let editor = $state.raw<{id:string;original:Plan|null}|null>(null);
  let fields = $state(planFields(null));
  let attempted = $state(false);
  let form = $state<HTMLFormElement>();
  let heading = $state<HTMLHeadingElement>();
  const check = $derived(checkFields(plans??[],editor?.id??'',fields));
  const terms = $derived(check.terms);
  const draft = $derived(editor && plans ? savePlan(plans,editor.id,editor.original,fields) : null);
  const changed = $derived.by(()=>{
    if (!editor) return false;
    const initial = planFields(editor.original);
    return initial.name!==fields.name || initial.price!==fields.price || initial.days!==fields.days;
  });
  const locked = $derived(busy || $auth.busy || !actor || denied);
  const abandon = () => !changed || confirm('Να απορριφθούν οι μη αποθηκευμένες αλλαγές;');

  function reset() {
    editor=null;editOrigin=undefined;
    fields=planFields(null);
    attempted=false;
  }

  let editOrigin:HTMLElement|undefined;
  async function edit(original:Plan|null,origin:HTMLElement) {
    if (locked || editor || !plans || (!original && plans.length>=planLimit) ||
        (original && (original.status==='published' || !plans.includes(original)))) return;
    notice=''; error='';
    editOrigin=origin;
    editor={id:original?.plan_id??crypto.randomUUID(),original};
    fields=planFields(original);
    await tick();
    form?.querySelector('input')?.focus();
  }

  async function cancelEdit() {
    if (locked || !abandon()) return;
    const origin=editOrigin;
    reset(); error='';
    await tick();
    (origin?.isConnected ? origin : heading)?.focus();
  }

  async function save(event:SubmitEvent) {
    event.preventDefault();
    if (locked || !editor || !plans) return;
    attempted=true;
    if (!draft) {
      await tick();
      form?.querySelector<HTMLInputElement>('[aria-invalid=true]')?.focus();
      return;
    }
    await request(draft);
  }

  function transition(plan:Plan,action:'publish'|'pause'|'archive') {
    if (editor || !plans?.includes(plan)) return;
    const change=transitionPlan(plan,action);
    if (change) void request(change);
  }

  async function request(change?:PlanChange) {
    if (locked || scope.signal.aborted) return;
    const previous=plans??[];
    const owner=actor;
    if (change) {
      if (!plans || !await reviewDialog.ask('«'+change.name+'» · '+price(change.amount_cents)+' / '+term(change.duration_days),
          confirmation[change.action],actionLabels[change.action])) return;
      if (locked || scope.signal.aborted || owner!==actor || plans!==previous) return;
    } else {
      if (!abandon()) return;
      reset(); plans=null;
    }
    busy=true; error=''; notice='';
    const options={
      params:{query:{organization_id:'lefteria_fc'}},credentials:'same-origin' as const,
      redirect:'error' as const,cache:'no-store' as const,headers:{'X-Lefteria-Admin':'1'},
      signal:AbortSignal.any([scope.signal,AbortSignal.timeout(15_000)])
    };
    try {
      const result=change
        ? await api.PUT('/api/admin/footvers/finance/subscription-plans',{...options,body:change})
        : await api.GET('/api/admin/footvers/finance/subscription-plans',options);
      if (scope.signal.aborted || owner!==actor) return;
      const code=result.response.status;
      if (code===401 || code===403) {
        plans=null; reset(); denied=true;
        if (code===401) auth.invalidateSession(); else void auth.bootstrap();
        return;
      }
      if (code===400 && editor) {
        error='Έλεγξε το όνομα, τη διάρκεια και την τιμή του πλάνου.';
        return;
      }
      if (code===409 || code===429) {
        error=code===409 ? 'Ο κατάλογος άλλαξε, υπάρχει ίδιο όνομα ή έφτασες τα 25 πλάνα. Ανανέωσε για να δεις τις τρέχουσες τιμές.' :
          'Έγιναν πολλές προσπάθειες. Δοκίμασε ξανά σε λίγο.';
        if (code===409) {plans=null; reset();}
        return;
      }
      const next=result.response.ok && readPlans(result.data,change,previous);
      if (!next) throw Error();
      plans=next;
      reset();
      if (change) notice=success[change.action];
    } catch {
      if (scope.signal.aborted || owner!==actor) return;
      plans=null; reset();
      error=change ? 'Δεν επιβεβαιώθηκε η αλλαγή. Ανανέωσε τον κατάλογο πριν δοκιμάσεις ξανά.' :
        'Ο κατάλογος δεν είναι διαθέσιμος. Δοκίμασε ξανά.';
    } finally {
      busy=false;
      if (change && !editor && !denied) heading?.focus();
    }
  }

  beforeNavigate(({cancel})=>{if (actor && !denied && !abandon()) cancel();});
  onMount(()=>{void request();return ()=>scope.abort();});
  let reviewDialog: ActionReview;
</script>

<ActionReview bind:this={reviewDialog} disabled={locked}
  context={JSON.stringify([actor,editor?.id,fields,plans?.map(p=>[p.plan_id,p.revision])])}/>
<section class="plans" data-testid="footvers-subscription-plans" aria-busy={busy}>
  <header class="admin-page-heading">
    <div>
      <p class="admin-eyebrow">FootVers · ΛΕΥΤΕΡΙΑ FC</p>
      <h1 bind:this={heading} tabindex="-1">Πλάνα Dedicated</h1>
    </div>
    {#if !denied}
      <div class="buttons">
        <button type="button" class="admin-secondary" disabled={locked} onclick={()=>void request()}>
          {error && !plans ? 'Δοκιμή ξανά' : 'Ανανέωση'}
        </button>
        {#if plans && !editor}
          <button type="button" class="admin-primary" disabled={locked || plans.length>=planLimit}
            onclick={event=>void edit(null,event.currentTarget)}>Νέο πλάνο</button>
        {/if}
      </div>
    {/if}
  </header>

  {#if denied}
    <p role="alert" class="admin-error">Δεν έχεις πρόσβαση στα πλάνα Dedicated.</p>
  {:else}
    <div class="intro">
      <strong>Δημοσίευση χωρίς αυτόματη χρέωση</strong>
      <p>Όλα τα συνδεδεμένα μέλη βλέπουν τα δημοσιευμένα πλάνα. Οι επιλέξιμοι ενήλικες μπορούν να δηλώσουν ενδιαφέρον και, εφόσον επιτρέπεται, να υποβάλουν ξεχωριστό αίτημα 24 ωρών. Καμία επιλογή δεν χρεώνει το μέλος ούτε ενεργοποιεί ή ανανεώνει συνδρομή.</p>
      <p>Οι δικαιούχοι παίκτες της ΛΕΥΤΕΡΙΑ FC και της Ακαδημίας διατηρούν δωρεάν Dedicated. Τα πλάνα δεν αλλάζουν την υπάρχουσα πρόσβαση.</p>
    </div>
  {/if}
  {#if busy}<p role="status">{plans ? 'Αποθήκευση αλλαγών…' : 'Φόρτωση πλάνων…'}</p>{/if}
  {#if error}<p role="alert" class="admin-error">{error}</p>{/if}
  {#if notice}<p role="status" class="admin-success">{notice}</p>{/if}

  {#if plans}
    {#if editor}
      <form class="admin-panel" bind:this={form} onsubmit={save} novalidate>
        <div class="fields">
          <h2>{editor.original ? 'Επεξεργασία πλάνου' : 'Νέο προσχέδιο'}</h2>
          <div class="name">
            <label for="plan-name">Όνομα πλάνου</label>
            <input id="plan-name" autocomplete="off" disabled={locked} required placeholder="π.χ. Dedicated Plus"
              aria-invalid={attempted && !!check.issues.name} aria-describedby="plan-name-hint" bind:value={fields.name}/>
            <small id="plan-name-hint" class:issue={attempted && !!check.issues.name}>
              {attempted && check.issues.name || '2–48 χαρακτήρες με τουλάχιστον ένα γράμμα'}
            </small>
          </div>
          <div>
            <label for="plan-days">Διάρκεια σε ημέρες</label>
            <input id="plan-days" inputmode="numeric" autocomplete="off" disabled={locked} required placeholder="30"
              aria-invalid={attempted && !!check.issues.days} aria-describedby="plan-days-hint" bind:value={fields.days}/>
            <small id="plan-days-hint" class:issue={attempted && !!check.issues.days}>
              {attempted && check.issues.days || 'Από 1 έως 366 ημέρες'}
            </small>
          </div>
          <div>
            <label for="plan-price">Συνολική τιμή σε ευρώ</label>
            <input id="plan-price" inputmode="decimal" autocomplete="off" disabled={locked} required placeholder="9,90"
              aria-invalid={attempted && !!check.issues.price} aria-describedby="plan-price-hint" bind:value={fields.price}/>
            <small id="plan-price-hint" class:issue={attempted && !!check.issues.price}>
              {attempted && check.issues.price || '0,01 έως 10.000 €'}
            </small>
          </div>
        </div>
        <aside class="preview" aria-label="Προεπισκόπηση πλάνου">
          <p class="admin-eyebrow">Προεπισκόπηση</p>
          <strong>{check.issues.name ? 'Dedicated' : fields.name.trim()}</strong>
          {#if terms}
            {@const daily = terms.amount_cents/terms.duration_days}
            <p><b>{price(terms.amount_cents)}</b> για {term(terms.duration_days)}</p>
            <small>Μέση ημερήσια τιμή {daily<1 ? 'κάτω από '+price(1) : 'περίπου '+price(daily)}</small>
          {:else}
            <p>Συμπλήρωσε το όνομα, τη διάρκεια και την τιμή για να δεις την προσφορά.</p>
          {/if}
        </aside>
        <div class="buttons">
          <button type="submit" class="admin-primary" disabled={locked || (!!terms && !draft)}>
            {editor.original ? 'Αποθήκευση αλλαγών' : 'Αποθήκευση προσχεδίου'}
          </button>
          <button type="button" class="admin-secondary" disabled={locked} onclick={cancelEdit}>Ακύρωση</button>
        </div>
      </form>
    {/if}

    <section class="admin-panel">
      <div class="list-heading">
        <h2>Κατάλογος πλάνων</h2>
        <span>{plans.length} / {planLimit} πλάνα</span>
      </div>
      {#if plans.length===planLimit}
        <p>Για νέο πλάνο, αρχειοθέτησε ένα προσχέδιο ή πλάνο σε παύση.</p>
      {/if}
      {#if plans.length}
        <p>Βλέπεις μόνο το πλήθος δηλώσεων ανά πλάνο. Οι ώρες είναι σε ώρα Κύπρου.</p>
        {#key plans}
          <AdminFilteredList rows={plans} label="Φίλτρα πλάνων" searchLabel="Αναζήτηση πλάνου"
            statusLabel="Προβολή πλάνων" text={row=>row.name} disabled={locked||!!editor}
            filters={[
              {label:'Δημοσιευμένα',matches:row=>row.status==='published'},
              {label:'Προσχέδια',matches:row=>row.status==='draft'},
              {label:'Σε παύση',matches:row=>row.status==='paused'}
            ]} orders={[
              {label:'Όνομα',by:row=>row.name},
              {label:'Χαμηλότερη τιμή',by:row=>row.amount_cents},
              {label:'Υψηλότερη τιμή',by:row=>row.amount_cents,descending:true},
              {label:'Μεγαλύτερη διάρκεια',by:row=>row.duration_days,descending:true},
              {label:'Περισσότερες δηλώσεις',by:row=>row.interested_count,descending:true},
              {label:'Πρόσφατη αλλαγή',by:row=>Date.parse(row.updated_at),descending:true}
            ]}>
            {#snippet children(rows:Plan[])}
              <ul aria-label="Πλάνα Dedicated">
                {#each rows as plan (plan.plan_id)}
                  <li>
                    <div class="identity">
                      <strong>{plan.name}</strong>
                      <span class="badge" data-state={plan.status}>{status[plan.status]}</span>
                      <small>Ενημέρωση <time datetime={plan.updated_at}>{dates.format(new Date(plan.updated_at))}</time></small>
                    </div>
                    <div class="amount">
                      <strong>{price(plan.amount_cents)}</strong>
                      <small>για {term(plan.duration_days)}</small>
                    </div>
                    <div class="interest">
                      {#if plan.status==='published'}
                        <b>{plan.interested_count}</b> {plan.interested_count===1 ? 'δήλωση ενδιαφέροντος' : 'δηλώσεις ενδιαφέροντος'}
                      {:else}
                        Κρυφό από τα μέλη
                      {/if}
                    </div>
                    <div class="actions">
                      <RecordActions label={plan.name} context={[actor,plan.plan_id,plan.revision,plan.status].join('/')} disabled={locked || !!editor}>
                        {#snippet primary()}
                          {#if plan.status!=='published'}
                            <IconAction action="edit" label={'Επεξεργασία '+plan.name} disabled={locked || !!editor}
                              onclick={event=>void edit(plan,event.currentTarget)}/>
                          {/if}
                        {/snippet}
                        {#snippet more()}
                          {#if plan.status==='published'}
                            <button type="button" data-danger disabled={locked || !!editor}
                              onclick={()=>transition(plan,'pause')}>Παύση δημοσίευσης</button>
                          {:else}
                            <button type="button" disabled={locked || !!editor}
                              onclick={()=>transition(plan,'publish')}>Δημοσίευση</button>
                            <button type="button" data-danger disabled={locked || !!editor}
                              onclick={()=>transition(plan,'archive')}>Αρχειοθέτηση</button>
                          {/if}
                        {/snippet}
                      </RecordActions>
                    </div>
                  </li>
                {/each}
              </ul>
            {/snippet}
          </AdminFilteredList>
        {/key}
      {:else}
        <p role="status">Δεν υπάρχουν ακόμη πλάνα. Αποθήκευσε ένα προσχέδιο για να ελέγξεις τους όρους πριν από τη δημοσίευση.</p>
      {/if}
    </section>
  {/if}
</section>

<style>
  .plans{min-width:0;overflow-wrap:anywhere;display:grid;gap:12px}
  .plans .admin-page-heading,.plans h2,.plans p{margin:0}
  .plans p,small,.list-heading span,.interest{color:var(--admin-muted)}
  .plans .admin-eyebrow,.intro strong,.preview b{color:var(--admin-gold)}
  .plans .admin-error,.issue{color:var(--admin-error-ink)}
  .plans .admin-success{color:var(--admin-success-ink)}
  .intro{padding-inline-start:12px;border-inline-start:3px solid var(--admin-accent-border)}
  .intro p{max-width:100ch}
  .buttons,.list-heading,.identity{display:flex;align-items:center;flex-wrap:wrap;gap:8px}
  .list-heading{justify-content:space-between;margin-bottom:4px}
  .plans form{display:grid;grid-template-columns:minmax(0,3fr) minmax(0,2fr);gap:16px;margin:0}
  .fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:var(--admin-field-gap)}
  .fields h2,.fields .name,form .buttons{grid-column:1/-1}
  .fields input{display:block;margin:4px 0;font-size:1rem}
  .fields [aria-invalid=true]{border-color:var(--admin-error-border)}
  small,.interest,.list-heading span{font-size:.875rem}
  small{display:block;line-height:1.4}
  .preview{min-width:0;padding:16px;display:grid;align-content:center;gap:6px;border-radius:var(--admin-inner-radius);background:var(--admin-soft)}
  .preview strong,.preview b{font-size:1.25rem}
  .preview b,.amount,.interest b{font-variant-numeric:tabular-nums}
  ul{padding:0;list-style:none;margin:12px 0 0}
  li{padding:14px 0;display:grid;align-items:center;gap:8px 16px;border-top:1px solid var(--admin-line);
    grid-template-columns:minmax(0,1fr) 8rem 12rem 88px}
  li:last-child{padding-bottom:0}
  .identity{gap:4px 10px}
  .identity small{width:100%}
  li strong{font-size:1rem}
  .interest b{color:var(--admin-text)}
  .badge{font-size:.8125rem;font-weight:600;line-height:1.5;padding:2px 8px;border-radius:var(--admin-radius);
    background:var(--admin-info-fill);color:var(--admin-info-ink)}
  .badge[data-state=published]{background:var(--admin-success-fill);color:var(--admin-success-ink)}
  .badge[data-state=paused]{background:var(--admin-warning-fill);color:var(--admin-warning-ink)}
  @media(max-width:820px){
    .plans form{grid-template-columns:minmax(0,1fr)}
    li{grid-template-columns:minmax(0,1fr) auto}
    .amount{grid-column:2;grid-row:1;text-align:end}
    .actions{grid-column:2;grid-row:2}
  }
  @media(max-width:480px){
    .fields{grid-template-columns:minmax(0,1fr)}
    form .buttons button{width:100%}
    .identity{grid-column:1/-1;align-items:start}
    .amount{grid-column:1;grid-row:2;text-align:start}
    .actions{grid-column:2;grid-row:2/4}
    .interest{grid-column:1}
  }
</style>
