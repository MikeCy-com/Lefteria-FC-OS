<script lang="ts">
  import { onMount } from 'svelte';
  import PlayerXBrand from './PlayerXBrand.svelte';
  import { playIntro } from './intro.ts';

  let { onfinish }: { onfinish: () => void } = $props();
  let video: HTMLVideoElement;
  let player: ReturnType<typeof playIntro> | undefined;
  let playing = $state(false);
  let muted = $state(true);

  onMount(() => {
    player = playIntro(window, video, onfinish);
    return player.dispose;
  });
</script>

<main aria-label="Εισαγωγή PlayerX" data-testid="playerx-intro">
  {#if !playing}<PlayerXBrand/>{/if}
  <video bind:this={video} class:playing width="720" height="1280" muted playsinline
    preload="none" disablepictureinpicture aria-hidden="true"
    onplaying={() => playing = true} onvolumechange={() => muted = video.muted}></video>
  <div class="controls">
    <button class="audio" type="button" aria-label="Ήχος εισαγωγής" aria-pressed={!muted}
      onclick={() => video.muted = !video.muted}>
      <svg viewBox="0 0 24 24" aria-hidden="true">
        <path d="M3 9h4l5-4v14l-5-4H3z"/>
        {#if muted}
          <path d="m16 10 5 5m0-5-5 5"/>
        {:else}
          <path d="M16 9a5 5 0 0 1 0 6m3-9a9 9 0 0 1 0 12"/>
        {/if}
      </svg>
    </button>
    <button type="button" onclick={() => player?.finish()}>
      Παράλειψη
      <svg viewBox="0 0 24 24" aria-hidden="true"><path d="m7 6 6 6-6 6m10-12v12"/></svg>
    </button>
  </div>
</main>

<style>
  main {
    position: fixed;
    inset: 0;
    background: var(--playerx-black);
    display: grid;
    place-items: center;
  }
  video {
    position: absolute;
    inset: 0;
    width: 100%;
    height: 100%;
    object-fit: contain;
    pointer-events: none;
    opacity: 0;
  }
  video.playing { opacity: 1; }
  .controls {
    position: absolute;
    bottom: calc(20px + env(safe-area-inset-bottom));
    left: calc(20px + env(safe-area-inset-left));
    right: calc(20px + env(safe-area-inset-right));
    display: flex;
    justify-content: space-between;
    gap: 12px;
  }
  button {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    min-height: 48px;
    gap: 6px;
    border: 1px solid var(--lf-line);
    border-radius: 24px;
    padding: 0 14px;
    background: color-mix(in srgb, var(--lf-surface) 92%, transparent);
    color: var(--lf-text);
    cursor: pointer;
    font-weight: 600;
  }
  .audio { width: 48px; padding: 0; }
  svg { width: 22px; height: 22px; fill: none; stroke: currentColor; stroke-width: 1.8; stroke-linecap: round; stroke-linejoin: round; }
  button:not(.audio) svg, button[aria-pressed=true] { color: var(--playerx-green); }
</style>
