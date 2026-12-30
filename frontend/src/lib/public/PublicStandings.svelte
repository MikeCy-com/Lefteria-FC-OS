<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import type { PublicSectionStanding } from './types';
  import { clubRow, standingsTables } from './team-tables';
  import Icon from './PublicIcon.svelte';
  import { standingsMatches } from './standings-view';
  import StandingsComparison from './StandingsComparison.svelte';
  import TeamCrest from './TeamCrest.svelte';

  let { standings, teamName, clubLogo }: {
    standings: PublicSectionStanding[]; teamName: string; clubLogo?: string | null;
  } = $props();
  let selected = $state('');
  const groups = $derived(standingsTables(standings));
  let query = $state('');
  let search = $state<HTMLInputElement>();
  const matches = $derived(standingsMatches(groups, selected, query));
  function clear() {
    query = '';
    search?.focus();
  }
  const groupLabel = (group: typeof groups[number]) =>
    [group.competition || teamName, group.season || 'Χωρίς δηλωμένη σεζόν'].join(' · ');
</script>

<div class="standings-view">
  <header>
    {#if groups.length > 1}
      <ChoiceSearch title="Διοργάνωση και σεζόν">
        <label class="picker">Διοργάνωση και σεζόν
          <select bind:value={selected} data-testid="standings-filter">
            <option value="">Όλες οι βαθμολογίες</option>
            {#each groups as group (group.key)}
              <option value={group.key}>{groupLabel(group)}</option>
            {/each}
          </select>
        </label>
      </ChoiceSearch>
    {/if}
    <label class="lookup">Αναζήτηση ομάδας
      <span>
        <Icon name="search" size={18}/>
        <input bind:this={search} type="search" bind:value={query} maxlength="100" placeholder="Όνομα ομάδας"
          onkeydown={e => { if (e.key === 'Escape' && query) { e.preventDefault(); clear(); } }} />
      </span>
    </label>
    {#if query.trim()}
      <button onclick={clear} type="button" class="clear"><Icon name="close" size={16}/>Καθαρισμός</button>
    {/if}
  </header>
  <div role="status" aria-atomic="true">
    {#if query.trim()}
      {#if matches.rows.size}
        <p>{matches.rows.size} {matches.rows.size === 1 ? 'καταχώριση' : 'καταχωρίσεις'} · Οι θέσεις είναι αυτές της πλήρους βαθμολογίας.</p>
      {:else}
        <p>Δεν βρέθηκε ομάδα. Άλλαξε το όνομα ή τη διοργάνωση.</p>
      {/if}
    {/if}
  </div>
  {#each matches.boards as group (group.key)}
    <div class="league" data-testid="standings-board">
      <h2>{groupLabel(group)}</h2>
      {#if !query.trim()}
        <StandingsComparison rows={group.rows} label={groupLabel(group)} {clubLogo} />
      {/if}
      <table aria-label={groupLabel(group)}>
        <thead>
          <tr>
            <th scope="col" aria-label="Θέση">#</th>
            <th scope="col">Ομάδα</th>
            <th scope="col" aria-label="Αγώνες">ΑΓ</th>
            <th scope="col" class="wide" aria-label="Νίκες">Ν</th>
            <th scope="col" class="wide" aria-label="Ισοπαλίες">Ι</th>
            <th scope="col" class="wide" aria-label="Ήττες">Η</th>
            <th scope="col" class="wide">Γκολ</th>
            <th scope="col" aria-label="Διαφορά γκολ">ΔΓ</th>
            <th scope="col" aria-label="Βαθμοί">ΒΑΘ</th>
          </tr>
        </thead>
        <tbody>
          {#each group.rows as row, index (row.id)}
            {#if matches.rows.has(row)}
              <tr class:ours={clubRow(row.team_name)}>
                <td class="position">{index + 1}</td>
                <th scope="row">
                  <div class="side">
                    <TeamCrest name={row.team_name} logo={row.team_logo} clubName={teamName} {clubLogo} />
                    <div>{row.team_name}
                      <small>{row.won}Ν · {row.drawn}Ι · {row.lost}Η <span>Γκολ {row.goals_for}:{row.goals_against}</span></small>
                    </div>
                  </div>
                </th>
                <td>{row.played}</td>
                <td class="wide">{row.won}</td>
                <td class="wide">{row.drawn}</td>
                <td class="wide">{row.lost}</td>
                <td class="wide">{row.goals_for}:{row.goals_against}</td>
                <td>{Number(row.goal_difference) > 0 ? '+' : ''}{row.goal_difference}</td>
                <td class="points">{row.points}</td>
              </tr>
            {/if}
          {/each}
        </tbody>
      </table>
    </div>
  {/each}
  {#if matches.rows.size}<p class="key">ΑΓ Αγώνες · Ν Νίκες · Ι Ισοπαλίες · Η Ήττες · ΔΓ Διαφορά γκολ · ΒΑΘ Βαθμοί</p>{/if}
</div>

<style>
  .standings-view {container-type:inline-size}
  header {display:flex;align-items:end;justify-content:space-between;flex-wrap:wrap;gap:14px}
  label {display:grid;gap:6px;max-width:100%;font-size:15px;color:var(--lf-color-muted)}
  header label {flex:1 1 270px;min-width:0}
  .lookup span,.clear {display:flex;align-items:center;gap:8px;color:var(--lf-color-accent)}
  .lookup span {padding-inline:12px;border:1px solid var(--lf-color-border);background:var(--lf-color-surface)}
  input {font:inherit;font-size:16px;flex:1;min-width:0;border:none;background:none;min-height:44px;color:var(--lf-color-text)}
  .lookup span:focus-within {outline:2px solid var(--lf-color-accent);outline-offset:2px}
  .lookup input:focus-visible {outline:none}
  input::placeholder {color:var(--lf-color-muted)}
  .clear {cursor:pointer;background:none;min-height:44px;border:0;padding:0 10px;font:inherit}
  .clear:focus-visible {outline:2px solid currentColor}
  [role="status"] p {color:var(--lf-color-muted);margin:14px 0}
  select {min-width:0;width:100%;max-width:100%;padding:8px 12px;min-height:46px;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);color:var(--lf-color-text);font:inherit}
  select:focus-visible {outline:2px solid var(--public-gold);outline-offset:3px}
  .league {margin-top:24px}
  .league table {width:100%;border-collapse:collapse;font-variant-numeric:tabular-nums;white-space:normal}
  .league h2 {margin:0;padding:14px 18px;font:700 21px/1.15 var(--club-display);text-align:left;background:var(--lf-color-surface);border-top:2px solid var(--public-gold);overflow-wrap:anywhere}
  .league th,.league td {text-align:center;padding:13px 10px;border-bottom:1px solid var(--lf-color-border);font-size:16px;line-height:1.2}
  .league thead th {font-size:14px;color:var(--lf-color-muted);text-transform:uppercase}
  .league th:nth-child(2) {text-align:left;width:39%}
  .league .position {color:var(--lf-color-muted)}
  .league .points {color:var(--public-gold);font-weight:800;font-size:19px}
  .side {display:flex;align-items:center;text-align:left;gap:12px;overflow-wrap:anywhere}
  .side :global(.public-team-crest) {display:grid;place-items:center;flex:none;width:34px;height:34px;font-size:12px;color:var(--lf-color-muted)}
  .side :global(img) {width:100%;height:100%;object-fit:contain}
  .ours {background:color-mix(in srgb,var(--public-gold) 12%,transparent);box-shadow:inset 3px 0 var(--public-gold)}
  .ours .side {color:var(--public-gold)}
  small {display:none}
  .key,small {color:var(--lf-color-muted);font-weight:400;line-height:1.55}
  .key {margin:16px 0 0;font-size:14px}
  @container(max-width:680px) {
    .league {margin-top:14px}
    .wide {display:none}
    small {display:block;font-size:13px;margin-top:3px}
    small span {white-space:nowrap}
    .league th:nth-child(2) {width:auto}
    .league th,.league td {padding:12px 6px;font-size:15px}
    .league .position {padding-left:9px}
    .side {gap:7px}
    .league thead th {font-size:13px}
    label {width:100%}
  }
  @media(scripting:none) {header {display:none}}
  @container(max-width:375px) {
    .side :global(.public-team-crest) {display:none}
    .league th,.league td {padding-inline:4px}
    small span {display:block}
  }
</style>
