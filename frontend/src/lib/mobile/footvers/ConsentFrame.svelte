<script lang="ts">
  import type { Snippet } from 'svelte';
  import '../components/mobile-theme.css';
  let { children }:{children:Snippet} = $props();
</script>

<svelte:head>
  <title>Σύνδεση | FootVers</title>
  <meta name="robots" content="noindex,nofollow"/>
  <meta name="referrer" content="no-referrer"/>
</svelte:head>

<main class="lf-mobile-theme">
  <article>
    <img src="/footvers/icon-192.png" width="72" height="72" alt=""/>
    <div class="mark">Foot<span>Vers</span></div>
    <small>powered by ΛΕΥΤΕΡΙΑ FC</small>
    {@render children()}
  </article>
</main>

<style>
  main{min-height:100dvh;display:grid;place-items:center;padding:1rem}
  article{display:grid;justify-items:center;gap:.75rem;text-align:center;inline-size:min(100%,26rem);
    padding:clamp(1.25rem,5vw,2.25rem);background:var(--lf-surface);border:1px solid var(--lf-line);
    border-block-start:var(--lf-title-mark) solid var(--lf-accent);overflow-wrap:anywhere}
  .mark{font:800 2.5rem/1 var(--lf-heading)}
  span{color:var(--lf-accent)}
  small{color:var(--lf-muted);font-size:.875rem}
  article :global(h1){margin:.75rem 0 0;font-size:1.55rem}
  article :global(p){margin:0 0 .5rem;line-height:1.55;font-size:1rem}
  article :global(:is(button,a)){display:grid;place-items:center;min-height:48px;width:100%;text-decoration:none;
    padding:.75rem;font:600 1rem var(--lf-body);background:var(--lf-elevated);color:var(--lf-text);border:0;cursor:pointer}
  article :global(.continue){background:var(--lf-accent);color:var(--lf-on-accent)}
  article :global(:focus-visible){outline:2px solid var(--lf-accent);outline-offset:3px}
</style>
