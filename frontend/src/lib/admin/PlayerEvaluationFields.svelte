<script lang="ts">
  import {evaluationOverallFields, evaluationScoreGroups} from './player-evaluation-fields.ts';

  let {scoreInputs = $bindable(), overallInputs = $bindable(), disabled = false, onchange}: {
    scoreInputs: Record<string,string>; overallInputs: Record<string,string>;
    disabled?: boolean; onchange: () => void;
  } = $props();
</script>

<div class="evaluation-fields">
  <p>Προαιρετικές βαθμολογίες από 0 έως 100</p>
  {#each evaluationScoreGroups as group (group.key)}
    <details open={group.key === 'technical'} data-testid={'evaluation-fields-'+group.key}>
      <summary>{group.label}</summary>
      <div class="score-grid">
        {#each group.fields as [key,label] (key)}
          <label>{label}
            <input type="text" inputmode="numeric" {disabled}
              data-testid={'evaluation-score-'+key} value={scoreInputs[key] ?? ''}
              oninput={event => { scoreInputs = {...scoreInputs, [key]: event.currentTarget.value}; onchange(); }} />
          </label>
        {/each}
      </div>
    </details>
  {/each}
  <details data-testid="evaluation-fields-overall">
    <summary>Συνολική αξιολόγηση</summary>
    <div class="narrative-grid">
      {#each evaluationOverallFields as [key,label] (key)}
        <label>{label}
          <textarea rows="2" maxlength="1000" {disabled}
            data-testid={'evaluation-overall-'+key} value={overallInputs[key] ?? ''}
            oninput={event => { overallInputs = {...overallInputs, [key]: event.currentTarget.value}; onchange(); }}></textarea>
        </label>
      {/each}
    </div>
  </details>
</div>

<style>
  .evaluation-fields{display:grid;gap:8px;min-width:0}
  p{margin:0;color:var(--admin-muted)}
  details{min-width:0;border-bottom:1px solid var(--admin-line)}
  summary{padding:12px 0;color:var(--admin-text);font-weight:600;cursor:pointer}
  .score-grid,.narrative-grid{display:grid;gap:12px;padding:0 0 12px}
  .score-grid{grid-template-columns:repeat(auto-fit,minmax(min(100%,10rem),1fr))}
  .narrative-grid{grid-template-columns:repeat(auto-fit,minmax(min(100%,17rem),1fr))}
  label{display:grid;align-content:start;gap:4px;min-width:0;font-size:13px}
  input,textarea{box-sizing:border-box;width:100%;min-width:0;min-height:44px;padding:8px;color:var(--admin-text);background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:7px;font:inherit}
  textarea{resize:vertical}
</style>
