<script lang="ts">
  import type { Snippet } from 'svelte';
  import PublicIcon from './PublicIcon.svelte';
  import type { PublicIconName } from './icon-types';
  let { title, icon, testid, children }: { title: string; icon: PublicIconName; testid: string; children: Snippet } = $props();
</script>
<section class="policy-section" id={testid} tabindex="-1" aria-labelledby={`${testid}-title`} data-testid={testid}>
  <header><PublicIcon name={icon} size={23} /><h2 id={`${testid}-title`} data-section-title>{title}</h2></header>
  <div class="policy-section-copy">{@render children()}</div>
</section>

<style>
  .policy-section { padding-block:clamp(20px,4vw,34px);border-bottom:1px solid var(--policy-line,#3d3d3d);scroll-margin-top:calc(var(--public-header,76px) + 16px); }
  .policy-section:target { border-block-start:2px solid var(--policy-accent,#f6bb38); }
  header { display:flex;align-items:flex-start;gap:10px; }
  header :global(svg) { flex-shrink:0;margin-top:3px;color:var(--policy-accent,#f6bb38); }
  h2 { margin:0; font:750 clamp(22px,3.6vw,33px)/1.1 var(--lf-h2-family,'Fira Sans Extra Condensed',sans-serif); }
  .policy-section-copy { margin-top:11px; color:var(--policy-muted,#ccc); font-size:clamp(15px,1.8vw,17px); line-height:1.7; overflow-wrap:anywhere; }
  .policy-section-copy :global(p) { margin:0 0 10px; }
  .policy-section-copy :global(p:last-child) { margin-bottom:0; }
  .policy-section-copy :global(ul) { display:grid; gap:6px; margin:7px 0; padding-inline-start:22px; }
  .policy-section-copy :global(li::marker) { color:var(--policy-accent,#f6bb38); }
  .policy-section-copy :global(strong) { color:var(--lf-color-text,var(--club-paper,#fff)); }
  .policy-section-copy :global(a) { color:var(--policy-accent,#f6bb38); text-decoration:underline; }
</style>
