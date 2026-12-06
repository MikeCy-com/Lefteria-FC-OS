<script lang="ts">
  let { src, fallback, eager = false }: { src?: string | null; fallback: string; eager?: boolean } = $props();
  function recover(event: Event) {
    const photo = event.currentTarget as HTMLImageElement;
    if (photo.getAttribute('src') !== fallback) photo.src = fallback;
  }
</script>

<img src={src || fallback} alt="" loading={eager ? 'eager' : 'lazy'} decoding="async" onerror={recover} />
