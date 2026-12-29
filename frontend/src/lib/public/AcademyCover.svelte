<script lang="ts">
  import EditorialPhoto from './EditorialPhoto.svelte';
  import { publicImages } from './images';
  import type { PublicGroup } from './types';
  let { groups, compact = false }: { groups: readonly PublicGroup[]; compact?: boolean } = $props();
  const photo = $derived(groups.find(row => row.organization_id === 'lefteria_fc_academy' && row.banner_url)?.banner_url);
</script>

<div class="academy-cover" aria-hidden="true">
  <EditorialPhoto src={photo} fallback={publicImages.academy} eager={!compact}/>
</div>

<style>
  .academy-cover {
    position:absolute;inset:0;pointer-events:none;z-index:-1;overflow:hidden;
    background:var(--lf-color-surface);
  }
  .academy-cover :global(img) {
    display:block;width:100%;height:100%;object-fit:cover;object-position:var(--cover-position,center);
  }
  .academy-cover::after {content:'';position:absolute;inset:0;background:var(--cover-shade,transparent);}
</style>
