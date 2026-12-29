<script lang="ts">
  let { src, fallback, eager = false, class: className = '' }: { src?: string | null; fallback: string; eager?: boolean; class?: string } = $props();
  let unavailable = $state(false);
  function recover(event: Event) {
    const photo = event.currentTarget as HTMLImageElement;
    if (photo.getAttribute('src') !== fallback) photo.src = fallback;
    else unavailable = true;
  }
</script>

<img class={className} src={src || fallback} alt="" loading={eager ? 'eager' : 'lazy'}
  fetchpriority={eager ? 'high' : 'auto'} decoding="async"
  class:unavailable onload={() => unavailable = false} onerror={recover} />

<style>
  img.unavailable { visibility: hidden; }
</style>
