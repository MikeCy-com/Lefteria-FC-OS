<script lang="ts">
  import AcademyCover from './AcademyCover.svelte';
  import Icon from './PublicIcon.svelte';
  import PublicShell from './PublicShell.svelte';
  import type { PublicPageData, PublicOrganization } from './types';

  let { data, eyebrow, title, description, status, primaryHref, primaryLabel,
    secondaryHref = '/contact', secondaryLabel = 'ΕΠΙΚΟΙΝΩΝΙΑ', organization = 'lefteria_fc', partnerReferral = null }: {
      data: PublicPageData;
      eyebrow: string;
      title: string;
      description: string;
      status: string;
      primaryHref: string;
      primaryLabel: string;
      secondaryHref?: string;
      secondaryLabel?: string;
      organization?: PublicOrganization;
      partnerReferral?: string | null;
    } = $props();
</script>

<PublicShell site={data.site} branding={data.branding} {organization} navigationGroups={data.navigationGroups}>
  <div class="source-journey" data-testid="public-journey-page">
    <section aria-labelledby="journey-title" class="journey-content">
      <header class="journey-heading">
        {#if organization === 'lefteria_fc_academy'}
          <AcademyCover groups={data.site?.academy_groups ?? data.navigationGroups}/>
          <a class="journey-eyebrow" href="/academy"><Icon name="back" size={17}/>{eyebrow}</a>
        {:else}
          <p class="journey-eyebrow">{eyebrow}</p>
        {/if}
        <h1 id="journey-title">{title}</h1>
        <p class="journey-description">{description}</p>
        {#if partnerReferral}
          <p class="journey-referral" data-testid="partner-referral-badge">
            Παραπομπή μέσω συνεργάτη <strong>{partnerReferral}</strong>
          </p>
        {/if}
      </header>
      <div class="journey-details">
        {#if organization === 'lefteria_fc_academy'}
          <h2 class="journey-next"><Icon name="academy" size={22}/>Δοκιμαστική προπόνηση</h2>
        {/if}
        <div class="journey-notice" role="status" data-testid="journey-capability-status"><p>{status}</p></div>
        <div class="journey-actions">
          <a class="journey-primary" href={primaryHref} data-testid="journey-primary"><Icon name="users" size={18}/>{primaryLabel}<Icon name="arrow" size={17}/></a>
          <a class="journey-secondary" href={secondaryHref} data-testid="journey-secondary"><Icon name="mail" size={18}/>{secondaryLabel}<Icon name="arrow" size={17}/></a>
          {#if organization === 'lefteria_fc_academy'}
            <a class="journey-team" href="/trials">Δοκιμαστικά πρώτης ομάδας <Icon name="arrow" size={17}/></a>
          {/if}
        </div>
      </div>
    </section>
  </div>
</PublicShell>

<style>
  :global(.public-site[data-experience="club"]) .source-journey .journey-content {
    display:grid;
    grid-template-columns:minmax(0,1.4fr) minmax(295px,1fr);
    align-items:center;
    gap:0;
    max-width:var(--club-page-width,86rem);
    padding:0;border-top:0;
    text-align:start;
  }
  .source-journey .journey-content {margin-inline:auto}
  .source-journey .journey-heading {
    min-width:0;padding:clamp(22px,3vw,44px);
    position:relative;isolation:isolate;background:var(--lf-color-surface);
    --cover-shade:linear-gradient(0deg,color-mix(in srgb,var(--lf-color-bg) 96%,transparent) 4%,
      color-mix(in srgb,var(--lf-color-bg) 80%,transparent) 48%,color-mix(in srgb,var(--lf-color-bg) 36%,transparent));
    border-bottom:3px solid var(--lf-color-accent);
    display:flex;flex-direction:column;justify-content:end;
    min-height:clamp(350px,34vw,520px);
    color:var(--lf-color-text);
  }
  .journey-heading a {display:inline-flex;align-items:center;gap:8px;align-self:start;min-height:44px;text-decoration:none}
  .journey-heading a:hover {text-decoration:underline;text-underline-offset:5px}
  .journey-heading .journey-description {color:var(--lf-color-text);max-width:45ch;line-height:1.55}
  .journey-referral {max-width:100%;overflow-wrap:anywhere}
  .journey-heading a:focus-visible {outline:2px solid var(--public-gold);outline-offset:3px}
  :global(.public-site[data-experience="club"]) .source-journey .journey-content h1 {
    font:800 clamp(38px,6vw,72px)/1 var(--club-display,'Fira Sans Extra Condensed',sans-serif);text-wrap:balance;
  }
  :global(.public-site[data-experience="club"]) .source-journey .journey-notice {
    margin:0;padding:0 0 16px;border:0;border-bottom:1px solid var(--lf-color-border);background:none;
  }
  .journey-next {display:flex;gap:10px;align-items:center;margin:0 0 14px;font:700 24px/1.1 var(--club-display);color:var(--lf-color-accent)}
  .journey-team {color:var(--lf-color-muted);font-weight:600;text-underline-offset:4px}
  .journey-actions a:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  .journey-details { padding:clamp(14px,2.4vw,25px);background:var(--lf-color-surface);border-block-start:1px solid var(--lf-color-border); }
  .journey-actions { display:grid;justify-content:stretch;gap:8px;margin-block-start:16px; }
  .journey-actions a { display:flex;justify-content:space-between;gap:8px;align-items:center;min-height:48px;line-height:1.25;overflow-wrap:anywhere }
  .journey-actions a :global(svg) {flex:none}
  .journey-details {min-width:0;align-self:stretch;display:grid;align-content:center}
  .journey-notice p {color:var(--lf-color-text);font-size:17px}
  .journey-actions .journey-team {padding-inline:0;margin-top:8px}
  @media(max-width:840px) {
    :global(.public-site[data-experience="club"]) .source-journey {padding:16px var(--lf-layout-page-side-padding,14px);min-height:auto}
    .source-journey .journey-heading {min-height:clamp(250px,54vw,360px);padding:16px}
    .journey-actions {margin-top:10px}
    .journey-next {margin-bottom:8px}
    .journey-actions .journey-team {margin-top:0}
    :global(.public-site[data-experience="club"]) .source-journey .journey-content { grid-template-columns:minmax(0,1fr); }
  }
</style>

