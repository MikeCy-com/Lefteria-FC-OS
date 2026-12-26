<script lang="ts">
  import PublicIcon from '../public/PublicIcon.svelte';
  import type { PublicIconName } from '../public/icon-types';
  let { icon, label, value, hint, href, testId, pressed, disabled, onclick }: {
    icon: PublicIconName;
    label: string;
    value: number | string;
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
    <strong class:long={typeof value==='string' && value.length>9}>{value}</strong>
    {#if href}<span class="admin-stat-arrow"><PublicIcon name="arrow" size={16}/></span>{/if}
  </span>
  <span class="admin-stat-label">{label}</span>
  {#if hint}<small class="admin-stat-hint">{hint}</small>{/if}
{/snippet}

{#if href}
  <a class="admin-stat-tile" data-testid={testId} {href} data-sveltekit-reload>
    {@render content()}
  </a>
{:else if onclick}
  <button type="button" class="admin-stat-tile" data-testid={testId} aria-pressed={pressed} {disabled} {onclick}>
    {@render content()}
  </button>
{:else}
  <div class="admin-stat-tile" data-testid={testId}>
    {@render content()}
  </div>
{/if}
