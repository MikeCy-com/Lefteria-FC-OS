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
  <div class="club-access" class:with-photo={!!welcomeImage}>
    <section class="club-access-panel" aria-labelledby="app-access-heading">
      <img class="club-access-crest" src={data.branding?.logo_url || '/mobile/club-logo.png'} alt="" width="84" height="84" />
      <h1 id="app-access-heading">Σύνδεση στην εφαρμογή</h1>
      <p>Δες το πρόγραμμα, τα μηνύματα και τα νέα της ομάδας σου.</p>
      <a class="club-access-action" href="/app/login" data-testid="public-member-login">
        Σύνδεση με κινητό <span aria-hidden="true">→</span>
      </a>
      <a class="club-access-action secondary" href="/app/login?mode=register" data-testid="public-fan-register">
        Εγγραφή φιλάθλου <span aria-hidden="true">→</span>
      </a>
      <a class="club-access-guest" href="/app">Συνέχεια ως επισκέπτης <span aria-hidden="true">→</span></a>
      <p class="academy-link">Για εγγραφή αθλητή <a href="/academy/registration">Αίτηση στην Ακαδημία</a></p>
    </section>
    {#if welcomeImage}<div class="club-access-photo" aria-hidden="true"><img src={welcomeImage} alt="" /></div>{/if}
  </div>
</PublicShell>

<style>
  .club-access {
    display: grid;
    grid-template-columns:minmax(0, 1fr);
    max-width: var(--lf-layout-page-max-width, 90rem);
    margin-inline: auto;
    background:var(--lf-color-bg,var(--club-ink));
    color: var(--lf-color-text, var(--club-paper));
    border-block-end:1px solid var(--lf-color-border);
  }
  @media (min-width:721px) {
    .club-access.with-photo { grid-template-columns:minmax(0, .9fr) minmax(0, 1.1fr); }
  }
  .club-access:not(.with-photo) .club-access-panel { width:min(100%,36rem); margin:auto; }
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
  .club-access-panel {
    min-width: 0;
    align-self:center;
    padding:clamp(1.25rem,4vw,3.75rem);
    border-block-start:3px solid var(--lf-color-accent);
  }
  .club-access-crest {
    display: block;
    object-fit: contain;
  }
  .club-access-panel h1 {
    margin: .7rem 0 .55rem;
    font: 750 clamp(1.625rem, 3.2vw, 2.125rem) / 1.12 var(--club-font-display);
    overflow-wrap:anywhere;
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
  .club-access-action.secondary { margin-top:0; border:1px solid var(--lf-color-border); background:transparent; color:var(--lf-color-text); }
  .club-access-panel .academy-link { margin-top:1rem; padding-top:.7rem; border-top:1px solid var(--lf-color-border); font-size:.875rem; }
  .academy-link a { display:inline-flex; align-items:center; min-height:44px; margin-inline-start:.35rem; color:var(--lf-color-link); }
  .club-access-guest { display:inline-flex;align-items:center;gap:12px;min-height:44px;color:var(--lf-color-link);font-weight:700; }
  @media (max-width: 720px) {
    .club-access { grid-template-columns: minmax(0, 1fr); }
    .club-access-photo { min-height:clamp(8rem,36vw,13rem); }
  }
</style>
