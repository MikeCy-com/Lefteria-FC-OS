<script lang="ts">
  import type {PublicSite,PublicGroup,PublicArticle} from './types';
  import {latestCompletedFirstTeamFixtures,displayedFinalScore} from './home-match-showcase';
  import {fixturePublicLink} from './public-urls';
  import {articleLink,greekDate} from './content';
  import Icon from './PublicIcon.svelte';
  let {site,groups,articles,newsAvailable}:{site:PublicSite|null;groups:PublicGroup[];articles:PublicArticle[];newsAvailable:boolean}=$props();
  const live=$derived(site?.fixtures.find(f=>f.organization_id==='lefteria_fc'&&['Live','Half Time'].includes(f.status)));
  const last=$derived(latestCompletedFirstTeamFixtures(site?.fixtures??[])[0]);
  const score=$derived(live?displayedFinalScore(live):last?displayedFinalScore(last):null);
  const academyGroups=$derived(new Set(groups.filter(g=>g.organization_id==='lefteria_fc_academy').map(g=>g.id)).size);
  const latest=$derived(newsAvailable?articles[0]:undefined);
</script>
<div class="stadium-pulse" data-testid="home-club-pulse" aria-label="Η ζωή του συλλόγου">
  <a class="stadium-pulse-item" href={live?fixturePublicLink(live):last?fixturePublicLink(last):'/team?tab=schedule'}>
    <span class="public-caption"><span class="stadium-pulse-dot" class:live={!!live}></span>{live?'ΕΝΗΜΕΡΩΣΗ ΑΓΩΝΑ':last?'ΤΕΛΕΥΤΑΙΟ ΑΠΟΤΕΛΕΣΜΑ':'MATCHDAY'}</span>
    {#if live||last}<strong class="public-card-title">{(live??last)?.home_team} <span class="stadium-score">{score??'—'}</span> {(live??last)?.away_team}</strong>
      <small>{live?(live.status==='Half Time'?'Ημίχρονο · τελευταία ενημέρωση':'Σε εξέλιξη · τελευταία ενημέρωση'):greekDate(last?.match_date??null)}</small>
    {:else}<strong>Το πρόγραμμα της ομάδας</strong><small>Οι επίσημοι αγώνες</small>{/if}
    <Icon name="arrow" size={18}/>
  </a>
  <a class="stadium-pulse-item" href="/academy/groups">
    <span class="public-caption">THE NEXT GENERATION</span>
    <strong class="public-card-title">{academyGroups?academyGroups+' τμήματα Ακαδημίας':'Γνώρισε την Ακαδημία'}</strong>
    <small>Discipline · Development · Dreams</small><Icon name="arrow" size={18}/>
  </a>
  <a class="stadium-pulse-item" href={latest?articleLink(latest):'/news'}>
    <span class="public-caption">CLUB JOURNAL</span><strong class="public-card-title">{latest?.title??'Νέα του συλλόγου'}</strong>
    <small>{latest?.created_at?greekDate(latest.created_at):'Επίσημες ανακοινώσεις'}</small><Icon name="arrow" size={18}/>
  </a>
</div>
<style>
.stadium-pulse{width:100%;display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:var(--lf-layout-card-gap,16px);max-width:var(--lf-layout-page-max-width,1280px);margin:0 auto}
.stadium-pulse-item{position:relative;display:grid;align-content:start;gap:8px;min-width:0;padding:16px 30px 16px 14px;border-top:1px solid var(--lf-color-border,#494949);text-decoration:none;color:var(--lf-color-text,#fff)}
.stadium-pulse-item:focus-visible,.stadium-pulse-item:hover{border-top-color:var(--lf-color-accent,#f6bb38)}
.stadium-pulse-item>.public-caption{display:flex;align-items:center;gap:7px;letter-spacing:.08em;font-size:11px;font-weight:700;color:var(--lf-color-accent,#f6bb38)}
.stadium-pulse-item strong{font-family:var(--lf-card-family,'Fira Sans',sans-serif);font-size:var(--lf-card-desktop,18px);font-weight:var(--lf-card-weight,700);line-height:var(--lf-card-line,1.3);overflow-wrap:anywhere;display:-webkit-box;-webkit-line-clamp:3;-webkit-box-orient:vertical;overflow:hidden}
.stadium-pulse-item small{font-size:12px;color:var(--lf-color-muted,#bdbdbd)}
.stadium-pulse-item :global(svg){position:absolute;right:5px;top:17px;color:var(--lf-color-accent,#f6bb38)}
.stadium-pulse-dot{width:7px;height:7px;border:1px solid currentColor;border-radius:50%}
.stadium-pulse-dot.live{background:currentColor}
.stadium-score{color:var(--lf-color-accent,#f6bb38);font-variant-numeric:tabular-nums;white-space:nowrap}
@media(max-width:767px){.stadium-pulse{grid-template-columns:1fr;gap:4px}.stadium-pulse-item{padding:12px 30px 12px 0}.stadium-pulse-item strong{font-size:var(--lf-card-mobile,16px)}}
</style>
