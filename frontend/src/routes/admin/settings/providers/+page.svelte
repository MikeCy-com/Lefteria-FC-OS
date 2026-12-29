<script lang="ts">
  import {getContext} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import PlayerXPaymentMethods from '../../../../lib/admin/PlayerXPaymentMethods.svelte';
  import Icon from '../../../../lib/public/PublicIcon.svelte';
  import AdminFrame from '../../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../../lib/admin/AdminSessionStatus.svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../../lib/admin/controller.ts';

  type TwilioStatus={
    provider:'twilio';credential_source:'operator_configuration';
    account_sid_configured:boolean;auth_token_configured:boolean;
    from_number_configured:boolean;role_senders_configured:number;
    ready:boolean;editing_available:false;test_send_available:false
  };
  type PayablStatus={
    configured:boolean;environment:'sandbox';payment_links:boolean;
    subscriptions:boolean;employee_card_payouts:boolean;refunds:boolean;
    live_transactions:boolean
  };
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  let twilio=$state<TwilioStatus|null>(null);
  let payabl=$state<PayablStatus|null>(null);
  let loading=$state(false),paymentLoading=$state(false),revision=$state(0);
  let error=$state(''),payablError=$state('');
  const isSuperAdmin=$derived($auth.session?.user.role==='super_admin');
  const organizations=$derived($auth.session?.user.organizations.filter(
    org=>org.id==='lefteria_fc_academy'||org.id==='lefteria_fc')??[]);
  let selection=$state<{actor:string;id:string}|null>(null);
  const paymentOwner=$derived((selection?.actor===$auth.session?.user.id &&
    organizations.find(org=>org.id===selection?.id)?.id)||organizations[0]?.id||null);

  function verifiedTwilio(raw:unknown):raw is TwilioStatus{
    if(!raw||typeof raw!=='object'||Array.isArray(raw))return false;
    const x=raw as Record<string,unknown>;
    return x.provider==='twilio'&&x.credential_source==='operator_configuration'&&
      ['account_sid_configured','auth_token_configured','from_number_configured',
        'ready','editing_available','test_send_available'].every(k=>typeof x[k]==='boolean')&&
      x.editing_available===false&&x.test_send_available===false&&
      Number.isSafeInteger(x.role_senders_configured)&&
      (x.role_senders_configured as number)>=0&&
      (x.role_senders_configured as number)<=100;
  }
  function verifiedPayabl(raw:unknown):raw is PayablStatus{
    if(!raw||typeof raw!=='object'||Array.isArray(raw))return false;
    const x=raw as Record<string,unknown>;
    return x.environment==='sandbox'&&
      ['configured','payment_links','subscriptions','employee_card_payouts',
        'refunds','live_transactions'].every(k=>typeof x[k]==='boolean')&&
      x.live_transactions===false;
  }
  $effect(()=>{
    if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});
  });
  $effect(()=>{
    const actor=$auth.session?.user.id,granted=isSuperAdmin;
    void revision;
    twilio=null;error='';loading=false;
    if(!browser||!granted||!actor)return;
    const controller=new AbortController();
    loading=true;
    void (async()=>{
      try{
        const response=await fetch('/api/admin/settings/providers/twilio',{
          credentials:'same-origin',cache:'no-store',signal:controller.signal,
          headers:{Accept:'application/json'}
        });
        if(controller.signal.aborted)return;
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){error='Δεν υπάρχει πρόσβαση στις ρυθμίσεις SMS.';void auth.bootstrap();return;}
        if(!response.ok)throw Error('Δεν ήταν δυνατή η επιβεβαίωση των ρυθμίσεων Twilio.');
        const raw:unknown=await response.json();
        if(!verifiedTwilio(raw))throw Error('Η απάντηση Twilio δεν επαληθεύτηκε.');
        if(!controller.signal.aborted&&$auth.session?.user.id===actor)twilio=raw;
      }catch(e){
        if(!controller.signal.aborted)error=e instanceof Error?e.message:'Η κατάσταση Twilio δεν είναι διαθέσιμη.';
      }finally{
        if(!controller.signal.aborted)loading=false;
      }
    })();
    return()=>controller.abort();
  });
  $effect(()=>{
    const actor=$auth.session?.user.id,owner=paymentOwner;
    void revision;
    payabl=null;payablError='';paymentLoading=false;
    if(!browser||!isSuperAdmin||!actor||!owner)return;
    const controller=new AbortController();
    paymentLoading=true;
    void (async()=>{
      try{
        const response=await fetch('/api/admin/finance/payabl/status?organization_id='+
          encodeURIComponent(owner),{
            credentials:'same-origin',cache:'no-store',signal:controller.signal,
            headers:{Accept:'application/json'}
          });
        if(controller.signal.aborted)return;
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){payablError='Δεν υπάρχει πρόσβαση στις πληρωμές αυτού του οργανισμού.';return;}
        if(!response.ok)throw Error('Η κατάσταση payabl. δεν είναι διαθέσιμη.');
        const raw:unknown=await response.json();
        if(!verifiedPayabl(raw))throw Error('Η απάντηση payabl. δεν επαληθεύτηκε.');
        if(!controller.signal.aborted&&$auth.session?.user.id===actor&&paymentOwner===owner)
          payabl=raw;
      }catch(e){
        if(!controller.signal.aborted)payablError=e instanceof Error?e.message:'Η κατάσταση payabl. δεν είναι διαθέσιμη.';
      }finally{
        if(!controller.signal.aborted)paymentLoading=false;
      }
    })();
    return()=>controller.abort();
  });
</script>

<svelte:head><title>Πάροχοι SMS και πληρωμών | Λευτεριά FC</title></svelte:head>

{#snippet check(label:string, enabled:boolean)}
  <div>
    <dt>{label}</dt>
    <dd class:ready={enabled}>{enabled?'Ναι':'Όχι'}</dd>
  </div>
{/snippet}

{#if $auth.status==='authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="settings" busy={$auth.busy}
    onLogout={()=>void auth.logout()}>
    <div class="provider-settings" data-testid="admin-provider-settings">
      <header class="admin-workspace-intro">
        <h1>Πάροχοι SMS και πληρωμών</h1>
        <a href="/admin/settings#integration-settings"><Icon name="back" size={16}/> Ρυθμίσεις</a>
      </header>
      {#if !isSuperAdmin}
        <section class="admin-panel" role="alert">Οι ρυθμίσεις παρόχων είναι διαθέσιμες μόνο στον Super Admin.</section>
      {:else}
        <div class="toolbar">
          {#if organizations.length}
            <label>Οργανισμός πληρωμών
              <select value={paymentOwner??''} onchange={event=>{
                const id=event.currentTarget.value;
                if($auth.session&&organizations.some(org=>org.id===id))selection={actor:$auth.session.user.id,id};
              }}>
                {#each organizations as org}<option value={org.id}>{org.name}</option>{/each}
              </select>
            </label>
          {/if}
          <button type="button" class="admin-secondary" disabled={loading||paymentLoading}
            data-testid="admin-provider-refresh" onclick={()=>revision++}>
            {loading||paymentLoading?'Έλεγχος…':'Ανανέωση κατάστασης'}
          </button>
        </div>
        <nav class="admin-section-links" aria-label="Πάροχοι">
          <a href="#twilio-heading">SMS · Twilio</a>
          <a href="#payabl-heading">Πληρωμές · Payabl</a>
        </nav>
        <div class="services">
          <section aria-labelledby="twilio-heading" data-testid="admin-twilio-settings" aria-busy={loading}>
            <div class="title">
              <h2 class="admin-section-target" tabindex="-1" id="twilio-heading"><Icon name="phone" size={22}/> Twilio</h2>
              <span class:ready={twilio?.ready} role="status">{loading?'Έλεγχος…':twilio?.ready?'Ρυθμισμένο':twilio?'Ελλιπείς ρυθμίσεις':'Χωρίς επαλήθευση'}</span>
            </div>
            <p>Κωδικοί σύνδεσης μέσω SMS για την εφαρμογή μελών</p>
            {#if error}<p role="alert">{error}</p>
            {:else if twilio}
              <dl>
                {@render check('Αναγνωριστικό λογαριασμού (SID)',twilio.account_sid_configured)}
                {@render check('Κλειδί πρόσβασης (Auth Token)',twilio.auth_token_configured)}
                {@render check('Προεπιλεγμένος αριθμός',twilio.from_number_configured)}
                <div><dt>Αποστολείς ανά ρόλο</dt><dd>{twilio.role_senders_configured}</dd></div>
              </dl>
            {/if}
            <p class="guard"><Icon name="lock" size={18}/>Οι τιμές παραμένουν κρυφές. Ο έλεγχος ρυθμίσεων δεν αποστέλλει SMS και δεν επιβεβαιώνει παράδοση.</p>
          </section>

          <section aria-labelledby="payabl-heading" data-testid="admin-payabl-settings" aria-busy={paymentLoading}>
            <div class="title">
              <h2 class="admin-section-target" tabindex="-1" id="payabl-heading"><Icon name="bag" size={22}/> payabl.</h2>
              <span class:ready={payabl?.configured} role="status">{paymentLoading?'Έλεγχος…':payabl?.configured?'Ρυθμισμένο':payabl?'Χωρίς ρύθμιση':'Χωρίς επαλήθευση'}</span>
            </div>
            <p>Πληρωμές σε δοκιμαστικό περιβάλλον (sandbox)</p>
            {#if !paymentOwner}<p>Δεν έχει εκχωρηθεί οργανισμός πληρωμών.</p>
            {:else if payablError}<p role="alert">{payablError}</p>
            {:else if payabl}
              <dl>
                {@render check('Δοκιμαστικοί σύνδεσμοι',payabl.payment_links)}
                {@render check('Συνδρομές',payabl.subscriptions)}
                {@render check('Επιστροφές',payabl.refunds)}
                {@render check('Πληρωμές σε κάρτες προσωπικού',payabl.employee_card_payouts)}
              </dl>
            {/if}
            <p class="guard"><Icon name="lock" size={18}/>Οι πραγματικές συναλλαγές είναι κλειδωμένες. Δεν εμφανίζονται στοιχεία πρόσβασης.</p>
          </section>
        </div>
        {#if paymentOwner==='lefteria_fc_academy'}
          {#key $auth.session.user.id+':'+revision}
            <PlayerXPaymentMethods onExpired={()=>auth.invalidateSession()}/>
          {/key}
        {/if}
        {#if paymentOwner}
          <nav aria-label="Οικονομικές ρυθμίσεις">
            <a href={'/admin/finance?organization_id='+encodeURIComponent(paymentOwner)+'#finance-provider'}
              data-testid="admin-provider-payabl-finance">Οικονομικά και δοκιμαστικές πληρωμές <Icon name="arrow" size={18}/></a>
            <a href={'/admin/settings/pos-vat?organization_id='+encodeURIComponent(paymentOwner)}
              data-testid="admin-provider-vat-settings">ΦΠΑ προϊόντων <Icon name="arrow" size={18}/></a>
          </nav>
        {/if}
      {/if}
    </div>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}

<style>
  .provider-settings {display:grid;grid-template-columns:minmax(0,1fr);gap:18px;min-width:0;overflow-wrap:anywhere}
  .provider-settings header {margin:0;padding-bottom:12px}
  .toolbar,.title,dl div,a,h2 {display:flex;align-items:center;justify-content:space-between;gap:12px}
  .title,.toolbar {flex-wrap:wrap}
  .toolbar {align-items:end}
  label {display:grid;gap:6px;min-width:0;flex:0 1 420px;font-weight:600}
  select {width:100%;min-width:0;min-height:44px;background:var(--admin-surface);border:1px solid var(--admin-border);color:var(--admin-text);padding:8px;font:inherit}
  .services,nav {display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px}
  .services section {display:flex;flex-direction:column;gap:10px;border:1px solid var(--admin-line);background:var(--admin-surface);padding:12px}
  h2 {margin:0;font-family:var(--admin-display)}
  .provider-settings :global(svg) {flex:none}
  .title span {padding:6px 10px;background:var(--admin-soft);font-weight:600}
  .title span.ready,.ready {color:var(--admin-success-ink)}
  .title span.ready {background:var(--admin-success-fill)}
  dl,p,dd {margin:0}
  dl div {min-height:48px;padding-block:10px;border-top:1px solid var(--admin-line)}
  dd {font-weight:700;font-variant-numeric:tabular-nums;flex:none}
  p {color:var(--admin-muted);line-height:1.45}
  p[role="alert"] {color:var(--admin-error-ink)}
  .guard {display:flex;gap:10px;align-items:baseline;margin-top:auto;padding:12px;background:var(--admin-ink)}
  .guard :global(svg),h2 :global(svg),a {color:var(--admin-accent)}
  a {min-height:44px;width:fit-content;font-weight:600;text-underline-offset:4px}
  nav a {width:100%;min-height:54px;border:1px solid var(--admin-accent-border);padding:12px 16px}
  :is(a,select,button):focus-visible {outline:2px solid var(--admin-accent);outline-offset:3px}
  @media(max-width:980px){.services,nav{grid-template-columns:minmax(0,1fr)}}
</style>
