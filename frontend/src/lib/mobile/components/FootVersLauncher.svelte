<script lang="ts">
  import MobileIcon from './MobileIcon.svelte';
  let { href, android = null, ios = null, compact = false }:{
    href: string; android?: string|null; ios?: string|null; compact?: boolean
  } = $props();

  const availability = $derived(android && ios ? 'Android, iPhone και iPad' :
    android ? 'Διαθέσιμο για Android' : ios ? 'Διαθέσιμο για iPhone και iPad' :
    'Μόνο αν το έχεις ήδη εγκαταστήσει');
</script>

<div class="launch" class:compact>
  <a class="open" {href} rel="noreferrer" data-sveltekit-reload data-sveltekit-preload-data="off"
    data-testid="footvers-open">
    <img src="/footvers/icon-192.png" alt="" width="48" height="48"/>
    <span>
      <strong>Άνοιγμα FootVers</strong>
      <small>{availability}</small>
    </span>
    <MobileIcon name="arrow" size={21}/>
  </a>
  <a class="install" href="/app/footvers/install" data-sveltekit-preload-data="off">
    {android || ios ? 'Εγκατάσταση στο κινητό' : 'Διαθεσιμότητα εφαρμογής'}
  </a>
</div>

<style>
  .launch { inline-size:100%; min-width:0; display:grid; border:1px solid var(--lf-line);
    background:var(--lf-surface); border-radius:var(--lf-radius); text-align:start; overflow-wrap:anywhere; }
  .open { display:grid; grid-template-columns:auto minmax(0,1fr) auto; align-items:center;
    gap:12px; padding:16px; color:var(--lf-accent); text-decoration:none; min-height:56px; }
  img { border-radius:22%; display:block; }
  strong { display:block; font:700 1.125rem/1.2 var(--lf-heading); color:var(--lf-text); }
  small { display:block; color:var(--lf-muted); font:normal .9rem/1.35 var(--lf-body); margin-top:4px; }
  .install { display:flex; align-items:center; justify-content:center; min-height:48px; padding:8px 12px;
    color:var(--lf-accent); border-top:1px solid var(--lf-line); font-weight:600; text-underline-offset:3px; }
  a:hover { background:var(--lf-elevated); }
  a:focus-visible { outline:2px solid var(--lf-accent); outline-offset:-2px; }
  .compact .open { padding:12px; gap:8px; }
  .compact img { width:36px; height:36px; }
  .compact strong { font-size:1rem; }
</style>
