<script lang="ts">
  import PublicImage from './PublicImage.svelte';
  import PublicIcon from './PublicIcon.svelte';
  import PlayerStatistics from './PlayerStatistics.svelte';
  import type { PublicSections, SectionPlayer, SectionStaff } from './sections-types';
  let { player, staff, gallery = [], season = null, returnTeamId = null }: {
    player?: SectionPlayer; staff?: SectionStaff; gallery?: PublicSections['gallery'];
    season?: string | null; returnTeamId?: string | null
  } = $props();
  const person = $derived(player ?? staff!);
  const nameParts=$derived(person.name.trim().split(/\s+/));
  const isAcademyPlayer = $derived(player?.organization_id === 'lefteria_fc_academy');
  const isAcademyStaff = $derived(staff?.organization_id === 'lefteria_fc_academy');
  const publishedStats = $derived([
    {label:'Συμμετοχές',value:player?.statistics?.appearances},
    {label:'Γκολ',value:player?.statistics?.goals},
    {label:'Ασίστ',value:player?.statistics?.assists},
    {label:'Λεπτά',value:player?.statistics?.minutes_played}
  ].filter(item => item.value !== null && item.value !== undefined && item.value !== ''));
  const clubTeamLabel = $derived(
    player?.team_type === 'First Team' ? 'ΠΡΩΤΗ ΟΜΑΔΑ'
      : player?.team_type === 'Women' ? 'ΓΥΝΑΙΚΕΙΑ ΟΜΑΔΑ'
      : player?.team_type === 'Selected' ? 'ΕΠΙΛΕΓΜΕΝΗ ΟΜΑΔΑ'
      : player?.team_type || 'ΟΜΑΔΑ'
  );
  const teamQuery = $derived(returnTeamId &&
    (player?.organization_id === 'lefteria_fc' && player.team_id === returnTeamId ||
      staff?.organization_id === 'lefteria_fc' && staff.team_ids.includes(returnTeamId))
      ? '&team_id=' + encodeURIComponent(returnTeamId) : '');
  const facts = $derived(player ? [['ΘΕΣΗ', player.position], ['ΗΛΙΚΙΑ', player.age], ['ΕΘΝΙΚΟΤΗΤΑ', player.nationality], ['ΥΨΟΣ', player.height], ['ΒΑΡΟΣ', player.weight], ['ΠΟΔΙ', player.preferred_foot]] : [['ΡΟΛΟΣ', staff?.role], ['ΕΘΝΙΚΟΤΗΤΑ', staff?.nationality]]);
  let shareStatus=$state('');
  async function shareProfile(){
    const url=window.location.href;
    try{
      if(navigator.share){await navigator.share({title:person.name,text:`ΛΕΥΤΕΡΙΑ FC · ${person.name}`,url});shareStatus='';return;}
      await navigator.clipboard.writeText(url);shareStatus='Ο σύνδεσμος αντιγράφηκε.';
    }catch(error){
      if(error instanceof DOMException&&error.name==='AbortError')return;
      shareStatus='Δεν ήταν δυνατή η κοινοποίηση. Αντέγραψε τον σύνδεσμο από τη γραμμή διεύθυνσης.';
    }
  }
</script>
{#if player}
  <nav class="person-breadcrumbs" aria-label="Διαδρομή προφίλ">
    <a href="/">ΑΡΧΙΚΗ</a><span aria-hidden="true">/</span>
    <a href={isAcademyPlayer ? '/academy/groups' : '/team?tab=roster'+teamQuery}>
      {isAcademyPlayer ? 'ΑΚΑΔΗΜΙΑ' : 'ΠΡΩΤΗ ΟΜΑΔΑ'}
    </a><span aria-hidden="true">/</span>
    <span aria-current="page">{person.name}</span>
  </nav>
{/if}
<section class="person-hero" class:player-profile-hero={!!player} data-testid={player ? "player-hero" : undefined}>
  <div class="person-identity"><p class="public-eyebrow">ΛΕΥΤΕΡΙΑ FC · {player ? (isAcademyPlayer ? 'ΑΚΑΔΗΜΙΑ' : clubTeamLabel) : 'ΤΕΧΝΙΚΟ ΕΠΙΤΕΛΕΙΟ'}</p>{#if player}<span class="person-number" aria-label={`Αριθμός φανέλας ${player.number}`}>{player.number}</span>{/if}<h1 data-testid={player ? 'player-name' : undefined}>
  {#if player}
    {#if nameParts.length>1}<span>{nameParts.slice(0,-1).join(' ')}</span>{/if}
    <span class="person-name-highlight">{nameParts.at(-1)}</span>
  {:else}{person.name}{/if}
</h1>{#if player?.position || staff?.role}<p class="person-role">{player?.position ?? staff?.role}</p>{/if}
    {#if player}<button class="person-share" type="button" onclick={() => void shareProfile()} aria-label={`Κοινοποίηση προφίλ ${person.name}`} data-testid="player-share"><PublicIcon name="external" size={17}/> ΚΟΙΝΟΠΟΙΗΣΗ</button>{/if}
    {#if shareStatus}<p class="person-share-status" role="status">{shareStatus}</p>{/if}
    <a class="public-button public-button-outline" href={isAcademyPlayer || isAcademyStaff ? '/academy/groups' : (player ? '/team?tab=roster' + teamQuery : '/team?tab=staff' + teamQuery)}>← {isAcademyPlayer || isAcademyStaff ? 'Τα τμήματα της Ακαδημίας' : (player ? 'Όλο το ρόστερ' : 'Το επιτελείο')}</a></div>
  <div class="person-portrait" data-testid={player ? 'player-hero-photo' : undefined}><PublicImage src={person.image_url} alt={person.name} eager /></div>
  {#if publishedStats.length}
    <aside class="person-stat-bars" data-testid="player-stat-bars" aria-label="Δημοσιευμένα στατιστικά παίκτη">
      <dl class="person-stat-line">
        {#each publishedStats as item (item.label)}
          <div class="person-stat-label"><dt>{item.label}</dt><dd>{item.value}</dd></div>
        {/each}
      </dl>
    </aside>
  {/if}
</section>
{#if player}
  <nav class="profile-links" aria-label="Ενότητες προφίλ">
    <a href="#player-overview">Επισκόπηση</a>
    <a href="#player-statistics">Στατιστικά</a>
    {#if player.bio || player.previous_clubs.length}<a href="#player-biography">Βιογραφικό</a>{/if}
    {#if gallery.length}<a href="#player-gallery">Φωτογραφίες</a>{/if}
  </nav>
{/if}
<section id="player-overview" class="public-section person-content">
  <dl class="person-facts">{#if season}<div><dt>Σεζόν</dt><dd>{season}</dd></div>{/if}{#each facts as [label, value]}{#if value !== null && value !== undefined && value !== ''}<div><dt>{label}</dt><dd>{value}</dd></div>{/if}{/each}</dl>
  {#if player}<section id="player-statistics"><h2>ΣΤΑΤΙΣΤΙΚΑ</h2><PlayerStatistics statistics={player.statistics} />{#if !isAcademyPlayer}<a href={'/team?tab=statistics' + teamQuery}>Στατιστικά ομάδας →</a>{/if}</section>{/if}
  {#if person.bio}<section id={player ? 'player-biography' : undefined} class="person-story"><p class="public-eyebrow">ΤΟ ΠΡΟΦΙΛ</p><h2>ΓΝΩΡΙΣΕ ΤΟΝ {player ? 'ΠΑΙΚΤΗ' : 'ΑΝΘΡΩΠΟ'}</h2><p class="preserve-lines">{person.bio}</p></section>{/if}
  {#if player?.previous_clubs.length}<section id={player.bio ? undefined : 'player-biography'} class="person-story"><h2>ΠΡΟΗΓΟΥΜΕΝΕΣ ΟΜΑΔΕΣ</h2><ul>{#each player.previous_clubs as club}<li>{club.club_name}</li>{/each}</ul></section>{/if}
    {#if gallery.length}
    <section class="person-story" id="player-gallery"><h2>Φωτογραφίες</h2>
      <div class="player-gallery">{#each gallery as photo (photo.id)}
        <figure><PublicImage src={photo.image_url} alt={photo.title} /><figcaption>{photo.title}</figcaption></figure>
      {/each}</div>
    </section>
  {/if}
  {#if staff?.qualifications.length}<section class="person-story"><h2>ΠΡΟΣΟΝΤΑ</h2><ul>{#each staff.qualifications as item}<li>{item}</li>{/each}</ul></section>{/if}
  {#if staff?.badges.length}<section class="person-story"><h2>ΔΙΠΛΩΜΑΤΑ</h2><ul>{#each staff.badges as item}<li>{item}</li>{/each}</ul></section>{/if}
  {#if staff?.coaching_philosophy}<section class="person-story"><h2>ΦΙΛΟΣΟΦΙΑ</h2><p class="preserve-lines">{staff.coaching_philosophy}</p></section>{/if}
  {#if staff?.previous_experience.length}<section class="person-story"><h2>ΕΜΠΕΙΡΙΑ</h2>{#each staff.previous_experience as item}<p>{[item.club,item.role,item.years].filter(Boolean).join(' · ')}</p>{/each}</section>{/if}
</section>

<style>
  .person-breadcrumbs{display:flex;gap:10px;align-items:center;flex-wrap:wrap;
    padding:14px clamp(20px,4vw,58px);font-size:12px;color:var(--lf-color-muted,#bbbbbb);background:var(--lf-color-bg,#080909)}
  .person-breadcrumbs a{color:var(--public-gold);text-decoration:none}
  .person-breadcrumbs a:focus-visible{outline:2px solid var(--public-gold);outline-offset:4px}
  :global(.public-site) .person-name-highlight{display:block;color:var(--public-gold)}
  :global(.public-site) .player-profile-hero {
    grid-template-columns:minmax(210px,.72fr) minmax(0,1.35fr) minmax(190px,.72fr);
    align-items:stretch;gap:0 clamp(16px,2.4vw,38px);
    padding:clamp(20px,3vw,42px) var(--club-page-padding) 0;
    min-height:0;max-width:100%;background:
      radial-gradient(ellipse at 74% 84%,color-mix(in srgb,var(--lf-color-accent) 15%,transparent),transparent 60%),
      var(--lf-color-bg);
  }
  :global(.public-site) .player-profile-hero .person-portrait{
    grid-column:1;grid-row:1;padding:0;background:transparent;align-self:end;min-width:0;
  }
  :global(.public-site) .player-profile-hero .person-portrait :global(img){
    width:100%;height:clamp(250px,25vw,370px);object-fit:contain;object-position:center bottom;
  }
  :global(.public-site) .player-profile-hero .person-portrait :global(img[data-fallback="true"]){
    height:160px;margin-block-end:clamp(30px,8vw,96px);object-position:center;
  }
  :global(.public-site) .player-profile-hero .person-identity{
    grid-column:2;grid-row:1;min-width:0;padding:12px 0 24px;align-items:flex-start;justify-content:center;
  }
  :global(.public-site) .player-profile-hero .person-number{
    position:static;z-index:auto;color:var(--public-gold);
    font:800 clamp(44px,6.6vw,105px)/.87 var(--club-display);
  }
  :global(.public-site) .player-profile-hero .person-identity h1{
    font:800 clamp(38px,6vw,91px)/.92 var(--club-display);
    margin:8px 0 12px;text-transform:uppercase;
    overflow-wrap:anywhere;
  }
  :global(.public-site) .player-profile-hero .person-role{
    margin:0 0 20px;color:var(--public-gold);font-weight:700;font-size:16px;
  }
  :global(.public-site) .player-profile-hero .person-stat-bars{
    grid-column:3;grid-row:1;min-width:0;align-self:center;
    border-block-start:0;border-inline-start:1px solid var(--lf-color-border);
  }
  .person-stat-line {display:grid;grid-template-columns:minmax(0,1fr);margin:0;background:transparent}
  .person-stat-label {display:flex;align-items:center;justify-content:space-between;gap:10px;padding:12px 0 12px 18px;border:0;border-block-end:1px solid var(--lf-color-border)}
  .person-stat-label dt {color:var(--lf-color-muted);font-size:12px;overflow-wrap:anywhere}
  .person-stat-label dd {margin:0;color:var(--public-gold);font:800 clamp(24px,3vw,34px)/1.07 var(--club-display);font-variant-numeric:tabular-nums}
  .person-share {display:inline-flex;align-items:center;gap:8px;min-height:44px;padding:10px 14px;border:1px solid var(--lf-color-border);background:transparent;color:var(--lf-color-text);font-weight:800;cursor:pointer;}
  .person-share:hover {border-color:var(--lf-color-accent);color:var(--lf-color-accent);}
  .person-share-status {margin:0;color:var(--lf-color-muted);font-size:13px;}
  @media(max-width:650px){
    :global(.public-site) .player-profile-hero{grid-template-columns:minmax(0,1fr);padding-block-start:18px;gap:0}
    :global(.public-site) .player-profile-hero .person-portrait{grid-area:1/1;justify-self:center;width:min(100%,250px)}
    :global(.public-site) .player-profile-hero .person-portrait :global(img){height:220px}
    :global(.public-site) .player-profile-hero .person-portrait :global(img[data-fallback="true"]){height:96px;margin-bottom:12px}
    :global(.public-site) .player-profile-hero .person-identity{grid-area:2/1;align-items:flex-start;padding:12px 0 20px}
    :global(.public-site) .player-profile-hero .person-identity h1{font-size:clamp(32px,9vw,42px)}
    :global(.public-site) .player-profile-hero .person-stat-bars{grid-area:3/1;border-inline-start:0;border-block-start:1px solid var(--lf-color-border);}
    .person-stat-label {padding-inline:0;}
  }
</style>
