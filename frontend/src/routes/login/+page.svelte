<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import { publicImages } from '../../lib/public/images.ts';
  import type { PublicPageData } from '../../lib/public/types';

  let { data }: { data: PublicPageData } = $props();
  const welcomeImage = $derived(data.navigationGroups.find(group => group.banner_url)?.banner_url || publicImages.hero);
</script>

<svelte:head>
  <title>Σύνδεση | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="robots" content="noindex" />
</svelte:head>

<PublicShell site={data.site} branding={data.branding} navigationGroups={data.navigationGroups} organization="lefteria_fc">
  <div class="club-access">
    <div class="club-access-photo" aria-hidden="true">
      <img src={welcomeImage} alt="" />
    </div>
    <section class="club-access-panel" aria-labelledby="app-access-heading">
      <img class="club-access-crest" src={data.branding?.logo_url || '/mobile/club-logo.png'} alt="" width="68" height="68" />
      <h1 id="app-access-heading">Η εφαρμογή της Λευτεριάς</h1>
      <p>Δες το πρόγραμμά σου, τις ενημερώσεις της ομάδας και τις υπηρεσίες που είναι διαθέσιμες στον ρόλο σου.</p>
      <a class="club-access-action" href="/app/login">
        Σύνδεση με κινητό <span aria-hidden="true">→</span>
      </a>
      <p class="club-access-family">Οι γονείς μπορούν να διαχειρίζονται τους λογαριασμούς των παιδιών τους μέσα από την εφαρμογή.</p>
    </section>
  </div>
</PublicShell>

<style>
  .club-access {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    max-width: var(--lf-layout-page-max-width, 90rem);
    margin-inline: auto;
    background: var(--lf-color-surface, var(--club-ink));
    color: var(--lf-color-text, var(--club-paper));
  }
  .club-access-photo {
    position: relative;
    min-height: 100%;
    background: var(--lf-color-bg, var(--club-ink)) url('/club/sideline-background.webp') center / cover;
    overflow: hidden;
  }
  .club-access-photo img {
    position: absolute;
    width: 100%;
    height: 100%;
    object-fit: cover;
  }
  .club-access-panel {
    min-width: 0;
    padding: clamp(2rem, 7vw, 7rem);
  }
  .club-access-crest {
    display: block;
    object-fit: contain;
  }
  h1 {
    margin: 1.5rem 0 1rem;
    font: 800 clamp(2.6rem, 5vw, 5rem) / .95 'Fira Sans Extra Condensed', 'Fira Sans', sans-serif;
  }
  .club-access-panel p {
    max-width: 44ch;
    margin: 0;
    color: var(--lf-color-muted, var(--club-paper));
    font: 400 1rem / 1.65 'Fira Sans', sans-serif;
  }
  .club-access-action {
    display: flex;
    justify-content: space-between;
    align-items: center;
    gap: 1rem;
    min-height: 3.25rem;
    padding: .8rem 1rem;
    margin-block: 1.75rem;
    border-radius: var(--lf-layout-button-radius, .25rem);
    background: var(--public-gold);
    color: var(--lf-color-on-accent, var(--club-ink));
    font-weight: 700;
    text-decoration: none;
  }
  .club-access-action:hover { box-shadow: inset 0 0 0 2px currentColor; }
  p.club-access-family {
    padding-top: 1rem;
    border-top: 1px solid var(--lf-color-border, currentColor);
    font-size: .9rem;
  }
  @media (max-width: 720px) {
    .club-access { grid-template-columns: minmax(0, 1fr); }
    .club-access-photo { min-height: clamp(9rem, 36vw, 15rem); }
  }
</style>
