<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import type { PublicPageData } from '../../lib/public/types';

  let { data }: { data: PublicPageData } = $props();
  const welcomeImage = $derived(data.navigationGroups.find(group => group.banner_url)?.banner_url || data.site?.club?.stadium_image_url || null);
</script>

<svelte:head>
  <title>Σύνδεση | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="robots" content="noindex" />
</svelte:head>

<PublicShell site={data.site} branding={data.branding} navigationGroups={data.navigationGroups} organization="lefteria_fc">
  <div class="club-access">
    <section class="club-access-panel" aria-labelledby="app-access-heading">
      <img class="club-access-crest" src={data.branding?.logo_url || '/mobile/club-logo.png'} alt="" width="68" height="68" />
      <h1 id="app-access-heading">Η εφαρμογή της Λευτεριάς</h1>
      <p>Δες το πρόγραμμά σου, τις ενημερώσεις της ομάδας και τις υπηρεσίες που είναι διαθέσιμες στον ρόλο σου.</p>
      <a class="club-access-action" href="/app/login">
        Σύνδεση με κινητό <span aria-hidden="true">→</span>
      </a>
      <a class="club-access-guest" href="/app">Συνέχεια ως επισκέπτης <span aria-hidden="true">→</span></a>
    </section>
    <div class="club-access-photo" class:club-access-identity={!welcomeImage} aria-hidden="true">
      {#if welcomeImage}
        <img src={welcomeImage} alt="" />
      {:else}
        <img src={data.branding?.logo_url || '/club/logo512.png'} alt="" />
      {/if}
    </div>
  </div>
</PublicShell>

<style>
  .club-access {
    display: grid;
    grid-template-columns:minmax(0, .87fr) minmax(0, 1.13fr);
    max-width: var(--lf-layout-page-max-width, 90rem);
    margin-inline: auto;
    background:var(--lf-color-bg,var(--club-ink));
    color: var(--lf-color-text, var(--club-paper));
    border-block-end:1px solid var(--lf-color-border);
  }
  .club-access-photo {
    position: relative;
    min-height: 100%;
    background: var(--lf-color-bg, var(--club-ink));
    overflow: hidden;
  }
  .club-access-photo img {
    position: absolute;
    width: 100%;
    height: 100%;
    object-fit: cover;
  }
  .club-access-photo::after {
    content:"";position:absolute;inset:0;
    background:linear-gradient(90deg,color-mix(in srgb,var(--lf-color-bg,#080808) 38%,transparent),transparent 36%);
  }
  .club-access-identity {
    display:grid;place-items:center;isolation:isolate;
    background:linear-gradient(112deg,transparent 58%,var(--public-gold) 58% 59%,transparent 59% 61%,var(--public-gold) 61% 64%,transparent 64%),
      repeating-linear-gradient(112deg,var(--lf-color-surface) 0 36px,var(--lf-color-bg) 36px 72px)
  }
  .club-access .club-access-identity img {
    width:min(64%,360px);height:auto;position:relative;inset:auto;object-fit:contain;z-index:1
  }
  .club-access-panel {
    min-width: 0;
    align-self:center;
    padding:clamp(1.7rem,5vw,5.25rem);
    border-block-start:3px solid var(--lf-color-accent);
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
    max-width:26rem;
    margin-block:1.55rem .65rem;
    border-radius: var(--lf-layout-button-radius, .25rem);
    background: var(--public-gold);
    color: var(--lf-color-on-accent, var(--club-ink));
    font-weight: 700;
    text-decoration: none;
  }
  .club-access-action:hover { box-shadow: inset 0 0 0 2px currentColor; }
  .club-access-guest { display:inline-flex;align-items:center;gap:12px;min-height:44px;color:var(--lf-color-link);font-weight:700; }
  @media (max-width: 720px) {
    .club-access { grid-template-columns: minmax(0, 1fr); }
    .club-access-identity {display:none}
    .club-access-photo { min-height:clamp(10rem,49vw,15rem); }
  }
</style>
