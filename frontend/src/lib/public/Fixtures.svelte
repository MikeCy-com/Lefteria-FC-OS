<script lang="ts">
  import { followSnapshot, snapshotInstant } from './fixture-clock';
  import { displayedFinalScore } from './home-match-showcase';
  import type { PublicSite, PublicFixture } from './types';
  import { fixtureStatus, greekDate } from './content';
  import { fixturePublicLink } from './public-urls';
  let { fixtures, site }: { fixtures: PublicFixture[]; site: PublicSite|null } = $props();
  const snapshot = $derived(site?.generated_at && site.time_zone
    ? snapshotInstant({ generated_at:site.generated_at, time_zone:site.time_zone }) : null);
  const instants = $derived(new Map(site?.fixture_clock?.map(row => [row.id, row.kickoff_at])));
  let clock = $state<number | null>(null);
  $effect(() => followSnapshot(snapshot, value => clock = value));
  const status = (row: PublicFixture) => fixtureStatus(row, snapshot === null ? null : clock ?? snapshot, instants.get(row.id));

</script>

<div class="public-fixtures" aria-label="Αγώνες και αποτελέσματα">
  {#each fixtures as fixture (fixture.id)}
    {@const href = fixturePublicLink(fixture)}
    {@const detailLabel = `Λεπτομέρειες αγώνα ${fixture.home_team} – ${fixture.away_team}`}
    <article class="fixture-row">
      <div>
        <p class="public-eyebrow">{fixture.competition || status(fixture)}</p>
        <time datetime={fixture.match_date}>{greekDate(fixture.match_date)}{fixture.match_time ? ` · ${fixture.match_time}` : ''}</time>
      </div>
      <div class="fixture-teams">
        <strong>{fixture.home_team}</strong>
        <span>{['Completed','Live','Half Time'].includes(fixture.status) ? displayedFinalScore(fixture) ?? '—' : '—'}</span>
        <strong>{fixture.away_team}</strong>
      </div>
      <div class="fixture-venue">
        <span>{status(fixture)}</span>
        {#if fixture.venue}<p>{fixture.venue}</p>{/if}
        {#if href}<a class="fixture-detail-link" {href} aria-label={detailLabel}>ΛΕΠΤΟΜΕΡΕΙΕΣ ↗</a>{/if}
      </div>
      {#if href}<a class="fixture-mobile-detail-link" {href} aria-label={detailLabel}>ΛΕΠΤΟΜΕΡΕΙΕΣ ΑΓΩΝΑ ↗</a>{/if}
    </article>
  {/each}
</div>
