<script lang="ts">
  import {getContext} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import ZevControlCenter from '../../../lib/admin/ZevControlCenter.svelte';
  import {canOpenZev} from '../../../lib/admin/zev-access.ts';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const user=$derived($auth.status==='authenticated'?$auth.session?.user:null);
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
</script>

<svelte:head><title>ZÆVROX | ΛΕΥΤΕΡΙΑ FC</title><meta name="robots" content="noindex, nofollow"/></svelte:head>
{#if user&&canOpenZev(user)}
  {#key JSON.stringify([user.id,user.role,[...user.permissions].sort(),user.organizations.map(o=>o.id).sort()])}
    <AdminFrame {user} active="zev" busy={$auth.busy} onLogout={()=>void auth.logout()}>
      <ZevControlCenter {user} {auth}/>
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
