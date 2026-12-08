<script lang="ts">
  import PublicImage from './PublicImage.svelte';
  import { catalogHref, withCatalogSlugs } from './PublicCatalog';
  import type { PublicOrganization } from './types';

  type SponsorMark = {
    id: string;
    public_slug?: string | null;
    public_slug_aliases?: readonly string[] | null;
    transitional_slug?: string;
    organization_id: string;
    name: string;
    logo_url?: string | null;
    display_order?: number | string | null;
  };

  let { sponsors = [], organization }: {
    sponsors?: SponsorMark[];
    organization: PublicOrganization;
  } = $props();

  // Never reuse a Club sponsor just because it shares a name or logo with
  // an Academy sponsor. The server-projected organization is authoritative.
  const matching = $derived(withCatalogSlugs('sponsors',sponsors,organization)
    .sort((a,b) => Number(a.display_order)-Number(b.display_order)||a.name.localeCompare(b.name)));
  const owner = $derived(organization === 'lefteria_fc_academy' ? 'ΑΚΑΔΗΜΙΑΣ' : 'ΠΡΩΤΗΣ ΟΜΑΔΑΣ');
  const directory = $derived(organization === 'lefteria_fc_academy' ? '/sponsors/academy' : '/sponsors/first-team');
</script>

{#if matching.length}
  <section class="organization-sponsor-strip" aria-label={`Χορηγοί ${owner}`}
    data-testid="organization-sponsor-strip" data-organization={organization}>
    <div class="organization-sponsor-heading">
      <div>
        <p class="public-eyebrow" data-section-eyebrow>ΟΙ ΥΠΟΣΤΗΡΙΚΤΕΣ ΜΑΣ</p>
        <h2 data-section-title>ΧΟΡΗΓΟΙ <span class="title-accent">{owner}</span></h2>
      </div>
      <a href={directory} data-testid="organization-sponsor-directory">ΟΛΟΙ ΟΙ ΧΟΡΗΓΟΙ <span aria-hidden="true">→</span></a>
    </div>
    <div class="organization-sponsor-grid">
      {#each matching as sponsor (`${sponsor.organization_id}:${sponsor.id}`)}
        <a class="organization-sponsor" href={catalogHref('sponsors',sponsor,sponsor.name) + '&list_scope=' + (organization === 'lefteria_fc_academy' ? 'academy' : 'first_team')} aria-label={`Χορηγοί ${owner}: ${sponsor.name}`}
          data-testid="organization-sponsor-logo">
          {#if sponsor.logo_url}
            <PublicImage src={sponsor.logo_url} alt={sponsor.name}/>
          {:else}
            <strong>{sponsor.name}</strong>
          {/if}
        </a>
      {/each}
    </div>
  </section>
{/if}

<style>
  .organization-sponsor-strip {padding:24px clamp(16px,3vw,44px) 32px;background:var(--lf-color-bg,#080808);border-top:2px solid var(--lf-color-accent,#f6bb38);}
  .organization-sponsor-heading {display:flex;align-items:end;justify-content:space-between;flex-wrap:wrap;gap:16px;margin-bottom:20px;}
  .organization-sponsor-heading h2 {font-family:var(--lf-h2-family,'Fira Sans Extra Condensed',sans-serif);font-size:clamp(26px,3vw,42px);line-height:1;margin:0;}
  .organization-sponsor-heading>a {color:var(--lf-color-accent,#ffbf32);font-size:13px;font-weight:700;display:inline-flex;align-items:center;gap:12px;min-height:44px;}
  .organization-sponsor-grid {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(150px,100%),1fr));gap:12px;}
  .organization-sponsor {min-width:0;min-height:105px;display:grid;place-items:center;padding:13px;border:1px solid var(--lf-color-border,#373737);border-radius:var(--club-card-radius,3px);background:var(--lf-color-surface,#141414);}
  .organization-sponsor:hover,.organization-sponsor:focus-visible {border-color:var(--lf-color-accent,#ffbf32);box-shadow:inset 0 -2px var(--lf-color-accent,#ffbf32);}
  .organization-sponsor :global(img) {max-width:100%;max-height:75px;width:auto;height:auto;object-fit:contain;}
  .organization-sponsor strong {color:var(--lf-color-text,#eeeeee);font-weight:800;font-size:16px;text-align:center;overflow-wrap:anywhere;}
  @media(max-width:600px) {
    .organization-sponsor-strip {padding:20px 16px 30px;}
    .organization-sponsor-grid {grid-template-columns:repeat(2,minmax(0,1fr));}
  }
</style>
