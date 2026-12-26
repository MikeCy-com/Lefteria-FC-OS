<script lang="ts">
  import Icon from './PublicIcon.svelte';
  import type { PublicIconName } from './icon-types';

  let { label, links }: {
    label: string;
    links: readonly { label: string; href: string; icon: PublicIconName }[];
  } = $props();
</script>

{#if links.length}
  <nav class="section-links" class:extended={links.length > 3} aria-label={label}>
    {#each links as link (link.href)}
      <a href={link.href}>
        <Icon name={link.icon} size={19} />
        <span>{link.label}</span>
        <span class="direction" aria-hidden="true"><Icon name={link.href.startsWith('#') ? 'up' : 'arrow'} size={15}/></span>
      </a>
    {/each}
  </nav>
{/if}

<style>
  .section-links {
    display:grid;
    grid-auto-columns:minmax(0,1fr);
    grid-auto-flow:column;
    gap:1px;
    background:var(--lf-color-border,#333);
    border-block:1px solid var(--lf-color-border,#333);
    font:700 clamp(16px,1.3vw,20px)/1.15 var(--club-display,'Fira Sans Extra Condensed',sans-serif);
  }
  .section-links a {
    display:flex;
    align-items:center;
    justify-content:center;
    gap:10px;
    min-width:0;
    min-height:60px;
    padding:12px 10px;
    color:var(--lf-color-text,#fff);
    background:var(--lf-color-surface,#181818);
    overflow-wrap:anywhere;
    text-decoration:none;
  }
  a :global(svg) {flex:none;color:var(--lf-color-accent,#f6bb38)}
  .direction {display:flex;margin-inline-start:6px}
  [href^="#"] .direction {transform:rotate(180deg)}
  .section-links a:is(:hover,:focus-visible) {
    background:var(--lf-color-accent,#f6bb38);
    color:var(--lf-color-on-accent,#101010);
  }
  .section-links a:is(:hover,:focus-visible) :global(svg) {color:inherit}
  .section-links a:focus-visible {outline:2px solid currentColor;outline-offset:-5px}
  @media(max-width:1340px) {
    .extended {grid-auto-flow:row;grid-template-columns:repeat(3,minmax(0,1fr))}
  }
  @media(max-width:760px) {
    .section-links .direction {display:none}
    .section-links a {flex-direction:column;gap:6px;font-size:15px;text-align:center;padding:11px 3px}
    .extended {grid-template-columns:repeat(2,minmax(0,1fr))}
    .extended a {flex-direction:row;min-height:50px;justify-content:start;padding-inline:12px;text-align:start}
  }
</style>
