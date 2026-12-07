<script lang="ts">
  let { src, fallback, eager = false, class: className = '' }: { src?: string | null; fallback: string; eager?: boolean; class?: string } = $props();
  function recover(event: Event) {
    const photo = event.currentTarget as HTMLImageElement;
    if (photo.getAttribute('src') !== fallback) photo.src = fallback;
  }
</script>

<img class={className} src={src || fallback} alt="" loading={eager ? 'eager' : 'lazy'} decoding="async" onerror={recover} />
