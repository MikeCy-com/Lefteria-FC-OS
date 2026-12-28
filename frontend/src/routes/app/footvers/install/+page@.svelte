<script lang="ts">
  import { onMount } from 'svelte';
  import type { PageProps } from './$types';
  import '../../../../lib/mobile/components/mobile-theme.css';
  import MobileIcon from '../../../../lib/mobile/components/MobileIcon.svelte';
  let { data }: PageProps = $props();

  onMount(() => {
    // Safari on iPad may send a desktop user agent. Keep an explicit visit
    // to the chooser manual, and avoid returning to an automatic redirect.
    if (location.hash === '#choose' && data.ios && /Macintosh/.test(navigator.userAgent) &&
        navigator.maxTouchPoints > 1) location.replace(data.ios);
  });
</script>

<svelte:head>
  <title>Εγκατάσταση FootVers | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="robots" content="noindex,nofollow"/>
  <meta name="referrer" content="no-referrer"/>
</svelte:head>

<main class="lf-mobile-theme">
  <article>
    <img src="/footvers/icon-192.png" alt="" width="84" height="84"/>
    <h1>FootVers</h1>
    {#if data.ios || data.android}
      <p>Διάλεξε το κατάστημα της συσκευής σου για εγκατάσταση ή ενημέρωση.</p>
      {#if data.android}
        <a class="download" href={data.android} rel="noreferrer" data-sveltekit-reload>
          <strong>Google Play</strong><span>Android</span><MobileIcon name="arrow" size={20}/>
        </a>
      {:else}
        <p>Το FootVers δεν είναι ακόμη διαθέσιμο στο Google Play.</p>
      {/if}
      {#if data.ios}
        <a class="download" href={data.ios} rel="noreferrer" data-sveltekit-reload>
          <strong>App Store</strong><span>iPhone και iPad</span><MobileIcon name="arrow" size={20}/>
        </a>
      {:else}
        <p>Το FootVers δεν είναι ακόμη διαθέσιμο στο App Store.</p>
      {/if}
      <p>Μετά την εγκατάσταση πάτησε «Άνοιγμα» στο κατάστημα ή επέστρεψε στην εφαρμογή του συλλόγου και πάτησε «Άνοιγμα FootVers».</p>
    {:else}
      <p role="status">Οι σύνδεσμοι εγκατάστασης δεν είναι ακόμη διαθέσιμοι.</p>
    {/if}
    <p>Αν έχεις ήδη το FootVers, μπορείς να το ανοίξεις από το εικονίδιό του.</p>
    <a class="back" href="/app"><MobileIcon name="back" size={18}/> Πίσω στη ΛΕΥΤΕΡΙΑ FC</a>
  </article>
</main>

<style>
  main { min-height:100dvh; display:grid; place-items:center; background:var(--lf-bg); padding:1rem; }
  article { width:min(100%,26rem); display:grid; justify-items:center; gap:1rem; text-align:center;
    padding:clamp(1rem,5vw,2rem); background:var(--lf-surface); border:1px solid var(--lf-line);
    border-top:var(--lf-title-mark) solid var(--lf-accent); overflow-wrap:anywhere; }
  img { border-radius:22%; }
  h1 { font:700 2rem/1 var(--lf-heading); margin:0; }
  p { color:var(--lf-muted); margin:0; line-height:1.55; }
  a { display:flex; align-items:center; gap:10px; min-height:48px; color:var(--lf-text); }
  .download { width:100%; padding:14px; text-decoration:none; text-align:left; color:var(--lf-accent);
    background:var(--lf-elevated); border:1px solid var(--lf-line); border-radius:var(--lf-radius); }
  .download span { margin-left:auto; color:var(--lf-text); font-size:.875rem; }
  .back { font-weight:600; text-underline-offset:4px; }
  a:focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
</style>
