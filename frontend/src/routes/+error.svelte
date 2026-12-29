<script lang="ts">
  import { page } from '$app/state';
  import '../lib/mobile/components/mobile-theme.css';
  import {eventRecovery} from '../lib/public/event-recovery.ts';

  const eventLinks = $derived(eventRecovery(page.url,page.status));
  const brand = 'ΛΕΥΤΕΡΙΑ FC';
  const missing = $derived(page.status === 404 || page.status === 410);
  const title = $derived(eventLinks ? 'Οι εκδηλώσεις δεν φορτώθηκαν' : missing ? 'Η σελίδα δεν βρέθηκε' : 'Προσωρινό πρόβλημα');
  const protectedRoot = $derived(
    /^\/app(?:\/|$)/.test(page.url.pathname) ? '/app'
      : /^\/admin(?:\/|$)/.test(page.url.pathname) ? '/admin' : null
  );
</script>

<svelte:head>
  <title>{title} | {brand}</title>
  <meta name="robots" content="noindex" />
</svelte:head>

<main class="recovery">
  <a class="brand" href={protectedRoot ?? '/'} data-sveltekit-reload>
    <img src="/club/logo512.png" alt="" width="44" height="44" />
    <span>{brand}</span>
  </a>
  <section aria-labelledby="recovery-title">
    <p class="status" aria-label={`Κωδικός κατάστασης ${page.status}`}>{page.status}</p>
    <div class="recovery-copy">
      <h1 id="recovery-title">{title}</h1>
      {#if eventLinks}
        <p class="description">Δοκίμασε ξανά ή επίλεξε άλλη ενότητα. Τα φίλτρα ημερομηνίας και τύπου θα διατηρηθούν.</p>
        <nav class="event-options" aria-label="Εκδηλώσεις ανά ενότητα">
          {#each eventLinks as link}
            <a href={link.href} data-sveltekit-reload>{link.label}<span aria-hidden="true">→</span></a>
          {/each}
        </nav>
      {:else}
        <p class="description">{missing ? 'Ο σύνδεσμος μπορεί να έχει αλλάξει.' : 'Η φόρτωση της σελίδας δεν ολοκληρώθηκε.'}</p>
      {/if}
      <div class="actions">
        {#if !missing}<button type="button" onclick={() => window.location.reload()}>Φόρτωση ξανά</button>{/if}
        <a href={protectedRoot ?? '/'} data-sveltekit-reload>Στην αρχική <span aria-hidden="true">→</span></a>
      </div>
      {#if !protectedRoot}
        <nav aria-label="Συνέχεια πλοήγησης">
          <a href="/academy" data-sveltekit-reload>Ακαδημία</a>
          <a href="/team" data-sveltekit-reload>Πρώτη ομάδα</a>
          <a href="/news" data-sveltekit-reload>Νέα</a>
        </nav>
      {/if}
    </div>
  </section>
</main>

<style>
  .recovery {
    min-height: 100svh;
    padding:clamp(1.25rem,5vw,4rem);
    color:var(--lf-color-text,var(--club-paper));
    background:var(--lf-color-bg,var(--club-ink));
  }
  .brand { display: inline-flex; align-items: center; gap: .75rem; color: inherit; text-decoration: none; font-weight: 700; }
  .brand img { object-fit: contain; }
  section {
    display:grid;grid-template-columns:minmax(0,.27fr) minmax(0,1fr);align-items:start;gap:clamp(15px,4vw,48px);
    max-width:64rem;margin:clamp(2rem,7vw,6rem) auto 0;padding:clamp(1.2rem,4vw,3rem) 0;
    border-block-start:3px solid var(--club-accent);border-block-end:1px solid color-mix(in srgb,var(--club-paper) 19%,transparent);
  }
  .status { margin:0;color:var(--club-accent);font:800 clamp(2.4rem,8vw,4.7rem)/.95 'Fira Sans Extra Condensed',sans-serif; }
  .recovery-copy { min-width:0; }
  h1 { margin:0;font:800 clamp(2.05rem,6vw,4.6rem)/1 'Fira Sans Extra Condensed','Fira Sans',sans-serif;text-wrap:balance; }
  .description { max-width:52ch;margin:.8rem 0 0;color:color-mix(in srgb,var(--club-paper) 80%,transparent);line-height:1.55; }
  .actions, nav { display: flex; flex-wrap: wrap; gap: 1rem; }
  .actions { margin:1.35rem 0; }
  .actions a, .actions button {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    gap: .65rem;
    min-height: 2.75rem;
    padding: .65rem 1rem;
    border: 1px solid var(--club-accent);
    border-radius:var(--lf-layout-button-radius,0);
    background: var(--club-accent);
    color: var(--club-ink);
    font: inherit;
    font-weight: 700;
    text-decoration: none;
    cursor: pointer;
  }
  .actions button { background: transparent; color: var(--club-paper); }
  nav { padding-top:.35rem;border-top:1px solid color-mix(in srgb,var(--club-paper) 19%,transparent); }
  nav a { display: inline-flex; align-items: center; min-height: 2.75rem; color: inherit; text-underline-offset: .25em; }
  .event-options { border:0; gap:.625rem; }
  .event-options a {
    flex:1 1 11rem; justify-content:space-between; gap:.75rem; padding:.75rem 1rem;
    border:1px solid var(--club-accent); font-weight:700; text-decoration:none;
  }
  .event-options a span { color:var(--club-accent); }
  .event-options a:hover { background:color-mix(in srgb,var(--club-accent) 12%,transparent); }
  a:focus-visible, button:focus-visible { outline: 3px solid currentColor; outline-offset: 4px; }
  .actions a:focus-visible { outline-color: var(--club-accent); }
  @media(max-width:550px) { section { grid-template-columns:minmax(0,1fr); } }
</style>
