<script lang="ts">
  import PublicShell from '../../../lib/public/PublicShell.svelte';
  import PublicDetailActions from '../../../lib/public/PublicDetailActions.svelte';
  import { matchCalendar } from '../../../lib/public/match-calendar';
  import MatchCountdown from '../../../lib/public/MatchCountdown.svelte';
  import TeamCrest from '../../../lib/public/TeamCrest.svelte';
  import MatchHistory from '../../../lib/public/MatchHistory.svelte';
  import PublicIcon from '../../../lib/public/PublicIcon.svelte';
  import { fixtureStatus, greekDate } from '../../../lib/public/content';
  import { fanMatchEntryKind, openMatchBallot } from '../../../lib/public/fan-match-entry';
  import { publicAppHref } from '../../../lib/mobile/navigation';
  import { displayedFinalScore } from '../../../lib/public/home-match-showcase';
  import { CLUB_TIME_ZONE, kickoffInstant, snapshotInstant, followSnapshot, scheduledPhase } from '../../../lib/public/fixture-clock';
  import type { PublicMatchData } from '../../../lib/server/public-match';
  import {publishedClubTeams,withPublishedTeam} from '../../../lib/public/team-scope';
  import { fixturePublicLink, fixtureSegment, publicCanonicalHref, publicSocialImage } from '../../../lib/public/public-urls';
  let { data }: { data: PublicMatchData } = $props();
  const fixture = $derived(data.fixture);
  const matchPath = $derived(fixturePublicLink(fixture));
  const canonical = $derived(matchPath ? publicCanonicalHref(matchPath) : undefined);
  const socialImage = $derived(publicSocialImage(fixture.home_team_logo ?? fixture.away_team_logo));
  const academy = $derived(data.organization === 'lefteria_fc_academy');
  const team = $derived(publishedClubTeams(data.site?.teams).find(row=>row.id===fixture.team_id));
  const back = $derived(academy ? '/academy#academy-fixtures' : fixture.team_id && !team ? undefined :
    withPublishedTeam(fixture.status === 'Completed' ? '/team?tab=results' : '/team?tab=schedule',team));
  const group = $derived(data.site?.academy_groups.find(row => row.organization_id === data.organization && row.id === fixture.academy_group_id));
  const kickoff = $derived(kickoffInstant({ ...fixture, kickoff_at: data.kickoffAt }));
  const clockTime = $derived(kickoff === null ? null : new Intl.DateTimeFormat('el-GR', { timeZone: CLUB_TIME_ZONE, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' }).format(kickoff));
  const snapshot = $derived(data.site?.generated_at && data.site.time_zone
    ? snapshotInstant({generated_at: data.site.generated_at, time_zone: data.site.time_zone}) : null);
  let clock = $state<number | null>(null);
  $effect(() => followSnapshot(snapshot, value => clock = value));
  const now = $derived(snapshot === null ? null : clock ?? snapshot);
  const upcoming = $derived(scheduledPhase({...fixture, kickoff_at: data.kickoffAt}, now) === 'upcoming');
  const hasScore = $derived(['Completed', 'Live', 'Half Time'].includes(fixture.status) && displayedFinalScore(fixture) !== null);
  const fanEntry = $derived(fixture.status === 'Scheduled' && !upcoming ? null : fanMatchEntryKind(fixture, data.site?.teams ?? []));
  const calendar = $derived(upcoming ? matchCalendar(fixture, data.kickoffAt, data.site) : null);
  const voting = $derived(openMatchBallot(fixture, data.site?.teams ?? [], now));
  const matchSlug = $derived(fixtureSegment(fixture));
</script>

<svelte:head>
  <title>{fixture.home_team} – {fixture.away_team} | ΛΕΥΤΕΡΙΑ FC</title>
  <meta name="description" content={`${fixture.competition || 'Αγώνας'} · ${greekDate(fixture.match_date)}${fixture.venue ? ' · ' + fixture.venue : ''}`} />
  <meta property="og:type" content="website" />
  <meta property="og:title" content={fixture.home_team+' – '+fixture.away_team+' | ΛΕΥΤΕΡΙΑ FC'} />
  <meta property="og:description" content={`${fixture.competition || 'Αγώνας'} · ${greekDate(fixture.match_date)}`} />
  <meta property="og:url" content={canonical} />
  <meta name="twitter:card" content={socialImage ? 'summary_large_image' : 'summary'} />
  {#if socialImage}<meta property="og:image" content={socialImage} />{/if}
</svelte:head>
<PublicShell site={data.site} branding={data.branding} organization={data.organization} navigationGroups={data.navigationGroups}>
  <section class="match-detail" data-testid="public-match-detail">
    <header class="match-intro">
      {#if back}<a class="match-back" href={back}>← {academy ? 'Αγώνες Ακαδημίας' : fixture.status === 'Completed' ? 'Αποτελέσματα ομάδας' : 'Πρόγραμμα ομάδας'}</a>{/if}
      <p class="public-eyebrow">{academy ? 'Ακαδημία Λευτεριάς FC' : team?.name || 'Λευτεριά FC'}{group ? ` · ${group.name}` : ''}</p>
      <h1>{fixture.home_team} – {fixture.away_team}</h1>
    </header>
    <article class="match-scoreboard" aria-label={`${fixture.home_team} εναντίον ${fixture.away_team}`}>
      <header>
        <span class="competition"><PublicIcon name="trophy" size={18}/>{fixture.competition || 'Αγώνας'}</span>
        <p class="match-status" class:match-live={fixture.status === 'Live' || fixture.status === 'Half Time'}>{fixtureStatus(fixture, now, data.kickoffAt)}</p>
      </header>
      <div class="match-teams">
        <div class="match-team"><TeamCrest name={fixture.home_team} logo={fixture.home_team_logo} clubName={data.branding?.name || ''} clubLogo={data.branding?.logo_url} /><h2>{fixture.home_team}</h2><span>ΓΗΠΕΔΟΥΧΟΣ</span></div>
        <div class="match-score">
          {#if hasScore}<strong aria-label={`Σκορ ${fixture.home_score} προς ${fixture.away_score}`}>{fixture.home_score} : {fixture.away_score}</strong>
          {:else}<span class="match-versus" aria-hidden="true">VS</span><span class="sr-only">Δεν έχει καταχωριστεί σκορ</span>{/if}
        </div>
        <div class="match-team"><TeamCrest name={fixture.away_team} logo={fixture.away_team_logo} clubName={data.branding?.name || ''} clubLogo={data.branding?.logo_url} /><h2>{fixture.away_team}</h2><span>ΦΙΛΟΞΕΝΟΥΜΕΝΟΣ</span></div>
      </div>
      {#if upcoming}<MatchCountdown fixture={{...fixture, kickoff_at:data.kickoffAt}} {now}/>{/if}
      <footer class="match-facts">
        <p><PublicIcon name="calendar" size={17} /><time datetime={fixture.match_date}>{greekDate(fixture.match_date)}</time></p>
        <p><PublicIcon name="clock" size={17} />{#if clockTime || fixture.match_time}<span>{clockTime || fixture.match_time} <small>ΩΡΑ ΚΥΠΡΟΥ</small></span>{:else}<span class="match-time-pending">Η ώρα θα ανακοινωθεί</span>{/if}</p>
        {#if fixture.venue}<p><PublicIcon name="pin" size={17} /><span>{fixture.venue}</span></p>{/if}
        {#if calendar}
          <a class="save-match" download="lefteria-fc.ics" href={'data:text/calendar;charset=utf-8,' + encodeURIComponent(calendar)}
            data-testid="save-match"><PublicIcon name="download" size={18}/>Προσθήκη στο ημερολόγιο</a>
        {/if}
      </footer>
    </article>
    {#if fixture.status === 'Completed' && data.report && data.report.fixture === fixture.id}
      <a class="match-app-link" data-testid="match-report" href={data.report.href}>Ρεπορτάζ αγώνα <PublicIcon name="arrow" size={18}/></a>
    {/if}
    {#if fanEntry && matchSlug}
      <section class="match-fan-entry" aria-labelledby="match-fan-title">
        <div>
          <p data-section-eyebrow>{fanEntry === 'mvp' ? 'Ψηφοφορία' : 'Παιχνίδι φιλάθλων'}</p>
          <h2 id="match-fan-title" data-section-title>{fanEntry === 'mvp' ? 'Παίκτης του αγώνα' : 'Πρόβλεψη σκορ'}</h2>
          {#if voting}
            <p class="match-fan-info">Η ψηφοφορία είναι ανοιχτή. Διάλεξε τον παίκτη του αγώνα στην εφαρμογή.</p>
          {:else if fanEntry === 'mvp'}
            <p class="match-fan-info">Στην εφαρμογή μπορείς να ψηφίσεις όσο η ψηφοφορία είναι ανοιχτή ή να δεις το αποτέλεσμα όταν ανακοινωθεί.</p>
          {:else if fixture.status === 'Scheduled'}
            <p class="match-fan-info">Οι φίλαθλοι δίνουν την πρόβλεψή τους για το τελικό σκορ πριν από τη σέντρα.</p>
          {:else}
            <p class="match-fan-info">Οι προβλέψεις έκλεισαν με τη σέντρα. Αν έδωσες πρόβλεψη, μπορείς να τη δεις στην εφαρμογή.</p>
          {/if}
        </div>
        <a class="public-button" href={publicAppHref('matches', {match: matchSlug})} data-testid="public-match-fan-entry">
          {voting ? 'Ψήφισε στην εφαρμογή' : fanEntry === 'mvp' ? 'Ψηφοφορία στην εφαρμογή' : 'Πρόβλεψη στην εφαρμογή'} <PublicIcon name="arrow" size={18} />
        </a>
      </section>
    {:else if matchSlug}
      <!-- The two-parameter entry also works for signed-in calendar members.
           Guest and Fan views derive Academy scope from the verified lookup. -->
      <a class="match-app-link" href={publicAppHref('matches',{match:matchSlug})} data-testid="public-match-app-entry">
        Άνοιγμα αγώνα στην εφαρμογή <PublicIcon name="arrow" size={18}/>
      </a>
    {/if}
    <MatchHistory {fixture} fixtures={data.site?.fixtures ?? []} />
    {#if back}
      <PublicDetailActions {back} label={academy ? 'Αγώνες Ακαδημίας' : fixture.status === 'Completed' ? 'Όλα τα αποτελέσματα' : 'Πρόγραμμα αγώνων'} canonical={matchPath} />
    {/if}
  </section>
</PublicShell>

<style>
  .match-intro {padding:0 0 clamp(16px,2.4vw,27px)}
  .match-intro h1 {font:800 clamp(31px,4.2vw,62px)/1 var(--club-display);text-wrap:balance;overflow-wrap:anywhere}
  .match-back {min-height:44px;display:inline-flex;align-items:center;margin-bottom:9px;color:var(--lf-color-link)}
  .match-scoreboard {border:1px solid var(--lf-color-border);border-block-start:3px solid var(--lf-color-accent);border-radius:var(--club-card-radius);background:var(--lf-color-surface);overflow:hidden}
  .match-scoreboard > header {align-items:center;flex-flow:row wrap;padding:14px clamp(14px,3vw,28px)}
  .match-status {color:var(--lf-color-text);border:1px solid var(--lf-color-border);border-radius:var(--club-button-radius);padding:4px 8px;font-size:.85rem}
  .match-status.match-live {
    display:inline-flex;align-items:center;gap:8px;
    color:var(--lf-color-on-accent);background:var(--lf-color-accent);border-color:var(--lf-color-accent);font-weight:700;
  }
  .match-status.match-live::before {content:'';width:8px;height:8px;border-radius:50%;background:currentColor}
  .match-app-link {display:inline-flex;align-items:center;gap:8px;min-height:44px;margin-block-start:12px;color:var(--lf-color-link);font-weight:700}
  .match-app-link:focus-visible,.match-back:focus-visible,.save-match:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  .competition {display:inline-flex;align-items:center;gap:8px;overflow-wrap:anywhere;min-width:0;font:700 17px/1.2 var(--club-display)}
  .competition :global(svg) {flex:none}
  .match-detail .match-teams {
    position:relative;isolation:isolate;gap:clamp(8px,2vw,24px);
    padding:clamp(24px,4vw,48px) clamp(10px,2vw,24px);
    background:linear-gradient(105deg,var(--lf-color-bg),transparent 55%,var(--lf-color-bg)),
      repeating-linear-gradient(105deg,transparent 0 34px,color-mix(in srgb,var(--lf-color-text) 3%,transparent) 34px 68px);
  }
  .match-teams::before,.match-teams::after {
    content:'';position:absolute;inset:0;pointer-events:none;z-index:-1;
    color:color-mix(in srgb,var(--lf-color-text) 12%,transparent)
  }
  .match-teams::before {width:50%;border-inline-end:1px solid currentColor}
  .match-teams::after {
    width:clamp(86px,16vw,196px);aspect-ratio:1;margin:auto;max-height:90%;
    border:1px solid currentColor;border-radius:50%;background:var(--lf-color-surface)
  }
  .match-detail .match-team {min-width:0}
  .match-detail .match-team h2 {text-wrap:balance;}
  .match-detail .match-team > span {max-width:100%;overflow-wrap:anywhere;}
  .match-intro .public-eyebrow {color:var(--lf-color-accent);overflow-wrap:anywhere;}
  @media(max-width:480px) {
    .match-detail .match-team > span {font-size:.75rem;letter-spacing:normal;}
    .match-detail .match-teams {grid-template-columns:minmax(0,1fr) minmax(64px,auto) minmax(0,1fr);}
    .match-detail .match-score strong {font-size:clamp(1.75rem,8vw,2.25rem);}
  }
  .match-detail .match-team :global(.public-team-crest) {
    display:grid;place-items:center;margin:auto;width:min(100%,clamp(58px,9vw,100px));height:auto;
    aspect-ratio:1;border:1px solid var(--lf-color-border);border-radius:50%;background:var(--lf-color-bg)
  }
  .match-detail .match-team :global(.public-team-crest img) {width:88%;height:88%;object-fit:contain}
  .match-detail .match-team :global(.public-team-initials) {font:800 clamp(16px,2.4vw,28px)/1 var(--club-display);color:var(--lf-color-text)}
  .match-detail .match-score {min-width:0;font-variant-numeric:tabular-nums}
  .match-detail .match-score strong {color:var(--lf-color-accent);white-space:nowrap}
  .match-detail .match-score .match-versus {color:var(--lf-color-accent);font-style:italic}
  .match-scoreboard .save-match {
    display:inline-flex;align-items:center;justify-content:center;min-height:44px;
    gap:10px;padding:8px 14px;background:var(--lf-color-accent);color:var(--lf-color-on-accent);
    font-weight:700;text-decoration:none;text-align:center
  }
  .match-scoreboard .save-match:hover {text-decoration:underline;text-underline-offset:4px}
  @media(max-width:680px){
    .match-detail .match-scoreboard > .match-facts {display:grid;grid-template-columns:1fr;gap:12px;justify-items:start}
    .match-scoreboard .save-match {width:100%}
    .match-scoreboard .match-facts p {margin:0;font-size:15px}
    .match-detail .match-team h2 {font-size:clamp(15px,4.2vw,20px)}
    .match-detail .match-team > span {font-size:12px;overflow-wrap:anywhere}
  }
  .match-score strong, .match-score .match-versus {font:800 clamp(28px,6vw,76px)/1 var(--club-display);color:var(--lf-color-text);font-variant-numeric:tabular-nums}
  .match-team h2 {overflow-wrap:anywhere}
  .match-scoreboard > .match-facts {display:flex;flex-flow:row wrap;gap:12px 24px;padding:14px clamp(14px,3vw,28px)}
  .match-facts p {display:flex;align-items:center;gap:7px;min-width:0;color:var(--lf-color-text);overflow-wrap:anywhere}
  .match-facts :global(svg) {flex:none;color:var(--lf-color-accent)}
  .match-facts small {color:var(--lf-color-muted);font-size:.8rem}
  .match-fan-entry {display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:1rem 2rem;margin-top:1rem;padding:clamp(16px,2.4vw,28px);border:1px solid var(--lf-color-border);border-radius:var(--club-card-radius);background:var(--lf-color-surface)}
  .match-fan-entry > div {flex:1 1 22rem;min-width:0}
  .match-fan-info {max-width:58ch;margin:.5rem 0 0;color:var(--lf-color-muted)}
  .match-fan-entry a:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:4px}
</style>

