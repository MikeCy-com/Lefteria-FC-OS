<script lang="ts">
  import { browser } from '$app/environment';
  import { page } from '$app/state';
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
      <a href={link.href} aria-current={browser && link.href.startsWith('#') && link.href === page.url.hash ? 'location' : undefined}>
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
    isolation:isolate;
    background:var(--lf-color-border,#333);
    border-block:1px solid var(--lf-color-border,#333);
    font:700 clamp(16px,1.3vw,20px)/1.15 var(--club-display,'Fira Sans Extra Condensed',sans-serif);
  }
  .section-links a {
    display:flex;
    align-items:center;
    justify-content:start;
    gap:12px;
    min-width:0;
    min-height:60px;
    padding:12px clamp(12px,1.35vw,24px);
    color:var(--lf-color-text,#fff);
    background:var(--lf-color-surface,#181818);
    overflow-wrap:anywhere;
    text-decoration:none;
  }
  a :global(svg) {flex:none;color:var(--lf-color-accent,#f6bb38)}
  .section-links a[aria-current] {box-shadow:inset 0 -3px var(--lf-color-accent);}
  .section-links a > span {min-width:0;text-wrap:balance;}
  .direction {display:flex;margin-inline-start:auto;flex:none}
  @media(min-width:768px) {
    .section-links a {min-height:72px;}
    .section-links a > :global(svg:first-child) {width:24px;height:24px;}
  }
  @media(prefers-reduced-motion:no-preference) and (hover:hover) {
    .section-links a {transition:background .16s ease,color .16s ease;}
    .direction {transition:translate .16s ease;}
    a:hover .direction {translate:4px 0;}
    a[href^="#"]:hover .direction {translate:0 4px;}
  }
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
  @media(max-width:767px) {
    .section-links .direction {display:none}
    .section-links a {flex-direction:column;justify-content:center;gap:8px;font-size:15px;text-align:center;padding:11px 3px}
    .extended {grid-template-columns:repeat(2,minmax(0,1fr))}
    .extended a {flex-direction:row;min-height:52px;justify-content:start;padding-inline:12px;text-align:start}
    .extended a:last-child:nth-child(odd) {grid-column:1/-1;justify-content:center}
  }
</style>
