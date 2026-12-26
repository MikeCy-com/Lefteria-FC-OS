<script lang="ts">
  import { onMount } from 'svelte';
  import LaunchPitch from './LaunchPitch.svelte';

  let { ready, onfinish }: { ready: boolean; onfinish: () => void } = $props();
  let scene: HTMLDivElement;
  let crest: HTMLImageElement;
  let settled = $state(false);
  const duration = 900;
  const fade = 160;

  onMount(() => {
    // The request may have failed before hydration attached the error handler.
    if (crest.complete && !crest.naturalWidth) { onfinish(); return; }
    // The server-rendered animation can already be in progress at hydration.
    // Always release the screen, even if an image or CSS animation fails.
    const elapsed = Number(scene.getAnimations?.()[0]?.currentTime) || 0;
    const timeout = window.setTimeout(() => settled = true, Math.max(0, duration - elapsed));
    return () => window.clearTimeout(timeout);
  });

  // Keep the finished badge in place during a slow first session check.
  // Fade directly to the real destination, never through a second splash.
  $effect(() => {
    if (!ready || !settled) return;
    const timeout = window.setTimeout(onfinish, fade);
    return () => window.clearTimeout(timeout);
  });
</script>

<svelte:window onkeydown={event => { if (ready && event.key === 'Escape') onfinish(); }}/>

<div class="opening" class:leaving={settled && ready}
  style:--duration={duration + 'ms'} style:--fade={fade + 'ms'}
  data-testid="mobile-app-launch" role="status" aria-label="Η εφαρμογή της Λευτεριάς FC ανοίγει">
  <LaunchPitch/>
  <div class="identity" bind:this={scene} data-testid="mobile-welcome">
    <img bind:this={crest} class="crest" src="/mobile/club-logo.png" alt="" width="500" height="500"
      fetchpriority="high" onerror={onfinish}/>
  </div>
</div>
{#if ready}
  <!-- Consume the tap here so it can never activate the screen underneath. -->
  <button type="button" class="skip" onclick={onfinish} aria-label="Παράλειψη εισαγωγής"></button>
{/if}

<style>
  .opening, .skip { position:fixed; inset:0; }
  .opening {
    z-index:10000; display:grid; place-items:center; overflow:hidden;
    background:var(--club-ink);
    padding:env(safe-area-inset-top) env(safe-area-inset-right) env(safe-area-inset-bottom) env(safe-area-inset-left);
  }
  .identity { position:relative; width:min(51vw, 43vh, 268px); aspect-ratio:1; }
  .crest { display:block; width:100%; height:auto; }
  .skip {
    z-index:10001; width:100%; height:100%; padding:0; border:0;
    background:transparent; cursor:pointer; -webkit-tap-highlight-color:transparent;
  }
  .skip:focus-visible { outline:2px solid var(--club-accent); outline-offset:-6px; }
  @media (prefers-reduced-motion:no-preference) {
    .identity { animation:reveal var(--duration) ease-out both; }
    .opening { transition:opacity var(--fade) ease-out; }
    .opening.leaving { opacity:0; }
  }
  @keyframes reveal {
    from { opacity:.15; transform:scale(.92); }
    62%, to { opacity:1; transform:scale(1); }
  }
</style>
