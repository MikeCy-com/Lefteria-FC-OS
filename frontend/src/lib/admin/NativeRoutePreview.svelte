<script lang="ts">
  import WebsitePageBlocks from '../public/WebsitePageBlocks.svelte';
  import { nativeEditorialPublicPath, NATIVE_SECTION_CATALOG, resolveNativeSectionLayout,
    type NativeEditorialRegion, type WebsitePageContent } from '../public/website-pages';
  import type { PublicOrganization } from '../public/types';

  let { region, owner, draft }: {
    region: NativeEditorialRegion; owner: PublicOrganization; draft: WebsitePageContent
  } = $props();
  const path = $derived(NATIVE_SECTION_CATALOG[region] && nativeEditorialPublicPath(region, owner));
  const order = $derived(resolveNativeSectionLayout(region, draft.native_sections)?.placements);
  let frame = $state<HTMLIFrameElement>();
  let blocks = $state<HTMLDivElement>();
  let published = $state(false);
  let reload = $state(0);
  let previewState = $state<'loading'|'ready'|'failed'>('loading');
  let missing = $state<string[]>([]);

  // The frame requests only the canonical public URL. No draft or preview token
  // is sent to it. Its scripts, submissions, popups and top navigation are disabled.
  function project() {
    try {
      const doc = frame?.contentDocument;
      const home = region === 'canonical-home-sections';
      const root = doc?.querySelector(home ? '.club-home-inner' : '#public-main');
      if (!doc || !root || !order || !blocks?.firstElementChild || !path || doc.location.origin !== location.origin ||
          doc.location.pathname + doc.location.search !== path ||
          !doc.querySelector('.public-site[data-organization="lefteria_fc"]')) {
        previewState = 'failed';
        return;
      }
      doc.body.inert = true;
      missing = [];
      if (!published) {
        const nodes = new Map(Array.from(root.querySelectorAll<HTMLElement>('[data-native-section]'),
          node => [node.dataset.nativeSection, node]));
        const columns = nodes.get('match-center')?.querySelector('.centre-columns');
        const ordered = order.filter(row => row.enabled).map(row => row.id);
        const adjacent = ordered.includes('match-center') && ordered.indexOf('standings') === ordered.indexOf('match-center') + 1;
        columns?.classList.toggle('with-standings', adjacent && nodes.has('standings'));
        for (const node of nodes.values()) node.remove();
        if (draft.blocks.length) {
          const section = nodes.get('editorial') ?? doc.createElement('section');
          section.dataset.nativeSection = 'editorial';
          if (!home) section.classList.add('public-section', 'team-cms-region');
          section.replaceChildren(doc.importNode(blocks.firstElementChild, true));
          nodes.set('editorial', section);
        } else nodes.delete('editorial');
        for (const id of ordered) {
          if (id === 'hero') continue;
          const node = nodes.get(id);
          if (!node) {
            if (id !== 'editorial') missing.push(NATIVE_SECTION_CATALOG[region]?.find(row => row.id === id)?.label ?? id);
            continue;
          }
          if (id === 'standings') node.querySelector('.home-standings')?.classList.toggle('compact', adjacent);
          (id === 'standings' && adjacent && columns ? columns : root).append(node);
        }
      }
      previewState = 'ready';
    } catch { previewState = 'failed'; }
  }
  function show(original: boolean) {
    previewState = 'loading';
    published = original;
    reload++;
  }
</script>

{#if path && order && owner === 'lefteria_fc'}
  <div class="preview-tools">
    <button type="button" aria-pressed={!published} onclick={() => show(false)}>Πρόχειρο</button>
    <button type="button" aria-pressed={published} onclick={() => show(true)}>Δημοσιευμένη σελίδα</button>
    <button type="button" onclick={() => show(published)}>Ανανέωση</button>
  </div>
  <div hidden inert bind:this={blocks}><WebsitePageBlocks blocks={draft.blocks} pageLayout={draft.layout} editorial /></div>
  <p role="status">{previewState === 'failed' ? 'Δεν φορτώθηκε η προεπισκόπηση. Δοκίμασε ξανά.' :
    previewState === 'loading' ? 'Φόρτωση σελίδας…' : 'Στιγμιότυπο με δημόσια δεδομένα. Οι ενέργειες είναι απενεργοποιημένες.'}</p>
  {#if previewState === 'ready' && missing.length}
    <p>Δεν υπάρχουν διαθέσιμα δημοσιευμένα στοιχεία για {missing.join(', ')}.</p>
  {/if}
  {#key JSON.stringify([path, reload, published ? null : draft])}
    <iframe title="Ιδιωτική προεπισκόπηση σελίδας" data-testid="native-route-preview"
      bind:this={frame} sandbox="allow-same-origin" referrerpolicy="no-referrer"
      src={path} onload={project} class:ready={previewState==='ready'}></iframe>
  {/key}
{/if}
<style>
  iframe {width:100%;height:72vh;border:0;visibility:hidden;background:var(--lf-color-bg)}
  iframe.ready {visibility:visible}
  .preview-tools {display:flex;flex-wrap:wrap;gap:8px}
  .preview-tools button {min-height:44px;padding:8px 12px;color:inherit;background:transparent;border:1px solid currentColor}
  .preview-tools button[aria-pressed=true] {border-color:var(--lf-color-accent);font-weight:700}
  p {font-size:14px;line-height:1.5}
</style>
