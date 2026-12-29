<script lang="ts">
  import { page } from '$app/state';
  import { trialSchedule, groupEnquiryHref } from '../../../lib/public/academy-enquiries';
  import AcademyGroupExplorer from '../../../lib/public/AcademyGroupExplorer.svelte';
  import AcademyGroupPlayers from '../../../lib/public/AcademyGroupPlayers.svelte';
  import ProfileGallery from '../../../lib/public/ProfileGallery.svelte';
  import { calendarMonths, matchesFixture, monthGrid } from '../../../lib/public/fixture-month';
  import Icon from '../../../lib/public/PublicIcon.svelte';
  import AcademySeasonSummary from '../../../lib/public/AcademySeasonSummary.svelte';
  import type { AcademySeasonRecord } from '../../../lib/public/academy-season-record';
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import EditorialPhoto from '../../../lib/public/EditorialPhoto.svelte';
  import { publicImages } from '../../../lib/public/images';
  import { organizationHref } from '../../../lib/public/content';
  import Fixtures from '../../../lib/public/Fixtures.svelte';
  import { personPublicLink, publicCanonicalHref, publicSocialImage } from '../../../lib/public/public-urls';
  import { onMount } from 'svelte';
  import TeamSectionPager from '../../../lib/public/TeamSectionPager.svelte';
  import { GROUP_PAGES,groupPagePath,legacyGroupSection,type GroupPage } from '../../../lib/public/group-pages';
  import type { PublicPageData, PublicGroup, PublicFixture } from '../../../lib/public/types';
  import type { SectionPlayer, PublicSections } from '../../../lib/public/sections-types';
  let { data }: { data: PublicPageData & { group: PublicGroup; groupFixtures: PublicFixture[]; groupFixturesComplete: boolean; groupPlayers: SectionPlayer[]; groupCoaches: {name:string; href:string|null}[]; groupGallery: PublicSections['gallery']; groupSectionsAvailable: boolean; groupSeasonRecord: AcademySeasonRecord | null; groupCounts: Partial<Record<GroupPage, number | null>>; section:GroupPage; canonicalPath:string } } = $props();
  const group = $derived(data.group);
  const otherGroups=$derived((data.site?.academy_groups??[]).filter(row=>row.organization_id==='lefteria_fc_academy'&&row.id!==group.id));
  const trialPeriod = $derived(trialSchedule(data.site,page.data.websitePages?.lefteria_fc_academy ?? null));
  const contact = $derived(groupEnquiryHref(group,trialPeriod));
  const schedule = $derived((group.training_schedule ?? '').split(/\r?\n/).map(line => line.trim()).filter(Boolean));
  const months = $derived(calendarMonths(data.groupFixtures));
  function fixtureMonth(fixture: PublicFixture) {
    const key = fixture.match_date.slice(0, 7);
    return months.get(key)?.has(fixture.match_date) ? key : '';
  }
  const canonical = $derived(publicCanonicalHref(data.canonicalPath));
  const groupIcons = {roster:'users',training:'clock',matches:'calendar',results:'event',statistics:'target',gallery:'news'} as const;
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

{#snippet fixtureList()}
  <AcademyGroupExplorer items={data.groupFixtures} matches={matchesFixture}
    category={fixtureMonth} optionLabel={month => monthGrid(month).label}
    label="Ομάδα, διοργάνωση ή γήπεδο" all="Όλοι οι μήνες">
    {#snippet children(rows)}<Fixtures site={data.site} fixtures={rows}/>{/snippet}
  </AcademyGroupExplorer>
{/snippet}

<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc_academy" navigationGroups={data.navigationGroups} canonicalPath={data.canonicalPath}>
  <section class="group-hero group-workspace-hero">
    <div class="group-hero-image"><EditorialPhoto src={group.banner_url} fallback={publicImages.academy} eager /></div>
    <div class="group-hero-copy">
      <nav class="group-breadcrumb" aria-label="Διαδρομή">
        <a href="/">Αρχική</a><span aria-hidden="true">/</span><a href="/academy">Ακαδημία</a><span aria-hidden="true">/</span><a href="/academy/groups">Τμήματα</a>
      </nav>
      {#if otherGroups.length}
        <details class="group-change">
          <summary><Icon name="users" size={18}/>Αλλαγή τμήματος</summary>
          <nav aria-label={'Άλλα τμήματα · '+pageTitle}>
            {#each otherGroups as row (row.id)}
              <a href={groupPagePath(row,data.section)}>{row.name} <Icon name="arrow" size={16}/></a>
            {/each}
          </nav>
        </details>
      {/if}
      <div class="group-identity">
        <div>
          {#if group.age_range || group.season}
            <p class="public-eyebrow">{[group.age_range, group.season && 'Σεζόν ' + group.season].filter(Boolean).join(' · ')}</p>
          {/if}
          <h1>{group.name}</h1>
          {#if group.description}<p class="group-description">{group.description}</p>{/if}
        </div>
        {#if data.groupCoaches.length || schedule.length || data.section !== 'training'}
          <div class="group-metadata">
            {#if data.groupCoaches.length}
              <div class="group-coaches">
                <strong><Icon name="users" size={17}/> Προπονητικό επιτελείο</strong>
                {#each data.groupCoaches as coach}
                  {#if coach.href}<a href={coach.href}>{coach.name}</a>{:else}<span>{coach.name}</span>{/if}
                {/each}
              </div>
            {/if}
            {#if data.section !== 'training'}
              <a class="group-training-link" href={groupPagePath(group,'training')}>
                <Icon name="clock" size={17}/>
                <span>
                  <span class:sr-only={schedule.length > 0}>Ώρες και τοποθεσία</span>
                  {#if schedule.length}<span class="preserve-lines">{group.training_schedule}</span>{/if}
                </span>
                <Icon name="arrow" size={16}/>
              </a>
            {:else if schedule.length}
              <p class="group-training-link"><Icon name="clock" size={17}/><span class="preserve-lines">{group.training_schedule}</span></p>
            {/if}
          </div>
        {/if}
      </div>
    </div>
  </section>
  <nav class="group-tabs" aria-label="Σελίδες τμήματος" data-testid="group-page-navigation">
    {#each GROUP_PAGES as [section,label]}
      <a href={groupPagePath(group,section)} aria-current={data.section===section?'page':undefined}>
        <Icon name={groupIcons[section]} size={18}/>{label}{#if data.groupCounts[section] != null} <span>({data.groupCounts[section]})</span>{/if}
      </a>
    {/each}
  </nav>
  {#key data.canonicalPath}
  {#if data.section==='roster'}
  <section class="academy-group-roster public-section" id="roster" aria-labelledby="roster-heading" data-testid="group-roster-section">
    <p class="public-eyebrow" data-section-eyebrow>{group.name}</p>
    <h2 id="roster-heading" data-section-title>ΤΟ ΡΟΣΤΕΡ ΜΑΣ</h2>
    {#if data.groupSectionsAvailable}
      {#if data.groupPlayers.length}
        <AcademyGroupPlayers {group} players={data.groupPlayers}/>
      {:else}<p class="empty-group">Δεν έχουν δημοσιευτεί αθλητές για αυτό το τμήμα.</p>{/if}
    {:else}<p class="empty-group" role="status">Το δημοσιευμένο ρόστερ δεν είναι προσωρινά διαθέσιμο.</p>{/if}
  </section>
  {:else if data.section==='training'}
  <section class="group-information" id="training" aria-labelledby="training-heading">
    <div>
      <p class="public-eyebrow" data-section-eyebrow>ΕΒΔΟΜΑΔΙΑΙΟ ΠΡΟΓΡΑΜΜΑ</p>
      <h2 id="training-heading" data-section-title>Προπονήσεις {group.name}</h2>
      {#if schedule.length}
        <ul class="sessions">
          {#each schedule as line}
            <li><Icon name="clock" size={20}/><span>{line}</span></li>
          {/each}
        </ul>
      {:else}
        <p class="empty-group">Δεν έχει καταχωριστεί πρόγραμμα προπονήσεων.</p>
      {/if}
    </div>
    <div class="training-panel">
      {#if group.location_name || group.city}
        <h3><Icon name="pin" size={18}/> Χώρος προπόνησης</h3>
        <p>{[group.location_name, group.city].filter(Boolean).join(' · ')}</p>
      {/if}
      {#if contact}
        <a href={contact}>{trialPeriod.status==='open'?'Ζήτησε δοκιμαστικό':'Ρώτησε για το τμήμα'} <Icon name="arrow" size={18}/></a>
      {:else}
        <a href={organizationHref('/contact', data.organization)}>Επικοινωνία με την Ακαδημία <Icon name="arrow" size={18}/></a>
      {/if}
      <a href="/academy/groups#academy-family-costs">Κόστος και δοκιμαστικά <Icon name="arrow" size={18}/></a>
    </div>
  </section>
  {:else if data.section==='matches'}
  <section class="group-matches" id="matches" aria-labelledby="matches-heading"><p class="public-eyebrow" data-section-eyebrow>ΤΟ ΠΡΟΓΡΑΜΜΑ ΜΑΣ</p><h2 id="matches-heading" data-section-title>ΑΓΩΝΕΣ ΤΜΗΜΑΤΟΣ</h2>
    {#if !data.groupFixturesComplete}<p class="empty-group" role="status">Το πλήρες πρόγραμμα του τμήματος δεν είναι διαθέσιμο αυτή τη στιγμή.</p>{/if}
    {#if data.groupFixtures.length}{@render fixtureList()}
    {:else if data.groupFixturesComplete}<p class="empty-group">Δεν έχουν καταχωριστεί προσεχείς αγώνες για αυτό το τμήμα.</p>{/if}
  </section>
  {:else if data.section==='results'}
  <section class="group-matches group-results" id="results" aria-labelledby="results-heading">
    <p class="public-eyebrow" data-section-eyebrow>ΟΙ ΑΓΩΝΕΣ ΤΟΥ ΤΜΗΜΑΤΟΣ</p>
    <h2 id="results-heading" data-section-title>ΑΠΟΤΕΛΕΣΜΑΤΑ</h2>
    {#if !data.groupFixturesComplete}<p class="empty-group" role="status">Ο πλήρης κατάλογος αποτελεσμάτων του τμήματος δεν είναι διαθέσιμος αυτή τη στιγμή.</p>{/if}
    {#if data.groupFixtures.length}{@render fixtureList()}
    {:else if data.groupFixturesComplete}<p class="empty-group">Δεν έχουν καταχωριστεί αποτελέσματα για αυτό το τμήμα.</p>{/if}
  </section>
  {:else if data.section==='statistics'}
  <AcademySeasonSummary record={data.groupSeasonRecord} groupName={group.name} available={data.groupSectionsAvailable} />
  <section class="academy-group-statistics public-section" id="statistics" aria-labelledby="stats-heading" data-testid="group-stats-section">
    <p class="public-eyebrow" data-section-eyebrow>ΣΤΑΤΙΣΤΙΚΑ ΠΟΥ ΕΧΟΥΝ ΔΗΜΟΣΙΕΥΤΕΙ</p><h2 id="stats-heading" data-section-title>ΣΤΑΤΙΣΤΙΚΑ ΑΘΛΗΤΩΝ</h2>
    <p class="group-stats-description">Συμμετοχές, γκολ, ασίστ και λεπτά ανά αθλητή.</p>
    {#if !data.groupSectionsAvailable}<p class="empty-group" role="status">Τα δημοσιευμένα στατιστικά δεν είναι προσωρινά διαθέσιμα.</p>
    {:else if data.groupPlayers.some(player=>player.statistics)}
      <AcademyGroupPlayers {group} players={data.groupPlayers} statistics/>
    {:else}<p class="empty-group">Δεν έχουν δημοσιευτεί ατομικά στατιστικά για αυτό το τμήμα.</p>{/if}
  </section>
  {:else if data.section==='gallery'}
  <section class="academy-group-gallery public-section" id="gallery" aria-labelledby="gallery-heading" data-testid="group-gallery-section">
    <p class="public-eyebrow" data-section-eyebrow>ΣΤΙΓΜΕΣ ΤΟΥ ΤΜΗΜΑΤΟΣ</p><h2 id="gallery-heading" data-section-title>ΦΩΤΟΓΡΑΦΙΕΣ</h2>
    {#if !data.groupSectionsAvailable}<p class="empty-group" role="status">Η δημοσιευμένη γκαλερί δεν είναι προσωρινά διαθέσιμη.</p>
    {:else if data.groupGallery.length}
      <ProfileGallery gallery={data.groupGallery} label={'Φωτογραφίες τμήματος ' + group.name}/>
    {:else}<p class="empty-group">Δεν έχουν δημοσιευτεί φωτογραφίες για αυτό το τμήμα.</p>{/if}
  </section>
  {/if}
  {/key}
  <TeamSectionPager team={group.name} current={data.section}
    links={GROUP_PAGES.map(([id,label])=>({id,label,href:groupPagePath(group,id)}))}/>
</PublicShell>


<style>
  :global(.public-site[data-experience="club"]) .group-workspace-hero {
    display:grid;align-items:center;min-height:clamp(224px,22vw,320px);padding:0;
  }
  .group-workspace-hero .group-hero-copy {width:100%;max-width:var(--club-page-width);min-width:0;margin-inline:auto;padding:clamp(20px,3vw,42px) var(--club-page-padding)}
  .group-breadcrumb {display:flex;flex-wrap:wrap;align-items:center;gap:10px;margin-bottom:20px;font-size:.85rem}
  .group-breadcrumb a {display:inline-flex;align-items:center;min-height:44px}
  .group-breadcrumb a,.group-metadata a {color:var(--lf-color-text)}
  .group-identity {display:grid;grid-template-columns:minmax(0,1.4fr) minmax(0,1fr);align-items:end;gap:24px}
  .group-metadata {display:grid;gap:10px;overflow-wrap:anywhere;border-inline-start:3px solid var(--lf-color-accent);padding:16px 20px;background:color-mix(in srgb,var(--lf-color-bg) 88%,transparent)}
  .group-metadata .group-training-link {display:grid;grid-template-columns:18px 1fr 16px;align-items:center;gap:10px;color:var(--lf-color-text);min-height:44px;text-decoration:none}
  .group-training-link :global(svg),.group-coaches strong {color:var(--lf-color-accent)}
  .group-coaches strong {display:flex;align-items:center;gap:10px}
  .group-coaches + .group-training-link {border-top:1px solid var(--lf-color-border);padding-top:8px}
  .group-metadata p {margin:0}
  .group-metadata a.group-training-link:hover {text-decoration:underline}
  .group-metadata a:focus-visible,.group-tabs a:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:-3px}
  .group-coaches {display:grid;gap:4px}
  .group-coaches :is(a,span) {align-content:center;min-height:28px}
  .group-coaches a {display:inline-flex;align-items:center;min-height:44px;text-underline-offset:4px}
  .preserve-lines {white-space:pre-line;line-height:1.45}
  @media(max-width:650px){.group-identity{grid-template-columns:minmax(0,1fr)}}

  .group-hero-copy h1 {font:800 clamp(36px,6vw,72px)/1 var(--club-display);overflow-wrap:anywhere;margin-bottom:12px}
  .group-tabs {position:sticky;top:var(--public-header);z-index:3;display:grid;grid-template-columns:repeat(6,minmax(0,1fr));gap:0;padding:0 var(--club-page-padding);background:var(--lf-color-bg)}
  .group-tabs a {display:flex;align-items:center;justify-content:center;flex-wrap:wrap;gap:0 4px;min-height:44px;border-bottom:2px solid transparent;text-align:center;font-size:clamp(13px,1.3vw,17px)}
  .group-tabs a[aria-current="page"] {border-color:var(--lf-color-accent);color:var(--lf-color-on-accent);background:var(--lf-color-accent)}
  .group-tabs a[aria-current="page"] span {color:inherit}
  .group-tabs a[aria-current="page"]:focus-visible {outline-color:var(--lf-color-on-accent)}
  .group-tabs a {padding:8px 4px;overflow-wrap:anywhere;line-height:1.2;min-width:0;font-family:var(--club-display);font-weight:700}
  .group-tabs a :global(svg) {flex:none;margin-inline-end:4px;}
  .group-tabs a:not([aria-current]) :global(svg) {color:var(--lf-color-accent);}
  @media(max-width:1120px) {
    .group-tabs a :global(svg) {display:none}
  }
  .group-tabs a:hover:not([aria-current]) {border-color:var(--lf-color-accent)}
  .group-tabs a span {color:var(--lf-color-muted);font-size:.8em}
  @media(max-width:820px) {
    .group-tabs {grid-template-columns:repeat(3,minmax(0,1fr));padding:0 6px}
    .group-tabs a {font-size:clamp(14px,3.85vw,16px)}
    .group-workspace-hero .group-hero-copy {padding-block:12px 20px}
    .group-breadcrumb {margin-bottom:8px}
    .group-identity {gap:12px}
    .group-metadata {padding:10px 12px;gap:6px}
  }
  .group-information {align-items:start;grid-template-columns:minmax(0,1.2fr) minmax(0,1fr);overflow-wrap:anywhere}
  .training-panel {border-radius:var(--club-card-radius);min-width:0;padding:clamp(16px,2vw,26px)}
  .training-panel h3 {display:flex;align-items:center;gap:10px;color:var(--lf-color-accent);margin-bottom:12px}
  .training-panel p {font:700 clamp(20px,2vw,28px)/1.2 var(--club-display);margin:0 0 20px}
  .training-panel>a {align-items:center;font-size:17px;font-weight:600;min-height:46px;gap:10px;margin:0}
  .training-panel p+a {border-top:1px solid var(--lf-color-border);padding-top:18px}
  .training-panel a:hover {text-decoration:underline}
  .sessions {margin:0;list-style:none;padding:0}
  .sessions li {display:flex;align-items:center;gap:14px;padding-block:16px;border-top:1px solid var(--lf-color-border);font:700 21px/1.35 var(--club-display);font-variant-numeric:tabular-nums}
  .sessions li:last-child {border-bottom:1px solid var(--lf-color-border)}
  .sessions :global(svg),.training-panel :global(svg) {flex:none;color:var(--lf-color-accent)}
  .academy-group-roster,.academy-group-statistics,.academy-group-gallery,.group-matches,.group-information {scroll-margin-top:155px;background:var(--lf-color-bg);padding:clamp(22px,3vw,42px) var(--club-page-padding)}
  :is(.academy-group-roster,.academy-group-statistics,.academy-group-gallery,.group-matches,.group-information) h2 {font:900 clamp(28px,3vw,42px)/1.06 var(--club-display);margin:8px 0 18px;overflow-wrap:anywhere}
  .group-stats-description {color:var(--lf-color-muted);margin-bottom:16px}
  @media(max-width:750px){.group-information{grid-template-columns:minmax(0,1fr)}}
  @media(max-height:550px){.group-tabs{position:static}}
  .group-change{display:grid;justify-items:start;margin-bottom:16px}
  .group-change summary,.group-change a{display:inline-flex;align-items:center;gap:8px;cursor:pointer;min-height:44px;background:var(--lf-color-bg);padding:8px 14px;border:1px solid var(--lf-color-border);color:var(--lf-color-text);font:700 17px/1.1 var(--club-display);text-decoration:none}
  .group-change summary::after{content:'+';color:var(--lf-color-accent)}
  .group-change[open] summary::after{content:'−'}
  .group-change nav{display:flex;flex-wrap:wrap;gap:8px;margin-top:8px}
  .group-change :global(svg),.group-change a:hover{color:var(--lf-color-accent)}
  .group-tabs a{min-height:52px;text-decoration:none}
  .group-information .sessions{display:grid;gap:10px}
  .group-information .sessions li{background:var(--lf-color-surface);border:0;border-left:3px solid var(--lf-color-accent);padding:18px;line-height:1.35;overflow-wrap:anywhere}
  .sessions li :global(svg){flex:none;color:var(--lf-color-accent)}
  .group-information .training-panel{border-top:3px solid var(--lf-color-accent);background:var(--lf-color-surface);padding:clamp(16px,3vw,32px)}
  .training-panel a{display:inline-flex;align-items:center;gap:10px;min-height:46px;color:var(--lf-color-accent)}
  .group-matches,.academy-group-statistics,.academy-group-gallery,.academy-group-roster{border-block-start:1px solid var(--lf-color-border)}
  .group-matches h2,.academy-group-statistics h2,.academy-group-roster h2,.academy-group-gallery h2{margin-bottom:24px}
  .group-stats-description{color:var(--lf-color-muted);max-width:62ch;line-height:1.55}
  @media(max-width:767px){
    .group-tabs{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));padding-inline:0;gap:1px}
    .group-tabs a{font-size:14px;min-height:46px}
    .group-tabs a :global(svg){display:none}
    .group-information .sessions li{font-size:19px}
    .group-change summary{font-size:16px}
  }
</style>
