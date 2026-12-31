<script lang="ts">
  import ChoiceSearch from '../../../lib/ui/ChoiceSearch.svelte';
  import AcademyGroupLinks from '../../../lib/public/AcademyGroupLinks.svelte';
  import { MediaQuery } from 'svelte/reactivity';
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import EditorialPhoto from '../../../lib/public/EditorialPhoto.svelte';
  import { publicImages } from '../../../lib/public/images';
  import Icon from '../../../lib/public/PublicIcon.svelte';
  import AcademyDirectoryGroupCard from '../../../lib/public/AcademyDirectoryGroupCard.svelte';
  import { buildAcademyTerritoryDirectory, filterAcademyDirectory } from '../../../lib/public/academy-territory-directory';
  import { groupChoices, selectGroups } from '../../../lib/public/academy-group-finder';
  import AcademyFamilyCosts from '../../../lib/public/AcademyFamilyCosts.svelte';
  import { groupEnquiryHref, type TrialSchedule, type FamilyQuote } from '../../../lib/public/academy-enquiries';
  import type { PublicGroup } from '../../../lib/public/types';
  import { academyGroupLink } from '../../../lib/public/navigation';
  import { personPublicLink } from '../../../lib/public/public-urls';
  import type { PublicSectionPageData } from '../../../lib/public/sections-types';
  let { data }: { data: PublicSectionPageData & {editorialLead:string|null; quotes:FamilyQuote[]|null; schedule:TrialSchedule} } = $props();
  const groups = $derived((data.site?.academy_groups ?? []).filter(group => group.organization_id === 'lefteria_fc_academy'));
  const academyImage = $derived(groups.find(group => group.banner_url)?.banner_url ?? null);
  // Only backend-published public DTOs for a group which also appears in
  // the canonical administrator-approved public group directory.
  let search = $state('');
  let field = $state<HTMLInputElement>();
  const directory = $derived(buildAcademyTerritoryDirectory(groups));
  let season = $state(''), age = $state(''), place = $state(''), birthYear = $state('');
  const choices = $derived(groupChoices(directory));
  const desktopFilters = new MediaQuery('(min-width:768px)', true);
  const selectedLabels = $derived([season, age, birthYear, choices.locations.find(row => row.value === place)?.label].filter(Boolean));
  $effect(() => {
    if (season && !choices.seasons.includes(season)) season = '';
    if (age && !choices.ages.includes(age)) age = '';
    if (birthYear && !choices.birthYears.includes(birthYear)) birthYear = '';
    if (place && !choices.locations.some(row => row.value === place)) place = '';
  });
  const hasFilters = $derived(Boolean(search.trim() || season || age || place || birthYear));
  const territory = $derived(selectGroups(filterAcademyDirectory(directory, search), season, age, place, birthYear));
  const resultCount = $derived(territory.unassigned.length + territory.cities.reduce(
    (count, city) => count + city.locations.reduce((n, location) => n + location.groups.length, 0), 0
  ));
  function resetSearch() {
    search = '';
    field?.focus();
  }
  function resetFilters() {
    season = age = place = birthYear = '';
    resetSearch();
  }
  const publishedGroupIds = $derived(new Set(groups.map(group => group.id)));
  const publicPlayers = $derived((data.sections?.players ?? []).filter(player =>
    player.organization_id === 'lefteria_fc_academy' &&
    player.team_type === 'Academy' &&
    player.academy_group_ids.some(id => publishedGroupIds.has(id))));
  const groupPlayers = (id:string) => publicPlayers.filter(player => player.academy_group_ids.includes(id));
  const groupCoaches = (id:string) => (data.sections?.staff ?? []).filter(coach =>
    coach.organization_id === 'lefteria_fc_academy' && coach.academy_group_ids.includes(id));

</script>

{#snippet groupCard(group: PublicGroup)}
  <div class="group-entry">
    <AcademyDirectoryGroupCard {group} coaches={groupCoaches(group.id)} />
    <AcademyGroupLinks {group}/>
    {#if groupEnquiryHref(group,data.schedule)}
      {@const action=data.schedule.status==='open'?'Ζήτησε δοκιμαστικό':'Ρώτησε για το τμήμα'}
      <a class="group-trial" href={groupEnquiryHref(group,data.schedule)} data-testid="group-trial"
        aria-label={action+' · '+group.name}>{action} <Icon name="arrow" size={17}/></a>
    {:else}
      <a class="group-trial" href="/contact?organization_id=lefteria_fc_academy&topic=academy#contact-compose">Επικοινωνία με την Ακαδημία</a>
    {/if}
  </div>
{/snippet}

<svelte:head><title>ΗΛΙΚΙΑΚΑ ΤΜΗΜΑΤΑ | ΛΕΥΤΕΡΙΑ FC</title><meta name="description" content="Τα ηλικιακά τμήματα της ακαδημίας Λευτεριά FC, οι χώροι και τα προγράμματα προπονήσεών τους." /></svelte:head>
<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc_academy" navigationGroups={data.navigationGroups}>
  <section class="academy-intro" data-testid="academy-groups-hero">
    <div class="academy-groups-hero-image"><EditorialPhoto src={academyImage} fallback={publicImages.academy} eager /></div>
    <div class="academy-groups-hero-copy">
    <p class="public-eyebrow">Ανάπτυξη νέων</p><h1>ΛΕΥΤΕΡΙΑ FC <span>ACADEMY</span></h1>
    <p class="intro-copy">{data.editorialLead ?? 'Γνώρισε τα τμήματά μας και βρες τις πληροφορίες προπονήσεων και αγώνων για κάθε ηλικιακή ομάδα.'}</p>
    <nav class="academy-section-links" aria-label="Ακαδημία"><a href="#groups-heading">Κατάλογος τμημάτων</a>{#if groups.length}<a href="#academy-family-costs">Κόστος και δοκιμαστικά</a>{/if}<a href="/academy/registration">Εγγραφή αθλητή</a><a href="/academy/philosophy">Η φιλοσοφία μας</a></nav>
    </div>
  </section>
  <section class="academy-directory" aria-labelledby="groups-heading">
    <div class="directory-heading">
      <div>
        <p class="public-eyebrow" data-section-eyebrow>ΚΑΤΑΛΟΓΟΣ ΤΜΗΜΑΤΩΝ</p>
        <h2 id="groups-heading" data-section-title>Ηλικιακές κατηγορίες</h2>
      </div>
      <span role="status" data-testid="group-count">{hasFilters ? resultCount + ' από ' : ''}{groups.length} {groups.length === 1 ? 'τμήμα' : 'τμήματα'}</span>
    </div>
    {#if groups.length}
      <div class="group-finder" role="search" aria-label="Αναζήτηση τμήματος">
        <div>
          <label for="group-search"><Icon name="search" size={18}/><span class="sr-only">Βρες τμήμα</span></label>
          <input type="search" id="group-search" data-testid="group-search" autocomplete="off"
            placeholder="Τμήμα, ηλικία, πόλη ή γήπεδο" maxlength="80"
            bind:this={field} bind:value={search}
            onkeydown={e => { if (e.key === 'Escape' && search) { e.preventDefault(); resetSearch(); } }} />
          {#if search}
            <button type="button" aria-label="Καθαρισμός αναζήτησης" onclick={resetSearch}><Icon name="close" size={20}/></button>
          {/if}
        </div>
        {#if choices.seasons.length || choices.ages.length || choices.birthYears.length || choices.locations.length}
        <details class="filter-options" open={desktopFilters.current}>
          <summary>
            Φίλτρα τμημάτων
            {#if selectedLabels.length}<span>{selectedLabels.join(' · ')}</span>{/if}
            <Icon name="chevron" size={18}/>
          </summary>
        <div class="group-filters">
          {#if choices.seasons.length}
            <ChoiceSearch title="Σεζόν">
              <label>Σεζόν
                <select bind:value={season} data-testid="group-season">
                  <option value="">Όλες οι σεζόν</option>
                  {#each choices.seasons as label (label)}<option value={label}>{label}</option>{/each}
                </select>
              </label>
            </ChoiceSearch>
          {/if}
          {#if choices.ages.length}
            <label>Ηλικιακή κατηγορία
              <select bind:value={age} data-testid="group-age">
                <option value="">Όλες οι ηλικίες</option>
                {#each choices.ages as label (label)}<option value={label}>{label}</option>{/each}
              </select>
            </label>
          {/if}
          {#if choices.birthYears.length}
            <ChoiceSearch title="Έτος γέννησης">
              <label>Έτος γέννησης
                <select bind:value={birthYear} data-testid="group-birth-year">
                  <option value="">Όλα τα έτη</option>
                  {#each choices.birthYears as year (year)}<option value={year}>{year}</option>{/each}
                </select>
              </label>
            </ChoiceSearch>
          {/if}
          {#if choices.locations.length}
            <ChoiceSearch title="Τοποθεσία προπόνησης">
              <label>Τοποθεσία προπόνησης
                <select bind:value={place} data-testid="group-location">
                  <option value="">Όλες οι τοποθεσίες</option>
                  {#each choices.locations as row (row.value)}<option value={row.value}>{row.label}</option>{/each}
                </select>
              </label>
            </ChoiceSearch>
          {/if}
        </div>
        </details>
        {/if}
        {#if hasFilters && resultCount}
          <button type="button" class="reset-filters" onclick={resetFilters}>Καθαρισμός φίλτρων</button>
        {/if}
      </div>
      {#if !resultCount}
        <div class="no-groups">
          <p>Δεν βρέθηκε τμήμα για αυτή την αναζήτηση.</p>
          <button type="button" onclick={resetFilters}>Όλα τα τμήματα <Icon name="arrow" size={17}/></button>
        </div>
      {/if}
    {/if}
    {#if groups.length}<AcademyFamilyCosts quotes={data.quotes} schedule={data.schedule}/>{/if}
    {#if territory.cities.length}
      <nav class="academy-city-index" aria-label="Πόλεις της ακαδημίας" data-testid="academy-city-navigation">
        {#each territory.cities as city (city.id)}
          <a href={`#academy-city-${city.slug}`}><Icon name="pin" size={16}/>{city.name}</a>
        {/each}
      </nav>
    {/if}
    {#each territory.cities as city (city.id)}
      <section class="academy-city-section" aria-labelledby={`academy-city-${city.slug}`} data-testid="academy-verified-city">
        <div class="academy-territory-heading">
          <p class="public-eyebrow">ΠΟΛΗ ΑΚΑΔΗΜΙΑΣ</p>
          <h3 id={`academy-city-${city.slug}`}>{city.name}</h3>
        </div>
        {#each city.locations as location (location.id)}
          <section class="academy-location-section" aria-labelledby={`academy-location-${city.slug}-${location.slug}`} data-testid="academy-verified-location">
            <div class="academy-territory-heading academy-territory-location">
              <p class="public-eyebrow">ΤΟΠΟΘΕΣΙΑ</p>
              <h4 id={`academy-location-${city.slug}-${location.slug}`}>{location.name}</h4>
              <span>{location.groups.length} {location.groups.length === 1 ? 'τμήμα' : 'τμήματα'}</span>
            </div>
            <div class="academy-cards">
              {#each location.groups as group (group.id)}
                {@render groupCard(group)}
              {/each}
            </div>
          </section>
        {/each}
      </section>
    {/each}
    {#if territory.unassigned.length}
      <section class="academy-location-pending" aria-labelledby="academy-unassigned-title" data-testid="academy-unassigned-groups">
        <h3 id="academy-unassigned-title">ΤΜΗΜΑΤΑ ΧΩΡΙΣ ΕΠΙΒΕΒΑΙΩΜΕΝΗ ΤΟΠΟΘΕΣΙΑ</h3>
        <p>Τα δημοσιευμένα τμήματα εμφανίζονται εδώ μέχρι να αντιστοιχιστούν σε πόλη και τοποθεσία από τη διοίκηση.</p>
        <div class="academy-cards">
          {#each territory.unassigned as group (group.id)}
            {@render groupCard(group)}
          {/each}
        </div>
      </section>
    {:else if groups.length === 0}
      <p class="public-empty">Δεν έχουν καταχωριστεί ηλικιακά τμήματα.</p>
    {/if}
  </section>
  <section class="academy-groups-philosophy public-section" aria-labelledby="academy-groups-philosophy-title" data-testid="academy-groups-philosophy">
    <div class="academy-groups-philosophy-copy">
      <p class="public-eyebrow" data-section-eyebrow>ΦΙΛΟΣΟΦΙΑ ΑΝΑΠΤΥΞΗΣ</p>
      <h2 id="academy-groups-philosophy-title" data-section-title>Η ΑΝΑΠΤΥΞΙΑΚΗ ΜΑΣ <em>ΦΙΛΟΣΟΦΙΑ</em></h2>
      <p>Στην Ακαδημία της Λευτεριά FC πιστεύουμε στην ολιστική ανάπτυξη των νέων αθλητών. Η τεχνική κατάρτιση, η τακτική κατανόηση, η φυσική κατάσταση και η ψυχική ανθεκτικότητα εξελίσσονται μαζί.</p>
      <ul>
        <li>Ατομική εξέλιξη πάνω από τα αποτελέσματα σε επίπεδο νέων.</li>
        <li>Μεθοδολογίες προπόνησης προσαρμοσμένες στην ηλικία.</li>
        <li>Ισορροπία εκπαίδευσης και ποδοσφαίρου.</li>
        <li>Σταδιακή πορεία προς την πρώτη ομάδα.</li>
      </ul>
      <a href="/academy/philosophy" class="public-button public-button-outline">ΜΑΘΕ ΤΗ ΦΙΛΟΣΟΦΙΑ ΜΑΣ ↗</a>
    </div>
    <div class="academy-groups-public-players" data-testid="academy-groups-player-previews">
      <h3>ΟΙ ΑΘΛΗΤΕΣ ΤΩΝ ΤΜΗΜΑΤΩΝ ΜΑΣ</h3>
      {#if !data.sectionsAvailable}
        <p class="public-empty" role="status">Τα δημοσιευμένα στοιχεία αθλητών δεν είναι προσωρινά διαθέσιμα.</p>
      {:else}
        {#each groups as group (group.id)}
          {#if groupPlayers(group.id).length}
            <div class="academy-group-preview">
              <div class="academy-group-preview-heading">
                <a href={academyGroupLink(group)}>{group.name}</a>
                <span>{group.age_range ?? ''}</span>
              </div>
              <div class="academy-group-preview-players">
                {#each groupPlayers(group.id).slice(0,6) as player (player.id)}
                  <a href={personPublicLink('player',player)} class="academy-player-preview" data-testid="academy-published-player">
                    <span>{player.position || 'ΑΘΛΗΤΗΣ'}</span>
                    <strong>{player.name}</strong>
                  </a>
                {/each}
              </div>
              {#if groupPlayers(group.id).length > 6}
                <a class="academy-more-group" href={academyGroupLink(group)}>ΟΛΟ ΤΟ ΡΟΣΤΕΡ ↗</a>
              {/if}
            </div>
          {/if}
        {/each}
        {#if !publicPlayers.length}<p class="public-empty">Δεν έχουν δημοσιευτεί αθλητές για τα διαθέσιμα τμήματα.</p>{/if}
      {/if}
    </div>
  </section>
  <section class="academy-groups-registration public-section" data-testid="academy-groups-registration">
    <p class="public-eyebrow" data-section-eyebrow>ΑΚΑΔΗΜΙΑ ΛΕΥΤΕΡΙΑ FC</p>
    <h2 data-section-title>ΕΝΤΥΠΟ <em>ΕΓΓΡΑΦΗΣ</em></h2>
    <p>Μόνο αν θέλεις να προχωρήσεις σε εγγραφή, ξεκίνησε την αίτηση για την οικογένειά σου. Για πληροφορίες ή δοκιμαστικά επίλεξε τμήμα παραπάνω.</p>
    <a href="/academy/registration" class="public-button" data-testid="academy-registration-cta-btn">ΕΓΓΡΑΦΗ ΑΘΛΗΤΗ ↗</a>
  </section>
</PublicShell>


<style>
  .academy-groups-hero-copy h1 span {color:var(--lf-color-accent)}
  .academy-groups-hero-copy h1 {text-wrap:balance;overflow-wrap:anywhere}
  .academy-directory h2 {scroll-margin-top:calc(var(--public-header) + 10px)}
  .group-finder {margin-top:16px}
  .filter-options {margin-top:8px;border-block-end:1px solid var(--lf-color-border)}
  .filter-options summary {
    display:flex;align-items:center;gap:12px;min-height:48px;cursor:pointer;list-style:none;
    color:var(--lf-color-text);font:700 1.125rem/1.2 var(--club-display);padding-block:8px;
  }
  .filter-options summary::-webkit-details-marker {display:none}
  .filter-options summary span {color:var(--lf-color-accent);font-size:1rem;overflow-wrap:anywhere}
  .filter-options summary :global(svg) {margin-inline-start:auto;flex:none;transform:rotate(90deg)}
  .filter-options[open] summary :global(svg) {transform:rotate(-90deg)}
  .filter-options summary:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:2px}
  .filter-options[open] {padding-block-end:16px}
  .group-finder label[for="group-search"] {position:absolute;inset:0 auto 0 12px;display:grid;align-items:center;color:var(--lf-color-accent)}
  .no-groups button {display:flex;align-items:center;gap:9px;color:var(--lf-color-accent);font:700 18px var(--club-display)}
  .group-finder > div {position:relative;min-width:0}
  .group-finder input {
    width:100%;border:1px solid var(--lf-color-border);color:var(--lf-color-text);
    min-height:44px;padding:8px 44px 8px 38px;font-size:16px;background:var(--lf-color-surface)
  }
  .group-finder input::-webkit-search-cancel-button {appearance:none}
  .group-finder input:placeholder-shown {padding-inline-end:8px}
  .group-finder button,.no-groups button {cursor:pointer;background:transparent;border:0;min-height:44px}
  .group-finder > div > button {position:absolute;inset:0 0 0 auto;width:44px;display:grid;place-items:center;color:var(--lf-color-text)}
  .group-filters {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,190px),1fr));gap:12px}
  .group-filters:not(:empty) {margin-top:12px}
  .group-filters label {display:grid;min-width:0;gap:6px;color:var(--lf-color-text);font-weight:700}
  .group-filters select {width:100%;min-width:0;min-height:44px;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);color:var(--lf-color-text);font:inherit;font-weight:400;font-size:16px;padding:8px}
  .group-finder .reset-filters {color:var(--lf-color-link);font:inherit;text-decoration:underline;padding:0}
  .group-entry {display:grid;min-width:0;grid-template-rows:1fr auto auto;border-radius:var(--club-card-radius);overflow:hidden}
  .group-trial {display:flex;align-items:center;justify-content:space-between;gap:8px;min-height:48px;padding:10px 16px;border:1px solid var(--lf-color-border);color:var(--lf-color-link);font-weight:700}
  .group-trial:hover {border-color:var(--lf-color-accent)}
  .no-groups {margin-block:20px;line-height:1.55}
  .no-groups p {margin:0}
  .no-groups button {padding:0}
  .academy-directory :is(button,input,a,select):focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  .academy-territory-heading h3 {scroll-margin-block-start:calc(var(--public-header,64px) + 32px)}
  @media(max-width:600px){
    .academy-directory .directory-heading {flex-wrap:wrap;gap:8px}
  }
  .academy-cards {gap:var(--club-card-gap)}
  .academy-city-index{display:flex;gap:10px;flex-wrap:wrap;margin:22px 0 32px}
  .academy-city-index a{display:inline-flex;gap:8px;align-items:center;min-height:44px;padding:10px 17px;border:1px solid var(--public-gold);color:var(--lf-color-accent,#f2d18e);text-decoration:none;font-weight:700;background:var(--lf-color-surface,#151310)}
  .academy-city-index a:hover,.academy-city-index a:focus-visible{border-color:var(--public-gold);color:var(--lf-color-text,#ffffff);outline-offset:3px}
  .academy-city-section{margin:28px 0 44px;scroll-margin-top:95px}
  .academy-location-section{margin:19px 0 32px;scroll-margin-top:95px}
  .academy-territory-heading{display:flex;align-items:baseline;gap:13px;flex-wrap:wrap;padding:12px 0 16px;border-bottom:1px solid var(--lf-color-border,#715926)}
  .academy-territory-heading h3{font:900 clamp(28px,3vw,44px)/1.12 'Fira Sans Extra Condensed',sans-serif;margin:0;color:var(--public-gold)}
  .academy-territory-heading h4{font:800 clamp(22px,2.2vw,30px)/1.2 'Fira Sans Extra Condensed',sans-serif;margin:0;color:var(--lf-color-text,#ffffff)}
  .academy-territory-heading .public-eyebrow{margin:0}
  .academy-territory-location{border-bottom-color:var(--lf-color-border,#383225);margin:6px 0 18px}
  .academy-territory-location span{margin-inline-start:auto;color:var(--lf-color-muted,#c4c4c4);font-size:13px}
  .academy-location-pending{border-top:1px solid var(--lf-color-border,#4f4026);padding:28px 0}
  .academy-location-pending h3{font:800 25px 'Fira Sans Extra Condensed',sans-serif;color:var(--public-gold)}
  .academy-location-pending>p{color:var(--lf-color-muted,#c4c4c4);margin:10px 0 24px;line-height:1.55}
  .academy-groups-hero-image{position:absolute;inset:0;pointer-events:none;overflow:hidden;z-index:0}
  .academy-groups-hero-image :global(img){width:100%;height:100%;object-fit:cover;opacity:.38}
  .academy-groups-hero-image::after{content:"";position:absolute;inset:0;background:linear-gradient(90deg,color-mix(in srgb,var(--lf-color-bg,#060607) 92.941%,transparent),color-mix(in srgb,var(--lf-color-bg,#060607) 54.902%,transparent) 72%,color-mix(in srgb,var(--lf-color-bg,#060607) 36.078%,transparent))}
  .academy-groups-hero-copy{position:relative;z-index:1}
  .academy-groups-philosophy{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1fr);gap:clamp(28px,5vw,70px);background:var(--lf-color-bg,#0b0b0b);border-block:1px solid var(--lf-color-border,#4b4027)}
  .academy-groups-philosophy h2,.academy-groups-registration h2{font:900 clamp(30px,3.5vw,56px)/1.06 'Fira Sans Extra Condensed',sans-serif;margin:12px 0 25px}
  .academy-groups-philosophy h2 em,.academy-groups-registration h2 em{font-style:normal;color:var(--public-gold)}
  .academy-groups-philosophy-copy>p:not(.public-eyebrow){color:var(--lf-color-muted,#dadada);line-height:1.75;font-size:15px;max-width:68ch}
  .academy-groups-philosophy-copy ul{padding:0;list-style:none;display:grid;gap:15px;margin:26px 0}
  .academy-groups-philosophy-copy li{padding-left:17px;border-left:3px solid var(--public-gold);color:var(--lf-color-text,#eeeeee);font-size:15px;line-height:1.55}
  .academy-groups-public-players h3{font:800 25px/1.15 'Fira Sans Extra Condensed',sans-serif;margin-bottom:18px}
  .academy-group-preview{border-top:1px solid var(--lf-color-border,#5d4b2b);padding:15px 0 20px}
  .academy-group-preview-heading{display:flex;flex-wrap:wrap;gap:10px;align-items:center;margin-bottom:14px}
  .academy-group-preview-heading a{color:var(--public-gold);font:800 22px 'Fira Sans Extra Condensed',sans-serif}
  .academy-group-preview-heading span{font-size:12px;color:var(--lf-color-muted,#aaaaaa)}
  .academy-group-preview-players{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:9px}
  .academy-player-preview{display:flex;flex-direction:column;gap:7px;min-height:76px;padding:12px;border:1px solid var(--lf-color-border,#393939);background:var(--lf-color-surface,#161616);text-decoration:none;overflow-wrap:anywhere}
  .academy-player-preview span{font-size:11px;color:var(--public-gold)}
  .academy-player-preview strong{font-size:14px;color:var(--lf-color-text,#ffffff)}
  .academy-player-preview:hover,.academy-player-preview:focus-visible{border-color:var(--public-gold)}
  .academy-more-group{display:inline-block;margin-top:15px;color:var(--public-gold);font-size:13px;font-weight:800}
  .academy-groups-registration{text-align:center;background:var(--lf-color-bg,#101010);border-top:1px solid var(--lf-color-border,#4d3c1e)}
  .academy-groups-registration p:not(.public-eyebrow){color:var(--lf-color-muted,#d1d1d1);line-height:1.6;margin:0 auto 22px;max-width:60ch}
  .academy-groups-registration .public-button{display:inline-flex;min-height:48px;align-items:center}
  @media(max-width:900px){.academy-groups-philosophy{grid-template-columns:1fr}}
  @media(max-width:520px){.academy-groups-philosophy,.academy-groups-registration{padding:28px 16px}.academy-group-preview-players{grid-template-columns:repeat(2,minmax(0,1fr))}}
</style>
