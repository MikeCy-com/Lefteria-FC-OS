<script lang="ts">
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
        <p class="journey-eyebrow">{eyebrow}</p>
        <h1 id="journey-title">{title}</h1>
        <p class="journey-description">{description}</p>
        {#if partnerReferral}
          <p class="journey-referral" data-testid="partner-referral-badge">
            Παραπομπή μέσω συνεργάτη <strong>{partnerReferral}</strong>
          </p>
        {/if}
      </header>
      <div class="journey-details">
        <div class="journey-notice" role="status" data-testid="journey-capability-status"><p>{status}</p></div>
        <div class="journey-actions">
          <a class="journey-primary" href={primaryHref} data-testid="journey-primary">{primaryLabel}<span aria-hidden="true">→</span></a>
          <a class="journey-secondary" href={secondaryHref} data-testid="journey-secondary">{secondaryLabel}<span aria-hidden="true">↗</span></a>
        </div>
      </div>
    </section>
  </div>
</PublicShell>

<style>
  :global(.public-site[data-experience="club"]) .source-journey .journey-content {
    display:grid;
    grid-template-columns:minmax(0,1.3fr) minmax(0,1fr);
    align-items:start;
    gap:clamp(20px,5vw,70px);
    max-width:var(--club-page-width,86rem);
    padding:var(--club-gutter,36px) var(--club-page-padding,clamp(16px,5vw,54px));
    text-align:start;
  }
  .journey-heading { border-block-start:3px solid var(--lf-color-accent);padding-block-start:16px; }
  :global(.public-site[data-experience="club"]) .source-journey .journey-content h1 {
    font:800 clamp(38px,6vw,72px)/1 var(--club-display,'Fira Sans Extra Condensed',sans-serif);text-wrap:balance;
  }
  :global(.public-site[data-experience="club"]) .source-journey .journey-notice {
    margin:0;padding:0 0 16px;border:0;border-bottom:1px solid var(--lf-color-border);background:none;
  }
  .journey-details { padding:clamp(14px,2.4vw,25px);background:var(--lf-color-surface);border-block-start:1px solid var(--lf-color-border); }
  .journey-actions { display:grid;justify-content:stretch;gap:8px;margin-block-start:16px; }
  .journey-actions a { display:flex;justify-content:space-between;align-items:center;min-height:44px; }
  @media(max-width:720px) {
    :global(.public-site[data-experience="club"]) .source-journey .journey-content { grid-template-columns:minmax(0,1fr); }
  }
</style>

