<script lang="ts">
  import CatalogFinder from './CatalogFinder.svelte';
  import type { CatalogData } from '../server/public-catalog';
  import { catalogListHref, catalogScopeLabel, partnerIntroduction, partnerTypeLabel, type CatalogScope } from './PublicCatalog';
  import PublicSectionHeading from "./PublicSectionHeading.svelte";
  import PublicIcon from './PublicIcon.svelte';
  import PublicImage from './PublicImage.svelte';

  let { data }: { data: CatalogData } = $props();

  const scopes: {scope: CatalogScope; label: string}[] = [
    {scope:null,label:'Όλοι'}, {scope:'first_team',label:'Πρώτη ομάδα'}, {scope:'academy',label:'Ακαδημία'}
  ];
  const heading = $derived(partnerIntroduction(data.scope));
  const contact = $derived('/contact?topic=partnership'+(data.scope ? '&team='+data.scope : ''));
</script>

<section class="partners-directory" data-testid="public-partners-catalog" data-kind="partners">
  <header class="partners-intro">
    <span class="partner-badge">{heading.badge}</span>
    <h1>{heading.lead} <em>{heading.accent}</em></h1>
    <p>{heading.description}</p>
  </header>
  <div class="partners-index">
    <div class="index-heading">
      <PublicSectionHeading eyebrow={data.scope === 'academy' ? 'Ακαδημία' : data.scope === 'first_team' ? 'Πρώτη ομάδα' : 'Ομάδα και Ακαδημία'}>
        ΟΙ <em>ΣΥΝΕΡΓΑΤΕΣ</em> ΜΑΣ
      </PublicSectionHeading>
      <nav aria-label="Ενότητα συνεργατών">
        {#each scopes as option}
          <a href={catalogListHref('partners',option.scope)} aria-current={data.scope===option.scope ? 'page' : undefined}>{option.label}</a>
        {/each}
      </nav>
    </div>
    {#key [data.kind, data.scope, data.when, data.eventType].join('/')}
      <CatalogFinder {data}>
        {#snippet children(cards)}
          {#if data.cards.length}
            <div class="partners-grid">
              {#each cards as card (`${card.organization}:${card.id}`)}
                <a class="catalog-card partner-card" href={card.href}>
                  {#if card.image}<div class="partner-photo"><PublicImage src={card.image} alt="" /></div>{/if}
                  <div class="partner-copy">
                    <div class="partner-card-badges">
                      <span class="partner-badge">{partnerTypeLabel(card.label)}</span>
                      <span class="partner-badge partner-scope">{card.scopeLabel || catalogScopeLabel(card.organization)}</span>
                    </div>
                    <h3>{card.title}</h3>
                    {#if card.summary}<p>{card.summary}</p>{/if}
                    {#if card.executiveName}<p class="executive">{#if card.executiveRole}{card.executiveRole} · {/if}{card.executiveName}</p>{/if}
                    <span class="partner-cta">Μάθε περισσότερα <PublicIcon name="arrow" size={15}/></span>
                  </div>
                </a>
              {/each}
            </div>
          {:else}
            <p class="catalog-empty">Δεν έχουν δημοσιευτεί συνεργάτες για αυτή την ενότητα.</p>
          {/if}
        {/snippet}
      </CatalogFinder>
    {/key}
    <aside class="join-partners">
      <p data-section-eyebrow>Νέες συνεργασίες</p>
      <h2 data-section-title>ΓΙΝΕ <em>ΣΥΝΕΡΓΑΤΗΣ</em></h2>
      <p>Θέλεις να γίνεις συνεργάτης της Λευτεριάς FC; Επικοινώνησε με την ομάδα μας.</p>
      <a class="public-button" href={contact}>Επικοινωνία <PublicIcon name="arrow" size={17}/></a>
    </aside>
  </div>
</section>

<style>
  .partners-directory { width:100%;margin-inline:auto;padding-inline:var(--club-page-padding);color:var(--lf-color-text);background:var(--lf-color-bg); }
  .partners-intro,.partners-index { max-width:var(--club-page-width);margin-inline:auto; }
  .partners-intro { padding-block:clamp(24px,3vw,44px);border-bottom:1px solid var(--lf-color-border); }
  .partners-directory :is(h1,h2,h3),.partner-cta,.partner-badge { font-family:var(--club-display);text-transform:uppercase; }
  .partners-directory :is(h1,h2,h3,p) { margin:0; }
  .partners-intro h1 { margin-top:14px;font-size:clamp(36px,3.8vw,56px);font-weight:800;line-height:1.04; }
  .partners-directory em { color:var(--lf-color-accent);font-style:normal; }
  .partners-intro p { margin-top:24px;max-width:66ch;font-size:clamp(16px,1.3vw,19px);line-height:1.65;color:var(--lf-color-muted); }
  .partner-badge { display:inline-block;align-self:start;padding:5px 10px;border:1px solid var(--lf-color-border);
    color:var(--lf-color-accent);background:var(--lf-color-surface);font-size:12px;font-weight:650;line-height:1.1; }
  .partners-index { padding-block:clamp(20px,3vw,44px); }
  .index-heading { display:flex;align-items:end;justify-content:space-between;gap:14px;flex-wrap:wrap;margin-bottom:16px; }
  .join-partners h2 { font-size:clamp(23px,2.1vw,32px);line-height:1.1; }
  .index-heading nav { display:flex;flex-wrap:wrap;gap:4px; }
  .index-heading nav a { display:inline-flex;align-items:center;justify-content:center;min-height:44px;padding-inline:12px;background:var(--lf-color-surface);color:var(--lf-color-text);text-decoration:none;font-weight:650; }
  .index-heading nav a[aria-current="page"] { color:var(--lf-color-on-accent);background:var(--lf-color-accent) }
  .index-heading nav a:is(:hover,:focus-visible) {outline:2px solid var(--lf-color-accent);outline-offset:1px}
  .partners-grid { display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:var(--club-card-gap); }
  .partners-grid .partner-card { display:flex;min-width:0;flex-direction:column;border:1px solid var(--lf-color-border);overflow:hidden;
    background:var(--lf-color-surface);color:inherit;text-decoration:none;transition:border-color 180ms ease; }
  .partners-grid .partner-card:is(:hover,:focus-visible) { border-color:var(--lf-color-accent); }
  .partner-photo { display:grid;place-items:center;aspect-ratio:2.3;overflow:hidden;color:var(--lf-color-muted); }
  .partner-photo :global(img) { width:100%;height:100%;object-fit:cover;transition:transform 240ms ease; }
  .partner-photo:has(:global(img[data-fallback="true"])) {display:none;}
  .partners-grid .partner-card:not(:has(.partner-photo)),.partners-grid .partner-card:has(:global(img[data-fallback="true"])) {
    border-block-start:3px solid var(--lf-color-accent);
  }
  .partner-copy {min-width:0;overflow-wrap:anywhere}
  @media(prefers-reduced-motion:no-preference) and (hover:hover) {
    .partner-card:is(:hover,:focus-visible) .partner-photo :global(img) {transform:scale(1.025);}
  }
  .partner-copy { display:grid;align-content:start;justify-items:start;gap:12px;padding:clamp(16px,1.6vw,24px); }
  .partner-card-badges { display:flex;flex-wrap:wrap;gap:6px; }
  .partner-scope { color:var(--lf-color-muted); }
  .partner-copy h3 { font-size:clamp(21px,1.8vw,27px);line-height:1.08;overflow-wrap:anywhere; }
  .partner-copy p,.join-partners p { color:var(--lf-color-muted);line-height:1.55; }
  .partner-copy .executive { width:100%;border-top:1px solid var(--lf-color-border);padding-top:12px;font-size:.85rem; }
  .partner-cta { display:inline-flex;align-items:center;gap:5px;color:var(--lf-color-accent);font-weight:750; }
  .join-partners { margin-top:clamp(36px,4.2vw,64px);padding:clamp(22px,3.7vw,52px);background:var(--lf-color-surface);border:1px solid var(--lf-color-border);border-inline-start:3px solid var(--lf-color-accent); }
  .join-partners p { margin:14px 0 22px; }
  @media(max-width:1023px){ .partners-grid{ grid-template-columns:repeat(2,minmax(0,1fr)); } }
  @media(max-width:639px){ .partners-grid{ grid-template-columns:minmax(0,1fr); }.index-heading{align-items:start;}.index-heading nav{width:100%;} }
  @media(prefers-reduced-motion:reduce){ .partners-grid .partner-card,.partner-photo :global(img){transition:none;}.partner-card:is(:hover,:focus-visible) .partner-photo :global(img){transform:none;} }
</style>
