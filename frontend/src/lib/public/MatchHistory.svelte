<script lang="ts">
  import PublicSectionHeading from './PublicSectionHeading.svelte';
  import type { PublicFixture } from './types';
  import { greekDate } from './content';
  import { fixturePublicLink } from './public-urls';
  import { matchHistory } from './match-history';

  let { fixture, fixtures }: { fixture: PublicFixture; fixtures: PublicFixture[] } = $props();
  const history = $derived(matchHistory(fixture, fixtures));
</script>

{#if history.results.length}
  <section class="encounters" aria-labelledby="encounters-title">
    <header>
      <PublicSectionHeading id="encounters-title" eyebrow={fixture.home_team + ' – ' + fixture.away_team} title="Ιστορικό αναμετρήσεων" />
      <span>{history.results.length} {history.results.length === 1 ? 'αγώνας' : 'αγώνες'}</span>
    </header>
    <dl>
      <div><dt>Νίκες · {fixture.home_team}</dt><dd>{history.homeWins}</dd></div>
      <div><dt>Ισοπαλίες</dt><dd>{history.draws}</dd></div>
      <div><dt>Νίκες · {fixture.away_team}</dt><dd>{history.awayWins}</dd></div>
    </dl>
    <ul>
      {#each history.results as result (result.id)}
        <li><a href={fixturePublicLink(result)}>
          <time datetime={result.match_date}>{greekDate(result.match_date)}</time>
          <span>{result.home_team} – {result.away_team}</span>
          <strong aria-label={`Σκορ ${result.home_score} προς ${result.away_score}`}>{result.home_score}–{result.away_score}</strong>
        </a></li>
      {/each}
    </ul>
  </section>
{/if}

<style>
  .encounters{margin-top:1rem;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);padding:clamp(14px,2.4vw,28px)}
  header{display:flex;align-items:baseline;justify-content:space-between;gap:.75rem;flex-wrap:wrap}
  header span{color:var(--lf-color-accent);font-weight:700}
  dl{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:5px;margin:1rem 0}
  dl div{display:flex;flex-direction:column-reverse;justify-content:flex-end;align-items:center;text-align:center;padding:.6rem .3rem;border:1px solid var(--lf-color-border);background:var(--lf-color-bg)}
  dt{font-size:.84rem;line-height:1.2;overflow-wrap:anywhere} dd{font:800 1.65rem/1.1 var(--club-display);margin:0 0 .22rem;color:var(--lf-color-accent)}
  ul{list-style:none;padding:0;margin:0} li{border-top:1px solid var(--lf-color-border)}
  a span {overflow-wrap:anywhere}
  a:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  a[href] strong::after {content:' ↗';font-size:15px;color:var(--lf-color-accent)}
  a{display:grid;grid-template-columns:minmax(8rem,auto) minmax(0,1fr) auto;align-items:center;gap:1.2rem;min-height:44px;padding:.5rem 0;color:inherit;text-decoration:none}
  a[href]:hover,a:focus-visible{color:var(--lf-color-accent)} time{font-size:.85rem} strong{font:800 1.22rem/1 var(--club-display)}
  @media(max-width:600px){a{grid-template-columns:minmax(0,1fr) auto;gap:.25rem .75rem}time{grid-column:1}a span{grid-row:2;grid-column:1}strong{grid-column:2;grid-row:1/3}}
</style>
