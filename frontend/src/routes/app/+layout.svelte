<script lang="ts">
  import { onMount, setContext } from 'svelte';
  import { browser } from '$app/env';
  import { beforeNavigate } from '$app/navigation';
  import { page } from '$app/state';
  import MobileWelcome from '../../lib/mobile/components/MobileWelcome.svelte';
  import { createMobileAuthController, MOBILE_AUTH_CONTEXT } from '../../lib/mobile/controller.ts';
  import { browserMobileSessionStorage } from '../../lib/mobile/session.ts';
  import { FOOTVERS_CONTEXT } from '../../lib/mobile/footvers/client';
  import type { Snippet } from 'svelte';

  let { children }: { children: Snippet } = $props();
  // Shared mobile components must always use the OS identity on the web.
  setContext(FOOTVERS_CONTEXT, null);
  const controller = createMobileAuthController({
    baseUrl: browser ? window.location.origin : '',
    storage: browserMobileSessionStorage()
  });
  setContext(MOBILE_AUTH_CONTEXT, controller);
  let launching = $state(true);
  let offline = $state(false);
  let pendingCrestMissing = $state(false);
  let firstEntry = $state(true);
  const isHome = $derived((page.url.pathname === '/app' || page.url.pathname === '/app/') && !page.url.search);
  const welcome = $derived(firstEntry && isHome && !offline);
  function dismissWelcome() { firstEntry = false; }
  beforeNavigate(dismissWelcome);
  const showLaunch = $derived(launching || $controller.status === 'initializing');
  onMount(() => {
    let mounted = true;
    let starting = false;
    // The animation belongs to the initial app entry only. Never replay it on
    // reconnect, navigation, a session recheck or a return from sign-in.
    const reduced = window.matchMedia('(prefers-reduced-motion: reduce)');
    if (!isHome || window.location.hash || reduced.matches || document.hidden) dismissWelcome();
    reduced.addEventListener('change', dismissWelcome);
    document.addEventListener('visibilitychange', dismissWelcome);

    async function syncConnectivity() {
      offline = navigator.onLine === false;
      if (offline) dismissWelcome();
      if (!launching || offline || starting) return;
      starting = true;
      try {
        await controller.bootstrap();
      } finally {
        starting = false;
        if (mounted && !offline) launching = false;
      }
    }

    window.addEventListener('online', syncConnectivity);
    window.addEventListener('offline', syncConnectivity);
    void syncConnectivity();
    return () => {
      mounted = false;
      reduced.removeEventListener('change', dismissWelcome);
      document.removeEventListener('visibilitychange', dismissWelcome);
      window.removeEventListener('online', syncConnectivity);
      window.removeEventListener('offline', syncConnectivity);
      controller.dispose();
    };
  });
</script>

<svelte:head>
  {#if showLaunch}<title>Λευτεριά FC</title><meta name="robots" content="noindex" />{/if}
</svelte:head>

{#if welcome}
  <MobileWelcome ready={!showLaunch} onfinish={dismissWelcome}/>
{/if}

{#if showLaunch && !welcome}
  <main class="app-launch" data-testid="mobile-app-launch">
    {#if offline}
      <div role="status">
        <h1>Είσαι εκτός σύνδεσης</h1>
        <p>Μόλις συνδεθείς ξανά, η εφαρμογή θα ανοίξει αυτόματα.</p>
      </div>
    {:else}
      <div role="status" aria-label="Η εφαρμογή ανοίγει">
        {#if pendingCrestMissing}
          <p>Η εφαρμογή ανοίγει…</p>
        {:else}
          <!-- Same official artwork, also available if the opening image failed. -->
          <img src="/club/logo512.png" alt="Λευτεριά FC" width="160" height="160" fetchpriority="high"
            onerror={() => pendingCrestMissing = true} />
        {/if}
      </div>
    {/if}
  </main>
{:else if !showLaunch}
  <!-- Load the real destination in parallel, keeping covered controls out of the tab order. -->
  <div class="app-destination" inert={welcome}>
    {#if offline}
      <p class="app-offline-notice" role="status">Είσαι εκτός σύνδεσης. Για ενημερώσεις χρειάζεται σύνδεση στο διαδίκτυο.</p>
    {/if}
    {@render children()}
  </div>
{/if}

<style>
  .app-destination { display:contents; }
  .app-launch { display:grid; place-items:center; min-height:100vh; min-height:100dvh; padding:24px;
    box-sizing:border-box; background:#080808; color:#f8f8f8; text-align:center; }
  .app-offline-notice {
    margin:0; padding:max(.65rem, env(safe-area-inset-top)) 1rem .65rem;
    position:sticky; top:0; z-index:30; text-align:center;
    background:#f5c648; color:#111; font:600 .9rem/1.45 system-ui,sans-serif;
  }
  .app-launch img { display:block; width:clamp(112px, 30vw, 160px); height:auto; }
  .app-launch h1 { margin:0 0 8px; font-size:clamp(1.45rem, 5vw, 2rem); }
  .app-launch p { margin:0; max-width:32ch; color:#d5d5d5; line-height:1.55; }
</style>
