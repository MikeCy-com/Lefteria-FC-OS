<script lang="ts" generics="T extends string">
  let {label, items, selected, onSelect, disabled=false}: {
    label:string;
    items:readonly {id:T;label:string;count?:number}[];
    selected:T;
    onSelect:(id:T)=>void;
    disabled?:boolean;
  }=$props();
</script>

<div role="group" aria-label={label} class="choices">
  {#each items as item (item.id)}
    <button type="button" {disabled} aria-pressed={selected===item.id} onclick={()=>onSelect(item.id)}>
      {item.label}
      {#if item.count!==undefined}<span>{item.count.toLocaleString('el-CY')}</span>{/if}
    </button>
  {/each}
</div>

<style>
  .choices {display:flex;flex-wrap:wrap;gap:6px;min-width:0}
  .choices button {
    display:inline-flex;justify-content:center;align-items:center;gap:6px;flex:1 1 auto;
    min-width:0;min-height:44px;padding:6px 10px;overflow-wrap:anywhere;
    color:var(--admin-muted);font:600 .875rem/1.3 var(--admin-type);
    background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:var(--admin-radius)
  }
  .choices button[aria-pressed=true] {
    background:var(--admin-tint);border-color:var(--admin-accent-border);color:var(--admin-accent)
  }
  .choices button:focus-visible {outline:2px solid var(--admin-accent);outline-offset:2px}
  span {display:inline-grid;place-items:center;min-width:1.5rem;padding:2px 6px;border-radius:var(--admin-radius);
    background:var(--admin-elevated);color:var(--admin-text);font-variant-numeric:tabular-nums}
  [aria-pressed=true] span {color:var(--admin-ink);background:var(--admin-accent)}
  @media(forced-colors:active){[aria-pressed=true]{outline:2px solid Highlight;outline-offset:-4px}}
</style>
