<script lang="ts">
  import {getContext,type Snippet} from 'svelte';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import AdminSignIn from '../../../lib/admin/AdminSignIn.svelte';
  import PlayerXBrand from '../../../lib/playerx/PlayerXBrand.svelte';
  import '../../../lib/playerx/brand.css';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  let {children}:{children:Snippet}=$props();
</script>

<svelte:head>
  <title>PlayerX · Διαχείριση σχολής</title>
</svelte:head>

{#if $auth.status==='authenticated' && $auth.session}
  {@render children()}
{:else if $auth.status==='anonymous' || $auth.status==='sms'}
  <!-- Keep the original school URL, organization and section throughout login. -->
  <AdminSignIn school busy={$auth.busy} error={$auth.error} onLogin={auth.login}
    smsPending={$auth.status==='sms'} onVerifySms={auth.verifySms} onCancelSms={auth.cancelSms}/>
{:else}
  <main class="playerx-surface playerx-admin entry" aria-busy={$auth.busy}>
    <PlayerXBrand/>
    {#if $auth.status==='unavailable'}
      <p role="alert">{$auth.error||'Η σύνδεση στη σχολή δεν είναι διαθέσιμη.'}</p>
      <button class="admin-primary" disabled={$auth.busy} onclick={()=>void auth.bootstrap()}>Δοκιμή ξανά</button>
      <button class="admin-secondary" disabled={$auth.busy} onclick={()=>void auth.logout()}>Αποσύνδεση</button>
    {:else}
      <p role="status">Έλεγχος σύνδεσης…</p>
    {/if}
  </main>
{/if}
<style>
  .entry{display:grid;place-content:center;justify-items:center;min-height:100dvh;background:var(--playerx-black);gap:12px;padding:24px;text-align:center}
</style>
