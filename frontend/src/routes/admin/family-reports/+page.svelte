<script lang="ts">
  import { getContext } from 'svelte';
  import { browser } from '$app/env';
  import { goto } from '$app/navigation';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import CoachFamilyReports from '../../../lib/admin/CoachFamilyReports.svelte';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  $effect(()=>{
    if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});
  });
</script>
<svelte:head><title>Αναφορές προς οικογένειες | Λευτεριά FC</title></svelte:head>
{#if $auth.status==='authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="family-reports" busy={$auth.busy} onLogout={()=>void auth.logout()}>
    <section class="family-report-page">
      <header class="admin-workspace-intro">
        <p class="admin-eyebrow">ΠΡΟΠΟΝΗΤΗΣ · ΙΔΙΩΤΙΚΗ ΕΠΙΚΟΙΝΩΝΙΑ</p>
        <h1>Αναφορές προς οικογένειες</h1>
      </header>
      {#if $auth.session.user.role==='coach' && hasAdminPermission($auth.session.user.permissions,'messages:write_assigned')}
        {#key $auth.session.user.id}<CoachFamilyReports user={$auth.session.user}/>{/key}
      {:else}
        <div class="admin-panel">
          <p role="alert">Η κοινοποίηση αναφορών είναι διαθέσιμη στους προπονητές των αθλητών.</p>
          <a class="admin-secondary" href="/admin">Επιστροφή στην επισκόπηση</a>
        </div>
      {/if}
    </section>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()} />
{/if}
