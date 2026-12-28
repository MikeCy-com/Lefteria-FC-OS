<script lang="ts">
  import { onMount, setContext } from 'svelte';
  import { browser } from '$app/env';
  import { beforeNavigate } from '$app/navigation';
  import { page } from '$app/state';
  import MobileWelcome from '../../lib/mobile/components/MobileWelcome.svelte';
  import { createMobileAuthController, MOBILE_AUTH_CONTEXT } from '../../lib/mobile/controller.ts';
  import { browserMobileSessionStorage, createMobileSessionStorage } from '../../lib/mobile/session.ts';
  import { FOOTVERS_CONTEXT, webStoragePrefix, type FootVersClient } from '../../lib/mobile/footvers/client';
  import { untrack } from 'svelte';
  import type { Snippet } from 'svelte';

  let { children, data }: { children: Snippet; data:{ isFootVers:boolean; footVersClient:FootVersClient|null } } = $props();
  // One deployment has exactly one identity boundary for its whole lifetime.
  const standalone = untrack(() => data.isFootVers);
  const client = untrack(() => data.footVersClient);
  setContext(FOOTVERS_CONTEXT, standalone ? client : null);
  const controller = createMobileAuthController({
    baseUrl: browser ? window.location.origin : '',
    footVers: standalone,
    storage: !standalone ? browserMobileSessionStorage()
      : client ? browserMobileSessionStorage(webStoragePrefix(client)) : createMobileSessionStorage(null)
  });
  setContext(MOBILE_AUTH_CONTEXT, controller);
  let launching = $state(true);
  let offline = $state(false);
  let pendingCrestMissing = $state(false);
  let firstEntry = $state(true);
  const isHome = $derived((page.url.pathname === '/app' || page.url.pathname === '/app/') && !page.url.search);
  const welcome = $derived(!standalone && firstEntry && isHome && !offline);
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
      // When a player is connecting, never turn an inconclusive check for
      // an existing account into permission to replace it.
      const guestOnFailure = standalone && page.route.id === '/app/[...path]';
      if (!launching || (offline && !guestOnFailure) || starting) return;
      starting = true;
      try {
        // performance.now() starts at navigation. Server registration and
        // hydration already spent part (or all) of the five-second budget.
        await controller.bootstrap(standalone ? { deadline: offline ? 0 : 5_000, guestOnFailure } : undefined);
      } finally {
        starting = false;
        if (mounted && (!offline || guestOnFailure)) launching = false;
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
  {#if showLaunch}<title>{standalone?'FootVers':'Λευτεριά FC'}</title><meta name="robots" content="noindex" />{/if}
</svelte:head>

{#if welcome}
  <MobileWelcome ready={!showLaunch} onfinish={dismissWelcome}/>
{/if}

{#if showLaunch && !welcome}
  <main class="app-launch" class:footvers-launch={standalone && !offline} data-testid="mobile-app-launch">
    {#if offline}
      <div role="status">
        <h1>Είσαι εκτός σύνδεσης</h1>
        <p>Μόλις συνδεθείς ξανά, η εφαρμογή θα ανοίξει αυτόματα.</p>
      </div>
    {:else if standalone}
      <div role="status" class="supporters" class:animate={launching && firstEntry && isHome}>
        <img src="/footvers/loader.png" alt="Το FootVers ανοίγει…" width="660" height="660" fetchpriority="high" />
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
    {:else if standalone && $controller.restoreDeferred && $controller.status === 'anonymous' && isHome && $controller.step === 'phone'}
      <div class="app-offline-notice guest-notice">
        <span role="status">Συνεχίζεις ως επισκέπτης.</span>
        <a href="/app" data-sveltekit-reload>Έλεγχος σύνδεσης ξανά</a>
      </div>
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
  .guest-notice { position:static; display:flex; flex-wrap:wrap; align-items:center; justify-content:center;
    column-gap:1rem; padding-block:max(.25rem, env(safe-area-inset-top)) .25rem; }
  .guest-notice a { display:inline-flex; align-items:center; min-height:44px; color:inherit; }
  .app-launch img { display:block; width:clamp(112px, 30vw, 160px); height:auto; }
  /* Match the black canvas in the supplied artwork, including outside its square frame. */
  .footvers-launch { background:black; padding:0; }
  .supporters { position:relative; width:min(84vmin, 330px); }
  .supporters img { width:100%; aspect-ratio:1; }
  /* The first frame remains visible while the GIF loads, or if it fails. */
  @media (prefers-reduced-motion:no-preference) {
    .supporters.animate::after {
      content:''; position:absolute; inset:0; background:center / contain no-repeat url('/footvers/loader.gif');
      animation:finish-supporters 4.8s steps(1, end) forwards;
    }
    @keyframes finish-supporters { to { background-image:none; } }
  }
  .app-launch h1 { margin:0 0 8px; font-size:clamp(1.45rem, 5vw, 2rem); }
  .app-launch p { margin:0; max-width:32ch; color:#d5d5d5; line-height:1.55; }
</style>
