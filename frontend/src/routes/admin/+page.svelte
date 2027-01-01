<script lang="ts">
  import { getContext } from 'svelte';
  import { goto } from '$app/navigation';
  import { browser } from '$app/env';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../lib/admin/controller.ts';
  import AdminWorkspace from '../../lib/admin/AdminWorkspace.svelte';
  import AdminSessionStatus from '../../lib/admin/AdminSessionStatus.svelte';

  const controller = getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  $effect(() => { if (browser && $controller.status === 'anonymous') void goto('/admin/login', { replace: true }); });
  $effect(() => {
    if(browser && $controller.status==='authenticated' && $controller.session?.user.role==='footvers_manager')
      void goto('/footvers-admin',{replace:true});
    else if(browser&&$controller.status==='authenticated'&&window.location.hash==='#tab=staff')
      void goto('/admin/staff',{replaceState:true});
  });
</script>

<svelte:head><title>Διαχείριση | Λευτεριά FC</title></svelte:head>
{#if $controller.status === 'authenticated' && $controller.session}
  {@const user = $controller.session.user}
  {#if user.role==='footvers_manager'}<p role="status">Άνοιγμα FootVers…</p>
  {:else}
  {#key JSON.stringify([$controller.sessionGeneration,user.id,user.role,user.organizations.map(org=>org.id).sort(),[...user.permissions].sort()])}
    <AdminWorkspace auth={controller} session={$controller.session} busy={$controller.busy} onLogout={() => void controller.logout()}
      onRefresh={() => void controller.bootstrap()} />
  {/key}
  {/if}
{:else}
  <AdminSessionStatus unavailable={$controller.status === 'unavailable'} busy={$controller.busy} error={$controller.error}
    onRetry={() => void controller.bootstrap()} onLogout={() => void controller.logout()} />
{/if}
