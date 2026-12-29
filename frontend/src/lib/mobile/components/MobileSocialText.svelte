<script lang="ts">
  import type {FanMention} from '../fan-social.ts';
  import {socialParts} from '../fan-social-text.ts';
  let {body,mentions=[]}:{body:string;mentions?:FanMention[]}=$props();
  const parts=$derived(socialParts(body,mentions));
</script>
{#each parts as part}{#if part.href}<a class:mention={!!part.handle} href={part.href}>{part.text}</a>{:else}{part.text}{/if}{/each}
<style>
  a{font-weight:750;color:var(--lf-accent);overflow-wrap:anywhere;text-decoration:underline;text-underline-offset:.18em;text-decoration-color:var(--lf-brand-edge)}
  a.mention{text-decoration-style:dotted}
  a:hover,a:focus-visible{text-decoration-color:currentColor}
</style>
