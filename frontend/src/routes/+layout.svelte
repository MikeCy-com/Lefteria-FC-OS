<script lang="ts">
  import '../lib/public/fonts';
  import './app.css';
  import { page } from '$app/state';
  const posTerminal=$derived(page.url.pathname==='/admin/pos/terminal'||page.url.pathname==='/admin/pos/terminal/');
  import { appInstall } from '../lib/mobile/app-install';
  $effect(()=>{if(posTerminal)return appInstall.start(window);});
  import '../lib/accessibility.css';
  let { children } = $props();
</script>

<svelte:head>
  {#if posTerminal}
    <link rel="manifest" href="/pos.webmanifest"/>
    <meta name="apple-mobile-web-app-capable" content="yes"/>
    <meta name="apple-mobile-web-app-title" content="ΛΕΥΤΕΡΙΑ POS"/>
  {/if}
  <meta name="theme-color" content={posTerminal ? '#0a0a0a' : '#080808'}/>
</svelte:head>

{@render children()}
