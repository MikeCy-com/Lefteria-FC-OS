<script lang="ts">
  import {evaluationScoreGroups,recordedEvaluationFields, type EvaluationReadout} from './player-evaluation-fields.ts';

  let {evaluation,showMissing=false}: {evaluation: EvaluationReadout;showMissing?:boolean} = $props();
  const recorded = $derived(recordedEvaluationFields(evaluation));
  const groups=$derived(showMissing?evaluationScoreGroups.map(group=>({
    label:group.label,
    fields:group.fields.map(([key,label])=>({key,label,
      value:recorded.scores.find(saved=>saved.label===group.label)?.fields.find(field=>field.key===key)?.value??null
    }))
  })):recorded.scores);
</script>

<div class="evaluation-readout" class:show-missing={showMissing} data-testid="player-evaluation-readout">
  {#each groups as group (group.label)}
    <div>
      <div class="group-heading"><strong>{group.label}</strong>
        {#if showMissing}<span>{group.fields.filter(field=>field.value!==null).length} / {group.fields.length} καταχωρισμένα κριτήρια</span>{/if}
      </div>
      <dl class="scores">
        {#each group.fields as field (field.key)}
          {#if field.value!==null}
            <div data-testid={'evaluation-recorded-'+field.key}><dt>{field.label}</dt><dd>{field.value}/100</dd></div>
          {:else}
            <div class="missing" data-testid={'evaluation-missing-'+field.key}><dt>{field.label}</dt><dd>Δεν καταχωρίστηκε</dd></div>
          {/if}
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
  .group-heading{display:flex;gap:6px 12px;align-items:baseline;justify-content:space-between;flex-wrap:wrap}
  .group-heading span{font-size:12px;color:var(--admin-muted)}
  .show-missing>div{padding-block-end:12px;border-block-end:1px solid var(--admin-line)}
  .show-missing .scores{gap:0 16px}
  .show-missing .scores>div{padding:8px 0}
  .missing dd{font-size:12px;font-weight:400;color:var(--admin-muted)}
</style>
