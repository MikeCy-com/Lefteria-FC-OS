<script lang="ts">
  import type { Snippet } from 'svelte';
  import type { CatalogData } from '../server/public-catalog';
  import { catalogScopeLabel } from './PublicCatalog';
  import PublicIcon from './PublicIcon.svelte';
  import PublicImage from './PublicImage.svelte';

  let { data, editorial }: { data: CatalogData; editorial?: Snippet } = $props();
  const tiers = [
    {key:'mega', title:'Mega Sponsor'}, {key:'gold', title:'Gold Sponsor'},
    {key:'silver', title:'Silver Sponsor'}, {key:'supporter', title:'Supporter'}
  ];
  const groups = $derived.by(() => {
    const groups = tiers.map(tier => ({ ...tier, sponsors:data.cards.filter(card => card.label.toLowerCase() === tier.key) }));
    const other = data.cards.filter(card => !tiers.some(tier => tier.key === card.label.toLowerCase()));
    return [...groups, {key:'other',title:'Χορηγοί',sponsors:other}].filter(group => group.sponsors.length);
  });
  const scopeTitle = $derived(data.scope === 'academy' ? 'Ακαδημίας' : data.scope === 'first_team' ? 'Ομάδας' : 'του συλλόγου');
  const contact = $derived('/contact?topic=partnership'+(data.scope ? '&team='+data.scope : ''));
</script>

<section class="sponsors-directory" data-testid="public-sponsors-catalog" data-kind="sponsors">
  <header>
    <span class="sponsor-badge" data-testid={data.fixedScope ? 'catalog-locked-organization' : undefined}>Λευτεριά FC</span>
    <h1>Χορηγοί <em>{scopeTitle}</em></h1>
    <p>{data.scope === 'academy' ? 'Οι χορηγοί που στηρίζουν την Ακαδημία Λευτεριά FC και επενδύουν στο μέλλον του κυπριακού ποδοσφαίρου.'
      : data.scope === 'first_team' ? 'Οι χορηγοί που στηρίζουν την ομάδα της Λευτεριάς FC και συμβάλλουν στην ανάπτυξη του συλλόγου.'
      : 'Οι επίσημοι χορηγοί της ομάδας και της Ακαδημίας Λευτεριά FC.'}</p>
    {#if !data.fixedScope}<nav aria-label="Ενότητα χορηγών">
      <a href="/sponsors" aria-current={!data.scope ? 'page' : undefined}>Όλοι</a>
      <a href="/sponsors/first-team" aria-current={data.scope==='first_team' ? 'page' : undefined}>Ομάδα</a>
      <a href="/sponsors/academy" aria-current={data.scope==='academy' ? 'page' : undefined}>Ακαδημία</a>
    </nav>{/if}
  </header>
  {@render editorial?.()}
  {#each groups as group (group.key)}
    <section class="sponsor-tier" data-level={group.key}>
      <p data-section-eyebrow>{data.scope === 'academy' ? 'Ακαδημία' : data.scope === 'first_team' ? 'Πρώτη ομάδα' : 'Ομάδα και Ακαδημία'}</p>
      <h2 data-section-title><PublicIcon name={group.key==='mega' ? 'trophy' : group.key==='supporter' ? 'heart' : 'shield'} size={20}/>{group.title}</h2>
      <div class="sponsor-grid">
        {#each group.sponsors as card (`${card.organization}:${card.id}`)}
          <a class="catalog-card sponsor-card" href={card.href}>
            {#if card.image}<div class="sponsor-logo"><PublicImage src={card.image} alt="" /></div>{/if}
            <div class="sponsor-copy">
              {#if !data.scope}<small>{card.scopeLabel || catalogScopeLabel(card.organization)}</small>{/if}
              {#if group.key==='other' && card.label}<small>{card.label}</small>{/if}
              <h3>{card.title}</h3>
              {#if card.summary}<p>{card.summary}</p>{/if}
              {#if card.sponsorWebsite}<p class="sponsor-site">{card.sponsorWebsite}</p>{/if}
              <span>Περισσότερα <PublicIcon name="chevron" size={14}/></span>
            </div>
          </a>
        {/each}
      </div>
    </section>
  {:else}
    <p class="sponsors-empty">Δεν έχουν δημοσιευτεί χορηγοί για αυτή την ενότητα.</p>
  {/each}
  <aside class="join-sponsors"><div>
    <p data-section-eyebrow>Νέες χορηγίες</p>
    <h2 data-section-title>Θέλεις να γίνεις <em>χορηγός;</em></h2>
    <p>Επικοινώνησε μαζί μας για να στηρίξεις {data.scope === 'academy' ? 'την Ακαδημία' : 'τη Λευτεριά FC'}.</p>
  </div><a class="public-button" href={contact}>Επικοινωνία <PublicIcon name="arrow" size={16}/></a></aside>
</section>

<style>
  .sponsors-directory{width:100%;margin-inline:auto;padding-inline:clamp(16px,1.67vw,24px);color:var(--lf-color-text)}
  .sponsors-directory>header,.sponsor-tier,.join-sponsors,.sponsors-empty{max-width:80rem;margin-inline:auto}
  header{padding-block:clamp(36px,4vw,60px) clamp(36px,4.2vw,64px);border-bottom:1px solid var(--lf-color-border)}
  .sponsors-directory :is(h1,h2,h3,p){margin:0}
  .sponsors-directory :is(h1,h2,h3){font-family:var(--club-display);text-transform:uppercase;line-height:1.08}
  .sponsor-badge{display:inline-block;padding:5px 10px;border:1px solid var(--lf-color-border);color:var(--lf-color-accent);font:700 .8rem/1 var(--club-display)}
  .sponsors-directory h1{margin-top:16px;font-size:clamp(36px,3.8vw,56px)}
  .sponsors-directory em{font-style:normal;color:var(--lf-color-accent)}
  header p,.join-sponsors p{margin-top:18px;max-width:64ch;line-height:1.55;color:var(--lf-color-muted)}
  nav{display:flex;flex-wrap:wrap;gap:16px;margin-top:12px}
  nav a{min-height:44px;display:inline-flex;align-items:center;color:inherit}nav a[aria-current]{color:var(--lf-color-accent)}
  .sponsor-tier{padding-top:clamp(32px,4.2vw,64px)}
  .sponsor-tier h2{display:flex;align-items:center;gap:10px;font-size:1.5rem;color:var(--lf-color-accent)}
  .sponsor-grid{position:relative;display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:20px;margin-top:9px;padding-top:30px}
  [data-level="gold"] .sponsor-grid{grid-template-columns:repeat(2,minmax(0,1fr))}
  [data-level="mega"] .sponsor-grid{grid-template-columns:1fr}
  .sponsor-grid .sponsor-card{display:flex;flex-direction:column;min-width:0;color:inherit;text-decoration:none;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);transition:border-color .18s ease}
  .sponsor-logo{height:128px;display:grid;place-items:center;min-width:0;border-bottom:1px solid var(--lf-color-border)}
  .sponsor-logo :global(img){width:70%;height:70%;object-fit:contain}
  [data-level="mega"] .sponsor-card{flex-direction:row;align-items:center}
  [data-level="mega"] .sponsor-logo{width:clamp(100px,20vw,192px);height:144px;flex-shrink:0;border:0;border-inline-end:1px solid var(--lf-color-border)}
  .sponsor-copy{padding:clamp(16px,2vw,24px);overflow-wrap:anywhere;min-width:0}.sponsor-copy h3{font-size:1.35rem}
  .sponsor-copy p,.sponsor-copy small{color:var(--lf-color-muted);font-size:.875rem;line-height:1.45}
  .sponsor-copy p{margin-top:8px;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}
  .sponsor-copy span{display:inline-flex;align-items:center;gap:.3rem;color:var(--lf-color-accent);margin-top:14px}
  .sponsor-grid .sponsor-card:is(:hover,:focus-visible){border-color:var(--lf-color-accent)}
  .sponsors-empty{padding-block:32px}.join-sponsors{display:flex;align-items:center;justify-content:space-between;gap:20px;margin-top:clamp(32px,4.2vw,64px);padding-block:clamp(32px,4.2vw,64px);border-top:1px solid var(--lf-color-border)}
  .join-sponsors h2{font-size:clamp(24px,2.4vw,36px)}.join-sponsors p{margin-top:8px}
  @media(max-width:700px){.sponsor-grid,[data-level="gold"] .sponsor-grid{grid-template-columns:1fr}.join-sponsors{align-items:flex-start;flex-direction:column}}
  @media(prefers-reduced-motion:reduce){.sponsor-grid .sponsor-card{transition:none}}
</style>
