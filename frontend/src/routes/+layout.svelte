<script lang="ts">
  import '../lib/public/fonts';
  import './app.css';
  import '../lib/playerx/brand.css';
  import { isPublicReadRoute, refreshFootball } from '../lib/public/refresh-football';
  import { page } from '$app/state';
  const schoolPages = new Set([
    '/playerx', '/auth/start', '/auth/callback', '/auth/web-callback',
    '/admin/playerx', '/admin/playerx/quizzes'
  ]);
  const playerX = $derived(schoolPages.has(page.url.pathname.replace(/\/$/, '')));
  const staffConsole=$derived(page.url.pathname==='/footvers-admin'||page.url.pathname.startsWith('/footvers-admin/'));
  const posTerminal=$derived(page.url.pathname==='/admin/pos/terminal'||page.url.pathname==='/admin/pos/terminal/');
  import { appInstall } from '../lib/mobile/app-install';
  $effect(()=>{if(posTerminal)return appInstall.start(window);});
  $effect(() => {
    if (isPublicReadRoute(page.url.pathname)) return refreshFootball();
  });
  import '../lib/accessibility.css';
  let { children } = $props();
</script>

<svelte:head>
  {#if !staffConsole}
  {#if playerX}
    <link rel="icon" type="image/png" sizes="64x64" href="/playerx/favicon.png" />
    <link rel="apple-touch-icon" sizes="180x180" href="/playerx/apple-touch-icon.png" />
  {:else}
    <link rel="icon" type="image/png" sizes="500x500" href="/club/logo512.png" />
    <link rel="apple-touch-icon" sizes="192x192" href="/os/crest-192.png?v=0204ff8f" />
  {/if}
  {#if posTerminal}
    <link rel="manifest" href="/pos.webmanifest"/>
    <meta name="apple-mobile-web-app-capable" content="yes"/>
    <meta name="apple-mobile-web-app-title" content="ΛΕΥΤΕΡΙΑ POS"/>
  {/if}
  <meta name="theme-color" content={playerX ? '#000000' : posTerminal ? '#0a0a0a' : '#080808'}/>
  {/if}
</svelte:head>

{@render children()}
