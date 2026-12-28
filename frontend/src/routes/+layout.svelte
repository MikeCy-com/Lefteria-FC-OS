<script lang="ts">
  import '../lib/public/fonts';
  import './app.css';
  import { isPublicReadRoute, refreshFootball } from '../lib/public/refresh-football';
  import { page } from '$app/state';
  const staffConsole=$derived(page.url.pathname==='/footvers-admin'||page.url.pathname.startsWith('/footvers-admin/'));
  const posTerminal=$derived(page.url.pathname==='/admin/pos/terminal'||page.url.pathname==='/admin/pos/terminal/');
  import { appInstall } from '../lib/mobile/app-install';
  $effect(() => { if (!staffConsole) return appInstall.start(window); });
  $effect(() => {
    if (isPublicReadRoute(page.url.pathname)) return refreshFootball();
  });
  import '../lib/accessibility.css';
  let { children } = $props();
</script>

<svelte:head>
  {#if !staffConsole}
  <link rel="manifest" href={posTerminal?'/pos.webmanifest':'/manifest.webmanifest'}/>
  <meta name="theme-color" content={posTerminal ? '#0a0a0a' : '#080808'}/>
  <meta name="apple-mobile-web-app-title" content={posTerminal?'ΛΕΥΤΕΡΙΑ POS':'ΛΕΥΤΕΡΙΑ FC'}/>
  {/if}
</svelte:head>

{@render children()}
