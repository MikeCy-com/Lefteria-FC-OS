<script lang="ts">
  import { onMount, setContext, type Snippet } from 'svelte';
  import { page } from '$app/state';
  import { goto } from '$app/navigation';
  import { schoolManagerPath } from '../../lib/admin/playerx-panel.ts';
  import { browser } from '$app/env';
  import { ADMIN_AUTH_CONTEXT, createAdminAuthController } from '../../lib/admin/controller.ts';
  import '../../lib/admin/admin.css';
  import '../../lib/admin/admin-shell.css';
  import '../../lib/admin/admin-workspaces.css';

  let { children }: { children: Snippet } = $props();
  const controller = createAdminAuthController({ baseUrl: browser ? window.location.origin : '' });
  setContext(ADMIN_AUTH_CONTEXT, controller);
  // Don't mount another workspace (even via a saved link) for school staff.
  const redirectSchool=$derived($controller.session?.user.role==='school_manager' &&
    !schoolManagerPath(page.url.pathname));
  $effect(()=>{
    if(browser && redirectSchool)void goto('/admin/playerx',{replace:true});
  });
  onMount(() => {
    void controller.bootstrap();
    const refresh = () => { void controller.bootstrap(); };
    const interval = setInterval(() => controller.expireIfNeeded(), 15_000);
    window.addEventListener('focus', refresh);
    return () => { clearInterval(interval); window.removeEventListener('focus', refresh); controller.dispose(); };
  });
</script>

<svelte:head><meta name="robots" content="noindex, nofollow" /></svelte:head>
<div class="admin-app">
  {#if redirectSchool}<p role="status">Άνοιγμα PlayerX…</p>
  {:else}{@render children()}{/if}
</div>
