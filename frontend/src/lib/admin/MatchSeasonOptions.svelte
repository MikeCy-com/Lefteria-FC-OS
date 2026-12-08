<script lang="ts">
  import type { MatchSeason } from './match-seasons';
  let { options, selected }: { options: MatchSeason[]; selected: string } = $props();

  const repeatedNames = $derived.by(() => {
    const seen = new Set<string>();
    const repeated = new Set<string>();
    for (const season of options) {
      if (seen.has(season.name)) repeated.add(season.name);
      seen.add(season.name);
    }
    return repeated;
  });
</script>

<option value="">Χωρίς επιλογή</option>
{#if selected && !options.some(season => season.id === selected)}
  <option value={selected} disabled>Η σεζόν δεν είναι πλέον διαθέσιμη</option>
{/if}
{#each options as season (season.id)}
  <option value={season.id}>{season.name}{repeatedNames.has(season.name) ? ' · ' + season.id : ''}</option>
{/each}
