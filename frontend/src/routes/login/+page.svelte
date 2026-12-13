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
  <div class="club-access">
    <section class="club-access-panel" aria-labelledby="app-access-heading">
      <div class="access-brand">
        <PublicImage src={data.branding?.logo_url || '/mobile/club-logo.png'} alt="" eager />
        <span>ΛΕΥΤΕΡΙΑ FC</span>
      </div>
      <h1 id="app-access-heading">Η εφαρμογή της Λευτεριάς</h1>
      <p>Δες το πρόγραμμά σου, τις ενημερώσεις της ομάδας και τις υπηρεσίες που είναι διαθέσιμες στον ρόλο σου.</p>
      <div class="access-actions">
        <a class="club-access-action" href="/app/login">
          <PublicIcon name="phone" size={20}/>
          <span>Σύνδεση με κινητό<small>Με κωδικό SMS</small></span>
          <PublicIcon name="arrow" size={20}/>
        </a>
        <a class="club-access-guest" href="/app">
          <PublicIcon name="users" size={20}/>
          <span>Συνέχεια ως επισκέπτης<small>Δημόσια νέα και αγώνες</small></span>
          <PublicIcon name="arrow" size={20}/>
        </a>
      </div>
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
    <div class="club-access-photo" class:club-access-identity={!showPhoto} aria-hidden="true">
      {#if showPhoto && welcomeImage}
        <img src={welcomeImage} alt="" onerror={event => failedImage = event.currentTarget.getAttribute('src')} />
      {:else}
        <PublicImage src={data.branding?.logo_url} alt="" eager />
      {/if}
    </div>
  </div>
</PublicShell>

<style>
  .club-access {
    display: grid;
    grid-template-columns:minmax(0, 1fr) minmax(0, 1.08fr);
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
    padding:clamp(24px,4vw,60px);
    border-block-start:3px solid var(--lf-color-accent);
  }
  .access-brand,.access-help summary,.access-help a,.access-links,.access-actions a {display:flex;align-items:center;gap:12px}
  .access-brand {color:var(--lf-color-accent);font:800 17px/1.1 var(--club-display);letter-spacing:.04em}
  .access-brand :global(img) {width:50px;height:50px;object-fit:contain}
  h1 {margin:14px 0;font:800 clamp(38px,4.4vw,70px)/.98 var(--lf-h1-family,var(--club-display));text-wrap:balance;overflow-wrap:anywhere}
  .club-access-panel p {max-width:45ch;margin:0;color:var(--lf-color-muted);font-size:17px;line-height:1.55}
  .access-actions {display:grid;gap:10px;margin:26px 0 16px}
  .access-actions a {padding:14px 16px;min-height:64px;color:inherit;text-decoration:none;font-size:18px;font-weight:750;line-height:1.22;border:1px solid var(--lf-color-border);border-radius:var(--lf-layout-button-radius,0)}
  .access-actions a:hover,.access-actions a:focus-visible {border-color:var(--lf-color-accent);box-shadow:inset 0 0 0 1px currentColor}
  .access-actions .club-access-action {background:var(--lf-color-accent);border-color:var(--lf-color-accent);color:var(--lf-color-on-accent)}
  .access-actions span {flex:1}
  .access-actions :global(svg) {flex-shrink:0}
  .access-actions small {display:block;font-size:14px;font-weight:500;line-height:1.3;margin-top:3px}
  .club-access-guest small {color:var(--lf-color-muted)}
  .club-access-guest :global(svg) {color:var(--lf-color-accent)}
  .access-help {border-block:1px solid var(--lf-color-border)}
  .access-help summary {justify-content:space-between;cursor:pointer;min-height:50px;font-weight:700;list-style:none}
  .access-help summary::-webkit-details-marker {display:none}
  .access-help[open] summary :global(svg) {transform:rotate(180deg)}
  .access-help a,.access-links a {min-height:44px;color:var(--lf-color-accent);font-size:15px}
  .access-links {flex-wrap:wrap;column-gap:22px;row-gap:0;margin-top:5px}
  .access-links a {display:inline-flex;align-items:center;color:var(--lf-color-muted)}
  .access-links a:hover,.access-help summary:hover {color:var(--lf-color-accent)}
  .club-access-panel :is(a,summary):focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  @media(max-width:720px) {
    .club-access {grid-template-columns:minmax(0,1fr)}
    .club-access-panel {padding:18px clamp(16px,5vw,36px) 20px}
    .club-access-identity {display:none}
    .club-access-photo {min-height:clamp(10rem,49vw,15rem)}
    .access-actions {margin-top:20px}
    .access-actions a {padding:12px;gap:10px;font-size:17px}
  }
</style>
