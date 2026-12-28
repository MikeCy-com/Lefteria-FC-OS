<script lang="ts">
  import MobileIcon from './MobileIcon.svelte';
  import type { UiAction } from './component-types.ts';

  type SchoolView = 'traininghub' | 'hub';
  let { role, activeTab, onSelect, busy = false }: {
    role: 'player' | 'fan';
    activeTab: SchoolView;
    onSelect: (tab: SchoolView) => UiAction;
    busy?: boolean;
  } = $props();

  // An explicit choice mounts the other view. Prefetching lessons can start
  // a personal delivery schedule, so this control never loads content itself.
  const views = $derived([
    { tab: 'traininghub', icon: 'book', label: 'Η διαδρομή μου' },
    { tab: 'hub', icon: role === 'player' ? 'users' : 'shield',
      label: role === 'player' ? 'Τάξη & κουίζ' : 'Συνδρομές' }
  ] as const);
</script>

<nav class="school-switch" aria-label="Σχολή Ποδοσφαίρου" data-testid="mobile-school-navigation">
  <strong>Σχολή Ποδοσφαίρου</strong>
  <div>
    {#each views as view (view.tab)}
      <button type="button" aria-current={activeTab === view.tab ? 'page' : undefined}
        data-testid={'school-view-' + view.tab} disabled={busy}
        onclick={() => { if (view.tab !== activeTab) void onSelect(view.tab); }}>
        <MobileIcon name={view.icon} size={19}/>
        <span>{view.label}</span>
      </button>
    {/each}
  </div>
</nav>

<style>
  .school-switch {
    display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between;
    gap:12px; margin-block-end:16px; border-bottom:1px solid var(--lf-line);
  }
  strong { font:800 var(--lf-workspace-title)/1.2 var(--lf-heading); overflow-wrap:anywhere; }
  .school-switch div { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:8px; }
  button {
    display:flex; align-items:center; justify-content:center; gap:8px;
    min-width:0; min-height:48px; padding:10px 16px; cursor:pointer;
    border:0; border-bottom:var(--lf-title-mark) solid transparent;
    background:transparent; color:var(--lf-muted); font:inherit; font-weight:600;
    overflow-wrap:anywhere; line-height:1.3;
  }
  button:hover { color:var(--lf-text); background:var(--lf-surface); }
  button[aria-current] { border-color:var(--lf-accent); color:var(--lf-accent); }
  button :global(svg) { flex-shrink:0; }
  @media(max-width:767px) {
    .school-switch { gap:6px; margin-block-end:12px; }
    .school-switch div { width:100%; gap:4px; }
    button { padding:8px 4px; gap:6px; font-size:.875rem; }
  }
  @media(max-width:359px) { button :global(svg) { display:none; } }
</style>
