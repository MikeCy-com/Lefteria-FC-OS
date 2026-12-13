<script lang="ts">
  import { onMount } from 'svelte';
  import { positionLabel } from '../player-position';
  import { searchKey } from './fixture-month';
  import { personPublicLink } from './public-urls';
  import { orderedPlayers, recordedNumber, statColumns, type StatKey } from './team-tables';
  import type { SectionPlayer } from './sections-types';
  import AcademyGroupExplorer from './AcademyGroupExplorer.svelte';
  import Icon from './PublicIcon.svelte';
  import PublicImage from './PublicImage.svelte';
  import SquadNumber from './SquadNumber.svelte';

  let { players, statistics = false }: { players: SectionPlayer[]; statistics?: boolean } = $props();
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
              {@const href = personPublicLink('player', player)}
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
      <div class="grid">
        {#each rows as player (player.id)}
          {@const href = personPublicLink('player', player)}
          {@const numbered = player.number != null && player.number !== ''}
          <article data-testid="group-public-player">
            <div class="portrait">
              {#if !player.image_url && player.number != null && player.number !== ''}
                <SquadNumber number={player.number}/>
              {:else}
                <PublicImage src={player.image_url} alt=""/>
              {/if}
            </div>
            <div class="identity">
              <h3>
                {#if href}
                  <a {href}>{player.name}<Icon name="arrow" size={16}/></a>
                {:else}{player.name}{/if}
              </h3>
              {#if numbered || player.position}
                <p>{#if numbered}<strong>#{player.number}</strong>{/if}{player.position ? positionLabel(player.position) : ''}</p>
              {/if}
            </div>
          </article>
        {/each}
      </div>
    {/if}
  {/snippet}
</AcademyGroupExplorer>

<style>
  .grid {display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,205px),1fr));gap:16px}
  article {position:relative;min-width:0;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);border-radius:var(--club-card-radius);overflow:hidden}
  .portrait {display:grid;place-items:center;aspect-ratio:5/4;background:linear-gradient(112deg,transparent 58%,#ffffff06 58% 61%,transparent 61% 64%,#ffffff06 64% 67%,transparent 67%),var(--lf-color-bg)}
  .portrait :global(img) {width:100%;height:100%;object-fit:cover}
  .portrait :global(img[data-fallback="true"]) {width:48%;height:auto;object-fit:contain}
  .identity {padding:14px;border-top:2px solid var(--lf-color-accent);overflow-wrap:anywhere}
  h3 {margin:0;font:800 21px/1.15 var(--club-display)}
  h3 a,.identity p {display:flex;align-items:center;gap:8px}
  h3 a {justify-content:space-between;color:inherit;text-decoration:none}
  h3 a:after {content:"";position:absolute;inset:0}
  h3 a :global(svg) {flex:none;color:var(--lf-color-accent)}
  article:has(a:hover),article:focus-within {border-color:var(--lf-color-accent)}
  article:focus-within {outline:2px solid var(--lf-color-accent);outline-offset:2px}
  .identity p,.note {margin:6px 0 0;color:var(--lf-color-muted);font-size:15px;flex-wrap:wrap}
  strong {color:var(--lf-color-accent);font-variant-numeric:tabular-nums}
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
    .grid {grid-template-columns:repeat(2,minmax(0,1fr));gap:10px}
    article {display:flex;flex-direction:column}
    .identity {padding:10px;order:-1;border:0;border-bottom:2px solid var(--lf-color-accent);flex:1}
    h3 {font-size:18px}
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
