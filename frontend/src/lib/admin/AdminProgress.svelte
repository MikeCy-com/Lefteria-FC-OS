<script lang="ts">
  let {label, value, total}: {label:string; value:number; total:number}=$props();
</script>

{#if total>0 && value>=0 && value<=total}
  <div class="progress">
    <div><span>{label}</span><strong>{value.toLocaleString('el-CY')} / {total.toLocaleString('el-CY')}</strong></div>
    <progress aria-label={label} {value} max={total}></progress>
  </div>
{/if}

<style>
  .progress {display:grid;min-width:0;gap:6px;color:var(--admin-muted);font:500 .875rem/1.4 var(--admin-type)}
  .progress div {display:flex;align-items:baseline;justify-content:space-between;gap:4px 12px;flex-wrap:wrap}
  strong {color:var(--admin-text);font-variant-numeric:tabular-nums}
  progress {display:block;width:100%;height:6px;border:0;border-radius:var(--admin-radius);overflow:hidden;
    appearance:none;background:var(--admin-elevated);accent-color:var(--admin-accent)}
  progress::-webkit-progress-bar {background:var(--admin-elevated)}
  progress::-webkit-progress-value {background:var(--admin-accent)}
  progress::-moz-progress-bar {background:var(--admin-accent)}
  @media(forced-colors:active){progress{appearance:auto}}
</style>
