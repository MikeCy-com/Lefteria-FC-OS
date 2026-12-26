<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import type { PublicPageData } from '../../lib/public/types';
  import type { components } from '../../lib/api/schema';
  type FirstTeamTrialSettings = components['schemas']['FirstTeamTrialsSettings'];
  let { data }: { data: PublicPageData & { trialSettings: FirstTeamTrialSettings } } = $props();
</script>

<svelte:head>
  <title>ΔΟΚΙΜΑΣΤΙΚΑ ΠΡΩΤΗΣ ΟΜΑΔΑΣ | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content="Πληροφορίες για τις αιτήσεις δοκιμαστικών της πρώτης ομάδας Λευτεριά FC. Δείτε την τρέχουσα ενημέρωση και τα στοιχεία επικοινωνίας του συλλόγου." />
</svelte:head>

<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc" navigationGroups={data.navigationGroups}>
<div class="trials-page" data-testid="trials-page">
  <div class="trials-shell">
    <a class="back-link" href="/team" data-testid="trials-back-link">
      <span aria-hidden="true">←</span> Πίσω στην πρώτη ομάδα
    </a>

    <header class="trials-header">
      <p class="team-badge">Πρώτη ομάδα</p>
      <h1 data-testid="trials-headline">{data.trialSettings.headline.toLocaleUpperCase("el-CY") || "Δοκιμαστικά πρώτης ομάδας"}</h1>
      <p class="subtitle">{data.trialSettings.subtitle || "Επίσημες πληροφορίες για τα δοκιμαστικά της πρώτης ομάδας."}</p>
    </header>

    <section class="closed-card" aria-labelledby="trials-closed-heading" data-testid="trials-closed">
      <h2 id="trials-closed-heading">ΟΙ ΑΙΤΗΣΕΙΣ ΔΕΝ ΕΙΝΑΙ ΑΚΟΜΗ ΑΝΟΙΧΤΕΣ</h2>
      <p class="source-closed">{data.trialSettings.closed_message || "Οι εγγραφές για δοκιμαστικά είναι προσωρινά κλειστές. Παρακαλούμε δοκιμάστε ξανά σύντομα."}</p>
      <div class="actions" aria-label="Επίσημες πληροφορίες">
        <a class="action-primary" href="/team">ΓΝΩΡΙΣΕ ΤΗΝ ΠΡΩΤΗ ΟΜΑΔΑ <span aria-hidden="true">↗</span></a>
        <a class="action-secondary" href="/contact">ΕΠΙΚΟΙΝΩΝΙΑ <span aria-hidden="true">→</span></a>
      </div>
      <a class="academy-trials" href="/join">Δοκιμαστικά Ακαδημίας <span aria-hidden="true">→</span></a>
    </section>
  </div>
</div>
</PublicShell>

<style>
  :global(.public-site[data-experience="club"]) .trials-shell {
    display:grid;grid-template-columns:minmax(0,1.2fr) minmax(0,1fr);align-items:start;gap:18px clamp(20px,5vw,70px);
    max-width:var(--club-page-width,86rem);margin-inline:auto;
  }
  .back-link { grid-column:1/-1; }
  .trials-header { border-top:3px solid var(--lf-color-accent);padding-top:16px;text-align:start; }
  :global(.public-site[data-experience="club"]) .trials-header h1 {font:800 clamp(38px,6vw,70px)/1 var(--club-display,'Fira Sans Extra Condensed',sans-serif);text-wrap:balance}
  :global(.public-site[data-experience="club"]) .trials-header .team-badge {
    display:inline-block;padding:0;border:0;background:none;color:var(--lf-color-accent);font-weight:700;
  }
  :global(.public-site[data-experience="club"]) .closed-card {
    margin:0;text-align:start;border:0;border-block-start:1px solid var(--lf-color-border);background:var(--lf-color-surface);
    border-radius:var(--lf-layout-card-radius,0);
  }
  .closed-card .actions {justify-content:start}
  .closed-card .academy-trials {display:flex;align-items:center;gap:12px;min-height:44px;margin-top:12px;color:var(--lf-color-muted);text-underline-offset:4px}
  .closed-card .academy-trials:is(:hover,:focus-visible) {color:var(--lf-color-accent)}
  @media(max-width:720px) {
    :global(.public-site[data-experience="club"]) .trials-page { padding-inline:var(--lf-layout-page-side-padding,16px); }
    :global(.public-site[data-experience="club"]) .trials-shell { grid-template-columns:minmax(0,1fr);gap:10px; }
    .trials-shell .back-link {margin:0;min-height:44px}
    .trials-shell .closed-card {padding:16px}
    .trials-shell .closed-card .actions {gap:8px;margin-top:12px}
    .closed-card .academy-trials {margin-top:8px}
  }
</style>

