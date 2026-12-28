<script lang="ts">
  import { onMount } from 'svelte';
  import type { PageProps } from './$types';
  import '../../../../lib/mobile/components/mobile-theme.css';
  import MobileIcon from '../../../../lib/mobile/components/MobileIcon.svelte';
  let { data }: PageProps = $props();

  let ready = $state(false);
  let linkField = $state<HTMLTextAreaElement>();
  let device = $state<'ios'|'android'|null>(null);
  let storeVisited = $state(false);
  const stores = $derived.by(() => {
    const google = { name:'Google Play', device:'Android', href:data.android };
    const apple = { name:'App Store', device:'iPhone και iPad', href:data.ios };
    return device === 'ios' ? [apple,google] : [google,apple];
  });
  let copied = $state<'idle'|'pending'|'done'|'select'>('idle');
  let reset: ReturnType<typeof setTimeout>;
  const platforms = $derived(data.android && data.ios ? 'Android, iPhone και iPad' :
    data.android ? 'Android' : 'iPhone και iPad');

  onMount(() => {
    // Desktop-mode iPads can arrive from the automatic fallback. Leave an
    // explicit visit to the chooser manual so a user can always get back.
    const ua = navigator.userAgent;
    const touchMac = /Macintosh/.test(ua) && navigator.maxTouchPoints > 1;
    const apple = touchMac || /iPhone|iPad|iPod/i.test(ua);
    const android = /Android/i.test(ua);
    if (android !== apple) device = apple ? 'ios' : 'android';
    if (location.hash === '#choose' && data.ios && touchMac && !android) location.replace(data.ios);
    ready = true;
    return () => { ready = false; clearTimeout(reset); };
  });

  async function copyLink() {
    const href = data.transfer?.href;
    if (!href || copied === 'pending') return;
    clearTimeout(reset);
    copied = 'pending';
    try {
      await navigator.clipboard.writeText(href);
      if (!ready || data.transfer?.href !== href) return;
      copied = 'done';
      reset = setTimeout(() => { copied = 'idle'; }, 4000);
    } catch {
      if (!ready || data.transfer?.href !== href) return;
      copied = 'select';
      linkField?.focus();
      linkField?.select();
    }
  }
</script>

<svelte:head>
  <title>Εγκατάσταση FootVers | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="robots" content="noindex,nofollow"/>
  <meta name="referrer" content="no-referrer"/>
</svelte:head>

<main class="lf-mobile-theme">
  <article class:available={!!data.transfer} aria-labelledby="app-name">
    <section class="choice">
      <header>
        <img src="/footvers/icon-192.png" alt="" width="68" height="68"/>
        <div>
          <h1 id="app-name">FootVers</h1>
          <p>Η κοινότητα του ποδοσφαίρου</p>
        </div>
      </header>
      {#if data.transfer}
        <h2>Εγκατάσταση στο κινητό</h2>
        <div class="stores">
          {#each stores as store (store.name)}
            {#if store.href}
              <a class="store" href={store.href} rel="noreferrer" data-sveltekit-reload
                onclick={() => { storeVisited = true; }}>
                <span><strong>{store.name}</strong><small>{store.device}</small></span>
                <MobileIcon name="arrow" size={22}/>
              </a>
            {/if}
          {/each}
        </div>
        {#if !data.android || !data.ios}
          <p class="unlisted">Δεν είναι ακόμη διαθέσιμο στο {data.android ? 'App Store' : 'Google Play'}.</p>
        {/if}
        {#if device && data[device] && storeVisited}
          <a class="retry" href={data.transfer.href} rel="noreferrer" data-sveltekit-reload>
            Άνοιγμα FootVers <MobileIcon name="arrow" size={19}/>
          </a>
        {:else}
          <p>Μετά την εγκατάσταση, πάτησε «Άνοιγμα» στο κατάστημα ή επέστρεψε στην εφαρμογή του συλλόγου.</p>
        {/if}
      {:else}
        <h2>Διαθεσιμότητα</h2>
        <p role="status">Το FootVers δεν είναι ακόμη διαθέσιμο στο Google Play ή στο App Store.</p>
        <p>Αν το έχεις ήδη εγκαταστήσει, άνοιξέ το από το εικονίδιό του.</p>
      {/if}
    </section>
    {#if data.transfer}
      <section class="transfer" aria-label="Σύνδεσμος εγκατάστασης">
        {#if data.transfer.image}
          <div class="scan">
            <h2>Σκάναρε με την κάμερα</h2>
            <img class="qr" src={data.transfer.image} width="190" height="190"
              alt="Κωδικός QR για άνοιγμα ή εγκατάσταση του FootVers"/>
            <p>{platforms}</p>
          </div>
        {/if}
        <div class="copy">
          <label for="app-link">Σύνδεσμος για το κινητό</label>
          <textarea id="app-link" rows="2" readonly dir="ltr" value={data.transfer.href}
            bind:this={linkField} onfocus={(e) => e.currentTarget.select()}></textarea>
          {#if ready}
            <button type="button" onclick={copyLink} aria-disabled={copied === 'pending'}>
              {#if copied === 'done'}<MobileIcon name="check" size={19}/> Αντιγράφηκε
              {:else if copied === 'pending'}Αντιγραφή…
              {:else}Αντιγραφή συνδέσμου{/if}
            </button>
          {/if}
          <span role="status" aria-live="polite">
            {#if copied === 'select'}Αντίγραψε τον επιλεγμένο σύνδεσμο από το πεδίο.
            {:else if copied === 'done'}<span class="reader">Ο σύνδεσμος αντιγράφηκε.</span>{/if}
          </span>
        </div>
      </section>
    {/if}
    <a class="back" href="/app"><MobileIcon name="back" size={19}/> Πίσω στη ΛΕΥΤΕΡΙΑ FC</a>
  </article>
</main>

<style>
  main { min-height:100dvh; display:grid; place-items:center; background:var(--lf-bg);
    padding:max(1rem,env(safe-area-inset-top)) 1rem max(1rem,env(safe-area-inset-bottom)); }
  article { width:min(100%,27rem); display:grid; grid-template-columns:minmax(0,1fr);
    --inset:clamp(1rem,4vw,2rem); background:var(--lf-surface); border:1px solid var(--lf-line);
    border-top:var(--lf-title-mark) solid var(--lf-accent); overflow-wrap:anywhere; }
  section,header>div { min-width:0; }
  .choice, .transfer { padding:var(--inset); display:grid; align-content:center; gap:1rem; }
  header { display:flex; align-items:center; gap:1rem; margin-bottom:.5rem; }
  header img { width:clamp(3.25rem,15vw,4.25rem); height:auto; border-radius:22%; }
  h1,h2,p { margin:0; }
  h1 { font:800 clamp(2rem,7vw,2.5rem)/1.1 var(--lf-heading); }
  h2 { font-size:var(--lf-page-title); }
  p { color:var(--lf-muted); font-size:1rem; line-height:1.45; }
  header p,.unlisted,.scan p { font-size:.9375rem; }
  a,button { display:flex; align-items:center; gap:.5rem; min-height:48px; color:var(--lf-text); }
  .stores { display:grid; gap:.625rem; }
  .store { padding:.75rem 1rem; text-decoration:none; justify-content:space-between;
    color:var(--lf-accent); background:var(--lf-elevated); border:1px solid var(--lf-line); border-radius:var(--lf-radius); }
  .store:hover { border-color:var(--lf-brand-edge); }
  strong,small { display:block; }
  strong { color:var(--lf-text); font-size:1.0625rem; }
  small { font-size:.875rem; color:var(--lf-muted); }
  .transfer { border-top:1px solid var(--lf-line); }
  .scan { display:none; }
  .copy { display:grid; grid-template-columns:minmax(0,1fr); gap:.5rem; }
  label { font-weight:600; }
  textarea,button { width:100%; min-width:0; padding:.625rem .75rem; min-height:44px;
    font-size:1rem; border-radius:var(--lf-radius); }
  .retry { justify-content:center; text-decoration:none; font-weight:700; color:var(--lf-accent); }
  textarea { display:block; line-height:1.35; overflow-wrap:anywhere; resize:vertical; field-sizing:content;
    color:var(--lf-text); background:var(--lf-bg); border:1px solid var(--lf-line); }
  button { background:var(--lf-accent); color:var(--lf-on-accent); border:0; cursor:pointer;
    justify-content:center; font-weight:700; }
  button:hover { background:var(--lf-accent-bright); }
  .copy>span:empty { display:none; }
  .reader { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
  .back { grid-column:1/-1; justify-content:center; padding:.875rem 1rem; border-top:1px solid var(--lf-line);
    font-weight:600; color:var(--lf-accent); text-decoration:none; }
  .back:hover { text-decoration:underline; text-underline-offset:3px; }
  @media(min-width:48rem) {
    .available { width:min(100%,50rem); grid-template-columns:minmax(0,1.15fr) minmax(0,1fr); }
    .transfer { border-top:0; border-left:1px solid var(--lf-line); gap:1.25rem; }
    .scan { display:grid; justify-items:center; gap:.75rem; text-align:center; }
    .qr { background:var(--lf-text); max-width:100%; height:auto; image-rendering:pixelated; }
  }
</style>
