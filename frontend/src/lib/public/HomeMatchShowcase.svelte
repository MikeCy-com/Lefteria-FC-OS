<script lang="ts">
  import {onMount} from 'svelte';
  import type {PublicSite,PublicFixture} from './types';
  import {snapshotInstant,nextPublicFixture,fixtureCountdown} from './fixture-clock';
  import {greekDate} from './content';
  import {fixturePublicLink} from './public-urls';
  import {latestCompletedFirstTeamFixtures,displayedFinalScore} from './home-match-showcase';
  import TeamCrest from './TeamCrest.svelte';
  let {site,available=true}:{site:PublicSite|null;available?:boolean}=$props();
  let now=$state<number|null>(null);
  const snapshot=$derived(site?.generated_at&&site.time_zone?snapshotInstant({generated_at:site.generated_at,time_zone:site.time_zone}):null);
  const current=$derived(snapshot===null?null:now??snapshot);
  const firstTeam=$derived((site?.fixtures??[]).filter(f=>f.organization_id==='lefteria_fc').map(f=>({...f,kickoff_at:site?.fixture_clock?.find(t=>t.id===f.id)?.kickoff_at??null})));
  const next=$derived(nextPublicFixture(firstTeam,current));
  const last=$derived(latestCompletedFirstTeamFixtures(firstTeam)[0]);
  const remaining=$derived(next&&current!==null?fixtureCountdown(next,current):null);
  const score=$derived(last?displayedFinalScore(last):null);
  onMount(()=>{const update=()=>now=Date.now();update();const timer=window.setInterval(update,1000);return()=>window.clearInterval(timer);});
</script>
{#snippet teams(fixture:PublicFixture,center:string)}
  <div class="showcase-teams">
    <div><TeamCrest name={fixture.home_team} logo={fixture.home_team_logo} clubName={site?.club?.name} clubLogo={site?.club?.logo_url}/><strong class="public-card-title">{fixture.home_team}</strong></div>
    <strong class="showcase-score">{center}</strong>
    <div><TeamCrest name={fixture.away_team} logo={fixture.away_team_logo} clubName={site?.club?.name} clubLogo={site?.club?.logo_url}/><strong class="public-card-title">{fixture.away_team}</strong></div>
  </div>
{/snippet}
<section class="home-match-showcase" aria-label="Αγώνες πρώτης ομάδας" data-testid="home-match-showcase">
  {#if !available}
    <div class="showcase-unavailable" role="status" data-testid="home-match-showcase-unavailable">
      <div><p class="public-eyebrow">ΚΕΝΤΡΟ ΑΓΩΝΩΝ</p><h2>Τα στοιχεία αγώνων δεν είναι διαθέσιμα αυτή τη στιγμή.</h2>
        <p>Δοκιμάστε ξανά αργότερα ή ανοίξτε το πρόγραμμα της ομάδας.</p></div>
      <a class="public-button public-button-outline" href="/team?tab=schedule">ΠΡΟΓΡΑΜΜΑ ΑΓΩΝΩΝ ↗</a>
    </div>
  {:else}
  <article class="showcase-card">
    <h2>ΕΠΟΜΕΝΟΣ ΑΓΩΝΑΣ</h2>
    {#if next}
      <p class="public-caption">{next.competition??''} · {greekDate(next.match_date)} {next.match_time??''}</p>
      {@render teams(next,'VS')}
      {#if remaining}<div class="showcase-countdown" aria-label="Αντίστροφη μέτρηση">{#each remaining as value,i}<div><strong>{String(value).padStart(2,'0')}</strong><small>{['ΗΜΕΡΕΣ','ΩΡΕΣ','ΛΕΠΤΑ','ΔΕΥΤ.'][i]}</small></div>{/each}</div>{/if}
      {#if next.venue}<p>{next.venue}</p>{/if}
      <a class="public-button public-button-outline" href={fixturePublicLink(next)}>ΛΕΠΤΟΜΕΡΕΙΕΣ ΑΓΩΝΑ ↗</a>
    {:else}<p>Δεν έχει δημοσιευτεί επόμενος αγώνας.</p><a class="public-button public-button-outline" href="/team?tab=schedule">ΠΡΟΓΡΑΜΜΑ ↗</a>{/if}
  </article>
  <article class="showcase-card">
    <h2>ΤΕΛΕΥΤΑΙΟΣ ΑΓΩΝΑΣ</h2>
    {#if last}
      <p class="public-caption">{last.competition??''} · {greekDate(last.match_date)}</p>
      {@render teams(last,score??'—')}
      <p>{score===null?'Το τελικό σκορ δεν έχει δημοσιευτεί.':'Τελικό αποτέλεσμα'}</p>
      <a class="public-button public-button-outline" href={fixturePublicLink(last)}>ΛΕΠΤΟΜΕΡΕΙΕΣ ΑΓΩΝΑ ↗</a>
    {:else}<p>Δεν έχουν δημοσιευτεί αποτελέσματα.</p><a class="public-button public-button-outline" href="/team?tab=results">ΑΠΟΤΕΛΕΣΜΑΤΑ ↗</a>{/if}
  </article>
  {/if}
</section>
<style>
.home-match-showcase{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:var(--lf-layout-card-gap,16px);padding:24px var(--lf-layout-gutter,28px)}
.showcase-unavailable{grid-column:1/-1;display:flex;align-items:center;justify-content:space-between;gap:24px;padding:clamp(20px,3vw,34px);border:1px solid var(--lf-color-border,#303030);border-inline-start:3px solid var(--lf-color-accent,#f5a623);background:var(--lf-color-surface,#111);color:var(--lf-color-text,#fff)}
.showcase-unavailable h2{margin:0;color:var(--lf-color-text,#fff);font:800 clamp(20px,2.4vw,30px)/1.1 'Fira Sans Extra Condensed',sans-serif}
.showcase-unavailable p:not(.public-eyebrow){margin:8px 0 0;color:var(--lf-color-muted,#aaa);font-size:14px;line-height:1.55}
.showcase-unavailable .public-eyebrow{margin:0 0 6px;color:var(--lf-color-accent,#f5a623);font-size:11px;font-weight:800;letter-spacing:.1em}
.showcase-unavailable .public-button{flex:none}
.showcase-card{background:var(--lf-color-bg,#080808);border:1px solid var(--lf-color-border,#303030);color:var(--lf-color-text,#fff);border-radius:0;display:flex;flex-direction:column;align-items:center;text-align:center;gap:14px;padding:24px 16px;min-width:0}
.showcase-card h2{color:var(--lf-color-accent,#f5a623);margin:0}
.showcase-card p{margin:0}
.showcase-teams{width:100%;display:grid;grid-template-columns:minmax(0,1fr) auto minmax(0,1fr);align-items:center;gap:12px}
.showcase-teams>div{display:grid;justify-items:center;gap:10px;overflow-wrap:anywhere;min-width:0}
.showcase-teams :global(.public-team-crest){width:clamp(60px,8vw,100px);height:clamp(60px,8vw,100px);margin:0}
.showcase-score{font-size:clamp(24px,4vw,48px);font-variant-numeric:tabular-nums;white-space:nowrap;color:var(--lf-color-accent,#f5a623)}
.showcase-countdown{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:8px;width:min(100%,320px)}
.showcase-countdown>div{border:1px solid var(--lf-color-border,#393939);padding:8px 2px;display:grid;gap:4px}
.showcase-countdown strong{font-size:24px;font-variant-numeric:tabular-nums}
.showcase-countdown small{font-size:10px}
.showcase-card .public-button{margin-top:auto}
@media(max-width:767px){.home-match-showcase{grid-template-columns:minmax(0,1fr);padding:16px var(--lf-layout-gutter,16px)}.showcase-unavailable{align-items:flex-start;flex-direction:column;gap:16px}}
</style>
