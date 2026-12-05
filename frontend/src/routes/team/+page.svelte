<script lang="ts">
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import {onMount} from 'svelte';
  import PublicImage from '../../lib/public/PublicImage.svelte';
  import PublicTeamMatchOverview from '../../lib/public/PublicTeamMatchOverview.svelte';
  import PublicMatchScheduleTable from '../../lib/public/PublicMatchScheduleTable.svelte';
  import PublicIcon from '../../lib/public/PublicIcon.svelte';
  import { publicImages } from '../../lib/public/images';
  import OrganizationSponsorStrip from '../../lib/public/OrganizationSponsorStrip.svelte';
  import Unavailable from '../../lib/public/Unavailable.svelte';
  import { greekDate, safePublicHref } from '../../lib/public/content';
  import { personPublicLink } from '../../lib/public/public-urls';
  import { isPublishedFirstTeam, matchesPublicClubTeam, publishedClubTeams, selectTeamGallery, selectTeamVenues } from '../../lib/public/team-scope';
  import { publishedCurrentSeason } from '../../lib/public/current-season';
  import type { TeamPageData, TeamTab } from '../../lib/public/sections-types';
  import WebsitePageBlocks from '../../lib/public/WebsitePageBlocks.svelte';
  import type {WebsiteBlock,WebsitePageLayout} from '../../lib/public/website-pages';
  let { data }: { data: TeamPageData & {editorialBlocks:WebsiteBlock[];editorialLayout:WebsitePageLayout|null} } = $props();
  let search = $state(''); let position = $state(''); let cupOnly = $state(false);
  const navigation: [TeamTab, string][] = [['overview','Η ΟΜΑΔΑ'],['roster','ΡΟΣΤΕΡ'],['staff','ΕΠΙΤΕΛΕΙΟ'],['schedule','ΠΡΟΓΡΑΜΜΑ'],['results','ΑΠΟΤΕΛΕΣΜΑΤΑ'],['statistics','ΣΤΑΤΙΣΤΙΚΑ'],['gallery','ΓΚΑΛΕΡΙ'],['venues','ΓΗΠΕΔΑ'],['standings','ΒΑΘΜΟΛΟΓΙΑ']];
  const title = $derived(navigation.find(([id]) => id === data.tab)?.[1] ?? 'Η ΟΜΑΔΑ');
  const isMatchView = $derived(data.tab === 'schedule' || data.tab === 'results');
  const selectedTeam = $derived((data.site?.teams ?? []).find(team => team.id === data.selectedTeamId));
  // Only a verified club team may contribute its own public hero image.
  // A neutral pitch is the safe fallback when no club banner is published.
  const teamHeadingPhoto = $derived(
    (selectedTeam?.organization_id === 'lefteria_fc' ? selectedTeam.banner_url : null) ||
    data.site?.club?.stadium_image_url || publicImages.pitch);

  const teamsCount = $derived(publishedClubTeams(data.site?.teams).length);
  // The legacy standings projection is First-Team-only. Do not present it
  // as Women's/Selected Team standings without an authoritative team scope.
  const isSelectedFirstTeam = $derived(isPublishedFirstTeam(selectedTeam));
  const firstTeamStandings = $derived(isSelectedFirstTeam
    ? (data.sections?.standings ?? []).filter(row=>row.organization_id==='lefteria_fc')
    : []);
  const withTeam = (path: string, id: string | null = data.selectedTeamId) =>
    id ? path + (path.includes('?') ? '&' : '?') + 'team_id=' + encodeURIComponent(id) : path;
  const tabPath=(tab:TeamTab)=>tab==='overview'?'/team':tab==='standings'?'/team/standings':'/team?tab='+tab;
  onMount(()=>{const followOldStandings=()=>{if(data.tab==='overview'&&window.location.hash==='#standings')window.location.replace(withTeam('/team/standings'));};followOldStandings();window.addEventListener('hashchange',followOldStandings);return()=>window.removeEventListener('hashchange',followOldStandings);});
  const matchesTeam = (teamId: string | null) => matchesPublicClubTeam(teamId,data.selectedTeamId,teamsCount);
  const fixtures = $derived((data.site?.fixtures ?? []).filter(item =>
    item.organization_id === 'lefteria_fc' && matchesTeam(item.team_id) &&
    (cupOnly
      ? /(?:κύπελλ|κυπελλ|cup)/i.test(item.competition ?? '')
      : data.tab === 'results' ? item.status === 'Completed'
      : data.tab === 'schedule' ? item.status !== 'Completed' : true)));
  const players = $derived((data.sections?.players ?? []).filter(row =>
    row.organization_id === 'lefteria_fc' && matchesTeam(row.team_id) &&
    (data.selectedTeamId !== null || row.team_type === 'First Team')));
  const staff = $derived((data.sections?.staff ?? []).filter(row =>
    row.organization_id === 'lefteria_fc' &&
    (!data.selectedTeamId || row.team_ids.includes(data.selectedTeamId) ||
      (teamsCount <= 1 && row.team_ids.length === 0))));
  const positions = $derived([...new Set(players.map(row => row.position).filter((value): value is string => !!value))]);
  const normalize = (value: string) => value.normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLocaleLowerCase('el-GR');
  const mapHref = (value: string | null | undefined) => value ? safePublicHref(value) : null;
  const filtered = $derived(players.filter(row => (!position || row.position === position) && normalize(row.name + ' ' + row.number).includes(normalize(search.trim()))));
  const rosterGroups = $derived.by(() => {
    const groups = new Map<string, typeof players>();
    for (const player of filtered) {
      const positionLabel = player.position || 'Χωρίς δημοσιευμένη θέση';
      const members = groups.get(positionLabel);
      if (members) members.push(player);
      else groups.set(positionLabel, [player]);
    }
    return groups;
  });
  const gallery = $derived(selectTeamGallery(data.sections?.gallery ?? [], players,
    data.selectedTeamId, isSelectedFirstTeam));
  const venues = $derived(selectTeamVenues(data.sections?.venues ?? [], fixtures,
    data.selectedTeamId, isSelectedFirstTeam));
  const competitions = $derived([...new Set(firstTeamStandings.map(row => row.competition))]);
  const currentSeason = $derived(publishedCurrentSeason(data.sections?.seasons, 'lefteria_fc'));
  const lastMatch = $derived([...fixtures]
    .filter(item => item.status === 'Completed' && item.home_score !== null && item.away_score !== null)
    .sort((a, b) => b.match_date.localeCompare(a.match_date) || b.id.localeCompare(a.id))[0] ?? null);
</script>
<svelte:head><title>{title} · {selectedTeam?.name ?? 'ΠΡΩΤΗ ΟΜΑΔΑ'} | ΛΕΥΤΕΡΙΑ FC</title><meta name="description" content={`${selectedTeam?.name ?? 'ΛΕΥΤΕΡΙΑ FC'} · Παίκτες, τεχνικό επιτελείο, πραγματικά στατιστικά, αγώνες και αποτελέσματα.`} /></svelte:head>
<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc" navigationGroups={data.navigationGroups} canonicalPath={data.tab==='standings'?'/team/standings':undefined}>
  <section class="public-page-heading team-heading" class:team-secondary-page={data.tab !== 'overview'}>
    {#if data.tab === 'overview'}
      <div class="team-heading-photo" aria-hidden="true" data-testid="team-heading-photo">
        <PublicImage src={teamHeadingPhoto} alt="" eager />
      </div>
    {/if}
    <div class="team-identity">
      {#if data.tab === 'overview'}
        {#if currentSeason}<p class="public-eyebrow" data-testid="team-current-season">Σεζόν {currentSeason.name}</p>{/if}
        <h1>{#if isSelectedFirstTeam || !selectedTeam}Πρώτη <span class="team-title-gold">ομάδα</span>{:else}{selectedTeam.name}{/if}</h1>
      {:else}
        <div class="team-breadcrumb">
          <a href={withTeam('/team')}>{selectedTeam?.name || 'Πρώτη ομάδα'}</a>
          {#if currentSeason}<span data-testid="team-current-season">Σεζόν {currentSeason.name}</span>{/if}
        </div>
        <h1>{title}</h1>
      {/if}
    </div>
    {#if teamsCount > 1}
      <nav class="public-team-selector" aria-label="Επίλεξε ομάδα" data-testid="public-team-selector">
        {#each (data.site?.teams ?? []).filter(team => team.organization_id === 'lefteria_fc') as team (team.id)}
          <a href={withTeam(tabPath(data.tab), team.id)}
            aria-current={team.id === data.selectedTeamId ? 'page' : undefined}
            data-testid="public-team-select">{team.name}</a>
        {/each}
      </nav>
    {/if}
    <nav class="public-subnav team-tabs" aria-label="Ενότητες ομάδας" data-testid="team-view-navigation">
      {#each navigation as [id,label] (id)}
        <a href={withTeam(tabPath(id))} aria-current={data.tab === id ? 'page' : undefined}>{label}</a>
      {/each}
    </nav>
  </section>
  {#if data.editorialBlocks?.length}
    <section class="public-section team-cms-region" aria-label="Δημοσιευμένες ενότητες ομάδας" data-testid="team-cms-region">
      <WebsitePageBlocks pageLayout={data.editorialLayout} blocks={data.editorialBlocks ?? []}/>
    </section>
  {/if}
  {#if !data.available}<Unavailable />{:else}<section class="public-section team-section">
    {#if data.tab === 'overview'}
      {#each (data.site?.teams ?? []).filter(team => team.id === data.selectedTeamId) as team (team.id)}<article class="public-team-overview">{#if team.banner_url}<PublicImage src={team.banner_url} alt="" />{/if}<div><p class="public-eyebrow">{team.level || 'ΛΕΥΤΕΡΙΑ FC'}</p><h2>{team.name}</h2>{#if team.description}<p class="preserve-lines">{team.description}</p>{/if}<a class="public-button" href={withTeam('/team?tab=roster')}>ΓΝΩΡΙΣΕ ΤΟΥΣ ΠΑΙΚΤΕΣ ↗</a></div></article>{/each}
      {#if lastMatch}
        <article class="team-last-match" data-testid="team-last-match">
          <h2>Τελευταιος Αγωνας</h2>
          <p><time datetime={lastMatch.match_date}>{greekDate(lastMatch.match_date)}</time>{#if lastMatch.venue} — {lastMatch.venue}{/if}</p>
          <p class="team-last-score"><span>{lastMatch.home_team}</span><strong>{lastMatch.home_score} - {lastMatch.away_score}</strong><span>{lastMatch.away_team}</span></p>
          <p>Τελικο Σκορ</p>
        </article>
      {/if}
    {:else if data.tab === 'standings'}
      <div id="standings" class="standings-anchor" data-testid="team-scoped-standings">
        {#if firstTeamStandings.length}
          {#each competitions as competition}
            <div class="section-heading"><h2>ΒΑΘΜΟΛΟΓΙΑ</h2><p>{competition}</p></div>
            <div class="table-scroll"><table>
              <caption class="sr-only">Βαθμολογία {competition} · {selectedTeam?.name ?? 'ΛΕΥΤΕΡΙΑ FC'}</caption>
              <thead><tr><th scope="col">ΟΜΑΔΑ</th><th scope="col">ΑΓ</th><th scope="col">Ν</th><th scope="col">Ι</th><th scope="col">Η</th><th scope="col">ΓΚΟΛ</th><th scope="col">Β</th></tr></thead>
              <tbody>{#each firstTeamStandings.filter(row=>row.competition===competition) as row (row.id)}
                <tr><th scope="row">{row.team_name}</th><td>{row.played}</td><td>{row.won}</td><td>{row.drawn}</td><td>{row.lost}</td><td>{row.goals_for}:{row.goals_against}</td><td class="points">{row.points}</td></tr>
              {/each}</tbody>
            </table></div>
          {/each}
        {:else}
          <p class="public-empty" data-testid="team-standings-unavailable">Δεν έχει δημοσιευτεί επιβεβαιωμένη βαθμολογία για αυτή την ομάδα.</p>
        {/if}
      </div>
    {/if}
    {#if isMatchView}
      <div class="team-match-tools">
        <button type="button" class="public-button public-button-outline" aria-pressed={cupOnly}
          onclick={() => cupOnly = !cupOnly} data-testid="match-cup-filter"><PublicIcon name="trophy" size={18}/> Αγώνες κυπέλλου</button>
      </div>
      {#if data.tab === 'schedule'}
        <PublicTeamMatchOverview {fixtures} standings={firstTeamStandings}
          site={data.site} teamId={data.selectedTeamId} clubName={data.site?.club?.name ?? 'ΛΕΥΤΕΡΙΑ FC'}
          clubLogo={data.site?.club?.logo_url ?? null} />
      {/if}
      <PublicMatchScheduleTable {fixtures} view={data.tab === 'results' ? 'results' : 'schedule'} clubName={selectedTeam?.name ?? data.site?.club?.name ?? 'ΛΕΥΤΕΡΙΑ FC'}
        clubLogo={data.site?.club?.logo_url ?? null} />
    {:else if data.tab === 'roster'}
      <div class="roster-intro"><div><p class="public-eyebrow">ΟΙ ΑΝΘΡΩΠΟΙ ΠΙΣΩ ΑΠΟ ΤΗ ΦΑΝΕΛΑ</p><h2>ΤΟ ΡΟΣΤΕΡ ΜΑΣ</h2><p data-testid="team-roster-season">Σεζον {currentSeason?.name ?? '—'}</p></div><span>{players.length} ΠΑΙΚΤΕΣ</span></div>
      <div class="roster-filters" role="search" aria-label="Αναζήτηση παικτών"><label>ΑΝΑΖΗΤΗΣΗ ΠΑΙΚΤΗ<input type="search" bind:value={search} placeholder="Όνομα ή αριθμός φανέλας" aria-controls="roster-results" /></label><label>ΘΕΣΗ<select bind:value={position} aria-controls="roster-results"><option value="">Όλες οι θέσεις</option>{#each positions as item}<option value={item}>{item}</option>{/each}</select></label>{#if search || position}<button type="button" class="roster-reset" onclick={() => { search = ''; position = ''; }}>ΚΑΘΑΡΙΣΜΟΣ ΦΙΛΤΡΩΝ</button>{/if}</div><p class="roster-count" role="status" aria-live="polite">{filtered.length} ΑΠΟ {players.length} ΠΑΙΚΤΕΣ</p>
      <div id="roster-results" class="team-roster-groups">
        {#each rosterGroups as [group, members] (group)}
          <section aria-label={group}>
            <h3 class="roster-position-name">{group}</h3>
            <div class="people-grid">
              {#each members as player (player.id)}
                <a class="person-card roster-player-card" href={withTeam(personPublicLink('player', player))}>
                  <div class="person-image">
                    <span class="shirt-number" aria-hidden="true">{player.number}</span>
                    <PublicImage src={player.image_url} alt="" />
                  </div>
                  <div class="person-card-copy">
                    <p><span>#{player.number} · {player.position || selectedTeam?.name || 'ΛΕΥΤΕΡΙΑ FC'}</span><span aria-hidden="true">↗</span></p>
                    <h4>{player.name}</h4>
                    <span class="profile-label">ΤΟ ΠΡΟΦΙΛ</span>
                  </div>
                </a>
              {/each}
            </div>
          </section>
        {:else}
          <p class="public-empty">{players.length ? 'Δεν βρέθηκαν παίκτες με αυτά τα φίλτρα.' : 'Δεν έχουν δημοσιευτεί παίκτες.'}</p>
        {/each}
      </div>
    {:else if data.tab === 'staff'}
      <div class="section-heading"><h2>ΤΕΧΝΙΚΟ ΕΠΙΤΕΛΕΙΟ</h2></div><div class="people-grid">{#each staff as person (person.id)}<a class="person-card" href={withTeam(personPublicLink('staff',person))}><div class="person-image"><PublicImage src={person.image_url} alt="" /></div><div class="person-card-copy"><p>{person.role}<span aria-hidden="true">↗</span></p><h3>{person.name}</h3><span class="profile-label">ΓΝΩΡΙΣΕ ΤΟ ΕΠΙΤΕΛΕΙΟ</span></div></a>{:else}<p class="public-empty">Δεν έχει δημοσιευτεί τεχνικό επιτελείο.</p>{/each}</div>
    {:else if data.tab === 'statistics'}
      <div class="section-heading"><h2>ΣΤΑΤΙΣΤΙΚΑ ΠΑΙΚΤΩΝ</h2></div><p class="table-description">Τα καταγεγραμμένα στοιχεία της ομάδας. Η παύλα σημαίνει ότι δεν υπάρχει καταγεγραμμένο στοιχείο.</p>
      {#if players.length}<div class="table-scroll"><table><caption class="sr-only">Στατιστικά παικτών {selectedTeam?.name ?? 'της ομάδας'}</caption><thead><tr><th scope="col">ΠΑΙΚΤΗΣ</th><th scope="col">ΣΥΜΜΕΤΟΧΕΣ</th><th scope="col">ΓΚΟΛ</th><th scope="col">ΑΣΙΣΤ</th><th scope="col">ΛΕΠΤΑ</th><th scope="col">ΚΙΤΡΙΝΕΣ</th><th scope="col">ΚΟΚΚΙΝΕΣ</th></tr></thead><tbody>{#each players as player (player.id)}<tr><th scope="row"><a href={withTeam(personPublicLink('player',player))}>{player.number} · {player.name} ↗</a></th><td>{player.statistics?.appearances ?? '—'}</td><td class="points">{player.statistics?.goals ?? '—'}</td><td>{player.statistics?.assists ?? '—'}</td><td>{player.statistics?.minutes_played ?? '—'}</td><td>{player.statistics?.yellow_cards ?? '—'}</td><td>{player.statistics?.red_cards ?? '—'}</td></tr>{/each}</tbody></table></div>{:else}<p class="public-empty">Δεν έχουν δημοσιευτεί στοιχεία παικτών.</p>{/if}
    {:else if data.tab === 'gallery'}
      <div class="section-heading"><h2>ΣΤΙΓΜΕΣ ΤΗΣ ΟΜΑΔΑΣ</h2></div><div class="gallery-grid">{#each gallery as image (image.id)}<figure><PublicImage src={image.image_url} alt={image.title} /><figcaption><p class="public-eyebrow">{image.category}</p><h3>{image.title}</h3>{#if image.description}<p>{image.description}</p>{/if}</figcaption></figure>{:else}<p class="public-empty">Δεν έχουν δημοσιευτεί φωτογραφίες.</p>{/each}</div>
    {:else if data.tab === 'venues'}
      <div class="section-heading"><h2>ΤΑ ΓΗΠΕΔΑ ΜΑΣ</h2></div><div class="venue-grid">{#each venues as venue (venue.id)}<article class="venue-card">{#if venue.image_url}<PublicImage src={venue.image_url} alt={venue.name} />{/if}<div><p class="public-eyebrow">{venue.is_home_ground ? 'Η ΕΔΡΑ ΜΑΣ' : 'ΓΗΠΕΔΟ'}</p><h3>{venue.name}</h3>{#if venue.address || venue.city}<p>{[venue.address,venue.city,venue.country].filter(Boolean).join(', ')}</p>{/if}<dl>{#if venue.surface}<div><dt>ΕΠΙΦΑΝΕΙΑ</dt><dd>{venue.surface}</dd></div>{/if}{#if venue.capacity !== null}<div><dt>ΧΩΡΗΤΙΚΟΤΗΤΑ</dt><dd>{venue.capacity}</dd></div>{/if}</dl>{#if mapHref(venue.map_url)}<a class="public-button public-button-outline" href={mapHref(venue.map_url)!} target="_blank" rel="noreferrer">ΧΑΡΤΗΣ ↗</a>{/if}</div></article>{:else}<p class="public-empty">Δεν έχουν δημοσιευτεί γήπεδα.</p>{/each}</div>
    {/if}
  </section>{/if}
  {#if isSelectedFirstTeam}
    <OrganizationSponsorStrip organization="lefteria_fc" sponsors={data.sections?.sponsors ?? []} />
  {/if}
</PublicShell>

<style>
  :global(.public-site[data-route="/team"]) .team-title-gold{color:var(--public-gold)}
  .team-last-match{margin-top:28px;padding:22px;border:1px solid var(--lf-color-border,#837448);background:var(--lf-color-surface,#101112)}
  .team-last-match h2{font:800 28px/1 'Fira Sans Extra Condensed',sans-serif;letter-spacing:.04em}
  .team-last-score{display:flex;gap:16px;align-items:center;justify-content:space-between;margin:14px 0;font-weight:700}
  .team-last-score strong{font:800 32px/1 'Fira Sans Extra Condensed',sans-serif}
  .public-team-selector{display:flex;gap:8px;flex-wrap:wrap;margin:20px 0 18px}
  .public-team-selector a{display:inline-flex;min-height:44px;align-items:center;
    padding:9px 15px;border:1px solid var(--lf-color-border,#837448);border-radius:6px;
    color:var(--public-gold);background:var(--lf-color-surface,#101112);font-size:14px;font-weight:700}
  .public-team-selector a[aria-current="page"]{background:var(--public-gold);color:var(--public-black);border-color:var(--public-gold)}
  .public-team-selector a:focus-visible{outline:2px solid var(--public-gold);outline-offset:3px}

  :global(.public-site[data-experience="club"]) .team-heading {
    display:flex;
    flex-direction:column;
    justify-content:flex-end;
    isolation:isolate;
    position:relative;
    min-height:clamp(300px,32vw,460px);
    padding:var(--club-gutter) var(--public-page-inset, max(var(--club-page-padding), calc((100% - var(--club-page-width)) / 2))) 0;
    border-bottom:1px solid var(--lf-color-border);
    background:var(--lf-color-bg);
  }
  :global(.public-site[data-experience="club"]) .team-secondary-page {
    min-height:0;
    padding-block-start:clamp(24px,4vw,42px);
    background:linear-gradient(110deg,var(--lf-color-surface),var(--lf-color-bg) 77%);
  }
  .team-identity {
    display:grid;
    align-content:end;
    min-height:0;
    gap:10px;
    padding-block-end:clamp(26px,4vw,48px);
    overflow-wrap:anywhere;
  }
  :global(.public-site[data-experience="club"]) .team-heading .team-identity h1 {
    margin:0;
    font:800 clamp(43px,6.6vw,84px)/.94 var(--club-display);
    text-wrap:balance;
  }
  :global(.public-site[data-experience="club"]) .team-secondary-page .team-identity h1 {
    font-size:clamp(36px,5vw,64px);
  }
  .team-breadcrumb {display:flex;flex-wrap:wrap;gap:8px 18px;font-size:14px;color:var(--lf-color-muted);width:fit-content;padding-top:8px;border-top:2px solid var(--lf-color-accent)}
  .team-breadcrumb a {font-weight:700;color:var(--lf-color-link)}
  .team-heading-photo {
    position:absolute;
    inset:0;
    z-index:-1;
    overflow:hidden;
    pointer-events:none;
  }
  .team-heading-photo::after {
    content:"";
    position:absolute;
    inset:0;
    background:linear-gradient(90deg, var(--lf-color-bg), color-mix(in srgb,var(--lf-color-bg) 76%,transparent) 42%, transparent),
      linear-gradient(0deg,var(--lf-color-bg),transparent 82%);
  }
  .team-heading-photo :global(img) {width:100%;height:100%;object-fit:cover;object-position:center 55%}
  .team-heading-photo :global(img[data-fallback="true"]) {
    width:min(45%,400px);
    margin-inline-start:auto;
    padding:14px;
    opacity:.42;
    object-fit:contain;
  }
  :global(.public-site[data-experience="club"]) .team-heading .team-tabs {
    gap:3px;
    overflow-x:auto;
    border:0;
    border-block-start:1px solid var(--lf-color-border);
    padding:0;
    min-height:48px;
    align-items:stretch;
  }
  :global(.public-site[data-experience="club"]) .team-heading .team-tabs a {
    flex:none;
    display:inline-flex;
    align-items:center;
    padding:12px clamp(10px,1.3vw,20px);
    min-height:46px;
    border-block-end:2px solid transparent;
    background:transparent;
    color:var(--lf-color-text);
  }
  :global(.public-site[data-experience="club"]) .team-heading .team-tabs a[aria-current] {
    border-color:var(--lf-color-accent);
    color:var(--lf-color-link);
  }
  :global(.public-site[data-experience="club"]) .team-heading .team-tabs a:focus-visible {outline-offset:-3px}
  .team-match-tools {display:flex;justify-content:flex-end;margin-bottom:16px}
  .team-roster-groups {display:grid;gap:clamp(24px,4vw,48px)}
  .roster-position-name {
    border-block-start:2px solid var(--lf-color-accent);
    padding-block-start:10px;
    margin:0 0 15px;
    font:800 clamp(24px,3vw,40px)/1 var(--club-display);
  }
  .roster-player-card .person-image {
    background:linear-gradient(130deg,var(--lf-color-surface),var(--lf-color-bg));
  }
  .roster-player-card .person-card-copy h4 {font:800 clamp(18px,2.1vw,28px)/1.1 var(--club-display);overflow-wrap:anywhere}
  .roster-player-card .person-card-copy p {gap:8px;overflow-wrap:anywhere}
  :global(.public-site[data-experience="club"]) .team-match-tools button[aria-pressed="true"] {
    background:var(--lf-color-accent);
    color:var(--lf-color-on-accent);
    border-color:var(--lf-color-accent);
  }
  @media(max-width:767px) {
    :global(.public-site[data-experience="club"]) .team-heading {min-height:290px}
    :global(.public-site[data-experience="club"]) .team-secondary-page { min-height:0; }
    .team-heading-photo :global(img) {object-position:68% center}
  }
</style>
