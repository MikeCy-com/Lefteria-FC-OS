<script lang="ts">
  import ChoiceSearch from '../ui/ChoiceSearch.svelte';
  import type { PublicSectionStanding } from './types';
  import { comparisonTeams } from './standings-view';
  import Icon from './PublicIcon.svelte';
  import TeamCrest from './TeamCrest.svelte';

  let { rows, label, clubLogo }: {
    rows: PublicSectionStanding[]; label: string; clubLogo?: string | null;
  } = $props();

  let opponentId = $state('');
  const teams = $derived(comparisonTeams(rows));
  const opponent = $derived(teams?.opponents.find(team => team.row.id === opponentId));
  const fields = [
    ['points', 'Βαθμοί'], ['played', 'Αγώνες'], ['won', 'Νίκες'], ['drawn', 'Ισοπαλίες'],
    ['lost', 'Ήττες'], ['goals_for', 'Γκολ υπέρ'], ['goals_against', 'Γκολ κατά'], ['goal_difference', 'Διαφορά γκολ']
  ] as const;
</script>

{#if teams}
  {@const club = teams.club}
  <details class="comparison" data-testid="standings-comparison">
    <summary>
      <span class="rank">{club.rank}η</span>
      <strong>{club.row.team_name}</strong>
      <b>{club.row.points} β.</b>
      <span class="toggle">Σύγκριση <Icon name="chevron" size={16}/></span>
    </summary>
    <div class="compare-body">
      <ChoiceSearch title="Αντίπαλος">
        <label>Σύγκριση με
          <select bind:value={opponentId} aria-label={'Σύγκριση ομάδων · ' + label}>
            <option value="">Επίλεξε ομάδα</option>
            {#each teams.opponents as team (team.row.id)}
              <option value={team.row.id}>{team.rank}η · {team.row.team_name}</option>
            {/each}
          </select>
        </label>
      </ChoiceSearch>
      <div aria-live="polite">
        {#if opponent}
          <table aria-label={'Στοιχεία ομάδων · ' + label}>
            <thead>
              <tr>
                <th scope="col">
                  <TeamCrest name={club.row.team_name} logo={club.row.team_logo} {clubLogo} />
                  {club.row.team_name}
                </th>
                <th scope="col">Στατιστικά</th>
                <th scope="col">
                  <TeamCrest name={opponent.row.team_name} logo={opponent.row.team_logo} />
                  {opponent.row.team_name}
                </th>
              </tr>
            </thead>
            <tbody>
              <tr><td>{club.rank}η</td><th scope="row">Θέση</th><td>{opponent.rank}η</td></tr>
              {#each fields as [key, title]}
                <tr><td>{club.row[key]}</td><th scope="row">{title}</th><td>{opponent.row[key]}</td></tr>
              {/each}
            </tbody>
          </table>
        {/if}
      </div>
    </div>
  </details>
{/if}

<style>
  .comparison {background:var(--lf-color-surface);border-bottom:1px solid var(--lf-color-border);font-variant-numeric:tabular-nums}
  summary,.toggle,label {display:flex;align-items:center;gap:10px}
  summary {list-style:none;padding:10px 16px;cursor:pointer;min-height:54px;border-block-start:1px solid var(--lf-color-border)}
  summary::-webkit-details-marker {display:none}
  summary strong {flex:1;min-width:0;overflow-wrap:anywhere}
  summary b,.rank {font:700 20px/1.1 var(--club-display);color:var(--lf-color-accent)}
  .toggle {margin-left:10px;border-left:1px solid var(--lf-color-border);padding-left:16px;font-weight:650}
  .toggle :global(svg) {transform:rotate(90deg)}
  details[open] .toggle :global(svg) {transform:rotate(-90deg)}
  summary:is(:hover,:focus-visible) .toggle {color:var(--lf-color-accent)}
  :is(summary,select):focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:-3px}
  .compare-body {border-top:1px solid var(--lf-color-border);padding:16px}
  label {justify-content:center;flex-wrap:wrap}
  select {min-width:0;width:min(100%,360px);min-height:44px;background:var(--lf-color-bg);color:var(--lf-color-text);border:1px solid var(--lf-color-border);font:inherit;padding-inline:12px}
  table {max-width:760px;margin:12px auto 0;width:100%;border-collapse:collapse;table-layout:fixed}
  th,td {padding:8px 4px;line-height:1.2;text-align:center;border-bottom:1px solid var(--lf-color-border);overflow-wrap:anywhere}
  th {font:650 17px/1.2 var(--club-display)}
  tbody th,thead th:nth-child(2) {color:var(--lf-color-muted);font-size:15px;font-weight:500}
  td {font-weight:700;font-size:18px}
  tr>:first-child {color:var(--lf-color-accent)}
  thead :global(.public-team-crest) {display:grid;place-items:center;margin:auto auto 6px;width:40px;height:40px;font-size:14px;border:1px solid var(--lf-color-border);border-radius:50%}
  thead :global(img) {width:100%;height:100%;object-fit:contain}
  @media(max-width:600px) {
    summary {padding:8px 10px;gap:7px;font-size:15px}
    .toggle {gap:3px;margin:0;padding-left:8px}
    .compare-body {padding:12px 8px}
    label {justify-content:start;padding-inline:4px}
    label select {width:100%}
  }
  @media(scripting:none) {.comparison {display:none}}
</style>
