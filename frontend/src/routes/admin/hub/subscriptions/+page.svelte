<script lang="ts">
  import ContextHint from '../../../../lib/ui/ContextHint.svelte';
  import AdminStatTile from '../../../../lib/admin/AdminStatTile.svelte';
  import {getContext} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../../lib/admin/permissions.ts';
  import {page} from '$app/state';
  import {grantedHubOrganizations,hubReturnHref,hubRouteOrganization} from '../../../../lib/admin/hub-workspace-access.ts';
  import {validFanHubOverview,type FanHubOverview,type FanHubOwner,type FanTrack}
    from '../../../../lib/admin/hub-fan-overview.ts';
  import AdminFrame from '../../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../../lib/admin/AdminSessionStatus.svelte';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  // Aggregate organization-wide finance is ONLY visible to a Super Admin.
  // The API and PostgreSQL revalidate live authority independently.
  const permitted=$derived($auth.status==='authenticated'&&$auth.session&&
    $auth.session.user.role==='super_admin'&&
    hasAdminPermission($auth.session.user.permissions,'finance:read')
      ? grantedHubOrganizations($auth.session.user) : []);
  const owner=$derived(hubRouteOrganization(page.url.searchParams,permitted));
  const returnHref=$derived(hubReturnHref($auth.session?.user??null,owner,'hub-fans'));
  let view=$state<'status'|'plans'|'privacy'>('status');
  let overview=$state<FanHubOverview|null>(null);
  let loading=$state(false),error=$state<string|null>(null),reload=$state(0);
  const names:Record<FanTrack,string>={
    parent:'Θεματολογία γονέων',player:'Θεματολογία αθλητών',both:'Γονέων & αθλητών'
  };
  const euro=(cents:number)=>new Intl.NumberFormat('el-CY',{
    style:'currency',currency:'EUR'
  }).format(cents/100);

  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  async function changeOrganization(event:Event){
    const select=event.currentTarget as HTMLSelectElement;
    const next=select.value as FanHubOwner;
    if(loading||!permitted.includes(next)||next===owner){select.value=owner??'';return;}
    const destination=new URL(page.url.href);
    destination.searchParams.set('organization_id',next);
    try{await goto(destination,{reset:false});}
    catch{
      select.value=owner??'';
      error='Δεν ήταν δυνατή η αλλαγή οργανισμού. Δοκιμάστε ξανά.';
    }
  }
  $effect(()=>{
    void $auth.session?.user.id;void owner;
    view='status';
  });
  $effect(()=>{
    const selected=owner,actor=$auth.session?.user.id,generation=reload;
    void actor;void generation;
    overview=null;error=null;loading=false;
    if(!browser||!selected||!permitted.includes(selected))return;
    const controller=new AbortController();
    loading=true;
    void(async()=>{
      try{
        const response=await fetch('/api/admin/hub/fan-subscriptions/overview?organization_id='+
          encodeURIComponent(selected),{
          credentials:'same-origin',cache:'no-store',signal:controller.signal
        });
        if(controller.signal.aborted)return;
        if(response.status===401){auth.invalidateSession();return;}
        if(response.status===403){void auth.bootstrap();return;}
        if(!response.ok)throw new Error();
        const data:unknown=await response.json();
        if(!validFanHubOverview(data,selected))throw new Error();
        if(!controller.signal.aborted&&owner===selected&&
           $auth.session?.user.id===actor)overview=data;
      }catch{
        if(!controller.signal.aborted)error='Δεν επιβεβαιώθηκαν τα στοιχεία συνδρομών.';
      }finally{
        if(!controller.signal.aborted)loading=false;
      }
    })();
    return()=>controller.abort();
  });
</script>

<svelte:head><title>Συνδρομές φιλάθλων · Σχολή Ποδοσφαίρου | ΛΕΥΤΕΡΙΑ FC</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame active="hub-subscriptions" user={$auth.session.user} busy={$auth.busy||loading}
    onLogout={()=>void auth.logout()}>
    <div class="fan-admin" data-testid="hub-fan-overview-workspace">
      <header class="admin-workspace-intro">
        <h1>Συνδρομές φιλάθλων</h1>
        <p>Σύνολα ανά οργανισμό, χωρίς προσωπικά στοιχεία ή κάρτες.</p>
        {#if returnHref}<a href={returnHref}>Επιστροφή στη Σχολή Ποδοσφαίρου</a>{/if}
      </header>
      {#if permitted.length&&!owner}
        <p class="error" role="alert">Ο οργανισμός στον σύνδεσμο δεν είναι διαθέσιμος για τον λογαριασμό σας.</p>
        <a href="/admin/hub/subscriptions">Άνοιγμα διαθέσιμου οργανισμού</a>
      {:else if owner}
        <div class="toolbar">
          <label>Οργανισμός
            <select value={owner} disabled={loading} onchange={changeOrganization}>
              {#each permitted as item}
                <option value={item}>{item==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>
              {/each}
            </select>
          </label>
          <button type="button" disabled={loading} onclick={()=>reload++}>Ανανέωση</button>
          {#if overview&&overview.organization_id===owner}
            <p class="timestamp">Ενημέρωση · {new Intl.DateTimeFormat('el-CY',{
              dateStyle:'medium',timeStyle:'short',timeZone:'Asia/Nicosia'
            }).format(new Date(overview.as_of))} (ώρα Κύπρου)</p>
          {/if}
        </div>
        {#if loading}<p role="status">Φόρτωση επαληθευμένων στοιχείων…</p>{/if}
        {#if error}<p role="alert" class="error">{error}</p>{/if}
        {#if overview&&overview.organization_id===owner}
          <div class="admin-workspace-tabs" role="group" aria-label="Συνδρομές φιλάθλων">
            <button type="button" aria-pressed={view==='status'} onclick={()=>view='status'}>Σύνοψη</button>
            <button type="button" aria-pressed={view==='plans'} onclick={()=>view='plans'}>Προγράμματα</button>
            <button type="button" aria-pressed={view==='privacy'} onclick={()=>view='privacy'}>Πρόσβαση</button>
          </div>
          {#if view==='status'}
          <section aria-labelledby="status-title">
            <div class="heading">
              <div class="admin-hint-row">
                <h2 id="status-title">Ενεργές συνδρομές</h2>
                <ContextHint label="Πώς επιβεβαιώνεται η συνδρομή" context={owner??''}
                  text="Οι επιβεβαιωμένες συνδρομές περιλαμβάνονται στις καταχωρισμένες ως ενεργές. Η επιβεβαίωση ελέγχει τη συναλλαγή Payabl, τη λήξη, τον λογαριασμό φιλάθλου και τυχόν επιστροφή ή αναστροφή."/>
              </div>
              <span>Συνολικές εγγραφές · {overview.counts.total_records}</span>
            </div>
            <div class="metrics admin-stat-grid">
              <AdminStatTile icon="shield" label="Ενεργές με επιβεβαιωμένη πληρωμή" value={overview.counts.verified_active}/>
              <AdminStatTile icon="users" label="Καταχωρισμένες ως ενεργές" value={overview.counts.recorded_active}/>
            </div>
            {#if overview.counts.recorded_active>overview.counts.verified_active}
              <p class="warning" role="status">
                Χωρίς πλήρη επιβεβαίωση · <strong>{overview.counts.recorded_active-overview.counts.verified_active}</strong>
                από τις {overview.counts.recorded_active} ενεργές εγγραφές. Δεν προσμετρώνται στην έγκυρη πρόσβαση.
              </p>
            {/if}
            <h2>Άλλες καταστάσεις</h2>
            <div class="metrics admin-stat-grid">
              <AdminStatTile icon="clock" label="Σε αναμονή πληρωμής" value={overview.counts.pending}/>
              <AdminStatTile icon="bell" label="Με ληξιπρόθεσμη κατάσταση" value={overview.counts.past_due}/>
              <AdminStatTile icon="ban" label="Ακυρωμένες" value={overview.counts.cancelled}/>
              <AdminStatTile icon="calendar" label="Ληγμένες" value={overview.counts.expired}/>
            </div>
          </section>
          {:else if view==='plans'}
          <section class="plans" aria-labelledby="plans-title">
            <h2 id="plans-title">Προγράμματα δοκιμαστικού Payabl</h2>
            {#if overview.plans.length}
              <ul>
                {#each overview.plans as plan (plan.track)}
                  <li>
                    <h3>{names[plan.track]}</h3>
                    <p><strong>{euro(plan.monthly_price_cents)}</strong> / {plan.duration_days} ημέρες</p>
                    <span class:enabled={plan.is_enabled}>{plan.is_enabled?'Ενεργό μόνο στο sandbox':'Ανενεργό'}</span>
                  </li>
                {/each}
              </ul>
            {:else}
              <p>Δεν έχουν καταχωριστεί τιμές συνδρομής για αυτόν τον οργανισμό.</p>
            {/if}
            <p class="note">Η εμφάνιση ενός τιμοκαταλόγου δεν ενεργοποιεί πραγματικές πληρωμές.
              Οι τιμές ορίζονται μόνο από εξουσιοδοτημένο διαχειριστή υποδομής σε απομονωμένο sandbox.
              Οι ανανεώσεις παραμένουν χειροκίνητες· δεν υπάρχει αποθήκευση κάρτας.</p>
          </section>
          {:else}
          <section class="privacy">
            <div class="admin-hint-row">
              <h2>Περιεχόμενο και ρόλοι</h2>
              <ContextHint label="Θεματολογία συνδρομής" context={owner??''}
                text="Ο φίλαθλος επιλέγει υλικό γονέα, αθλητή ή και τα δύο. Κάθε νέα συνδρομή ξεκινά ανεξάρτητη διαδρομή από το πρώτο μάθημα."/>
            </div>
            <p>Η επιλογή θεματολογίας δεν δημιουργεί δικαίωμα κηδεμόνα ούτε πρόσβαση σε δεδομένα παιδιών.</p>
            <p class="note">Η σελίδα είναι μόνο για ανάγνωση. Καμία αλλαγή χρέωσης, ακύρωση,
              επανενεργοποίηση ή αποστολή μηνύματος δεν μπορεί να γίνει εδώ.</p>
          </section>
          {/if}
        {:else if !loading&&!error}
          <p>Δεν υπάρχουν ακόμη επαληθευμένα συγκεντρωτικά στοιχεία.</p>
        {/if}
      {:else}
        <p>Η συγκεντρωτική διαχείριση συνδρομών είναι διαθέσιμη μόνο σε εξουσιοδοτημένο Super Admin.</p>
      {/if}
    </div>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
<style>
  .fan-admin{min-width:0;overflow-wrap:anywhere}
  h2{margin:0}
  h3{margin:0;font:700 19px/1.3 var(--admin-display)}
  a,.enabled{color:var(--admin-accent)}
  a{display:inline-flex;align-items:center;min-height:44px}
  .toolbar,.heading{display:flex;flex-wrap:wrap;align-items:end;gap:10px;margin:16px 0}
  .heading{align-items:center;justify-content:space-between;font-size:14px;color:var(--admin-muted)}
  label{display:grid;gap:6px;min-width:0;font-size:14px;font-weight:600}
  select,button{min-height:44px;padding:9px 14px;background:var(--admin-soft);color:var(--admin-accent);
    border:1px solid var(--admin-line);border-radius:var(--admin-radius);font:inherit}
  button:enabled:hover{border-color:var(--admin-accent)}
  button:disabled,select:disabled{opacity:.55;cursor:default}
  section{margin:12px 0}
  .metrics{margin:8px 0 12px}
  ul{display:grid;gap:10px;padding:0;list-style:none;margin:8px 0 12px;grid-template-columns:repeat(3,minmax(0,1fr))}
  li,.privacy{min-width:0;padding:12px;background:var(--admin-soft);border:1px solid var(--admin-line)}
  li strong{font:700 28px/1 var(--admin-display);font-variant-numeric:tabular-nums}
  .note,.timestamp,li span{color:var(--admin-muted);font-size:14px;line-height:1.55}
  .timestamp{margin:0}
  .warning,.error{border-inline-start:3px solid currentColor;padding:12px;font-size:15px;line-height:1.45;margin:0 0 18px}
  .warning{background:var(--admin-tint);color:var(--admin-accent)}
  .error{background:var(--admin-error-fill);color:var(--admin-error-ink)}
  @media(max-width:720px){
    .metrics{grid-template-columns:repeat(2,minmax(0,1fr));gap:7px}
    ul{grid-template-columns:1fr}
    .admin-workspace-tabs button,label{flex:auto}
    .heading{gap:4px}
    .toolbar select,.toolbar button{padding-inline:10px}
  }
</style>
