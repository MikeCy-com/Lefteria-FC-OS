<script lang="ts">
  import SquadPortraits from './SquadPortraits.svelte';
  import { onMount } from 'svelte';
  import { positionLabel } from '../player-position';
  import { searchKey } from './fixture-month';
  import { personPublicLink } from './public-urls';
  import { orderedPlayers, recordedNumber, statColumns, type StatKey } from './team-tables';
  import type { SectionPlayer } from './sections-types';
  import AcademyGroupExplorer from './AcademyGroupExplorer.svelte';

  import {academyGroupSegment} from './academy-group-urls';
  import type {PublicGroup} from './types';
  let { players, group, statistics = false }: { players: SectionPlayer[]; group?:PublicGroup; statistics?: boolean } = $props();
  function profile(player:SectionPlayer){
    const path=personPublicLink('player',player);
    return path&&group&&player.academy_group_ids.includes(group.id)?path+'?group='+encodeURIComponent(academyGroupSegment(group)):path;
  }
  const columns = statColumns.filter(([key]) =>
    key === 'appearances' || key === 'goals' || key === 'assists' || key === 'minutes_played');
  const compact: Partial<Record<StatKey, string>> = { appearances: 'Συμ.', assists: 'Ασ.', minutes_played: 'Λεπ.' };
  let interactive = $state(false);
  onMount(() => { interactive = true; });

  let sort = $state<StatKey | null>(null);
  let ascending = $state(false);
  const items = $derived(sort ? orderedPlayers(players, sort, ascending) : players);

  function order(key: StatKey) {
    // Third press returns to the published order, including ties and missing values.
    if (sort === key && ascending) sort = null;
    else {
      ascending = sort === key;
      sort = key;
    }
  }

  function matches(player: SectionPlayer, query: string) {
    const number = String(player.number ?? '').trim();
    return searchKey(player.name).includes(query) ||
      (number !== '' && (query === number || query === '#' + number));
  }
</script>

<AcademyGroupExplorer {items} {matches} label="Όνομα ή αριθμός φανέλας" all="Όλες οι θέσεις"
  category={player => player.position ? positionLabel(player.position) : ''}>
  {#snippet children(rows)}
    {#if statistics}
      <!-- svelte-ignore a11y_no_noninteractive_tabindex (Narrow screens need keyboard scrolling.) -->
      <div class="scroll" tabindex="0" role="region" aria-label="Πίνακας δημοσιευμένων ατομικών στατιστικών">
        <table>
          <thead>
            <tr>
              <th scope="col">Αθλητής</th>
              {#each columns as [key, title]}
                <th scope="col" aria-sort={sort === key ? (ascending ? 'ascending' : 'descending') : undefined}>
                  {#if interactive}
                    <button type="button" aria-label={title} onclick={() => order(key)}>
                      <span class="full">{title}</span><span class="compact">{compact[key] ?? title}</span>
                      <span class="direction" aria-hidden="true">{sort === key ? (ascending ? '↑' : '↓') : '↕'}</span>
                    </button>
                  {:else}{title}{/if}
                </th>
              {/each}
            </tr>
          </thead>
          <tbody>
            {#each rows as player (player.id)}
              {@const href = profile(player)}
              <tr>
                <th scope="row">
                  {#if href}<a {href}>{player.name}</a>{:else}{player.name}{/if}
                </th>
                {#each columns as [key]}
                  {@const value = recordedNumber(player.statistics?.[key])}
                  <td class:active={sort === key} class:missing={value === null}>{value ?? '—'}</td>
                {/each}
              </tr>
            {/each}
          </tbody>
        </table>
      </div>
      <p class="note">Η παύλα δηλώνει ότι δεν έχει δημοσιευτεί τιμή.</p>
    {:else}
      <SquadPortraits players={rows} {profile} academy/>
    {/if}
  {/snippet}
</AcademyGroupExplorer>

<style>
  .note {margin:8px 0;color:var(--lf-color-muted);font-size:15px}
  .scroll {overflow-x:auto;border:1px solid var(--lf-color-border)}
  .scroll:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:3px}
  table {width:100%;border-spacing:0;font-variant-numeric:tabular-nums}
  th,td {padding:0 10px;text-align:center;border-bottom:1px solid var(--lf-color-border);height:48px}
  th:first-child {position:sticky;left:0;min-width:110px;text-align:start;overflow-wrap:anywhere;border-right:1px solid var(--lf-color-border);background:var(--lf-color-surface)}
  th a {display:flex;align-items:center;min-height:44px;color:inherit;text-underline-offset:4px;text-decoration-color:var(--lf-color-accent)}
  th a:focus-visible,button:focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:-2px}
  thead th {font:700 17px var(--club-display);background:var(--lf-color-surface)}
  button {min-width:44px;min-height:44px;padding:0;white-space:nowrap;cursor:pointer;background:none;border:0;color:inherit;font:inherit}
  .compact {display:none}
  .direction,button:hover,th[aria-sort],.active {color:var(--lf-color-accent)}
  .active {background:color-mix(in srgb,var(--lf-color-accent) 7%,transparent)}
  .missing {color:var(--lf-color-muted)}
  @media(max-width:600px){
    td,th {padding-inline:6px}
  }
  @media(max-width:480px){
    .full {display:none}
    .compact {display:inline}
    th,td {padding-inline:1px}
    th:first-child {min-width:78px;padding-inline:5px;font-size:15px}
    thead th {font-size:15px}
  }
</style>
