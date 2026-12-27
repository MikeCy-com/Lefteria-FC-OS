<script lang="ts">
  import { onMount } from 'svelte';
  import type { PublicSite } from './types';
  import type { WebsitePageContent } from './website-pages';
  import { displayedFinalScore, featuredMatches } from './home-match-showcase';
  import { fixtureStatus } from './content';
  import { followSnapshot, clubDay, CLUB_TIME_ZONE, upcomingPublicFixtures, fixtureCountdown, snapshotInstant } from './fixture-clock';
  import { activeHeroImage } from './homepage-editorial';
  import { firstTeamHeroBanner } from './first-team-hero';
  import { publicImages } from './images';
  import { openMatchBallot } from './fan-match-entry';
  import { publicAppHref } from '../mobile/navigation';
  import { fixturePublicLink, fixtureSegment } from './public-urls';
  import { defaultPublicClubTeam, matchesPublicClubTeam, publishedClubTeams } from './team-scope';
  import Icon from './PublicIcon.svelte';
  import TeamCrest from './TeamCrest.svelte';
  import EditorialPhoto from './EditorialPhoto.svelte';
  let { site, report = null, groups = [], academyEditorial = null, teamEditorial = null }: {
    site: PublicSite | null;
    report?: {fixture:string;href:string} | null;
    groups?: import('./types').PublicGroup[];
    academyEditorial?: WebsitePageContent | null; teamEditorial?: WebsitePageContent | null
  } = $props();
  // The approved editorial snapshot supplies copy for its own organization.
  const headingLines = (content: WebsitePageContent | null) =>
    content?.blocks[0]?.type === 'heading'
      ? content.blocks[0].text.split(/\r?\n/).map(line=>line.trim()).filter(Boolean).slice(0,3)
      : null;
  const editorialDescription = (content: WebsitePageContent | null) =>
    content?.blocks[1]?.type === 'paragraph' ? content.blocks[1].text : null;
  const academyHeading = $derived(headingLines(academyEditorial));
  const teamHeading = $derived(headingLines(teamEditorial));
  const academyDescription = $derived(editorialDescription(academyEditorial));
  const teamDescription = $derived(editorialDescription(teamEditorial));
  let index = $state(0); let paused = $state(false); let visible = $state(true); let ready = $state(false);
  let hovered = $state(false); let focused = $state(false); let hidden = $state(false); let region: HTMLElement;
  const club = $derived(site?.club); const firstTeamBanner = $derived(firstTeamHeroBanner(site?.teams));
  const homeMotto = $derived(club?.motto?.trim());
  const defaultMotto = $derived(!homeMotto || /^one team[\s·•.,–—-]+one dream[.!]?$/i.test(homeMotto));
  const academySlide = $derived(index === 0);
  const academyBanner = $derived(groups.find(group => group.organization_id === 'lefteria_fc_academy' && group.banner_url)?.banner_url ?? null);

  const running = $derived(ready && !paused && !hovered && !focused && visible && !hidden);
  const slideDuration = 6500;
  $effect(() => {
    if (!running) return;
    const next = (index + 1) % backgrounds.length;
    const timer = window.setTimeout(() => { index = next; }, slideDuration);
    return () => window.clearTimeout(timer);
  });
  let clock = $state<number | null>(null);
  // SSR and initial hydration share the server snapshot. The mounted clock then
  // advances every second for the real countdown and refreshes on focus.
  const snapshot = $derived(site?.generated_at && site.time_zone ? { generated_at: site.generated_at, time_zone: site.time_zone } : null);
  const now = $derived(snapshotInstant(snapshot) === null ? null : clock ?? snapshotInstant(snapshot));
  $effect(() => followSnapshot(snapshotInstant(snapshot), value => clock = value));
  const publicationDay=$derived(now===null?null:clubDay(now));
  const backgrounds=$derived.by(()=>{
    const academy=activeHeroImage(academyEditorial,publicationDay);
    const team=activeHeroImage(teamEditorial,publicationDay);
    const defaults = [
      { src: academyBanner, fallback: publicImages.hero },
      { src: firstTeamBanner || club?.stadium_image_url, fallback: publicImages.pitch }
    ];
    return [academy,team].map((image,slide) => ({
      src: image?.url ?? defaults[slide].src,
      fallback: image && defaults[slide].src || defaults[slide].fallback,
      position: image?.position
    }));
  });
  const clubTeams = $derived(publishedClubTeams(site?.teams));
  const defaultTeamId = $derived(defaultPublicClubTeam(clubTeams)?.id ?? null);
  const fixtureRows = $derived(site?.fixtures.filter(row => row.organization_id === 'lefteria_fc' && !row.academy_group_id &&
    matchesPublicClubTeam(row.team_id,defaultTeamId,clubTeams.length)).map(row => ({ ...row,
    kickoff_at: site.fixture_clock?.find(instant => instant.id === row.id)?.kickoff_at ?? null })) ?? []);
  // Keep the selected match as earlier games kick off. Return to the next game
  // if the selected fixture is no longer scheduled.
  let selectedFixture = $state<string | null>(null);
  const nextPublicFixtures = $derived(featuredMatches(fixtureRows, upcomingPublicFixtures(fixtureRows, now), now));
  const fixtureIndex = $derived(Math.max(0, nextPublicFixtures.findIndex(row => row.id === selectedFixture)));
  const fixture = $derived(nextPublicFixtures[fixtureIndex]);
  function stepFixture(direction: number) {
    const count = nextPublicFixtures.length;
    if (count < 2) return;
    selectedFixture = nextPublicFixtures[(fixtureIndex + direction + count) % count].id;
  }
  const scheduled = $derived(fixture?.status === 'Scheduled');
  const matchday = $derived(scheduled && now !== null && fixture.match_date === clubDay(now));
  const score = $derived(fixture && !scheduled ? displayedFinalScore(fixture) : null);
  const countdown = $derived(scheduled && now !== null ? fixtureCountdown(fixture,now) : null);
  const fixtureDate = new Intl.DateTimeFormat('el-GR', { weekday:'long',day:'numeric',month:'long',timeZone:CLUB_TIME_ZONE });
  function select(next: number) { index = (next + backgrounds.length) % backgrounds.length; paused = true; }
  let start: Touch | null = null;
  function startSwipe(event: TouchEvent) {
    const target = event.target as Element;
    start = null;
    if (!target.closest('.club-hero-panel, .club-hero-media') || target.closest('a,button')) return;
    paused = true;
    if (event.touches.length === 1) start = event.touches[0];
  }
  function finishSwipe(event: TouchEvent) {
    const origin = start;
    start = null;
    const end = event.changedTouches[0];
    if (!origin || !end || end.identifier !== origin.identifier || event.touches.length) return;
    const dx = end.clientX - origin.clientX;
    const dy = end.clientY - origin.clientY;
    if (Math.abs(dx) > Math.max(50, Math.abs(dy) * 1.5)) select(index + (dx < 0 ? 1 : -1));
  }
  onMount(() => {
    const motion = window.matchMedia('(prefers-reduced-motion: reduce)');
    const updateMotion = () => { if (motion.matches) paused = true; };
    const visibility = () => { hidden = document.hidden; };
    updateMotion(); visibility(); motion.addEventListener('change', updateMotion); document.addEventListener('visibilitychange', visibility);
    const observer = new IntersectionObserver(entries => { visible = entries.some(entry => entry.isIntersecting); }, { threshold: 0.1 });
    observer.observe(region);
    ready = true;
    return () => { observer.disconnect(); motion.removeEventListener('change', updateMotion); document.removeEventListener('visibilitychange', visibility); };
  });
</script>
<section class="club-hero" data-testid="hero-section" aria-label="Λευτεριά FC">
  <div class="club-hero-layout" bind:this={region} role="region" aria-roledescription="καρουζέλ" aria-label="Ακαδημία και πρώτη ομάδα" data-testid="hero-carousel" data-slide={academySlide ? 'academy' : 'first-team'} data-rotating={running} style:--slide-duration={`${slideDuration}ms`}
    onpointerenter={event => { if (event.pointerType === 'mouse') hovered = true; }} onpointerleave={() => { hovered = false; }}
    onfocusin={() => { focused = true; }} onfocusout={event => { if (!event.currentTarget.contains(event.relatedTarget as Node)) focused = false; }}
    ontouchstart={startSwipe} ontouchend={finishSwipe} ontouchcancel={() => { start = null; }}>
    <div class="club-hero-panel">
    <div class="club-story-label">
      <span class="story-position" aria-hidden="true">{String(index + 1).padStart(2, '0')}<span> / {String(backgrounds.length).padStart(2, '0')}</span></span>
      {academySlide ? 'ΑΚΑΔΗΜΙΑ' : 'ΠΡΩΤΗ ΟΜΑΔΑ'}
    </div>
    <div class="club-hero-copy" aria-live={running ? 'off' : 'polite'} aria-atomic="true">
      <h1 class="club-slide-stack" data-testid="public-hero-title">
        <span aria-hidden={!academySlide}>{#if academyHeading?.length}
          {#each academyHeading as line, lineIndex (lineIndex)}
            {#if lineIndex === 1}<em>{line}</em>{:else}{line}{/if}
            {#if lineIndex < academyHeading.length-1}<br />{/if}
          {/each}
        {:else}Η ΠΟΛΗ ΜΑΣ.<br /><em>ΤΑ ΠΑΙΔΙΑ ΜΑΣ.</em><br />ΤΟ ΜΕΛΛΟΝ ΤΟΥΣ.{/if}</span>
        <span aria-hidden={academySlide}>{#if teamHeading?.length}
          {#each teamHeading as line, lineIndex (lineIndex)}
            {#if lineIndex === 1}<em>{line}</em>{:else}{line}{/if}
            {#if lineIndex < teamHeading.length-1}<br />{/if}
          {/each}
        {:else}ΤΑ ΧΡΩΜΑΤΑ ΜΑΣ.<br /><em>Η ΠΕΡΗΦΑΝΙΑ ΜΑΣ.</em>{/if}</span>
      </h1>
      <p class="club-slide-stack club-hero-description" data-testid="public-hero-description"><span aria-hidden={!academySlide}>{academyDescription ?? (club?.description || 'Χτίζουμε πρωταθλητές μέσα από το πάθος, την πειθαρχία και την ομαδικότητα. Ελάτε μαζί μας στο ταξίδι προς την κορυφή.')}</span><span aria-hidden={academySlide}>{teamDescription ?? 'Στο πλευρό της ομάδας μας, σε κάθε αγώνα.'}</span></p>
      <div class="club-hero-actions">
        {#if academySlide}
          <a href="/academy" class="public-button" data-testid="hero-join-academy">Γνώρισε την Ακαδημία <Icon name="external" size={18} /></a>
          <a href="/team" class="public-button public-button-outline" data-testid="hero-view-team">Ομάδα <Icon name="arrow" size={18} /></a>
        {:else}
          <a href="/team" class="public-button" data-testid="hero-first-team-link">Γνώρισε την ομάδα <Icon name="external" size={18} /></a>
          <a href="/team?tab=schedule" class="public-button public-button-outline" data-testid="hero-first-team-schedule">Πρόγραμμα αγώνων <Icon name="arrow" size={18} /></a>
        {/if}
      </div>
    </div>
    </div>
    <div class="club-hero-media" aria-hidden="true">
      {#each backgrounds as image, position}
        <div class="club-hero-image" style:--hero-phone-position={image.position} class:is-active={index === position} data-testid={`hero-slide-background-${position}`}>
          <EditorialPhoto src={image.src} fallback={image.fallback} eager={position === 0} />
        </div>
      {/each}
    </div>
    <div class="club-hero-controls" role="group" aria-label="Εναλλαγή κεντρικών εικόνων" data-testid="hero-slide-controls">
      <div class="club-hero-control-buttons">
        <button type="button" class="club-slide-arrow" onclick={() => select(index - 1)} aria-label="Προηγούμενη εικόνα" title="Προηγούμενη εικόνα" data-testid="hero-slide-previous"><Icon name="back" size={19} /></button>
        {#each ['Ακαδημία','Ομάδα'] as label, position}
          <button type="button" class="club-slide-select" onclick={() => select(position)} aria-label={`Προβολή εικόνας: ${label}`} aria-pressed={index === position} data-testid={`hero-slide-select-${position}`}>{label}</button>
        {/each}
        <button type="button" class="club-slide-arrow" onclick={() => select(index + 1)} aria-label="Επόμενη εικόνα" title="Επόμενη εικόνα" data-testid="hero-slide-next"><Icon name="chevron" size={19} /></button>
        <button type="button" onclick={() => { paused = !paused; focused = false; }} aria-label={paused ? 'Έναρξη αυτόματης εναλλαγής' : 'Παύση αυτόματης εναλλαγής'} title={paused ? 'Έναρξη αυτόματης εναλλαγής' : 'Παύση αυτόματης εναλλαγής'} aria-pressed={paused} data-testid="hero-slide-toggle"><Icon name={paused ? 'play' : 'pause'} size={16} /></button>
      </div>
      <div class="home-brand-interval" data-testid="home-brand-interval">
        {#if defaultMotto}<span lang="en">One Team <b aria-hidden="true">•</b> One Dream</span>
        {:else}<span>{homeMotto}</span>{/if}
      </div>
    </div>
    <div class="club-fixture-strip">
      <aside class="public-hero-fixture" class:public-hero-fixture-empty={!fixture}
        aria-labelledby="home-next-fixture" data-testid="public-hero-fixture" data-state={fixture ? undefined : 'unavailable'}>
        <div class="public-fixture-heading">
          <div>
            <h2 id="home-next-fixture"><Icon name="calendar" size={19} />{fixture && !scheduled ? fixtureStatus(fixture) : matchday ? 'Αγώνας σήμερα' : fixtureIndex ? 'Πρόγραμμα αγώνων' : 'Επόμενος αγώνας'}</h2>
            {#if fixture?.competition}<p class="public-fixture-competition">{fixture.competition}</p>{/if}
          </div>
          {#if fixture}
            <a href="/team?tab=schedule" class="club-fixture-overview" aria-label="Όλο το πρόγραμμα της πρώτης ομάδας"
              title="Όλο το πρόγραμμα της πρώτης ομάδας" data-testid="hero-fixture-overview"><Icon name="external" size={18} /></a>
          {/if}
        </div>
        {#if fixture}
          {@const matchHref = fixturePublicLink(fixture)}
          <a href={matchHref ?? '/team?tab=schedule'} class="public-fixture-teams">
            <div>
              <TeamCrest name={fixture.home_team} logo={fixture.home_team_logo} clubName={club?.name} clubLogo={club?.logo_url} />
              <strong>{fixture.home_team}</strong>
            </div>
            <span class="fixture-versus" aria-label={score ? 'Σκορ ' + score : 'εναντίον'}>{score ?? 'VS'}</span>
            <div>
              <TeamCrest name={fixture.away_team} logo={fixture.away_team_logo} clubName={club?.name} clubLogo={club?.logo_url} />
              <strong>{fixture.away_team}</strong>
            </div>
          </a>
          <div class="public-fixture-meta">
            <p class="public-fixture-date">
              <Icon name="calendar" size={16} />
              <span>{fixtureDate.format(new Date(fixture.match_date+'T12:00:00Z'))}{fixture.match_time ? ` · ${fixture.match_time}` : ''}</span>
            </p>
            {#if fixture.venue}<p class="public-fixture-venue"><Icon name="pin" size={16} /><span>{fixture.venue}</span></p>{/if}
            {#if nextPublicFixtures.length > 1}
              <div class="club-fixture-picker" role="group" aria-label="Αγώνες πρώτης ομάδας">
                <button type="button" aria-label="Προηγούμενος αγώνας" data-testid="hero-fixture-prev" onclick={() => stepFixture(-1)}><Icon name="back" size={18} /></button>
                <span aria-live="polite" aria-atomic="true">
                  {fixtureIndex+1} / {nextPublicFixtures.length}
                  <span class="fixture-announcement">{fixture.home_team} – {fixture.away_team}, {fixture.match_date} {fixture.match_time ?? ''}</span>
                </span>
                <button type="button" aria-label="Επόμενος αγώνας" data-testid="hero-fixture-next" onclick={() => stepFixture(1)}><Icon name="chevron" size={18} /></button>
              </div>
            {/if}
          </div>
          {#if countdown}
            <div class="public-countdown" data-testid="public-hero-countdown">
              {#each countdown as value, index}
                <div><strong>{String(value).padStart(2,'0')}</strong><span>{['ΗΜΕΡΕΣ','ΩΡΕΣ','ΛΕΠΤΑ','ΔΕΥΤ.'][index]}</span></div>
              {/each}
            </div>
          {:else if !fixture.match_time && scheduled}
            <p class="fixture-time-pending">Η ώρα θα ανακοινωθεί</p>
          {/if}
          {@const ballotSlug = openMatchBallot(fixture,site?.teams??[],now) ? fixtureSegment(fixture) : null}
          {#if ballotSlug || (fixture.status === 'Completed' && report?.fixture === fixture.id)}
            <div class="club-result-links">
              {#if report && report.fixture === fixture.id}<a data-testid="hero-match-report" href={report.href}>Ρεπορτάζ αγώνα</a>{/if}
              {#if ballotSlug}<a data-testid="hero-match-vote" href={publicAppHref('matches',{match:ballotSlug})}>Ψήφισε τον MVP</a>{/if}
            </div>
          {/if}
          <a href={matchHref ?? '/team?tab=schedule'} class="public-button public-fixture-details" data-testid="hero-fixture-details">{matchHref && (matchday || !scheduled) ? 'Κέντρο αγώνα' : matchHref ? 'Λεπτομέρειες αγώνα' : 'Πρόγραμμα αγώνων'} <Icon name="arrow" size={18} /></a>
        {:else}
          <div class="public-fixture-empty-copy" role="status">
            <strong>{site ? 'Δεν έχει δημοσιευτεί επόμενος αγώνας' : 'Το πρόγραμμα δεν είναι διαθέσιμο'}</strong>
          </div>
          <a href="/team?tab=schedule" class="public-button public-fixture-details" data-testid="hero-fixture-schedule">Δες το πρόγραμμα <Icon name="arrow" size={18} /></a>
        {/if}
      </aside>
    </div>
  </div>
</section>
