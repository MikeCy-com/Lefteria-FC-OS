<script lang="ts">
  import PublicSectionHeading from '../../lib/public/PublicSectionHeading.svelte';
  import PublicShell from '../../lib/public/PublicShell.svelte';
  import { publicImages } from '../../lib/public/images';
  import {onMount} from 'svelte';
  import PublicImage from '../../lib/public/PublicImage.svelte';
  import PublicTeamMatchOverview from '../../lib/public/PublicTeamMatchOverview.svelte';
  import PublicMatchScheduleTable from '../../lib/public/PublicMatchScheduleTable.svelte';
  import PublicIcon from '../../lib/public/PublicIcon.svelte';
  import OrganizationSponsorStrip from '../../lib/public/OrganizationSponsorStrip.svelte';
  import Unavailable from '../../lib/public/Unavailable.svelte';
  import { greekDate, safePublicHref } from '../../lib/public/content';
  import { personPublicLink, fixturePublicLink } from '../../lib/public/public-urls';
  import TeamCrest from '../../lib/public/TeamCrest.svelte';
  import { defaultPublicClubTeam, isPublishedFirstTeam, matchesPublicClubTeam, publishedClubTeams, selectTeamGallery, selectTeamVenues, withPublishedTeam } from '../../lib/public/team-scope';
  import { publishedCurrentSeason } from '../../lib/public/current-season';
  import type { TeamPageData, TeamTab } from '../../lib/public/sections-types';
  import WebsitePageBlocks from '../../lib/public/WebsitePageBlocks.svelte';
  import type {WebsiteBlock,WebsitePageLayout} from '../../lib/public/website-pages';
  let { data }: { data: TeamPageData & {editorialBlocks:WebsiteBlock[];editorialLayout:WebsitePageLayout|null;nativeSectionOrder:string[]} } = $props();
  let search = $state(''); let position = $state(''); let cupOnly = $state(false);
  const navigation: [TeamTab, string][] = [['overview','Η ΟΜΑΔΑ'],['roster','ΡΟΣΤΕΡ'],['staff','ΕΠΙΤΕΛΕΙΟ'],['schedule','ΠΡΟΓΡΑΜΜΑ'],['results','ΑΠΟΤΕΛΕΣΜΑΤΑ'],['statistics','ΣΤΑΤΙΣΤΙΚΑ'],['gallery','ΓΚΑΛΕΡΙ'],['venues','ΓΗΠΕΔΑ'],['standings','ΒΑΘΜΟΛΟΓΙΑ']];
  const title = $derived(navigation.find(([id]) => id === data.tab)?.[1] ?? 'Η ΟΜΑΔΑ');
  const teamSectionOrder = $derived(data.nativeSectionOrder?.length
    ? data.nativeSectionOrder : ['editorial','team-content','sponsors']);
  const isMatchView = $derived(data.tab === 'schedule' || data.tab === 'results');
  const clubTeams = $derived(publishedClubTeams(data.site?.teams));
  const selectedTeam = $derived(clubTeams.find(team => team.id === data.selectedTeamId));
  const teamName = $derived(selectedTeam?.name || data.site?.club?.name || 'ΛΕΥΤΕΡΙΑ FC');
  // Only a verified club team or club profile may contribute published media.
  // Missing artwork stays neutral instead of borrowing generic stock art.
  const teamHeadingPhoto = $derived(
    (selectedTeam?.organization_id === 'lefteria_fc' ? selectedTeam.banner_url : null) ||
    data.site?.club?.stadium_image_url || null);

  const teamsCount = $derived(publishedClubTeams(data.site?.teams).length);
  // The legacy standings projection is First-Team-only. Do not present it
  // as Women's/Selected Team standings without an authoritative team scope.
  const isSelectedFirstTeam = $derived(isPublishedFirstTeam(selectedTeam));
  const firstTeamStandings = $derived(isSelectedFirstTeam
    ? (data.sections?.standings ?? []).filter(row=>row.organization_id==='lefteria_fc')
    : []);
  const withTeam = (path: string, id: string | null = data.selectedTeamId) => {
    if (id === null) return path;
    const team=clubTeams.find(row=>row.id===id);
    if (!team) return undefined;
    return withPublishedTeam(path,team) ?? (team===defaultPublicClubTeam(clubTeams) ? path : undefined);
  };
  const selectableTeams=$derived(clubTeams.filter(team=>withTeam('/team',team.id)!==undefined));
  const tabPath=(tab:TeamTab)=>tab==='overview'?'/team':tab==='standings'?'/team/standings':'/team?tab='+tab;
  function profileInTeam(kind: 'player' | 'staff', row: Parameters<typeof personPublicLink>[1]) {
    const path = personPublicLink(kind,row);
    return path ? withTeam(path) : undefined;
  }
  onMount(()=>{const followOldStandings=()=>{const destination=withTeam('/team/standings'); if(destination&&data.tab==='overview'&&window.location.hash==='#standings')window.location.replace(destination);};followOldStandings();window.addEventListener('hashchange',followOldStandings);return()=>window.removeEventListener('hashchange',followOldStandings);});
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
  const recentResults = $derived([...fixtures].filter(item=>item.status==='Completed')
    .sort((a,b)=>b.match_date.localeCompare(a.match_date)||b.id.localeCompare(a.id)).slice(0,4));
  const nextFixture = $derived([...fixtures].filter(item=>item.status!=='Completed')
    .sort((a,b)=>a.match_date.localeCompare(b.match_date)||a.id.localeCompare(b.id))[0]??null);
  const overviewPlayers = $derived(players.slice(0,8));
  const overviewStaff = $derived(staff.slice(0,3));
  const recordedTotals = $derived.by(()=>{
    const values=players.map(player=>player.statistics).filter(Boolean);
    const sum=(key:'appearances'|'goals'|'assists'|'minutes_played')=>{
      const available=values.map(value=>value?.[key]).filter((value):value is number=>typeof value==='number');
      return available.length?available.reduce((total,value)=>total+value,0):null;
    };
    return {appearances:sum('appearances'),goals:sum('goals'),assists:sum('assists'),minutes:sum('minutes_played')};
  });
</script>
<svelte:head><title>{title} · {selectedTeam?.name ?? 'ΠΡΩΤΗ ΟΜΑΔΑ'} | ΛΕΥΤΕΡΙΑ FC</title><meta name="description" content={`${selectedTeam?.name ?? 'ΛΕΥΤΕΡΙΑ FC'} · Παίκτες, τεχνικό επιτελείο, πραγματικά στατιστικά, αγώνες και αποτελέσματα.`} /></svelte:head>
<PublicShell site={data.site} branding={data.branding} organization="lefteria_fc" navigationGroups={data.navigationGroups} canonicalPath={data.tab==='standings'?'/team/standings':undefined}>
  {#snippet children()}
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
    {#if selectableTeams.length > 1}
      <nav class="public-team-selector" aria-label="Επίλεξε ομάδα" data-testid="public-team-selector">
        {#each selectableTeams as team (team.id)}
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
  {#snippet teamEditorial()}
  {#if data.editorialBlocks?.length}
    <section class="public-section team-cms-region" aria-label="Δημοσιευμένες ενότητες ομάδας" data-testid="team-cms-region">
      <WebsitePageBlocks pageLayout={data.editorialLayout} blocks={data.editorialBlocks ?? []} editorial/>
    </section>
  {/if}
  {/snippet}
  {#snippet teamContent()}
  {#if !data.available || (!data.sectionsAvailable && !isMatchView)}<Unavailable />{:else}<section class="public-section team-section" data-native-section="team-content">
    {#if data.tab === 'overview'}
      {#if selectedTeam}{@const team=selectedTeam}<article class="public-team-overview">{#if team.banner_url}<PublicImage src={team.banner_url} alt="" />{/if}<div><PublicSectionHeading eyebrow={team.level || data.site?.club?.name || 'ΛΕΥΤΕΡΙΑ FC'} title={team.name} />{#if team.description}<p class="preserve-lines">{team.description}</p>{/if}<a class="public-button" href={withTeam('/team?tab=roster')}>ΓΝΩΡΙΣΕ ΤΟΥΣ ΠΑΙΚΤΕΣ ↗</a></div></article>{/if}
      {#if !selectedTeam?.description && data.site?.club?.description}<p class="team-overview-description">{data.site.club.description}</p>{/if}
      <div class="team-overview-grid" data-testid="team-overview-sections">
        {#if lastMatch}<article class="team-overview-card team-overview-last-match" data-testid="team-last-match">
          <div class="team-overview-card-heading">
            <PublicSectionHeading eyebrow={lastMatch.competition || teamName} title="ΤΕΛΕΥΤΑΙΟΣ ΑΓΩΝΑΣ" />
            <a href={withTeam('/team?tab=results')}>ΟΛΑ ΤΑ ΑΠΟΤΕΛΕΣΜΑΤΑ ↗</a></div>
          {#if lastMatch}
            <p><time datetime={lastMatch.match_date}>{greekDate(lastMatch.match_date)}</time>{#if lastMatch.venue} · {lastMatch.venue}{/if}</p>
            <a class="team-last-score" href={fixturePublicLink(lastMatch)}><span>{lastMatch.home_team}</span><strong>{lastMatch.home_score} - {lastMatch.away_score}</strong><span>{lastMatch.away_team}</span></a>
            <p class="team-match-status">ΤΕΛΙΚΟ ΣΚΟΡ</p>
          {:else}<p class="team-overview-empty">Δεν υπάρχουν δημοσιευμένοι ολοκληρωμένοι αγώνες.</p>{/if}
        </article>{/if}
        <article class="team-overview-card team-overview-roster" data-testid="team-overview-roster">
          <div class="team-overview-card-heading">
            <PublicSectionHeading eyebrow={teamName} title="ΡΟΣΤΕΡ" />
            <a href={withTeam('/team?tab=roster')}>ΟΛΟΙ ΟΙ ΠΑΙΚΤΕΣ ↗</a></div>
          {#if overviewPlayers.length}
            <ul class="team-overview-roster-list" aria-label="Προεπισκόπηση ρόστερ">
              {#each overviewPlayers as player (player.id)}
                <li><a href={profileInTeam('player',player)} class="team-overview-player">
                  <span class="team-overview-player-number">{player.number}</span>
                  <PublicImage src={player.image_url} alt="" eager={false}/>
                  <strong>{player.name}</strong><span>{player.position??'—'}</span>
                </a></li>
              {/each}
            </ul>
          {:else}<p class="team-overview-empty">Δεν έχουν δημοσιευτεί παίκτες.</p>{/if}
        </article>
        <article class="team-overview-card" data-testid="team-overview-next-match">
          <div class="team-overview-card-heading">
            <PublicSectionHeading eyebrow={nextFixture?.competition || teamName} title="ΕΠΟΜΕΝΟΣ ΑΓΩΝΑΣ" />
            <a href={withTeam('/team?tab=schedule')}>ΠΡΟΓΡΑΜΜΑ ↗</a></div>
          {#if nextFixture}
            <p><time datetime={nextFixture.match_date}>{greekDate(nextFixture.match_date)}{nextFixture.match_time ? ' · ' + nextFixture.match_time : ''}</time>{#if nextFixture.venue} · {nextFixture.venue}{/if}</p>
            {@const matchHref = fixturePublicLink(nextFixture)}
            <a href={matchHref ?? withTeam('/team?tab=schedule')} class="team-match-link" data-testid="team-next-match-details">
              <div class="team-next-match-score">
                <div><TeamCrest name={nextFixture.home_team} logo={nextFixture.home_team_logo} clubName={teamName} clubLogo={data.site?.club?.logo_url} />{nextFixture.home_team}</div>
                <strong>VS</strong>
                <div><TeamCrest name={nextFixture.away_team} logo={nextFixture.away_team_logo} clubName={teamName} clubLogo={data.site?.club?.logo_url} />{nextFixture.away_team}</div>
              </div>
              <span>{matchHref ? 'Λεπτομέρειες αγώνα' : 'Πρόγραμμα αγώνων'} <PublicIcon name="arrow" size={16} /></span>
            </a>
          {:else}<p class="team-overview-empty">Δεν υπάρχει δημοσιευμένος επόμενος αγώνας.</p>{/if}
        </article>
        <article class="team-overview-card" data-testid="team-overview-results">
          <div class="team-overview-card-heading">
            <PublicSectionHeading eyebrow={teamName} title="ΠΡΟΣΦΑΤΑ ΑΠΟΤΕΛΕΣΜΑΤΑ" />
            <a href={withTeam('/team?tab=results')}>ΟΛΟΙ ΟΙ ΑΓΩΝΕΣ ↗</a></div>
          {#if recentResults.length}
            <ul class="team-overview-results-list">{#each recentResults as fixture (fixture.id)}
              <li><a href={fixturePublicLink(fixture)}><time datetime={fixture.match_date}>{greekDate(fixture.match_date)}</time><span>{fixture.home_team}</span><strong>{fixture.home_score}–{fixture.away_score}</strong><span>{fixture.away_team}</span></a></li>
            {/each}</ul>
          {:else}<p class="team-overview-empty">Δεν έχουν δημοσιευτεί αποτελέσματα.</p>{/if}
        </article>
        <article class="team-overview-card" data-testid="team-overview-standings">
          <div class="team-overview-card-heading">
            <PublicSectionHeading eyebrow={competitions.length === 1 ? competitions[0] : teamName} title="ΒΑΘΜΟΛΟΓΙΑ" />
            <a href={withTeam('/team/standings')}>ΠΛΗΡΗΣ ΒΑΘΜΟΛΟΓΙΑ ↗</a></div>
          {#if firstTeamStandings.length}
            <div class="team-overview-table-wrap"><table><caption class="sr-only">Προεπισκόπηση βαθμολογίας {selectedTeam?.name??'Πρώτης ομάδας'}</caption>
              <thead><tr><th scope="col">#</th><th scope="col">ΟΜΑΔΑ</th><th scope="col">ΑΓ</th><th scope="col">Β</th></tr></thead>
              <tbody>{#each firstTeamStandings.slice(0,5) as row,index (row.id)}<tr><td>{index+1}</td><th scope="row">{row.team_name}</th><td>{row.played}</td><td>{row.points}</td></tr>{/each}</tbody>
            </table></div>
          {:else}<p class="team-overview-empty">Δεν έχει δημοσιευτεί βαθμολογία.</p>{/if}
        </article>
        <article class="team-overview-card team-overview-statistics" data-testid="team-overview-statistics">
          <div class="team-overview-card-heading">
            <PublicSectionHeading eyebrow={teamName} title="ΣΤΑΤΙΣΤΙΚΑ ΟΜΑΔΑΣ" />
            <a href={withTeam('/team?tab=statistics')}>ΣΤΑΤΙΣΤΙΚΑ ↗</a></div>
          <dl>{#each [['ΣΥΜΜΕΤΟΧΕΣ',recordedTotals.appearances],['ΓΚΟΛ',recordedTotals.goals],['ΑΣΙΣΤ',recordedTotals.assists],['ΛΕΠΤΑ',recordedTotals.minutes]] as [label,value] (label)}
            <div><dt>{label}</dt><dd>{value===null?'—':value}</dd></div>
          {/each}</dl>
          {#if !recordedTotals.appearances&&!recordedTotals.goals&&!recordedTotals.assists&&!recordedTotals.minutes}<p class="team-overview-empty">Δεν έχουν δημοσιευτεί στατιστικά.</p>{/if}
        </article>
        <article class="team-overview-card" data-testid="team-overview-staff">
          <div class="team-overview-card-heading">
            <PublicSectionHeading eyebrow={teamName} title="ΤΕΧΝΙΚΟ ΕΠΙΤΕΛΕΙΟ" />
            <a href={withTeam('/team?tab=staff')}>ΟΛΟ ΤΟ ΕΠΙΤΕΛΕΙΟ ↗</a></div>
          {#if overviewStaff.length}<div class="team-overview-staff-list">{#each overviewStaff as person (person.id)}<a href={profileInTeam('staff',person)}><PublicImage src={person.image_url} alt="" eager={false}/><span><strong>{person.name}</strong><small>{person.role}</small></span><b aria-hidden="true">↗</b></a>{/each}</div>
          {:else}<p class="team-overview-empty">Δεν έχει δημοσιευτεί τεχνικό επιτελείο.</p>{/if}
        </article>
      </div>
    {:else if data.tab === 'standings'}
      <div id="standings" class="standings-anchor" data-testid="team-scoped-standings">
        {#if firstTeamStandings.length}
          {#each competitions as competition}
            <div class="section-heading">
              <PublicSectionHeading eyebrow={competition || teamName} title="ΒΑΘΜΟΛΟΓΙΑ" />
            </div>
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
          site={data.site} team={selectedTeam} clubName={data.site?.club?.name ?? 'ΛΕΥΤΕΡΙΑ FC'}
          clubLogo={data.site?.club?.logo_url ?? null} />
      {/if}
      <PublicMatchScheduleTable {fixtures} view={data.tab === 'results' ? 'results' : 'schedule'} clubName={selectedTeam?.name ?? data.site?.club?.name ?? 'ΛΕΥΤΕΡΙΑ FC'}
        clubLogo={data.site?.club?.logo_url ?? null} />
    {:else if data.tab === 'roster'}
      <div class="roster-toolbar">
        <nav class="roster-position-filters" aria-label="Φίλτρο θέσης παίκτη" data-testid="roster-filters">
          <button type="button" class:active={!position} aria-pressed={!position} onclick={() => position = ''}>Όλοι</button>
          {#each positions as item (item)}<button type="button" class:active={position===item} aria-pressed={position===item} onclick={() => position = position===item ? '' : item}>{item}</button>{/each}
        </nav>
        <form class="roster-search" role="search" aria-label="Αναζήτηση παικτών" onsubmit={event=>event.preventDefault()}>
          <label><span class="sr-only">Αναζήτηση παίκτη</span><input type="search" bind:value={search} placeholder="Αναζήτηση παίκτη" aria-controls="roster-results" /></label>
        </form>
        <button type="button" class="roster-reset" data-testid="roster-reset"
          disabled={!search && !position} onclick={() => { search = ''; position = ''; }}>
          Καθαρισμός φίλτρων
        </button>
      </div>
      <p class="roster-count" role="status" aria-live="polite">{filtered.length} ΑΠΟ {players.length} ΠΑΙΚΤΕΣ</p>
      {#if filtered.length}
        <div id="roster-results" class="table-scroll roster-table-frame" data-testid="team-roster-table">
          <table class="roster-table">
            <caption data-testid="team-roster-season">{teamName} — ΣΕΖΟΝ {currentSeason?.name ?? '—'}</caption>
            <thead><tr><th scope="col">#</th><th scope="col">ΠΑΙΚΤΗΣ</th><th scope="col">ΘΕΣΗ</th><th scope="col">ΓΚΟΛ</th><th scope="col">ΑΣΙΣΤ</th><th scope="col">ΛΕΠΤΑ</th></tr></thead>
            <tbody>{#each filtered as player (player.id)}
              <tr>
                <td class="roster-number">{player.number}</td>
                <th scope="row"><a class="roster-player-link" href={profileInTeam('player',player)}>
                  <PublicImage src={player.image_url} alt="" eager={false} /><span>{player.name}</span><span class="roster-open" aria-hidden="true">↗</span>
                </a></th>
                <td>{player.position || selectedTeam?.name || 'ΛΕΥΤΕΡΙΑ FC'}</td>
                <td>{player.statistics?.goals ?? '—'}</td>
                <td>{player.statistics?.assists ?? '—'}</td>
                <td>{player.statistics?.minutes_played ?? '—'}</td>
              </tr>
            {/each}</tbody>
          </table>
        </div>
      {:else}
        <p class="public-empty">{players.length ? 'Δεν βρέθηκαν παίκτες με αυτά τα φίλτρα.' : 'Δεν έχουν δημοσιευτεί παίκτες.'}</p>
      {/if}
    {:else if data.tab === 'staff'}
      <div class="section-heading">
        <PublicSectionHeading eyebrow={teamName} title="ΤΕΧΝΙΚΟ ΕΠΙΤΕΛΕΙΟ" />
      </div>
      <div class="people-grid">{#each staff as person (person.id)}<a class="person-card" href={profileInTeam('staff',person)}><div class="person-image"><PublicImage src={person.image_url} alt="" /></div><div class="person-card-copy"><p>{person.role}<span aria-hidden="true">↗</span></p><h3>{person.name}</h3><span class="profile-label">ΓΝΩΡΙΣΕ ΤΟ ΕΠΙΤΕΛΕΙΟ</span></div></a>{:else}<p class="public-empty">Δεν έχει δημοσιευτεί τεχνικό επιτελείο.</p>{/each}</div>
    {:else if data.tab === 'statistics'}
      <div class="section-heading">
        <PublicSectionHeading eyebrow={teamName} title="ΣΤΑΤΙΣΤΙΚΑ ΠΑΙΚΤΩΝ" />
      </div>
      <p class="table-description">Τα καταγεγραμμένα στοιχεία της ομάδας. Η παύλα σημαίνει ότι δεν υπάρχει καταγεγραμμένο στοιχείο.</p>
      {#if players.length}<div class="table-scroll"><table><caption class="sr-only">Στατιστικά παικτών {selectedTeam?.name ?? 'της ομάδας'}</caption><thead><tr><th scope="col">ΠΑΙΚΤΗΣ</th><th scope="col">ΣΥΜΜΕΤΟΧΕΣ</th><th scope="col">ΓΚΟΛ</th><th scope="col">ΑΣΙΣΤ</th><th scope="col">ΛΕΠΤΑ</th><th scope="col">ΚΙΤΡΙΝΕΣ</th><th scope="col">ΚΟΚΚΙΝΕΣ</th></tr></thead><tbody>{#each players as player (player.id)}<tr><th scope="row"><a href={profileInTeam('player',player)}>{player.number} · {player.name} ↗</a></th><td>{player.statistics?.appearances ?? '—'}</td><td class="points">{player.statistics?.goals ?? '—'}</td><td>{player.statistics?.assists ?? '—'}</td><td>{player.statistics?.minutes_played ?? '—'}</td><td>{player.statistics?.yellow_cards ?? '—'}</td><td>{player.statistics?.red_cards ?? '—'}</td></tr>{/each}</tbody></table></div>{:else}<p class="public-empty">Δεν έχουν δημοσιευτεί στοιχεία παικτών.</p>{/if}
    {:else if data.tab === 'gallery'}
      <div class="section-heading">
        <PublicSectionHeading eyebrow={teamName} title="ΣΤΙΓΜΕΣ ΤΗΣ ΟΜΑΔΑΣ" />
      </div>
      <div class="gallery-grid">{#each gallery as image (image.id)}<figure><PublicImage src={image.image_url} alt={image.title} /><figcaption><p class="public-eyebrow">{image.category}</p><h3>{image.title}</h3>{#if image.description}<p>{image.description}</p>{/if}</figcaption></figure>{:else}<p class="public-empty">Δεν έχουν δημοσιευτεί φωτογραφίες.</p>{/each}</div>
    {:else if data.tab === 'venues'}
      <div class="section-heading">
        <PublicSectionHeading eyebrow={teamName} title="ΤΑ ΓΗΠΕΔΑ ΜΑΣ" />
      </div>
      <div class="venue-grid">{#each venues as venue (venue.id)}<article class="venue-card">{#if venue.image_url}<PublicImage src={venue.image_url} alt={venue.name} />{/if}<div><p class="public-eyebrow">{venue.is_home_ground ? 'Η ΕΔΡΑ ΜΑΣ' : 'ΓΗΠΕΔΟ'}</p><h3>{venue.name}</h3>{#if venue.address || venue.city}<p>{[venue.address,venue.city,venue.country].filter(Boolean).join(', ')}</p>{/if}<dl>{#if venue.surface}<div><dt>ΕΠΙΦΑΝΕΙΑ</dt><dd>{venue.surface}</dd></div>{/if}{#if venue.capacity !== null}<div><dt>ΧΩΡΗΤΙΚΟΤΗΤΑ</dt><dd>{venue.capacity}</dd></div>{/if}</dl>{#if mapHref(venue.map_url)}<a class="public-button public-button-outline" href={mapHref(venue.map_url)!} target="_blank" rel="noreferrer">ΧΑΡΤΗΣ ↗</a>{/if}</div></article>{:else}<p class="public-empty">Δεν έχουν δημοσιευτεί γήπεδα.</p>{/each}</div>
    {/if}
  </section>{/if}
  {/snippet}
  {#snippet teamSponsors()}
  {#if isSelectedFirstTeam}
    <div data-native-section="sponsors"><OrganizationSponsorStrip organization="lefteria_fc" sponsors={data.sections?.sponsors ?? []} /></div>
  {/if}
  {/snippet}
  {#each teamSectionOrder as section (section)}
    {#if section==='editorial'}{@render teamEditorial()}
    {:else if section==='team-content'}{@render teamContent()}
    {:else if section==='sponsors'}{@render teamSponsors()}
    {/if}
  {/each}
  {/snippet}
</PublicShell>

<style>
  :global(.public-site[data-route="/team"]) .team-title-gold{color:var(--public-gold)}
  .team-overview-description{max-width:76ch;margin:0 auto 28px;padding:0 20px;color:var(--lf-color-muted);font-size:clamp(15px,1.3vw,18px);line-height:1.75}
  .team-overview-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px;margin-block:26px 56px}
  .team-overview-card{min-width:0;padding:clamp(16px,2vw,24px);border:1px solid var(--lf-color-border);border-inline-start:3px solid var(--public-gold);background:linear-gradient(125deg,var(--lf-color-surface),color-mix(in srgb,var(--lf-color-bg) 85%,var(--lf-color-surface)));transition:border-color .22s ease,transform .22s ease,background-color .22s ease}
  .team-overview-card:hover{border-color:color-mix(in srgb,var(--public-gold) 60%,var(--lf-color-border));transform:translateY(-2px)}
  .team-overview-card-heading{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:10px 14px;margin-bottom:16px}
  .team-overview-card-heading>a{flex:none;color:var(--public-gold);font-size:11px;font-weight:800;letter-spacing:.035em;text-align:right}
  .team-overview-empty{margin:0;padding:12px 0;color:var(--lf-color-muted);font-size:14px;line-height:1.6}
  .team-overview-card>p:not(.team-overview-empty){color:var(--lf-color-muted);font-size:13px}
  .team-overview-last-match .team-last-score{margin:22px 0 12px}
  .team-overview-last-match .team-last-score strong,.team-next-match-score strong{color:var(--public-gold);font:800 clamp(26px,3vw,38px)/1 'Fira Sans Extra Condensed',sans-serif}
  .team-match-status{margin:0;color:var(--public-gold);font-size:11px;font-weight:800;letter-spacing:.12em}
  .team-overview-roster{grid-row:span 2}
  .team-overview-roster:has(.team-overview-empty){
    grid-row:auto;
    background:linear-gradient(90deg,var(--lf-color-surface) 29%,color-mix(in srgb,var(--lf-color-bg) 85%,transparent)),
      url('/club/logo512.png') right 70% / 52% auto no-repeat;
  }
  .team-overview-roster-list{display:grid;margin:0;padding:0;list-style:none}
  .team-overview-player{display:grid;grid-template-columns:28px 42px minmax(0,1fr) auto;align-items:center;gap:10px;min-height:60px;padding:7px 0;border-top:1px solid color-mix(in srgb,var(--lf-color-border) 52%,transparent);color:var(--lf-color-text);text-decoration:none}
  .team-overview-player:hover strong,.team-overview-staff-list a:hover strong{color:var(--public-gold)}
  .team-overview-player-number{color:var(--public-gold);font-weight:800;font-variant-numeric:tabular-nums}
  .team-overview-player :global(img),.team-overview-staff-list :global(img){width:42px;height:42px;object-fit:cover;border-radius:50%;background:var(--lf-color-bg)}
  .team-overview-player strong{font-size:13px;line-height:1.3;transition:color .18s ease}
  .team-overview-player>span:last-child{color:var(--lf-color-muted);font-size:12px}
  .team-next-match-score{display:grid;grid-template-columns:minmax(0,1fr) auto minmax(0,1fr);align-items:center;gap:12px;margin:16px 0;color:var(--lf-color-text);font-weight:700}
  .team-next-match-score>div{display:grid;justify-items:center;gap:7px;overflow-wrap:anywhere;text-align:center}
  .team-next-match-score :global(.public-team-crest){display:grid;place-items:center;width:56px;height:56px;background:var(--lf-color-bg);border-radius:50%;border:1px solid var(--lf-color-border)}
  .team-next-match-score :global(img){width:100%;height:100%;object-fit:contain}
  .team-match-link{display:block;color:var(--public-gold);text-decoration:none}
  .team-match-link>span{display:flex;align-items:center;justify-content:center;gap:10px;border-top:1px solid var(--lf-color-border);min-height:44px;font-weight:700}
  .team-overview-card :is(.team-match-link,.team-last-score,.team-overview-results-list a):is(:hover,:focus-visible){background:color-mix(in srgb,var(--public-gold) 8%,transparent)}
  .team-next-match-score strong{font-size:18px}
  .team-overview-results-list{display:grid;gap:0;margin:0;padding:0;list-style:none}
  .team-overview-results-list li{display:grid;grid-template-columns:94px minmax(0,1fr) auto minmax(0,1fr);gap:10px;border-top:1px solid color-mix(in srgb,var(--lf-color-border) 52%,transparent);font-size:12px}
  .team-overview-results-list a{grid-column:1/-1;display:grid;grid-template-columns:inherit;gap:inherit;min-height:48px;align-items:center;overflow-wrap:anywhere;color:inherit;text-decoration:none}
  .team-overview-results-list time{color:var(--lf-color-muted);font-size:11px}
  .team-overview-results-list span:last-child{text-align:right}
  .team-overview-results-list strong{color:var(--public-gold);font-size:14px;font-variant-numeric:tabular-nums}
  .team-overview-table-wrap{overflow-x:auto}
  .team-overview-card table{width:100%;border-collapse:collapse;font-size:12px}
  .team-overview-card th,.team-overview-card td{padding:9px 7px;border-top:1px solid color-mix(in srgb,var(--lf-color-border) 52%,transparent);text-align:left}
  .team-overview-card thead th{color:var(--lf-color-muted);font-size:10px;letter-spacing:.08em}
  .team-overview-card tbody td:first-child,.team-overview-card tbody td:last-child{color:var(--public-gold);font-weight:800}
  .team-overview-statistics dl{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:8px;margin:18px 0 0}
  .team-overview-statistics dl>div{display:grid;gap:6px;min-width:0;padding:10px 8px;background:var(--lf-color-bg)}
  .team-overview-statistics dt{color:var(--lf-color-muted);font-size:9px;font-weight:700;letter-spacing:.05em}
  .team-overview-statistics dd{margin:0;color:var(--public-gold);font:800 24px/1 'Fira Sans Extra Condensed',sans-serif}
  .team-overview-staff-list{display:grid;gap:8px}
  .team-overview-staff-list>a{display:grid;grid-template-columns:42px minmax(0,1fr) auto;align-items:center;gap:12px;padding:8px;color:var(--lf-color-text);border-top:1px solid color-mix(in srgb,var(--lf-color-border) 52%,transparent);text-decoration:none}
  .team-overview-staff-list>a>span{display:grid;gap:4px;min-width:0}
  .team-overview-staff-list strong{font-size:13px;transition:color .18s ease}
  .team-overview-staff-list small{color:var(--public-gold);font-size:10px;text-transform:uppercase}
  .team-overview-staff-list b{color:var(--public-gold)}
  @media(max-width:720px){.team-overview-grid{grid-template-columns:minmax(0,1fr);gap:12px;margin-block:18px 38px}.team-overview-roster{grid-row:auto}.team-overview-results-list li{grid-template-columns:78px minmax(0,1fr) auto minmax(0,1fr);gap:6px;font-size:10px}.team-overview-results-list time{font-size:9px}.team-overview-statistics dl{grid-template-columns:repeat(2,minmax(0,1fr))}}
  @media(prefers-reduced-motion:reduce){.team-overview-card,.team-overview-player strong,.team-overview-staff-list strong{transition:none}.team-overview-card:hover{transform:none}}
  .team-last-score{display:flex;gap:16px;align-items:center;justify-content:space-between;margin:14px 0;font-weight:700}
  .team-last-score strong{font:800 32px/1 'Fira Sans Extra Condensed',sans-serif}
  .public-team-selector{display:flex;gap:8px;flex-wrap:wrap;margin:20px 0 18px}
  .public-team-selector a{display:inline-flex;min-height:44px;align-items:center;
    padding:9px 15px;border:1px solid var(--lf-color-border);border-radius:6px;
    color:var(--public-gold);background:var(--lf-color-surface);font-size:14px;font-weight:700}
  .public-team-selector a[aria-current="page"]{background:var(--public-gold);color:var(--public-black);border-color:var(--public-gold)}
  .public-team-selector a:focus-visible{outline:2px solid var(--public-gold);outline-offset:3px}

  :global(.public-site[data-experience="club"]) .team-heading {
    display:flex;
    flex-direction:column;
    justify-content:flex-end;
    isolation:isolate;
    position:relative;
    min-height:clamp(248px,24vw,390px);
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
    font:italic 800 clamp(43px,5.6vw,76px)/1.04 var(--club-display);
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
    background:repeating-linear-gradient(112deg,transparent 0 60px,var(--lf-color-surface) 60px 62px);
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
    border:0;
    border-radius:0;
    border-block-end:3px solid transparent;
    background:transparent;
    color:var(--lf-color-text);
  }
  :global(.public-site[data-experience="club"]) .team-heading .team-tabs a[aria-current] {
    border-color:var(--lf-color-accent);
    background:var(--lf-color-accent);
    color:var(--lf-color-on-accent);
  }
  :global(.public-site[data-experience="club"]) .team-heading .team-tabs a:focus-visible {outline-offset:-3px}
  .team-match-tools {display:flex;justify-content:flex-end;margin-bottom:16px}
  .roster-toolbar {display:flex;align-items:center;justify-content:space-between;gap:12px;margin:0 0 16px;}
  .roster-position-filters {display:flex;flex-wrap:wrap;gap:7px;min-width:0;}
  .roster-position-filters button {min-height:38px;padding:8px 14px;border:1px solid var(--lf-color-border);border-radius:0;background:transparent;color:var(--lf-color-text);font-weight:650;cursor:pointer;}
  .roster-position-filters button.active,.roster-position-filters button:hover {border-color:var(--lf-color-accent);background:var(--lf-color-accent);color:var(--lf-color-on-accent);}
  .roster-search input {width:min(230px,30vw);min-height:40px;padding:8px 11px;border:1px solid var(--lf-color-border);background:var(--lf-color-surface);color:var(--lf-color-text);}
  .roster-reset {min-height:40px;padding:8px 12px;border:1px solid var(--lf-color-border);background:transparent;color:var(--lf-color-text);font:inherit;font-size:12px;font-weight:700;letter-spacing:.04em;text-transform:uppercase;cursor:pointer;transition:border-color .18s ease,color .18s ease,background-color .18s ease;}
  .roster-reset:not(:disabled):hover {border-color:var(--lf-color-accent);color:var(--lf-color-accent);}
  .roster-reset:disabled {opacity:.55;cursor:not-allowed;}
  .roster-count {margin:0 0 10px;color:var(--lf-color-muted);font-size:12px;}
  :global(.public-site[data-experience="club"]) .roster-table-frame {border:1px solid var(--lf-color-accent);border-radius:0;}
  :global(.public-site[data-experience="club"]) .roster-table {min-width:620px;width:100%;border-collapse:collapse;}
  :global(.public-site[data-experience="club"]) .roster-table caption {padding:16px 18px;text-align:left;background:var(--lf-color-surface);font:800 19px/1.15 var(--club-display);color:var(--lf-color-text);}
  :global(.public-site[data-experience="club"]) .roster-table th,
  :global(.public-site[data-experience="club"]) .roster-table td {height:72px;padding:10px 14px;border-top:1px solid var(--lf-color-border);text-align:left;white-space:nowrap;}
  :global(.public-site[data-experience="club"]) .roster-table thead th {height:46px;color:var(--lf-color-muted);font:700 11px/1.1 var(--club-display);}
  :global(.public-site[data-experience="club"]) .roster-table .roster-number {color:var(--lf-color-accent);font:800 19px/1 var(--club-display);}
  .roster-player-link {display:flex;align-items:center;gap:12px;color:var(--lf-color-text);text-decoration:none;font-weight:750;}
  .roster-player-link :global(img) {width:40px;height:40px;flex:none;border-radius:50%;object-fit:cover;background:var(--lf-color-surface);}
  .roster-player-link:hover span:nth-child(2) {color:var(--lf-color-accent);}
  .roster-open {color:var(--lf-color-accent);}
  :global(.public-site[data-experience="club"]) .team-match-tools button[aria-pressed="true"] {
    background:var(--lf-color-accent);
    color:var(--lf-color-on-accent);
    border-color:var(--lf-color-accent);
  }
  @media(max-width:767px) {
    :global(.public-site[data-experience="club"]) .team-heading {min-height:290px}
    :global(.public-site[data-experience="club"]) .team-secondary-page { min-height:0; }
    .team-heading-photo :global(img) {object-position:68% center}
    .roster-toolbar {align-items:stretch;flex-direction:column;}
    .roster-search input {width:100%;}
    :global(.public-site[data-experience="club"]) .roster-table {min-width:560px;}
  }
</style>
