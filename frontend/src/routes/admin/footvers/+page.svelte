<script lang="ts">
  import { getContext } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import { canOperateFootVers } from '../../../lib/admin/permissions';
  import FootVersFinance from '../../../lib/admin/FootVersFinance.svelte';
  import FootVersSubscriptionPlans from '../../../lib/admin/FootVersSubscriptionPlans.svelte';
  import FootVersSubscriptionHistory from '../../../lib/admin/FootVersSubscriptionHistory.svelte';
  import { deliveryFilters } from '../../../lib/admin/footvers-delivery';

  const auth = getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const user = $derived($auth.status === 'authenticated' ? $auth.session?.user : null);
  const tab = $derived(page.url.searchParams.get('tab'));
  const subscriptions = $derived(tab === 'subscriptions');
  const historyView = $derived(tab === 'subscription-history');
  // Only rebuild recognized old console links. Never forward a free-form return URL.
  const destination = $derived.by(() => {
    const query = page.url.searchParams;
    if (!query.has('section') && user?.role !== 'footvers_manager') return null;
    const section = query.get('section') ?? '';
    if (!['overview','pages','settings','members','safety','reports','content','business','campaigns'].includes(section))
      return '/footvers-admin';
    const target = new URLSearchParams({section});
    if (section === 'campaigns') {
      const kind = query.get('kind') ?? '', status = query.get('status') ?? '';
      if (kind === 'ad' || kind === 'listing') target.set('kind',kind);
      if (deliveryFilters.includes(status)) target.set('status',status);
    }
    return '/footvers-admin?' + target;
  });
  $effect(() => {
    if (destination) void goto(destination,{replace:true});
    else if ($auth.status === 'anonymous') void goto('/admin/login',{replace:true});
  });
</script>

<svelte:head><title>{historyView ? 'Ιστορικό συνδρομών' : subscriptions ? 'Συνδρομές Dedicated' : 'Οικονομικά FootVers'} | ΛΕΥΤΕΡΙΑ FC</title></svelte:head>
{#if destination}
  <main class="admin-signin"><a class="admin-primary" href={destination}>Άνοιγμα διαχείρισης FootVers</a></main>
{:else if user?.role === 'super_admin' && canOperateFootVers(user)}
  {#key user.id}
    <AdminFrame {user} active="footvers" busy={$auth.busy} onLogout={()=>void auth.logout()}>
      <nav class="admin-workspace-tabs" aria-label="Οικονομικά FootVers">
        <a href="/admin/footvers" aria-current={!subscriptions && !historyView ? 'page' : undefined}>Στατιστικά & πληρωμές</a>
        <a href="/admin/footvers?tab=subscriptions" aria-current={subscriptions ? 'page' : undefined}>Συνδρομές Dedicated</a>
        <a href="/admin/footvers?tab=subscription-history" aria-current={historyView ? 'page' : undefined}>Ιστορικό συνδρομών</a>
      </nav>
      {#if historyView}
        <FootVersSubscriptionHistory {auth}/>
      {:else if subscriptions}
        <FootVersSubscriptionPlans {auth}/>
      {:else}
        <FootVersFinance {auth}/>
      {/if}
    </AdminFrame>
  {/key}
{:else if user}
  <main class="admin-signin"><section class="admin-panel">
    <h1>Δεν έχεις πρόσβαση σε αυτή την ενότητα</h1>
    <a class="admin-secondary" href="/admin">Επιστροφή στη διαχείριση</a>
    <button class="admin-secondary" disabled={$auth.busy} onclick={()=>void auth.logout()}>Αποσύνδεση</button>
  </section></main>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}

<style>
  @media(max-width:540px){
    .admin-workspace-tabs a{flex:1 1 0}
  }
</style>
