<script lang="ts">
  import type { Snippet } from 'svelte';

  type Props = { eyebrow: string; id?: string } & (
    { title: string; children?: never } | { title?: never; children: Snippet }
  );

  let { eyebrow, id, title, children }: Props = $props();
</script>

<div class="public-section-title-group">
  <p data-section-eyebrow>{eyebrow}</p>
  <h2 {id} data-section-title>{#if children}{@render children()}{:else}{title}{/if}</h2>
</div>
