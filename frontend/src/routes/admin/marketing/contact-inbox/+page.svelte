<script lang="ts">
  import {getContext} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../../lib/admin/controller.ts';
  import AdminFrame from '../../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../../lib/admin/AdminSessionStatus.svelte';
  import WebsiteContactInbox from '../../../../lib/admin/WebsiteContactInbox.svelte';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const allowed=$derived($auth.status==='authenticated' && $auth.session?.user.role==='super_admin' &&
    $auth.session.user.organizations.some(org=>org.id==='lefteria_fc'||org.id==='lefteria_fc_academy'));
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
</script>

<svelte:head><title>Marketing · Μηνύματα ιστοσελίδας | ΛΕΥΤΕΡΙΑ FC</title></svelte:head>

{#if $auth.status==='authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="website-contact" busy={$auth.busy} onLogout={()=>void auth.logout()}>
    <header class="admin-workspace-intro">
      <p class="admin-eyebrow">Marketing</p>
      <h1>Επικοινωνία ιστοσελίδας</h1>
      <p class="admin-muted">Αιτήματα που υποβάλλονται από τη δημόσια φόρμα επικοινωνίας της Ακαδημίας και της Πρώτης Ομάδας.</p>
    </header>
    {#if allowed}
      <WebsiteContactInbox />
    {:else}
      <section class="admin-panel" data-testid="website-contact-access-denied">
        <h2>Δεν υπάρχει άδεια πρόσβασης</h2>
        <p class="admin-muted">Τα μηνύματα ιστοσελίδας είναι διαθέσιμα στον Super Admin των εξουσιοδοτημένων οργανισμών.</p>
      </section>
    {/if}
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
