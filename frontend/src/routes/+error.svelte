<script lang="ts">
  import { page } from '$app/state';
  import '../lib/mobile/components/mobile-theme.css';
  import Arena from '../lib/mobile/footvers/Arena.svelte';

  const footVers = $derived(page.data.isFootVers === true);
  const brand = $derived(footVers ? 'FootVers' : 'ΛΕΥΤΕΡΙΑ FC');
  const missing = $derived(page.status === 404);
  // Never consume login, handoff, invitation or notification routes here.
  const localGuest = $derived(footVers && page.status === 503 && !page.url.search &&
    (page.url.pathname === '/app' || page.url.pathname === '/app/'));
  const title = $derived(localGuest ? 'Λειτουργία επισκέπτη' : missing ? 'Η σελίδα δεν βρέθηκε' : 'Προσωρινό πρόβλημα');
  const protectedRoot = $derived(
    /^\/app(?:\/|$)/.test(page.url.pathname) ? '/app'
      : /^\/admin(?:\/|$)/.test(page.url.pathname) ? '/admin' : null
  );
</script>

<svelte:head>
  <title>{title} | {brand}</title>
  <meta name="robots" content="noindex" />
</svelte:head>

{#if localGuest}
  <main class="lf-mobile-theme footvers guest">
    <header>
      <img src="/footvers/logo-512.png" alt="FootVers" width="56" height="56" />
      <p role="status"><strong>{title}</strong>Η σύνδεση δεν είναι διαθέσιμη.</p>
      <a href="/app" data-sveltekit-reload>Δοκίμασε ξανά</a>
    </header>
    <Arena guest localOnly />
  </main>
{:else}
<main class="recovery">
  <a class="brand" href={protectedRoot ?? '/'} data-sveltekit-reload>
    <img src={footVers ? '/footvers/icon-192.png' : '/club/logo512.png'} alt="" width="44" height="44" />
    <span>{brand}</span>
  </a>
  <section aria-labelledby="recovery-title">
    <p class="status" aria-label={`Κωδικός κατάστασης ${page.status}`}>{page.status}</p>
    <div class="recovery-copy">
      <h1 id="recovery-title">{title}</h1>
      <p class="description">{missing ? 'Ο σύνδεσμος μπορεί να έχει αλλάξει.' : 'Η φόρτωση της σελίδας δεν ολοκληρώθηκε.'}</p>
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
{/if}

<style>
  .guest {
    --app-bar: 76px;
    --app-bottom-bar: 0px;
    padding-block: env(safe-area-inset-top,0px) env(safe-area-inset-bottom,0px);
  }
  .guest header {
    display:flex; align-items:center; gap:clamp(.5rem,2vw,1.25rem);
    padding:.5rem clamp(.75rem,3vw,3rem); min-height:var(--app-bar);
    border-bottom:1px solid var(--lf-line);
  }
  .guest p { margin:0; color:var(--lf-muted); font-size:.8rem; line-height:1.35; }
  .guest strong { display:block; font-size:1rem; color:var(--lf-text); }
  .guest a {
    margin-left:auto; display:flex; align-items:center; justify-content:center;
    min-height:44px; padding:.45rem .8rem; border-radius:.75rem;
    background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700;
    line-height:1.2; text-align:center; text-decoration:none;
  }
  .guest a:focus-visible { outline-color:var(--lf-text); }
  @media (max-width:365px) { .guest img { width:38px; height:38px; } }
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
  a:focus-visible, button:focus-visible { outline: 3px solid currentColor; outline-offset: 4px; }
  .actions a:focus-visible { outline-color: var(--club-accent); }
  @media(max-width:550px) { section { grid-template-columns:minmax(0,1fr); } }
</style>
