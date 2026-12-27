<script lang="ts">
  import '../lib/public/fonts';
  import './app.css';
  import { onMount } from 'svelte';
  import { isPublicReadRoute, refreshFootball } from '../lib/public/refresh-football';
  import { page } from '$app/state';
  const posTerminal=$derived(page.url.pathname==='/admin/pos/terminal'||page.url.pathname==='/admin/pos/terminal/');
  import { appInstall } from '../lib/mobile/app-install';
  const footVers = $derived(page.data.isFootVers === true);
  onMount(() => appInstall.start(window, footVers));
  $effect(() => {
    if (isPublicReadRoute(page.url.pathname)) return refreshFootball();
  });
  import '../lib/accessibility.css';
  let { children } = $props();
</script>

<svelte:head>
  {#if footVers}
    <link rel="manifest" href="/footvers/manifest.webmanifest"/>
    <link rel="icon" type="image/png" sizes="192x192" href="/footvers/icon-192.png"/>
    <link rel="apple-touch-icon" sizes="192x192" href="/footvers/icon-192.png"/>
  {:else}
    <link rel="manifest" href={posTerminal?'/pos.webmanifest':'/manifest.webmanifest'}/>
  {/if}
  <meta name="theme-color" content={posTerminal ? '#0a0a0a' : '#080808'}/>
  <meta name="apple-mobile-web-app-title" content={footVers?'FootVers':posTerminal?'ΛΕΥΤΕΡΙΑ POS':'ΛΕΥΤΕΡΙΑ FC'}/>
</svelte:head>

{@render children()}
