<script lang="ts">
  import type {Snippet} from 'svelte';

  let {title, context, children, progress}:{
    title:string;
    context?:string;
    children:Snippet;
    progress?:Snippet;
  }=$props();
</script>

<section class="summary" aria-label={title}>
  <header>
    <h2>{title}</h2>
    {#if context}<span>{context}</span>{/if}
  </header>
  {#if progress}{@render progress()}{/if}
  <div class="admin-stat-grid">{@render children()}</div>
</section>

<style>
  .summary {display:grid;grid-template-columns:minmax(0,1fr);gap:12px;margin-block:16px 24px;container-type:inline-size}
  header {display:flex;align-items:baseline;justify-content:space-between;flex-wrap:wrap;gap:4px 12px}
  .summary h2 {margin:0;font:700 1.125rem/1.3 var(--admin-display)}
  header span {font:400 .875rem/1.4 var(--admin-type);color:var(--admin-muted)}
  .summary .admin-stat-grid {grid-template-columns:repeat(4,minmax(0,1fr))}
  .summary .admin-stat-grid:has(>:global(:nth-child(6))) {grid-template-columns:repeat(6,minmax(0,1fr))}
  @container (max-width:60rem) {
    .summary .admin-stat-grid:has(>:global(:nth-child(6))) {grid-template-columns:repeat(3,minmax(0,1fr))}
  }
  @container (max-width:40rem) {
    .summary .admin-stat-grid,.summary .admin-stat-grid:has(>:global(:nth-child(6))) {
      grid-template-columns:repeat(2,minmax(0,1fr));gap:8px;
    }
  }
  @container (max-width:18rem) {
    .summary .admin-stat-grid,.summary .admin-stat-grid:has(>:global(:nth-child(6))) {grid-template-columns:minmax(0,1fr)}
  }
</style>
