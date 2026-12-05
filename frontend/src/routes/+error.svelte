<script lang="ts">
  import { page } from '$app/state';

  const missing = $derived(page.status === 404);
  const title = $derived(missing ? 'Η σελίδα δεν βρέθηκε' : 'Προσωρινό πρόβλημα');
</script>

<svelte:head>
  <title>{title} | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="robots" content="noindex" />
</svelte:head>

<main class="recovery">
  <a class="brand" href="/" data-sveltekit-reload>
    <img src="/club/logo512.png" alt="" width="44" height="44" />
    <span>ΛΕΥΤΕΡΙΑ FC</span>
  </a>
  <section aria-labelledby="recovery-title">
    <p class="status">{page.status}</p>
    <h1 id="recovery-title">{missing ? 'ΔΕΝ ΒΡΗΚΑΜΕ ΑΥΤΗ ΤΗ ΣΕΛΙΔΑ.' : 'ΑΣ ΤΟ ΔΟΚΙΜΑΣΟΥΜΕ ΞΑΝΑ.'}</h1>
    <p class="description">{missing ? 'Ο σύνδεσμος μπορεί να έχει αλλάξει. Επίλεξε μια ενότητα για να συνεχίσεις.' : 'Η σελίδα δεν φορτώθηκε σωστά. Μπορείς να τη φορτώσεις ξανά ή να επιστρέψεις στην αρχική.'}</p>
    <div class="actions">
      {#if !missing}<button type="button" onclick={() => window.location.reload()}>Φόρτωση ξανά</button>{/if}
      <a href="/" data-sveltekit-reload>Στην αρχική <span aria-hidden="true">→</span></a>
    </div>
    <nav aria-label="Συνέχεια πλοήγησης">
      <a href="/academy" data-sveltekit-reload>Ακαδημία</a>
      <a href="/team" data-sveltekit-reload>Πρώτη ομάδα</a>
      <a href="/news" data-sveltekit-reload>Νέα</a>
    </nav>
  </section>
</main>

<style>
  .recovery {
    min-height: 100svh;
    padding: clamp(1.25rem, 5vw, 5rem);
    background: var(--club-ink);
    color: var(--club-paper);
  }
  .brand { display: inline-flex; align-items: center; gap: .75rem; color: inherit; text-decoration: none; font-weight: 700; }
  .brand img { object-fit: contain; }
  section {
    max-width: 62rem;
    margin: clamp(2.5rem, 7vw, 6rem) auto 0;
    padding: clamp(1.5rem, 6vw, 5rem);
    border-radius: .5rem;
    border: 1px solid #303030;
    background: #141414;
    color: var(--club-paper);
  }
  .status { margin: 0 0 1rem; color: var(--club-accent); font-weight: 700; }
  h1 { margin: 0; font: 800 clamp(2.25rem, 7vw, 5.5rem) / .95 'Fira Sans Extra Condensed', 'Fira Sans', sans-serif; }
  .description { max-width: 52ch; margin: 1.25rem 0 0; color: #c9c9c9; line-height: 1.6; }
  .actions, nav { display: flex; flex-wrap: wrap; gap: 1rem; }
  .actions { margin: 1.75rem 0; }
  .actions a, .actions button {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    gap: .65rem;
    min-height: 2.75rem;
    padding: .65rem 1rem;
    border: 1px solid var(--club-accent);
    border-radius: .25rem;
    background: var(--club-accent);
    color: var(--club-ink);
    font: inherit;
    font-weight: 700;
    text-decoration: none;
    cursor: pointer;
  }
  .actions button { background: transparent; color: var(--club-paper); }
  nav { padding-top: 1rem; border-top: 1px solid #383838; }
  nav a { display: inline-flex; align-items: center; min-height: 2.75rem; color: inherit; text-underline-offset: .25em; }
  a:focus-visible, button:focus-visible { outline: 3px solid currentColor; outline-offset: 4px; }
  .actions a:focus-visible { outline-color: var(--club-accent); }
</style>
