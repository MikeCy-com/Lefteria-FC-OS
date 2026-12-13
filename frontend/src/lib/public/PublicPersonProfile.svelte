<script lang="ts">
  import SquadNumber from './SquadNumber.svelte';
  import PublicDetailActions from './PublicDetailActions.svelte';
  import PublicSectionHeading from './PublicSectionHeading.svelte';
  import { onMount } from 'svelte';
  import { positionLabel } from '../player-position';
  import PublicImage from './PublicImage.svelte';
  import PublicIcon from './PublicIcon.svelte';
  import { personPublicLink, publicCanonicalHref } from './public-urls';
  import { groupPagePath } from './group-pages';
  import type { PublicGroup } from './types';
  import PlayerStatistics from './PlayerStatistics.svelte';
  import AcademySportingStatistics from './AcademySportingStatistics.svelte';
  import { readAcademySportingProfile, type AcademySportingProfile } from './academy-sporting-profile';
  import type { PublicSections, SectionPlayer, SectionStaff } from './sections-types';
  let { player, staff, sportingProfile = null, gallery = [], season = null, returnTeamId = null, returnTeamSlug = null, groups = [] }: {
    player?: SectionPlayer; staff?: SectionStaff; sportingProfile?: AcademySportingProfile | null; gallery?: PublicSections['gallery'];
    season?: string | null; returnTeamId?: string | null; returnTeamSlug?: string | null; groups?: PublicGroup[]
  } = $props();
  const person = $derived(player ?? staff!);
  const nameParts=$derived(person.name.trim().split(/\s+/));
  const isAcademyPlayer = $derived(player?.organization_id === 'lefteria_fc_academy');
  const isAcademyStaff = $derived(staff?.organization_id === 'lefteria_fc_academy');
  const officialProfile = $derived(player && isAcademyPlayer && player.team_type === 'Academy'
    ? readAcademySportingProfile(sportingProfile, player.id) : null);
  const profileSeason = $derived(officialProfile ? officialProfile.current_season?.name ?? null : season);
  const heroRecord = $derived(officialProfile
    ? officialProfile.current_season?.statistics ?? officialProfile.all_verified : player?.statistics);
  const publishedStats = $derived([
    {label:'Συμμετοχές',value:heroRecord?.appearances},
    {label:'Γκολ',value:heroRecord?.goals},
    {label:'Ασίστ',value:heroRecord?.assists},
    {label:'Λεπτά',value:heroRecord?.minutes_played}
  ].filter(item => item.value !== null && item.value !== undefined && item.value !== ''));
  const clubTeamLabel = $derived(
    player?.team_type === 'First Team' ? 'ΠΡΩΤΗ ΟΜΑΔΑ'
      : player?.team_type === 'Women' ? 'ΓΥΝΑΙΚΕΙΑ ΟΜΑΔΑ'
      : player?.team_type === 'Selected' ? 'ΕΠΙΛΕΓΜΕΝΗ ΟΜΑΔΑ'
      : player?.team_type || 'ΟΜΑΔΑ'
  );
  const teamQuery = $derived(returnTeamId && returnTeamSlug &&
    (player?.organization_id === 'lefteria_fc' && player.team_id === returnTeamId ||
      staff?.organization_id === 'lefteria_fc' && staff.team_ids.includes(returnTeamId))
      ? '&team=' + encodeURIComponent(returnTeamSlug) : '');
  const staffBack = $derived(isAcademyStaff ? '/academy/groups' : '/team?tab=staff' + teamQuery);
  const position = $derived(player?.position?.trim() ? positionLabel(player.position) : null);
  const facts = $derived(player
    ? [['ΘΕΣΗ', position], ['ΗΛΙΚΙΑ', player.age], ['ΕΘΝΙΚΟΤΗΤΑ', player.nationality], ['ΥΨΟΣ', player.height], ['ΒΑΡΟΣ', player.weight], ['ΠΟΔΙ', player.preferred_foot]]
    : [['ΡΟΛΟΣ', staff?.role], ['ΕΘΝΙΚΟΤΗΤΑ', staff?.nationality]]);
  const tabs = $derived([
    { id:'player-overview', label:'Επισκόπηση' },
    { id:'player-statistics', label:'Στατιστικά' },
    ...(player?.bio || player?.previous_clubs.length ? [{ id:'player-biography', label:'Βιογραφικό' }] : []),
    ...(gallery.length ? [{ id:'player-gallery', label:'Φωτογραφίες' }] : [])
  ]);
  let fragment = $state<string | null>(null);
  onMount(() => {
    const sync = () => { fragment = window.location.hash; };
    sync();
    window.addEventListener('hashchange', sync);
    window.addEventListener('popstate', sync);
    return () => {
      window.removeEventListener('hashchange', sync);
      window.removeEventListener('popstate', sync);
    };
  });
  const currentPanel = $derived(fragment === null ? null : tabs.find(tab => '#' + tab.id === fragment)?.id ?? 'player-overview');
  const group = $derived.by(() => {
    if (!isAcademyPlayer || !player) return null;
    const assignments = groups.filter(group => group.organization_id === 'lefteria_fc_academy'
      && player?.academy_group_ids.includes(group.id));
    return assignments.length === 1 ? assignments[0] : null;
  });
  const rosterHref = $derived(isAcademyPlayer
    ? (group ? groupPagePath(group, 'roster') : '/academy/groups')
    : '/team?tab=roster' + teamQuery);
  const rosterLabel = $derived(isAcademyPlayer ? (group?.name ?? 'Ακαδημία') : clubTeamLabel);
  let shareStatus=$state('');
  let manualShareUrl = $state('');
  async function shareProfile(){
    const path = player && personPublicLink('player', player);
    if (!path) return;
    const activeTab = tabs.find(tab => '#' + tab.id === window.location.hash);
    const url = publicCanonicalHref(path) + (activeTab ? '#' + activeTab.id : '');
    shareStatus = '';
    manualShareUrl = '';
    try{
      if(navigator.share){await navigator.share({title:person.name,text:`ΛΕΥΤΕΡΙΑ FC · ${person.name}`,url});shareStatus='';return;}
      await navigator.clipboard.writeText(url);shareStatus='Ο σύνδεσμος αντιγράφηκε.';
    }catch(error){
      if(error instanceof DOMException&&error.name==='AbortError')return;
      shareStatus='Μπορείτε να αντιγράψετε τον σύνδεσμο του προφίλ.';
      manualShareUrl = url;
    }
  }
</script>
{#if player}
  <nav class="person-breadcrumbs" aria-label="Διαδρομή προφίλ">
    <a href="/">Αρχική</a><span aria-hidden="true">›</span>
    <a href={rosterHref}>{rosterLabel}</a><span aria-hidden="true">›</span>
    <span aria-current="page">{person.name}</span>
  </nav>
{/if}
{#snippet portrait()}
  <div class="person-portrait" data-testid={player ? 'player-hero-photo' : undefined}>
    {#if player && !person.image_url && player.number != null && player.number !== ''}
      <SquadNumber number={player.number}/>
    {:else}
      <PublicImage src={person.image_url} alt={person.name} eager />
    {/if}
  </div>
{/snippet}
<section class="person-hero" class:staff-hero={!!staff} class:player-profile-hero={!!player} data-testid={player ? "player-hero" : undefined}>
  {#if player}
    <div class="player-hero-inner">
    {@render portrait()}
    <div class="person-identity">
      <div class="player-nameplate">
        {#if player.number != null && player.number !== ''}<span class="person-number" aria-label={`Αριθμός φανέλας ${player.number}`}>{player.number}</span>{/if}
        <h1 data-testid="player-name">
          {#if nameParts.length > 1}<span>{nameParts.slice(0,-1).join(' ')}</span>{/if}
          <span class="person-name-highlight">{nameParts.at(-1)}</span>
        </h1>
      </div>
      <dl class="player-hero-facts">
        <div><dt>Ομάδα</dt><dd><a href={rosterHref}>{rosterLabel}</a></dd></div>
        {#if position}<div><dt>Θέση</dt><dd>{position}</dd></div>{/if}
        {#if profileSeason}<div><dt>Σεζόν</dt><dd>{profileSeason}</dd></div>{/if}
      </dl>
    </div>
    <aside class="player-record">
      <button class="person-share" type="button" onclick={() => void shareProfile()} aria-label={`Κοινοποίηση προφίλ ${person.name}`} data-testid="player-share"><PublicIcon name="external" size={16}/> Κοινοποίηση</button>
      {#if shareStatus}<p class="person-share-status" role="status">{shareStatus}</p>{/if}
      {#if manualShareUrl}<a class="person-share-fallback" href={manualShareUrl}>{manualShareUrl}</a>{/if}
      {#if publishedStats.length}
        {#if officialProfile}<p class="record-scope">{officialProfile.current_season ? 'Επίσημοι αγώνες · ' + officialProfile.current_season.name : 'Επαληθευμένοι επίσημοι αγώνες'}</p>
        {:else if isAcademyPlayer}<p class="record-scope">Δημοσιευμένα ιστορικά στοιχεία</p>{/if}
        <dl class="person-stat-line" data-testid="player-stat-bars" aria-label="Δημοσιευμένα στατιστικά παίκτη">
          {#each publishedStats as item (item.label)}
            <div class="person-stat-label"><dt>{item.label}</dt><dd>{item.value}</dd></div>
          {/each}
        </dl>
      {/if}
    </aside>
    </div>
  {:else}
    <div class="person-identity">
      <a class="staff-back" href={staffBack}><PublicIcon name="back" size={18}/>{isAcademyStaff ? 'Τα τμήματα της Ακαδημίας' : 'Το επιτελείο'}</a>
      <p class="public-eyebrow">{isAcademyStaff ? 'ΑΚΑΔΗΜΙΑ' : 'ΛΕΥΤΕΡΙΑ FC'} · ΤΕΧΝΙΚΟ ΕΠΙΤΕΛΕΙΟ</p>
      <h1>{nameParts.slice(0,-1).join(' ')} <span class="person-name-highlight">{nameParts.at(-1)}</span></h1>
      {#if staff?.role}<p class="person-role">{staff.role}</p>{/if}
      {#if staff?.nationality}<p class="staff-country">{staff.nationality}</p>{/if}
    </div>
    {@render portrait()}
  {/if}
</section>
{#snippet personFacts()}
  <dl class="person-facts">{#each facts as [label, value]}{#if value !== null && value !== undefined && value !== ''}<div><dt>{label}</dt><dd>{value}</dd></div>{/if}{/each}</dl>
{/snippet}
{#if player}
  <div class="player-detail" class:four-tabs={tabs.length === 4}>
    <nav class="profile-links player-sections" aria-label="Ενότητες προφίλ">
      {#each tabs as tab (tab.id)}
        <a data-sveltekit-reload href={'#' + tab.id} aria-current={currentPanel === tab.id ? 'location' : undefined}>{tab.label}</a>
      {/each}
    </nav>
    <div class="public-section person-content player-content">
      <section id="player-overview" class="profile-panel" tabindex="-1" aria-labelledby="profile-overview-title">
        <div class="public-section-heading">
          <PublicSectionHeading id="profile-overview-title" eyebrow={group?.name ?? (isAcademyPlayer ? 'Ακαδημία Λευτεριά FC' : clubTeamLabel)} title="Προφίλ παίκτη" />
        </div>
        {@render personFacts()}
        <a class="player-return" href={rosterHref}>← {group ? group.name : (isAcademyPlayer ? 'Τα τμήματα της Ακαδημίας' : 'Όλο το ρόστερ')}</a>
      </section>
      <section id="player-statistics" class="profile-panel" tabindex="-1" aria-labelledby="profile-statistics-title">
        <div class="public-section-heading">
          <PublicSectionHeading id="profile-statistics-title" eyebrow={player.name} title="Στατιστικά παίκτη" />
        </div>
        {#if officialProfile}
          <AcademySportingStatistics profile={officialProfile} />
        {:else}
          {#if isAcademyPlayer && player.statistics}<p class="record-scope">Δημοσιευμένα ιστορικά στοιχεία</p>{/if}
          <PlayerStatistics statistics={player.statistics} />
        {/if}
        {#if !isAcademyPlayer}<a href={'/team?tab=statistics' + teamQuery}>Στατιστικά ομάδας →</a>{/if}
      </section>
      {#if player.bio || player.previous_clubs.length}
        <section id="player-biography" class="profile-panel" tabindex="-1" aria-labelledby="profile-bio-title">
          <div class="public-section-heading">
            <PublicSectionHeading id="profile-bio-title" eyebrow={player.name} title="Βιογραφικό" />
          </div>
          {#if player.bio}<p class="profile-bio preserve-lines">{player.bio}</p>{/if}
          {#if player.previous_clubs.length}
            <h3>Προηγούμενες ομάδες</h3>
            <ul class="previous-clubs">{#each player.previous_clubs as club}<li>{club.club_name}</li>{/each}</ul>
          {/if}
        </section>
      {/if}
      {#if gallery.length}
        <section id="player-gallery" class="profile-panel" tabindex="-1" aria-labelledby="profile-gallery-title">
          <div class="public-section-heading">
            <PublicSectionHeading id="profile-gallery-title" eyebrow={player.name} title="Φωτογραφίες" />
          </div>
          <div class="player-gallery">{#each gallery as photo (photo.id)}
            <figure><PublicImage src={photo.image_url} alt={photo.title} /><figcaption>{photo.title}</figcaption></figure>
          {/each}</div>
        </section>
      {/if}
    </div>
  </div>
{:else}
<section class="public-section person-content staff-content">
  <div class="staff-stories">
  {#if staff?.bio}<section class="person-story"><p class="public-eyebrow" data-section-eyebrow>ΤΟ ΠΡΟΦΙΛ</p><h2 data-section-title>ΓΝΩΡΙΣΕ ΤΟΝ ΑΝΘΡΩΠΟ</h2><p class="preserve-lines">{staff.bio}</p></section>{/if}
  {#if staff?.qualifications.length}<section class="person-story"><PublicSectionHeading eyebrow={staff.name} title="ΠΡΟΣΟΝΤΑ" /><ul>{#each staff.qualifications as item}<li>{item}</li>{/each}</ul></section>{/if}
  {#if staff?.badges.length}<section class="person-story"><PublicSectionHeading eyebrow={staff.name} title="ΔΙΠΛΩΜΑΤΑ" /><ul>{#each staff.badges as item}<li>{item}</li>{/each}</ul></section>{/if}
  {#if staff?.coaching_philosophy}<section class="person-story"><PublicSectionHeading eyebrow={staff.name} title="ΦΙΛΟΣΟΦΙΑ" /><p class="preserve-lines">{staff.coaching_philosophy}</p></section>{/if}
  {#if staff?.previous_experience.length}<section class="person-story"><PublicSectionHeading eyebrow={staff.name} title="ΕΜΠΕΙΡΙΑ" />{#each staff.previous_experience as item}<p>{[item.club,item.role,item.years].filter(Boolean).join(' · ')}</p>{/each}</section>{/if}
  </div>
  {#if staff}
    <PublicDetailActions back={staffBack} label={isAcademyStaff ? 'Τμήματα Ακαδημίας' : 'Όλο το επιτελείο'} canonical={personPublicLink('staff',staff)} />
  {/if}
</section>
{/if}

<style>
  .record-scope { margin: 12px 0 8px; color: var(--lf-color-muted); font-size: .82rem; line-height: 1.4; overflow-wrap: anywhere; }
  .person-breadcrumbs,
  .player-hero-inner,
  :global(.public-site) .player-sections,
  :global(.public-site) .player-content {
    box-sizing: border-box;
    width: 100%;
    max-width: 1120px;
    margin-inline: auto;
    padding-inline: 16px;
  }
  .person-breadcrumbs {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 9px;
    padding-block: 12px;
    font-size: 12px;
    color: var(--lf-color-muted);
  }
  .person-breadcrumbs a {display:inline-flex;align-items:center;min-height:44px;font-size:14px}
  .person-breadcrumbs a, .player-return { color: inherit; text-decoration: none; }
  .person-breadcrumbs a:hover, .player-return:hover { color: var(--public-gold); }
  .person-breadcrumbs a:focus-visible, .player-return:focus-visible, .person-share:focus-visible {
    outline: 2px solid var(--public-gold);
    outline-offset: 3px;
  }
  :global(.public-site) .player-profile-hero {
    display: block;
    min-height: 0;
    border: 0;
    background:
      radial-gradient(ellipse at 34% 0%, color-mix(in srgb, var(--public-gold) 12%, transparent), transparent 68%),
      linear-gradient(165deg, var(--lf-color-surface), var(--lf-color-bg) 75%);
  }
  .player-hero-inner {
    display: grid;
    grid-template-columns: minmax(0, 280px) minmax(0, 1fr) minmax(0, 280px);
    align-items: center;
    gap: clamp(24px, 3vw, 42px);
    padding-block: clamp(34px, 5vw, 66px);
  }
  :global(.public-site) .player-profile-hero .person-portrait {
    padding: 0;
    width: 100%;
    height: 320px;
    background: var(--lf-color-surface);
    border-block-end: 3px solid var(--public-gold);
    border-radius: 2px;
    overflow: hidden;
  }
  :global(.public-site) .player-profile-hero .person-portrait :global(img) {
    display: block;
    width: 100%;
    height: 100%;
    object-fit: cover;
    object-position: center top;
  }
  :global(.public-site) .player-profile-hero .person-portrait :global(img[data-fallback="true"]) {
    width: 50%;
    max-height: 150px;
    object-fit: contain;
    object-position: center;
  }
  :global(.public-site) .player-profile-hero .person-identity {
    min-width: 0;
    padding: 0;
    overflow: visible;
  }
  .player-nameplate { display: flex; align-items: flex-start; gap: 12px; max-width: 100%; }
  :global(.public-site) .player-profile-hero .person-number {
    position: static;
    color: var(--public-gold);
    z-index: auto;
    font: 800 68px/1 var(--club-display);
  }
  :global(.public-site) .player-profile-hero .person-identity h1 {
    min-width: 0;
    margin: 0;
    font: 800 clamp(36px, 3.4vw, 48px)/1.07 var(--club-display);
    text-transform: uppercase;
    overflow-wrap: anywhere;
  }
  .person-name-highlight { display: block; color: var(--public-gold); }
  .player-hero-facts {
    display: grid;
    grid-template-columns: repeat(3, minmax(0, 1fr));
    gap: 14px 18px;
    margin: 24px 0 0;
    width: 100%;
    overflow-wrap: anywhere;
  }
  .player-hero-facts dt, .person-stat-label dt {
    font: 700 11px/1.3 var(--club-display);
    text-transform: uppercase;
  }
  .player-hero-facts dt { color: var(--public-gold); }
  .player-hero-facts dd { margin: 4px 0 0; font-size: 14px; font-weight: 600; }
  .player-record { min-width: 0; padding: 18px; border: 1px solid var(--lf-color-border); background: var(--lf-color-bg); }
  .person-share {
    display: inline-flex;
    align-items: center;
    justify-content: center;
    gap: 8px;
    min-height: 44px;
    padding: 10px 24px;
    border: 1px solid var(--lf-color-border);
    background: transparent;
    color: var(--lf-color-text);
    font: 700 14px/1.2 var(--club-display);
    text-transform: uppercase;
    cursor: pointer;
  }
  .person-share:hover { border-color: var(--public-gold); color: var(--public-gold); }
  .person-share-fallback { overflow-wrap: anywhere; }
  .person-share-status { margin-block: 8px 0; font-size: 13px; }
  .person-stat-line { display: grid; gap: 14px; margin: 18px 0 0; }
  .person-stat-label {
    display: flex;
    justify-content: space-between;
    align-items: baseline;
    gap: 12px;
    padding-block-end: 6px;
    border-block-end: 2px solid var(--lf-color-border);
  }
  .person-stat-label dt { color: var(--lf-color-muted); }
  .person-stat-label dd { margin: 0; color: var(--public-gold); font-variant-numeric: tabular-nums; }
  :global(.public-site) .player-sections {
    display: flex;
    flex-wrap: wrap;
    gap: 0;
    position:sticky;top:var(--public-header,64px);z-index:4;
    background:var(--lf-color-bg);padding-block:0;
    border-block-end:1px solid var(--lf-color-border);
  }
  .player-sections a {
    display:inline-flex;align-items:center;justify-content:center;min-height:48px;
    padding: 12px 18px;
    border-block-end: 3px solid transparent;
    color: var(--lf-color-text);
    font: 700 16px/1.2 var(--club-display);
    text-decoration: none;
  }
  .player-sections a:hover, .player-sections a:focus-visible { color: var(--public-gold); border-color: currentColor; }
  :global(.public-site) .player-content { padding-block: 36px 64px; }
  .player-content section[id].profile-panel {scroll-margin-block-start:calc(var(--public-header,64px) + 68px)}
  .player-content .person-facts {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(min(126px, 100%), 1fr));
    gap: 12px;
    padding: 0;
    border: 0;
  }
  .player-content .person-facts > div {
    padding: 14px;
    min-width: 0;
    background: var(--lf-color-surface);
    border-block-start: 2px solid var(--lf-color-border);
    overflow-wrap: anywhere;
  }
  .player-return { display: inline-block; padding-block: 14px; color: var(--public-gold); }

  /* Fragment navigation also selects the correct panel on first paint and without JavaScript. */
  .profile-panel:not(#player-overview):not(:target),
  .player-content:has(> .profile-panel:target:not(#player-overview)) > #player-overview { display: none; }

  .profile-panel:focus { outline: none; }
  .profile-panel:focus-visible { outline: 2px solid var(--public-gold); outline-offset: 4px; }
  .profile-panel .public-section-heading { margin-block: 0 24px; }
  .player-detail:not(:has(.profile-panel:target)) a[href="#player-overview"],
  .player-detail:has(#player-overview:target) a[href="#player-overview"],
  .player-detail:has(#player-statistics:target) a[href="#player-statistics"],
  .player-detail:has(#player-biography:target) a[href="#player-biography"],
  .player-detail:has(#player-gallery:target) a[href="#player-gallery"] { color: var(--public-gold); border-color: currentColor; }
  .profile-bio { max-width: 70ch; font-size: 1.05rem; line-height: 1.7; overflow-wrap: anywhere; }
  .previous-clubs { border-inline-start: 2px solid var(--public-gold); padding-inline-start: 18px; list-style: none; }
  .previous-clubs li + li { margin-top: 12px; }

  .player-sections a:focus-visible,.staff-back:focus-visible {outline:2px solid var(--public-gold);outline-offset:-3px}
  :global(.public-site) .player-profile-hero .person-portrait {
    display:grid;place-items:center;
    background:repeating-linear-gradient(115deg,var(--lf-color-bg) 0 16px,var(--lf-color-surface) 16px 32px)
  }
  .player-record .person-stat-label dd {font:800 22px/1 var(--club-display)}
  .player-record .person-stat-label dt {font-size:14px;overflow-wrap:anywhere}
  :global(.public-site[data-experience="club"]) .staff-hero {
    display:grid;grid-template-columns:minmax(0,1.3fr) minmax(0,1fr);align-items:center;gap:24px;
    min-height:0;padding:clamp(22px,4vw,48px) var(--club-page-padding);
    background:linear-gradient(112deg,var(--lf-color-bg) 38%,transparent 80%),
      repeating-linear-gradient(112deg,var(--lf-color-surface) 0 30px,var(--lf-color-bg) 30px 60px);
    border-block-end:3px solid var(--lf-color-accent)
  }
  .staff-hero .staff-back {display:inline-flex;align-items:center;gap:8px;min-height:44px;color:var(--lf-color-text);margin-bottom:20px}
  .staff-hero .person-identity {min-width:0;padding:0;overflow-wrap:anywhere}
  .staff-hero .person-identity h1 {margin-block:10px;font:800 clamp(38px,5vw,76px)/1 var(--club-display)}
  .staff-hero .person-role {display:inline-block;background:var(--lf-color-accent);color:var(--lf-color-on-accent);font-weight:700;padding:6px 12px}
  .staff-hero .staff-country {display:inline-block;margin-inline-start:10px;color:var(--lf-color-muted)}
  .staff-hero .person-portrait {width:100%;height:clamp(190px,24vw,310px);display:grid;place-items:center;overflow:hidden;padding:0}
  .staff-hero .person-portrait :global(img) {width:100%;height:100%;min-height:0;object-fit:contain}
  .staff-hero .person-portrait :global(img[data-fallback="true"]) {width:65%;max-height:230px}
  .staff-stories {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,300px),1fr));gap:16px}
  .staff-content .staff-stories .person-story {margin:0;min-width:0;padding:22px;border-top:2px solid var(--lf-color-accent);background:var(--lf-color-surface);overflow-wrap:anywhere}
  .staff-stories .person-story p:not(.public-eyebrow),.staff-stories .person-story li {line-height:1.55}
  @media(max-width:640px) {
    :global(.public-site[data-experience="club"]) .staff-hero {grid-template-columns:1fr;gap:8px}
    .staff-hero .person-portrait {grid-row:1;height:210px}
    .staff-hero .person-portrait:has(:global(img[data-fallback="true"])) {display:none}
    .staff-hero .staff-back {margin-bottom:10px}
  }
  .player-hero-facts a { color: inherit; text-underline-offset: .22em; }
  @media (max-width: 1120px) {
    .player-hero-inner {
      grid-template-columns: minmax(0, 224px) minmax(0, 1fr) minmax(0, 185px);
      gap: 24px;
    }
  }
  @media (max-width: 850px) {
    .player-hero-inner {
      grid-template-columns: minmax(0, 1fr);
      justify-items: center;
      gap: 22px;
      padding-block: 28px 34px;
      text-align: center;
    }
    :global(.public-site) .player-profile-hero .person-portrait { width: min(224px, 100%); height: 288px; }
    :global(.public-site) .player-profile-hero .person-identity { align-items: center; width: 100%; }
    :global(.public-site) .player-profile-hero .person-number { font-size: 56px; }
    :global(.public-site) .player-profile-hero .person-identity h1 { font-size: clamp(30px, 8.6vw, 40px); text-align: left; }
    .player-hero-facts { grid-template-columns: repeat(2, minmax(0, 1fr)); max-width: 440px; }
    .player-record { width: min(100%, 440px); }
    .person-stat-line { text-align: left; }
    .player-sections a { padding-inline: 10px; }
  }
  @media (max-width: 600px) {
    :global(.public-site) .player-sections {padding-inline:6px;display:grid;grid-template-columns:repeat(auto-fit,minmax(88px,1fr))}
    .player-sections a {min-width:0;overflow-wrap:anywhere;font-size:15px;padding-inline:3px}
    .four-tabs .player-sections {grid-template-columns:repeat(2,minmax(0,1fr))}
    .four-tabs .player-content section[id].profile-panel {scroll-margin-block-start:calc(var(--public-header,64px) + 112px)}
    .player-hero-inner {
      grid-template-columns: minmax(76px,.55fr) minmax(0,1fr);
      align-items: center;
      justify-items: stretch;
      gap: 16px;
      text-align: start;
    }
    :global(.public-site) .player-profile-hero .person-portrait { width: 100%; height: auto; aspect-ratio: 3 / 4; }
    :global(.public-site) .player-profile-hero .person-identity { align-items: start; }
    .player-nameplate { display: grid; gap: 4px; }
    :global(.public-site) .player-profile-hero .person-number { font-size: 1.9rem; }
    :global(.public-site) .player-profile-hero .person-identity h1 { font-size: clamp(25px,6.7vw,39px); }
    .player-hero-facts { margin-block-start: 12px; gap: 8px 12px; }
    .player-hero-facts dd { font-size: .85rem; }
    .player-record { width: 100%; grid-column: 1 / -1; padding: 12px; }
    .person-stat-line { grid-template-columns: repeat(4, minmax(0,1fr)); gap: 8px; }
    .person-stat-label { flex-direction: column-reverse; gap: 4px; border: 0; }
    .person-stat-label dd { font: 800 1.5rem/1 var(--club-display); }
  }
  @media (max-width: 410px) {
    .person-stat-line { grid-template-columns: repeat(2, minmax(0,1fr)); gap: 14px; }
  }
</style>
