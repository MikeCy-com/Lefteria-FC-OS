<script lang="ts">
  import { tick } from 'svelte';
  import Icon from '../public/PublicIcon.svelte';

  // For descriptive copy only. Always render the complete text for print and without scripting.
  let { text, context }: { text: string; context: string } = $props();
  const id = $props.id();
  let copy: HTMLSpanElement;
  let enhanced = $state(false), expanded = $state(false), clipped = $state(false);
  $effect(() => {
    // A different record starts collapsed, even in a reused panel.
    const content = text;
    expanded = false;
    clipped = false;
    enhanced = !!content && typeof ResizeObserver !== 'undefined';
    if (!enhanced) return;
    function measure() {
      if (!expanded) clipped = copy.scrollHeight > copy.clientHeight + 1;
    }
    const observer = new ResizeObserver(measure);
    observer.observe(copy);
    return () => observer.disconnect();
  });
  async function toggle(event: MouseEvent & {currentTarget: HTMLButtonElement}) {
    const button = event.currentTarget;
    expanded = !expanded;
    await tick();
    if (!expanded && button.isConnected) button.scrollIntoView({block:'nearest'});
  }
</script>

<span class="copy" class:enhanced class:expanded bind:this={copy} {id} dir="auto">{text}</span>
{#if clipped || expanded}
  {@const action = expanded ? 'Λιγότερα' : 'Διάβασε περισσότερα'}
  <button class="read-more" type="button" aria-controls={id} aria-expanded={expanded}
    aria-label={action+' · '+context} onclick={toggle}>
    {action} <Icon name="chevron" size={16}/>
  </button>
{/if}

<style>
  .copy {display:block;min-width:0;overflow-wrap:anywhere}
  @media screen {
    .copy.enhanced:not(.expanded) {display:-webkit-box;-webkit-line-clamp:4;-webkit-box-orient:vertical;overflow:hidden}
  }
  button.read-more {
    display:flex;align-items:center;justify-content:start;gap:6px;max-width:100%;min-height:44px;
    background:transparent;border:none;padding:4px 0;font:inherit;font-weight:650;text-align:start;overflow-wrap:anywhere;
    color:var(--admin-accent,var(--lf-accent,var(--lf-color-accent,var(--club-accent))));cursor:pointer
  }
  .read-more :global(svg) {transform:rotate(90deg);flex:none}
  .read-more[aria-expanded=true] :global(svg) {transform:rotate(-90deg)}
  .read-more:hover {text-decoration:underline;text-underline-offset:3px}
  .read-more:focus-visible {outline:2px solid currentColor;outline-offset:2px}
  @media print {button.read-more {display:none}}
</style>
