<script lang="ts">
  import type {PublicGroup,PublicSite} from './types';
  import type {WebsitePageContent} from './website-pages.ts';
  import Icon from './PublicIcon.svelte';
  import EditorialPhoto from './EditorialPhoto.svelte';
  import { publicImages } from './images';
  let {site,groups=[],editorial=null}:{site:PublicSite|null;groups?:PublicGroup[];editorial?:WebsitePageContent|null}=$props();
  const spotlightWords=$derived(editorial?.blocks[0]?.text.split('·').map(word=>word.trim()) ?? null);
  const sections=$derived((groups.length ? groups : (site?.academy_groups??[]))
    .filter(group => group.organization_id === 'lefteria_fc_academy'));
  const banners=$derived([...new Set(sections.map(group=>group.banner_url).filter((value):value is string=>!!value))]);
  const image=$derived(banners[1] ?? banners[0] ?? null);
</script>

<section class="home-academy-spotlight" aria-labelledby="home-academy-title"
  data-testid="home-academy-spotlight">
  <div class="home-academy-image"><EditorialPhoto src={image} fallback={publicImages.academy} /></div>
  <div class="home-academy-content">
    <p class="home-academy-eyebrow" data-section-eyebrow>Ακαδημία Λευτεριάς FC</p>
    {#if spotlightWords}
      <h2 id="home-academy-title" data-testid="home-academy-approved-title" data-section-title>
        {#each spotlightWords as word, index (index)}{#if index>0} <span>·</span> {/if}{word}{/each}
      </h2>
      <p data-testid="home-academy-approved-copy">{editorial?.blocks[1]?.text}</p>
    {:else}
      <h2 id="home-academy-title" data-section-title>ΑΝΑΠΤΥΞΗ <span>·</span> ΠΑΙΔΕΙΑ <span>·</span> ΟΝΕΙΡΑ</h2>
      <p>Κάθε παιδί έχει τη δική του διαδρομή. Γνώρισε τα τμήματα,
        τους ανθρώπους και την ποδοσφαιρική φιλοσοφία της Ακαδημίας μας.</p>
    {/if}
    {#if sections.length}
      <p class="home-academy-groups">{sections.length} {sections.length===1?'τμήμα':'τμήματα'}
        στο πρόγραμμα της Ακαδημίας</p>
    {/if}
    <div class="home-academy-actions">
      <a href="/academy/registration" class="public-button" data-testid="home-academy-registration-btn">Εγγραφή αθλητή <Icon name="external" size={18}/></a>
      <a href="/academy" class="public-button public-button-outline home-academy-link" data-testid="home-academy-link">Περισσότερα για την Ακαδημία <Icon name="arrow" size={18}/></a>
    </div>
  </div>
</section>

<style>
  .home-academy-spotlight {
    display:grid;
    grid-template-columns:minmax(0,1fr) minmax(0,1fr);
    min-height:340px;
    border:1px solid var(--lf-color-border);
    background:var(--lf-color-surface);
    color:var(--lf-color-text);
  }
  .home-academy-image {
    position:relative;
    min-height:210px;
    background:var(--lf-color-bg);
  }
  .home-academy-image :global(img) {
    position:absolute;inset:0;
    width:100%;height:100%;
    object-fit:cover;
  }
  .home-academy-content {
    padding:clamp(20px,4vw,48px);
    align-self:center;
    min-width:0;
  }
  .home-academy-eyebrow {
    color:var(--lf-color-link);
    font-weight:700;
    margin:0 0 8px;
  }
  h2 {
    font:800 clamp(28px,4vw,52px)/1.03 var(--club-display);
    margin:0 0 12px;
    color:var(--lf-color-text);
    overflow-wrap:anywhere;
  }
  h2 span { color:var(--lf-color-accent); }
  .home-academy-content>p:not(.home-academy-eyebrow) {
    font-size:15px;max-width:56ch;line-height:1.55;
    margin:0;color:var(--lf-color-muted);
  }
  .home-academy-content>.home-academy-groups {margin-top:8px;}
  .home-academy-actions {
    display:flex;flex-wrap:wrap;gap:10px;
    margin-top:18px;
  }
  @media(max-width:767px){
    .home-academy-spotlight {grid-template-columns:minmax(0,1fr);}
  }
</style>
