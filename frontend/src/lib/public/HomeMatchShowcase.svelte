<script lang="ts">
  import { onMount, type Snippet } from 'svelte';
  import type { PublicSite } from './types';
  import { snapshotInstant, upcomingPublicFixtures } from './fixture-clock';
  import { greekDate } from './content';
  import { fixturePublicLink } from './public-urls';
  import { latestCompletedFirstTeamFixtures, displayedFinalScore } from './home-match-showcase';
  import { defaultPublicClubTeam, matchesPublicClubTeam, publishedClubTeams } from './team-scope';
  import TeamCrest from './TeamCrest.svelte';
  import Icon from './PublicIcon.svelte';

  let { site, available = true, standings }: { site: PublicSite | null; available?: boolean; standings?: Snippet } = $props();
  let view = $state<'upcoming' | 'results'>('upcoming');
  let now = $state<number | null>(null);
  const teams = $derived(publishedClubTeams(site?.teams));
  const teamId = $derived(defaultPublicClubTeam(teams)?.id ?? null);
  const firstTeam = $derived((site?.fixtures ?? []).filter(match =>
    match.organization_id === 'lefteria_fc' && matchesPublicClubTeam(match.team_id, teamId, teams.length)));
  const snapshot = $derived(site?.generated_at && site.time_zone
    ? snapshotInstant({generated_at: site.generated_at, time_zone: site.time_zone}) : null);
  const timed = $derived(firstTeam.map(match => ({...match,
    kickoff_at: site?.fixture_clock?.find(clock => clock.id === match.id)?.kickoff_at ?? null})));
  const rows = $derived((view === 'results' ? latestCompletedFirstTeamFixtures(firstTeam)
    : upcomingPublicFixtures(timed, snapshot === null ? null : now ?? snapshot)).slice(0, 4));
  const fullSchedule = $derived(view === 'results' ? '/team?tab=results' : '/team?tab=schedule');
  onMount(() => {
    const update = () => { now = Date.now(); };
    update();
    const interval = window.setInterval(update, 1000);
    return () => window.clearInterval(interval);
  });
</script>
<section class="match-centre" aria-labelledby="home-match-centre-title" data-testid="home-match-showcase">
  <header>
    <div><p class="public-eyebrow" data-section-eyebrow>ΟΜΑΔΑ</p><h2 id="home-match-centre-title" data-section-title>ΑΓΩΝΙΣΤΙΚΗ <span class="title-accent">ΔΡΑΣΗ</span></h2></div>
    <a href={fullSchedule}>Όλοι οι αγώνες <Icon name="arrow" size={16}/></a>
  </header>
  <div class="centre-columns" class:with-standings={!!standings}>
    <div class="centre-fixtures">
      {#if !available}
        <p role="status" data-testid="home-match-showcase-unavailable">Τα στοιχεία αγώνων δεν είναι διαθέσιμα αυτή τη στιγμή.</p>
      {:else}
        <div class="centre-filters" role="group" aria-label="Αγώνες">
          <button type="button" aria-pressed={view === 'upcoming'} onclick={() => view = 'upcoming'}>Επόμενοι</button>
          <button type="button" aria-pressed={view === 'results'} onclick={() => view = 'results'}>Αποτελέσματα</button>
        </div>
        {#if rows.length}
          <ol>
            {#each rows as match (match.id)}
              <li><a href={fixturePublicLink(match)} class="fixture-line">
                <time datetime={match.match_date}>{greekDate(match.match_date)}{#if match.match_time}<small>{match.match_time}</small>{/if}</time>
                <span class="teams">
                  <span class="side home"><strong>{match.home_team}</strong><TeamCrest name={match.home_team} logo={match.home_team_logo} clubName={site?.club?.name} clubLogo={site?.club?.logo_url}/></span>
                  <b class="score">{view === 'results' ? displayedFinalScore(match) ?? '—' : 'VS'}</b>
                  <span class="side"><TeamCrest name={match.away_team} logo={match.away_team_logo} clubName={site?.club?.name} clubLogo={site?.club?.logo_url}/><strong>{match.away_team}</strong></span>
                </span>
                <span class="venue">{match.venue ?? ''}</span><Icon name="arrow" size={15}/>
              </a></li>
            {/each}
          </ol>
        {:else}
          <p role="status">{view === 'results' ? 'Δεν έχουν δημοσιευτεί αποτελέσματα.' : 'Δεν υπάρχουν προγραμματισμένοι αγώνες.'}</p>
        {/if}
      {/if}
    </div>
    {#if standings}{@render standings()}{/if}
  </div>
</section>
<style>
  .match-centre { min-width:0;color:var(--lf-color-text); }
  header { display:flex;gap:12px;align-items:end;justify-content:space-between;border-bottom:1px solid var(--lf-color-border);padding-bottom:18px; }
  header p,.centre-filters button,header a { font:800 .85rem/1.2 var(--club-display);text-transform:uppercase; }
  header p { color:var(--lf-color-accent);margin:0 0 6px;letter-spacing:.08em; }
  h2 { font:900 clamp(34px,4vw,60px)/1 var(--club-display);margin:0; }
  header a { display:inline-flex;align-items:center;gap:8px;min-height:44px;color:inherit; }
  .centre-columns { display:grid;align-items:start;gap:var(--lf-layout-card-gap,24px);margin-top:clamp(16px,3vw,40px); }
  .centre-columns.with-standings { grid-template-columns:minmax(0,1.9fr) minmax(0,1fr); }
  .centre-fixtures { min-width:0; }
  .centre-filters { display:flex;gap:20px;border-bottom:1px solid var(--lf-color-border); }
  .centre-filters button { min-height:44px;border-bottom:3px solid transparent;color:var(--lf-color-muted); }
  .centre-filters button[aria-pressed="true"] { border-color:var(--lf-color-accent);color:var(--lf-color-text); }
  ol { padding:0;margin:0;list-style:none; }
  .fixture-line { display:grid;grid-template-columns:minmax(72px,.8fr) minmax(0,2.7fr) minmax(50px,.7fr) 16px;align-items:center;gap:clamp(6px,1vw,16px);min-height:78px;border-bottom:1px solid var(--lf-color-border);padding:10px 4px;color:inherit; }
  time,.venue { font:.86rem/1.2 var(--club-display); }
  time { font-weight:700; } time small { display:block;margin-top:3px;font-weight:400; }
  .teams { display:grid;grid-template-columns:minmax(0,1fr) auto minmax(0,1fr);align-items:center;gap:8px; }
  .side { display:flex;align-items:center;gap:7px;min-width:0;font:800 clamp(13px,1.3vw,20px)/1.08 var(--club-display);overflow-wrap:anywhere; }
  .side.home { justify-content:end;text-align:end; }
  .side :global(.public-team-crest) { flex:none;width:28px;height:28px; }
  .score { min-width:44px;padding:8px 4px;border:1px solid var(--lf-color-border);font:800 1.1rem/1 var(--club-display);text-align:center;white-space:nowrap; }
  .venue,time small { color:var(--lf-color-muted); }
  .fixture-line:hover,header a:hover { color:var(--lf-color-accent); }
  .centre-fixtures > p { padding-block:14px;color:var(--lf-color-muted); }
  @media(max-width:1100px) { .centre-columns.with-standings { grid-template-columns:minmax(0,1fr); } }
  @media(max-width:600px) {
    .fixture-line { grid-template-columns:minmax(0,1fr) auto;grid-template-areas:'date arrow' 'clubs clubs' 'venue venue';gap:7px; }
    .fixture-line time { grid-area:date; } time small { display:inline;margin-left:6px; }
    .fixture-line > :global(svg) { grid-area:arrow; } .teams { grid-area:clubs; } .venue { grid-area:venue; }
    .venue:empty { display:none; }
  }
</style>
