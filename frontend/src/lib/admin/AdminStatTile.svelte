<script lang="ts">
  import PublicIcon from '../public/PublicIcon.svelte';
  import type { PublicIconName } from '../public/icon-types';
  let { icon, label, value, hint, href, testId, pressed, disabled, onclick, reload=true, highlight=false }: {
    icon: PublicIconName;
    label: string;
    value: number | string | null;
    reload?: boolean;
    highlight?: boolean;
    hint?: string;
    href?: string;
    testId?: string;
    pressed?: boolean;
    disabled?: boolean;
    onclick?: () => void;
  } = $props();
</script>

{#snippet content()}
  <span class="admin-stat-value">
    <span class="admin-stat-icon"><PublicIcon name={icon} size={19}/></span>
    <strong class:long={typeof value==='string' && value.length>9}>{value??'—'}</strong>
    {#if href||onclick&&pressed===undefined}<span class="admin-stat-arrow"><PublicIcon name="arrow" size={16}/></span>{/if}
  </span>
  <span class="admin-stat-label">{label}</span>
  {#if value===null}<small class="admin-stat-hint">Μη διαθέσιμο</small>
  {:else if hint}<small class="admin-stat-hint">{hint}</small>{/if}
{/snippet}

{#if href}
  <a class="admin-stat-tile" class:quiet={value===null} class:highlight={highlight&&value!==null}
    data-testid={testId} {href} data-sveltekit-reload={reload||undefined}>
    {@render content()}
  </a>
{:else if onclick}
  <button type="button" class="admin-stat-tile" class:quiet={value===null} class:highlight={highlight&&value!==null}
    data-testid={testId} aria-pressed={pressed} {disabled} {onclick}>
    {@render content()}
  </button>
{:else}
  <div class="admin-stat-tile" class:quiet={value===null} class:highlight={highlight&&value!==null} data-testid={testId}>
    {@render content()}
  </div>
{/if}

<style>
  .admin-stat-tile.highlight {
    background:var(--admin-tint);
    border-color:var(--admin-accent-border);
  }
  .highlight .admin-stat-icon {color:var(--admin-ink);background:var(--admin-accent)}
  .admin-stat-tile .admin-stat-value {flex-wrap:wrap}
</style>
