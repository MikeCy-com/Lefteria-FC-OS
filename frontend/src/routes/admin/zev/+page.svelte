<script lang="ts">
  import {getContext} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import {page} from '$app/state';
  import {canOpenZev} from '../../../lib/admin/zev-access.ts';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const user=$derived($auth.status==='authenticated'?$auth.session?.user:null);
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  // Preserve existing team/task deep links while the plain route is the stage.
  $effect(()=>{
    const hash=page.url.hash;
    if(browser&&user&&canOpenZev(user)&&/^#(?:zev-|catreen-team)/.test(hash))
      void goto('/admin/zev/settings'+hash,{replace:true});
  });
</script>

<svelte:head><title>Catreen | ΛΕΥΤΕΡΙΑ FC</title><meta name="robots" content="noindex, nofollow"/></svelte:head>
{#if user&&canOpenZev(user)}
  {#key $auth.sessionGeneration}
    <AdminFrame {user} active="zev" busy={$auth.busy} onLogout={()=>void auth.logout()}>
      <span data-testid="catreen-immersive-page" hidden></span>
    </AdminFrame>
  {/key}
{:else if user}
  <main class="admin-signin"><section class="admin-panel">
    <h1>Δεν έχεις πρόσβαση στο ZÆVROX</h1>
    <p>Το κεντρικό σύστημα απαιτεί δικαιώματα Super Admin και στους δύο οργανισμούς.</p>
    <a class="admin-secondary" href="/admin">Επιστροφή στη διαχείριση</a>
    <button class="admin-secondary" type="button" onclick={()=>void auth.logout()}>Αποσύνδεση</button>
  </section></main>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
