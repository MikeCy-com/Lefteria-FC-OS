<script lang="ts">
  import type { components } from '../api/schema';
  import { matchesFixture, searchKey } from './fixture-month';
  import { archiveResults } from './archive-results';
  import { displayedFinalScore } from './home-match-showcase';
  import { greekDate } from './content';
  import Icon from './PublicIcon.svelte';

  let { archive, clubName }: { archive: components['schemas']['PublicSectionArchive']; clubName?: string | null } = $props();
  const result = $derived(archiveResults(archive, clubName));
  const totals = $derived([
    ['Αγώνες ομάδας',result.matches], ['Νίκες',result.missingScores ? '—' : result.wins],
    ['Ισοπαλίες',result.missingScores ? '—' : result.draws], ['Ήττες',result.missingScores ? '—' : result.losses]
  ]);
  let query = $state('');
  let archiveSearch = $state<HTMLInputElement>();
  $effect(() => {
    void archive.id;
    query = '';
  });
  const term = $derived(searchKey(query));
  const matches = $derived(result.completed.filter(row => matchesFixture(row, term)));
  const remaining = $derived(archive.fixtures.filter(row => row.status!=='Completed'));
</script>
{#if archive.fixtures.length}
  <dl class="archive-totals" aria-label="Απολογισμός ομάδας">{#each totals as [label,total]}<div><dt>{label}</dt><dd>{total}</dd></div>{/each}</dl>
  {#if result.missingScores}<p class="archive-note">Εκκρεμεί το τελικό σκορ σε αγώνες της ομάδας.</p>{/if}
{/if}
<div class="season-panels">
  <section class="season-panel"><h3><Icon name="trophy" size={20}/>Κορυφαίοι σκόρερ</h3>
    {#if result.scorers.length}<ol class="scorers">
      {#each result.scorers as player,i}<li><span>{i+1}</span>{#if player.image_url}<img src={player.image_url} alt="" loading="lazy" decoding="async" />{/if}<strong>{player.name}</strong><b>{player.statistics.goals}</b></li>{/each}
    </ol>{:else if archive.top_scorer_name}<p>{archive.top_scorer_name}{#if archive.top_scorer_goals != null} · {archive.top_scorer_goals} γκολ{/if}</p>
    {:else}<p>Δεν έχουν καταχωριστεί σκόρερ.</p>{/if}
  </section>
  <section class="season-panel"><h3><Icon name="calendar" size={20}/>Αποτελέσματα σεζόν</h3>
    {#if result.completed.length}
      <div class="archive-filter">
        <label>Αναζήτηση αποτελέσματος
          <input type="search" bind:this={archiveSearch} bind:value={query} data-testid="archive-search" placeholder="Ομάδα ή διοργάνωση"/>
        </label>
        <button type="button" disabled={!query} onclick={() => {query='';archiveSearch?.focus()}}>Καθαρισμός</button>
      </div>
      <p class="archive-count" role="status">{matches.length} από {result.completed.length} αποτελέσματα</p>
      <!-- svelte-ignore a11y_no_noninteractive_tabindex (Scrollable results are keyboard accessible.) -->
      <div class="results" role="region" aria-label="Αποτελέσματα σεζόν" tabindex="0">
        {#each matches as row (row.id)}
          <div class="match"><span>{row.home_team}</span><b>{displayedFinalScore(row) ?? '—'}</b><span>{row.away_team}</span><time datetime={row.match_date}>{greekDate(row.match_date)}{#if row.competition} · {row.competition}{/if}{#if !displayedFinalScore(row)} · Αναμονή σκορ{/if}</time></div>
        {:else}
          <p>Δεν βρέθηκαν αποτελέσματα για αυτή την αναζήτηση.</p>
        {/each}
      </div>
    {:else}<p>Δεν έχουν καταχωριστεί αποτελέσματα.</p>{/if}
  </section>
</div>
{#if archive.player_stats.length}
  <section class="season-panel roster"><h3><Icon name="users" size={20}/>Αποστολή σεζόν</h3>
    <ul>{#each archive.player_stats as player}
      <li>{#if player.image_url}<img src={player.image_url} alt="" loading="lazy" decoding="async" />{/if}<div><strong>{player.name}</strong>
        <small>{#if player.statistics.goals != null}{player.statistics.goals} γκολ{/if}{#if player.statistics.appearances != null}{player.statistics.goals != null ? ' · ' : ''}{player.statistics.appearances} συμ.{/if}</small>
      </div></li>
    {/each}</ul>
  </section>
{/if}
{#if remaining.length}
  <section class="season-panel other-fixtures"><h3>Άλλοι αγώνες της σεζόν</h3>
    {#each remaining as row}<div class="match"><span>{row.home_team}</span><b>–</b><span>{row.away_team}</span><time datetime={row.match_date}>{greekDate(row.match_date)}</time></div>{/each}
  </section>
{/if}

<style>
  .archive-totals{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:clamp(8px,1.3vw,16px);margin:0 0 clamp(20px,3vw,40px)}
  .archive-totals div,.season-panel{border:1px solid var(--lf-color-border);background:var(--lf-color-surface)}
  .archive-totals div{display:flex;flex-direction:column-reverse;align-items:center;text-align:center;padding:clamp(14px,2vw,24px)}
  .archive-totals dt,.archive-note,.season-panel p,.roster small,time{color:var(--lf-color-muted)}
  .archive-totals dt{font-size:.77rem;text-transform:uppercase}.archive-totals dd{font:800 clamp(26px,3vw,38px)/1 var(--club-display);margin:0 0 5px}
  .archive-totals div:nth-child(2) dd,.season-panel h3 :global(svg),.scorers b{color:var(--lf-color-accent)}
  .season-panels{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:clamp(12px,2vw,24px)}
  .season-panel{padding:clamp(16px,2vw,24px);min-width:0}.season-panel h3{margin:0 0 16px;display:flex;align-items:center;gap:8px;font:800 1.25rem/1.1 var(--club-display);text-transform:uppercase}
  .season-panel p{margin:0}.scorers,.roster ul{list-style:none;padding:0;margin:0}
  .scorers li,.roster li{display:flex;align-items:center;gap:10px;padding:8px;overflow-wrap:anywhere;min-width:0}
  .season-panel img{width:38px;height:42px;object-fit:cover;flex-shrink:0}.scorers b{margin-inline-start:auto}
  .results{max-height:24rem;overflow:auto;overscroll-behavior:contain}
  .match,.roster li{border:1px solid var(--lf-color-border);background:var(--lf-color-bg)}
  .match{display:grid;grid-template-columns:1fr auto 1fr auto;align-items:center;gap:8px;padding:8px;overflow-wrap:anywhere;font-size:.86rem}
  .match+.match{margin-top:7px}.match b{white-space:nowrap}.match time{font-size:.75rem}
  .roster,.other-fixtures{margin-top:clamp(12px,2vw,24px)}.roster ul{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:10px}
  .roster small{display:block}.archive-note{margin-top:-10px}
  @media(max-width:850px){.season-panels{grid-template-columns:1fr}.roster ul{grid-template-columns:repeat(3,minmax(0,1fr))}}
  @media(max-width:620px){.archive-totals,.roster ul{grid-template-columns:repeat(2,minmax(0,1fr))}.match{grid-template-columns:1fr auto 1fr}.match time{grid-column:1/-1}.roster li{flex-wrap:wrap}}
  .archive-filter {display:flex;align-items:end;gap:8px;flex-wrap:wrap}
  .archive-filter label {display:grid;gap:6px;flex:1 1 155px;min-width:0;color:var(--lf-color-muted);font-size:14px}
  .archive-filter input,.archive-filter button {min-width:0;min-height:44px;background:var(--lf-color-bg);padding:8px;border:1px solid var(--lf-color-border);color:var(--lf-color-text);font-size:16px}
  .archive-filter button {color:var(--lf-color-accent);font-weight:650;font-size:14px}
  .archive-filter button:disabled {color:var(--lf-color-muted)}
  .season-panel .archive-count {margin:10px 0;color:var(--lf-color-muted);font-size:14px}
  .results .match {grid-template-columns:1fr auto 1fr;padding:12px 8px;gap:8px;font-size:15px;line-height:1.35}
  .results .match span:first-child {text-align:right}
  .results .match b {font:800 21px/1 var(--club-display);color:var(--lf-color-accent);font-variant-numeric:tabular-nums}
  .results .match time {grid-column:1/-1;text-align:center;color:var(--lf-color-muted);font-size:13px}
  .scorers li+li {border-top:1px solid var(--lf-color-border)}
  .scorers li>span {min-width:2ch;color:var(--lf-color-muted)}
  .scorers b {font:800 22px/1 var(--club-display)}
  @media(max-width:440px){.roster ul{grid-template-columns:minmax(0,1fr)}}
</style>
