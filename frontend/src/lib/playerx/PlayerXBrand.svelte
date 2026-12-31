<script lang="ts">
  let { variant = 'wordmark', alt = 'PlayerX' }: {
    variant?: 'wordmark' | 'header' | 'icon';
    alt?: string;
  } = $props();
</script>

{#if variant === 'icon'}
  <img class="icon" src="/playerx/icon.webp" {alt} width="1536" height="1536"/>
{:else}
  <img class="wordmark" class:compact={variant === 'header'} src="/playerx/wordmark.webp"
    {alt} width="1536" height="1024" fetchpriority="high"/>
{/if}

<style>
  img { display: block; max-width: 100%; height: auto; object-fit: contain; }
  .wordmark { width: clamp(200px, min(25vw, 35dvh), 300px); margin-inline: auto; }
  .compact { width: 108px; margin: 0; }
  .icon { width: 52px; border-radius: 12px; }
  @media (max-width: 767px) {
    .wordmark:not(.compact) { width: min(64vw, 30dvh, 244px); }
  }
</style>
