<script lang="ts">
  import {recordedEvaluationFields, type EvaluationReadout} from './player-evaluation-fields.ts';

  let {evaluation}: {evaluation: EvaluationReadout} = $props();
  const recorded = $derived(recordedEvaluationFields(evaluation));
</script>

<div class="evaluation-readout" data-testid="player-evaluation-readout">
  {#each recorded.scores as group (group.label)}
    <div>
      <strong>{group.label}</strong>
      <dl class="scores">
        {#each group.fields as field (field.key)}
          <div data-testid={'evaluation-recorded-'+field.key}><dt>{field.label}</dt><dd>{field.value}/100</dd></div>
        {/each}
      </dl>
    </div>
  {/each}
  {#if recorded.narratives.length}
    <dl class="narrative">
      {#each recorded.narratives as field (field.key)}
        <div data-testid={'evaluation-recorded-'+field.key}><dt>{field.label}</dt><dd>{field.value}</dd></div>
      {/each}
    </dl>
  {:else if recorded.scores.length === 0}
    <p>Δεν έχουν καταχωριστεί επιμέρους βαθμολογίες ή στοιχεία συνολικής αξιολόγησης.</p>
  {/if}
</div>

<style>
  .evaluation-readout{display:grid;gap:12px;margin-top:10px}
  dl,p,dd{margin:0}
  .scores,.narrative{display:grid;gap:8px}
  .scores{grid-template-columns:repeat(auto-fit,minmax(min(100%,10rem),1fr));margin-top:4px}
  .scores dt{color:var(--admin-muted)}
  .scores dd,.narrative dt{font-weight:600}
  .narrative dd{white-space:pre-wrap;overflow-wrap:anywhere}
</style>
