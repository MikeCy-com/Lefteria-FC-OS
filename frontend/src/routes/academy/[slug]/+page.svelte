<script lang="ts">
  import SquadNumber from '../../../lib/public/SquadNumber.svelte';
  import Icon from '../../../lib/public/PublicIcon.svelte';
  import { positionLabel } from '../../../lib/player-position';
  import AcademySeasonSummary from '../../../lib/public/AcademySeasonSummary.svelte';
  import type { AcademySeasonRecord } from '../../../lib/public/academy-season-record';
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import PublicImage from '../../../lib/public/PublicImage.svelte';
  import EditorialPhoto from '../../../lib/public/EditorialPhoto.svelte';
  import { publicImages } from '../../../lib/public/images';
  import { organizationHref } from '../../../lib/public/content';
  import Fixtures from '../../../lib/public/Fixtures.svelte';
  import { personPublicLink, publicCanonicalHref, publicSocialImage } from '../../../lib/public/public-urls';
  import { onMount } from 'svelte';
  import { GROUP_PAGES,groupPagePath,legacyGroupSection,type GroupPage } from '../../../lib/public/group-pages';
  import type { PublicPageData, PublicGroup, PublicFixture } from '../../../lib/public/types';
  import type { SectionPlayer, PublicSections } from '../../../lib/public/sections-types';
  let { data }: { data: PublicPageData & { group: PublicGroup; groupFixtures: PublicFixture[]; groupFixturesComplete: boolean; groupPlayers: SectionPlayer[]; groupCoaches: {name:string; href:string|null}[]; groupGallery: PublicSections['gallery']; groupSectionsAvailable: boolean; groupSeasonRecord: AcademySeasonRecord | null; groupCounts: Partial<Record<GroupPage, number | null>>; section:GroupPage; canonicalPath:string } } = $props();
  const group = $derived(data.group);
  const canonical = $derived(publicCanonicalHref(data.canonicalPath));
  const pageTitle=$derived(GROUP_PAGES.find(([key])=>key===data.section)?.[1]??'ΡΟΣΤΕΡ');
  onMount(()=>{const redirectLegacy=()=>{const old=legacyGroupSection(window.location.hash);if(old&&old!==data.section)window.location.replace(groupPagePath(group,old));};redirectLegacy();window.addEventListener('hashchange',redirectLegacy);return()=>window.removeEventListener('hashchange',redirectLegacy);});
  const socialImage = $derived(publicSocialImage(group.banner_url));
</script>

<svelte:head>
  <title>{group.name} · {pageTitle} | ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content={group.description || `Πληροφορίες, προπονήσεις και αγώνες του τμήματος ${group.name} της ακαδημίας Λευτεριά FC.`} />
  <meta property="og:type" content="website" />
  <meta property="og:title" content={group.name+' · '+pageTitle+' | ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑ FC'} />
  <meta property="og:description" content={group.description || 'Επίσημο ηλικιακό τμήμα της Ακαδημίας Λευτεριά FC.'} />
  <meta property="og:url" content={canonical} />
  <meta name="twitter:card" content={socialImage ? 'summary_large_image' : 'summary'} />
  {#if socialImage}<meta property="og:image" content={socialImage} />{/if}
</svelte:head>
<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc_academy" navigationGroups={data.navigationGroups} canonicalPath={data.canonicalPath}>
  <section class="group-hero group-workspace-hero">
    <div class="group-hero-image"><EditorialPhoto src={group.banner_url} fallback={publicImages.academy} eager /></div>
    <div class="group-hero-copy">
      <nav class="group-breadcrumb" aria-label="Διαδρομή">
        <a href="/">Αρχική</a><span aria-hidden="true">/</span><a href="/academy">Ακαδημία</a><span aria-hidden="true">/</span><a href="/academy/groups">Τμήματα</a>
      </nav>
      <div class="group-identity">
        <div>
          {#if group.age_range}<p class="public-eyebrow">{group.age_range}</p>{/if}
          <h1>{group.name}</h1>
          {#if group.description}<p class="group-description">{group.description}</p>{/if}
        </div>
        <div class="group-metadata">
          {#if data.groupCoaches.length}
            <div class="group-coaches">
              <strong>Προπονητικό επιτελείο</strong>
              {#each data.groupCoaches as coach}
                {#if coach.href}<a href={coach.href}>{coach.name}</a>{:else}<span>{coach.name}</span>{/if}
              {/each}
            </div>
          {/if}
          {#if group.training_schedule}<p class="group-info-line"><Icon name="clock" size={17}/><span class="preserve-lines">{group.training_schedule}</span></p>{/if}
          {#if group.season}<p class="group-info-line"><Icon name="calendar" size={17}/>Σεζόν {group.season}</p>{/if}
          {#if data.section !== 'training'}
            <a class="group-training-link" href={groupPagePath(group,'training')}>Ώρες και τοποθεσία <Icon name="arrow" size={16}/></a>
          {/if}
        </div>
      </div>
    </div>
  </section>
  <nav class="group-tabs" aria-label="Σελίδες τμήματος" data-testid="group-page-navigation">
    {#each GROUP_PAGES as [section,label]}
      <a href={groupPagePath(group,section)} aria-current={data.section===section?'page':undefined}>
        {label}{#if data.groupCounts[section] != null} <span>({data.groupCounts[section]})</span>{/if}
      </a>
    {/each}
  </nav>
  {#if data.section==='roster'}
  <section class="academy-group-roster public-section" id="roster" aria-labelledby="roster-heading" data-testid="group-roster-section">
    <p class="public-eyebrow" data-section-eyebrow>ΑΚΑΔΗΜΙΑ · {group.name}</p>
    <h2 id="roster-heading" data-section-title>ΤΟ ΡΟΣΤΕΡ ΜΑΣ</h2>
    {#if data.groupSectionsAvailable}
      {#if data.groupPlayers.length}
        <div class="academy-roster-grid">{#each data.groupPlayers as player (player.id)}
          <a class="academy-roster-player" href={personPublicLink('player',player)} data-testid="group-public-player">
            <div class="academy-player-photo">
              {#if !player.image_url && player.number != null && player.number !== ''}
                <SquadNumber number={player.number}/>
                <span class="sr-only">Αριθμός {player.number}</span>
              {:else}
                <PublicImage src={player.image_url} alt="" />
                {#if player.number != null && player.number !== ''}<span class="photo-number">#{player.number}</span>{/if}
              {/if}
            </div>
            <div class="academy-player-text"><h3>{player.name}</h3>{#if player.position}<p>{positionLabel(player.position)}</p>{/if}</div>
          </a>{/each}</div>
      {:else}<p class="empty-group">Δεν έχουν δημοσιευτεί αθλητές για αυτό το τμήμα.</p>{/if}
    {:else}<p class="empty-group" role="status">Το δημοσιευμένο ρόστερ δεν είναι προσωρινά διαθέσιμο.</p>{/if}
  </section>
  {:else if data.section==='training'}
  <section class="group-information" id="training" aria-labelledby="training-heading">
    <div><p class="public-eyebrow" data-section-eyebrow>ΤΟ ΕΒΔΟΜΑΔΙΑΙΟ ΠΡΟΓΡΑΜΜΑ</p>
      <h2 id="training-heading" data-section-title>Προπονήσεις {group.name}</h2><p class="information-copy">Ώρες, ημέρες και χώρος προπόνησης για το τμήμα.</p></div>
    <div class="training-panel"><h3>ΠΡΟΓΡΑΜΜΑ ΠΡΟΠΟΝΗΣΕΩΝ</h3><p class="training-schedule">{group.training_schedule || 'Δεν έχει καταχωριστεί πρόγραμμα προπονήσεων.'}</p>
      {#if group.location_name || group.city}<div class="training-venue"><span>ΧΩΡΟΣ ΠΡΟΠΟΝΗΣΕΩΝ</span><strong>{[group.location_name, group.city].filter(Boolean).join(' · ')}</strong></div>{/if}
      <a href={organizationHref('/contact', data.organization)}>Επικοινωνία με την Ακαδημία <span aria-hidden="true">↗</span></a>
    </div>
  </section>
  {:else if data.section==='matches'}
  <section class="group-matches" id="matches" aria-labelledby="matches-heading"><p class="public-eyebrow" data-section-eyebrow>ΤΟ ΠΡΟΓΡΑΜΜΑ ΜΑΣ</p><h2 id="matches-heading" data-section-title>ΑΓΩΝΕΣ ΤΜΗΜΑΤΟΣ</h2>
    {#if !data.groupFixturesComplete}<p class="empty-group" role="status">Το πλήρες πρόγραμμα του τμήματος δεν είναι διαθέσιμο αυτή τη στιγμή.</p>{/if}
    {#if data.groupFixtures.length}<Fixtures fixtures={data.groupFixtures} />
    {:else if data.groupFixturesComplete}<p class="empty-group">Δεν έχουν καταχωριστεί προσεχείς αγώνες για αυτό το τμήμα.</p>{/if}
  </section>
  {:else if data.section==='results'}
  <section class="group-matches group-results" id="results" aria-labelledby="results-heading">
    <p class="public-eyebrow" data-section-eyebrow>ΟΙ ΑΓΩΝΕΣ ΤΟΥ ΤΜΗΜΑΤΟΣ</p>
    <h2 id="results-heading" data-section-title>ΑΠΟΤΕΛΕΣΜΑΤΑ</h2>
    {#if !data.groupFixturesComplete}<p class="empty-group" role="status">Ο πλήρης κατάλογος αποτελεσμάτων του τμήματος δεν είναι διαθέσιμος αυτή τη στιγμή.</p>{/if}
    {#if data.groupFixtures.length}<Fixtures fixtures={data.groupFixtures} />
    {:else if data.groupFixturesComplete}<p class="empty-group">Δεν έχουν καταχωριστεί αποτελέσματα για αυτό το τμήμα.</p>{/if}
  </section>
  {:else if data.section==='statistics'}
  <AcademySeasonSummary record={data.groupSeasonRecord} groupName={group.name} available={data.groupSectionsAvailable} />
  <section class="academy-group-statistics public-section" id="statistics" aria-labelledby="stats-heading" data-testid="group-stats-section">
    <p class="public-eyebrow" data-section-eyebrow>ΣΤΑΤΙΣΤΙΚΑ ΠΟΥ ΕΧΟΥΝ ΔΗΜΟΣΙΕΥΤΕΙ</p><h2 id="stats-heading" data-section-title>ΣΤΑΤΙΣΤΙΚΑ ΑΘΛΗΤΩΝ</h2>
    <p class="group-stats-description">Συμμετοχές, γκολ, ασίστ και λεπτά ανά αθλητή.</p>
    {#if !data.groupSectionsAvailable}<p class="empty-group" role="status">Τα δημοσιευμένα στατιστικά δεν είναι προσωρινά διαθέσιμα.</p>
    {:else if data.groupPlayers.some(player=>player.statistics)}
      <!-- svelte-ignore a11y_no_noninteractive_tabindex (Keyboard scrolling for narrow tables) -->
      <div class="group-stats-scroll" tabindex="0" role="region" aria-label="Πίνακας δημοσιευμένων ατομικών στατιστικών">
        <table><thead><tr><th scope="col">ΑΘΛΗΤΗΣ</th><th scope="col">ΣΥΜΜΕΤΟΧΕΣ</th><th scope="col">ΓΚΟΛ</th><th scope="col">ΑΣΙΣΤ</th><th scope="col">ΛΕΠΤΑ</th></tr></thead>
        <tbody>{#each data.groupPlayers as player (player.id)}<tr><th scope="row">{player.name}</th>
          <td>{player.statistics?.appearances ?? '—'}</td><td>{player.statistics?.goals ?? '—'}</td><td>{player.statistics?.assists ?? '—'}</td><td>{player.statistics?.minutes_played ?? '—'}</td></tr>{/each}</tbody></table>
      </div>
    {:else}<p class="empty-group">Δεν έχουν δημοσιευτεί ατομικά στατιστικά για αυτό το τμήμα.</p>{/if}
  </section>
  {:else if data.section==='gallery'}
  <section class="academy-group-gallery public-section" id="gallery" aria-labelledby="gallery-heading" data-testid="group-gallery-section">
    <p class="public-eyebrow" data-section-eyebrow>ΣΤΙΓΜΕΣ ΤΟΥ ΤΜΗΜΑΤΟΣ</p><h2 id="gallery-heading" data-section-title>ΦΩΤΟΓΡΑΦΙΕΣ</h2>
    {#if !data.groupSectionsAvailable}<p class="empty-group" role="status">Η δημοσιευμένη γκαλερί δεν είναι προσωρινά διαθέσιμη.</p>
    {:else if data.groupGallery.length}
      <div class="academy-gallery-grid">{#each data.groupGallery as photo (photo.id)}<figure>
        <PublicImage src={photo.image_url} alt={photo.title} />
        <figcaption>{photo.title}</figcaption>
      </figure>{/each}</div>
    {:else}<p class="empty-group">Δεν έχουν δημοσιευτεί φωτογραφίες για αυτό το τμήμα.</p>{/if}
  </section>
  {/if}
</PublicShell>


<style>
  :global(.public-site[data-experience="club"]) .group-workspace-hero {
    display:grid;align-items:center;min-height:clamp(260px,31vw,420px);padding:0;
  }
  .group-workspace-hero .group-hero-copy {width:100%;max-width:var(--lf-layout-page-max-width,1280px);min-width:0;margin-inline:auto;padding:clamp(32px,5vw,72px) var(--club-page-padding)}
  .group-breadcrumb {display:flex;flex-wrap:wrap;align-items:center;gap:10px;margin-bottom:20px;font-size:.85rem}
  .group-breadcrumb a {display:inline-flex;align-items:center;min-height:44px}
  .group-breadcrumb a,.group-metadata a {color:var(--lf-color-text)}
  .group-identity {display:grid;grid-template-columns:minmax(0,2fr) minmax(0,1fr);align-items:end;gap:24px}
  .group-metadata {display:grid;gap:10px;overflow-wrap:anywhere;border-inline-start:3px solid var(--lf-color-accent);padding:16px 20px;background:color-mix(in srgb,var(--lf-color-bg) 88%,transparent)}
  .group-info-line {display:grid;grid-template-columns:18px 1fr;gap:8px;line-height:1.5}
  .group-info-line :global(svg) {margin-top:3px;color:var(--lf-color-accent)}
  .group-metadata .group-training-link {display:flex;align-items:center;justify-content:space-between;color:var(--lf-color-accent);border-top:1px solid var(--lf-color-border);min-height:44px;font-weight:700;text-decoration:none}
  .group-metadata .group-training-link:hover {text-decoration:underline}
  .group-metadata a:focus-visible,.group-tabs a:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:-3px}
  .group-coaches {display:grid;gap:4px}
  .group-metadata p {margin:0}
  @media(max-width:650px){.group-identity{grid-template-columns:minmax(0,1fr)}}

  .group-hero-copy h1 {font:800 clamp(36px,6vw,72px)/1 var(--club-display);overflow-wrap:anywhere;margin-bottom:12px}
  .group-tabs {position:sticky;top:var(--public-header);z-index:3;display:grid;grid-template-columns:repeat(6,minmax(0,1fr));gap:0;padding:0 var(--club-page-padding);background:var(--lf-color-bg)}
  .group-tabs a {display:flex;align-items:center;justify-content:center;flex-wrap:wrap;gap:0 4px;min-height:44px;border-bottom:2px solid transparent;text-align:center;font-size:clamp(13px,1.3vw,17px)}
  .group-tabs a[aria-current="page"] {border-color:var(--lf-color-accent);color:var(--lf-color-on-accent);background:var(--lf-color-accent)}
  .group-tabs a[aria-current="page"] span {color:inherit}
  .group-tabs a[aria-current="page"]:focus-visible {outline-color:var(--lf-color-on-accent)}
  .group-tabs a {padding:8px 3px;overflow-wrap:anywhere;line-height:1.2}
  .group-tabs a:hover:not([aria-current]) {border-color:var(--lf-color-accent)}
  .group-tabs a span {color:var(--lf-color-muted);font-size:.8em}
  @media(max-width:820px) {
    .group-tabs {grid-template-columns:repeat(3,minmax(0,1fr));padding:0 6px}
    .group-tabs a {font-size:clamp(12px,3.55vw,15px)}
    .group-workspace-hero .group-hero-copy {padding-block:12px 20px}
    .group-breadcrumb {margin-bottom:8px}
    .group-identity {gap:12px}
    .group-metadata {padding:12px;gap:7px}
  }
  .academy-roster-player,.training-panel {border-radius:var(--club-card-radius);overflow:hidden}
  .group-stats-scroll :is(th,td) {font-variant-numeric:tabular-nums}
  .academy-group-roster,.academy-group-statistics,.academy-group-gallery{scroll-margin-top:100px;background:var(--lf-color-bg,#0c0d0e)}
  .academy-group-roster h2,.academy-group-statistics h2,.academy-group-gallery h2{font:900 clamp(30px,3vw,48px)/1.06 'Fira Sans Extra Condensed',sans-serif;margin:8px 0 24px}
  .academy-roster-grid{display:grid;grid-template-columns:repeat(5,minmax(0,1fr));gap:15px}
  .academy-roster-player{display:block;background:var(--lf-color-surface,#18191a);border:1px solid var(--lf-color-border,#585044);min-width:0;color:var(--lf-color-text,#ffffff);text-decoration:none}
  .academy-roster-player:hover,.academy-roster-player:focus-visible{border-color:var(--public-gold)}
  .academy-player-photo{display:grid;place-items:center;position:relative;aspect-ratio:4/5;overflow:hidden;background:var(--lf-color-surface,#111111)}
  .academy-player-photo :global(img){width:100%;height:100%;object-fit:cover}
  .academy-player-photo>.photo-number{position:absolute;left:12px;bottom:10px;color:var(--public-gold);font:900 28px 'Fira Sans Extra Condensed',sans-serif}
  .academy-player-text{padding:14px}
  .academy-player-text h3{font:800 21px/1.15 'Fira Sans Extra Condensed',sans-serif;overflow-wrap:anywhere}
  .academy-player-photo :global(img[data-fallback="true"]) {width:55%;height:auto;object-fit:contain}
  .academy-player-text {border-top:2px solid var(--lf-color-accent)}
  .academy-player-text p{font-size:14px;color:var(--lf-color-muted,#c0c0c0);margin-top:9px}
  .group-stats-description{color:var(--lf-color-muted,#c2c2c2);margin-bottom:20px;max-width:78ch;font-size:14px}
  .group-stats-scroll{overflow-x:auto;border:1px solid var(--lf-color-border,#585044)}
  .group-stats-scroll:focus-visible{outline:2px solid var(--public-gold);outline-offset:4px}
  table{border-collapse:collapse;width:100%;min-width:500px}
  th,td{padding:15px 13px;text-align:left;border-bottom:1px solid var(--lf-color-border,#363636)}
  thead th{font-size:12px;color:var(--public-gold)}
  tbody th{font-weight:600;font-size:14px}
  tbody td{font-size:14px}
  .academy-gallery-grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:18px}
  .academy-gallery-grid figure{margin:0;background:var(--lf-color-surface,#161616);border:1px solid var(--lf-color-border,#54514b)}
  .academy-gallery-grid :global(img){width:100%;aspect-ratio:4/3;object-fit:cover}
  .academy-gallery-grid figcaption{font-size:13px;line-height:1.5;padding:12px;color:var(--lf-color-text,#e1e1e1)}
  @media(max-width:1050px){.academy-roster-grid{grid-template-columns:repeat(3,minmax(0,1fr))}}
  @media(max-width:650px){.academy-roster-grid,.academy-gallery-grid{grid-template-columns:repeat(2,minmax(0,1fr));gap:9px}.academy-group-roster,.academy-group-statistics,.academy-group-gallery{padding:25px 15px}.academy-player-text h3{font-size:18px}.academy-gallery-grid figcaption{font-size:12px}}
  @media(max-width:390px){.academy-roster-grid{grid-template-columns:minmax(0,1fr) minmax(0,1fr)}}
</style>
