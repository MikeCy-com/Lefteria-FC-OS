<script lang="ts">
  import { page } from '$app/state';
  import type { Snippet } from 'svelte';
  import type { PublicOrganization } from './types';
  import { nativeEditorialBlocks, nativeEditorialPageLayout } from './native-editorial-regions';
  import { isPublishedWebsitePage, resolveNativeSectionLayout, type PublishedWebsitePage } from './website-pages';
  import WebsitePageBlocks from './WebsitePageBlocks.svelte';

  type Region = 'canonical-academy-sections' | 'canonical-shop-sections' |
    'canonical-events-sections' | 'canonical-contact-sections' | 'canonical-news-sections';
  let { owner, region, children, editorial }: {
    owner: PublicOrganization; region: Region | null;
    children: Snippet<[string]>; editorial?: Snippet;
  } = $props();

  // Read the already verified public collection from the layout. Never fetch
  // drafts here or couple the order to the existence of an editorial block.
  const pages:PublishedWebsitePage[] = $derived(page.data?.websitePages?.[owner] ?? []);
  const published = $derived(pages.find(row => row?.slug === region && isPublishedWebsitePage(row,owner)));
  const placements = $derived(region && resolveNativeSectionLayout(region,published?.page.native_sections)?.placements);
  const blocks = $derived(region && !editorial ? nativeEditorialBlocks(pages,owner,region) : []);
  const pageLayout = $derived(region && blocks.length ? nativeEditorialPageLayout(pages,owner,region) : null);
</script>

{#if region && placements}
  <div data-native-flow={region}>
    {#each placements as item (item.id)}
      {#if item.enabled}
        {#if item.id === 'editorial'}
          {#if editorial}
            <div data-native-section="editorial">{@render editorial()}</div>
          {:else if blocks.length}
            <section aria-label="Δημοσιευμένες ενότητες σελίδας" data-testid="native-page-editorial" data-native-section="editorial">
              <WebsitePageBlocks {blocks} {pageLayout} editorial/>
            </section>
          {/if}
        {:else}
          <div data-native-section={item.id}>{@render children(item.id)}</div>
        {/if}
      {/if}
    {/each}
  </div>
{:else}
  {@render children('content')}
{/if}

<style>
  div[data-native-flow],div[data-native-section] { display:contents; }
</style>
