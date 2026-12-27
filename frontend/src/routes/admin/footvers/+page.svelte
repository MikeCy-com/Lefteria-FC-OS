<script lang="ts">
  import {getContext} from 'svelte';
  import {goto} from '$app/navigation';
  import {page} from '$app/state';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import {canOperateFootVers} from '../../../lib/admin/permissions';
  import FootVersConsole from '../../../lib/admin/FootVersConsole.svelte';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const user=$derived($auth.status==='authenticated' ? $auth.session?.user : null);
  $effect(()=>{ if ($auth.status==='anonymous') void goto('/admin/login',{replace:true}); });
</script>

<svelte:head><title>Διαχείριση FootVers | ΛΕΥΤΕΡΙΑ FC</title></svelte:head>
{#if user && canOperateFootVers(user)}
  {#key user.id+':'+user.role}
    <AdminFrame {user} active="footvers" busy={$auth.busy} onLogout={()=>void auth.logout()}>
      <FootVersConsole {auth} section={page.url.searchParams.get('section')??'overview'}/>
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
