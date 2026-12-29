<script lang="ts">
  import PublicIcon from '../../lib/public/PublicIcon.svelte';
  import PublicImage from '../../lib/public/PublicImage.svelte';
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import type { PublicPageData } from '../../lib/public/types';

  let { data }: { data: PublicPageData } = $props();
  const welcomeImage = $derived(data.navigationGroups.find(group => group.banner_url)?.banner_url || data.site?.club?.stadium_image_url || null);
  let failedImage = $state<string | null>(null);
  const showPhoto = $derived(!!welcomeImage && welcomeImage !== failedImage);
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
      <a class="club-access-action" href="/app/login" data-testid="public-member-login">
        <PublicIcon name="lock" size={18}/><span>Σύνδεση με κινητό</span><PublicIcon name="arrow" size={18}/>
      </a>
      <a class="club-access-action secondary" href="/app/login?mode=register" data-testid="public-fan-register">
        <PublicIcon name="user" size={18}/><span>Εγγραφή φιλάθλου</span><PublicIcon name="arrow" size={18}/>
      </a>
      <a class="club-access-guest" href="/app">Συνέχεια ως επισκέπτης <span aria-hidden="true">→</span></a>
      <p class="academy-link"><a href="/academy/registration">Εγγραφή αθλητή στην Ακαδημία <span aria-hidden="true">→</span></a></p>
      <details class="access-help">
        <summary>Βοήθεια με τη σύνδεση <PublicIcon name="chevron" size={18}/></summary>
        <p>Χρησιμοποίησε το κινητό που έχεις δηλώσει στον σύλλογο. Αν δεν έφτασε το SMS, έλεγξε τον αριθμό και ζήτησε νέο κωδικό όταν είναι διαθέσιμη η επαναποστολή.</p>
        <a href="/contact">Επικοινωνία με τον σύλλογο <PublicIcon name="arrow" size={15}/></a>
      </details>
      <nav class="access-links" aria-label="Έγγραφα λογαριασμού">
        <a href="/privacy">Απόρρητο</a>
        <a href="/terms#terms-section-accounts">Όροι λογαριασμού</a>
      </nav>
    </section>
    {#if welcomeImage}
    <div class="club-access-photo" class:club-access-identity={!showPhoto} aria-hidden="true">
      {#if showPhoto && welcomeImage}
        <img src={welcomeImage} alt="" onerror={event => failedImage = event.currentTarget.getAttribute('src')} />
      {:else}
        <PublicImage src={data.branding?.logo_url} alt="" eager />
      {/if}
    </div>
    {/if}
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
  .club-access:not(.with-photo) .club-access-photo {display:none}
  .club-access-photo {
    position: relative;
    min-height: 100%;
    background: var(--lf-color-bg, var(--club-ink));
    overflow: hidden;
  }
  .club-access-photo :global(img) {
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
  .club-access-photo.club-access-identity :global(img) {
    width:min(64%,360px);height:auto;position:relative;inset:auto;object-fit:contain;z-index:1
  }
  .club-access-panel {
    min-width: 0;
    align-self:center;
    padding:clamp(1rem,2.5vw,2rem);
    border-block-start:3px solid var(--lf-color-accent);
  }
  .club-access-crest {
    display: block;
    object-fit: contain;
  }
  .club-access-panel h1 {
    margin: .7rem 0 .55rem;
    font: 750 var(--club-title-size) / var(--club-heading-line) var(--club-font-display);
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
    min-height: 44px;
    padding: .625rem .875rem;
    max-width:26rem;
    margin-block:1rem .5rem;
    border-radius: var(--lf-layout-button-radius, .25rem);
    background: var(--public-gold);
    color: var(--lf-color-on-accent, var(--club-ink));
    font-weight: 700;
    text-decoration: none;
  }
  .club-access-action {display:grid;grid-template-columns:20px minmax(0,1fr) 20px;align-items:center;gap:12px;min-height:52px;}
  .club-access-action span {text-align:start;overflow-wrap:anywhere;}
  .club-access-panel :is(a,summary):focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px;}
  .club-access-photo:not(.club-access-identity)::after {
    position:absolute;content:'';inset:0;pointer-events:none;
    background:linear-gradient(108deg,var(--lf-color-bg),transparent 30%,transparent 85%,var(--lf-color-bg));
  }
  .club-access-action:hover { box-shadow: inset 0 0 0 2px currentColor; }
  .club-access-action.secondary { margin-top:0; border:1px solid var(--lf-color-border); background:transparent; color:var(--lf-color-text); }
  .club-access-panel .academy-link { margin-top:8px; border-top:1px solid var(--lf-color-border); font-size:.9375rem; }
  .academy-link a { display:inline-flex; align-items:center; gap:8px; min-height:44px; color:var(--lf-color-link); }
  .club-access-guest { display:inline-flex;align-items:center;gap:12px;min-height:44px;color:var(--lf-color-link);font-weight:700; }
  .access-help summary,.access-help a,.access-links {display:flex;align-items:center;gap:12px}
  .access-help {border-block:1px solid var(--lf-color-border)}
  .access-help summary {justify-content:space-between;cursor:pointer;min-height:44px;font-weight:700;list-style:none}
  .access-help summary::-webkit-details-marker {display:none}
  .access-help[open] summary :global(svg) {transform:rotate(180deg)}
  .access-help a,.access-links a {min-height:44px;color:var(--lf-color-accent);font-size:15px}
  .access-links {flex-wrap:wrap;column-gap:22px;row-gap:0;margin-top:5px}
  .access-links a {display:inline-flex;align-items:center;color:var(--lf-color-muted)}
  .access-links a:hover,.access-help summary:hover {color:var(--lf-color-accent)}
  @media (max-width: 720px) {
    .club-access { grid-template-columns: minmax(0, 1fr); }
    .club-access-photo { min-height:clamp(8rem,36vw,13rem); }
    .club-access .club-access-panel {padding:16px}
    .club-access-crest {width:52px;height:52px}
    .club-access-panel h1 {margin-block:8px}
  }
</style>
