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

  // The protected edge forbids embedding all HTTP responses. Build an inert
  // document locally from the approved public route. Never send the draft.
  async function project() {
    const target = frame;
    const route = path;
    if (!target || !route) return;
    try {
      const response = await fetch(route, {
        mode:'same-origin', cache:'no-store', redirect:'error', referrerPolicy:'no-referrer',
        headers:{Accept:'text/html'}, signal:AbortSignal.timeout(10000)
      });
      if (!response.ok || !response.headers.get('content-type')?.startsWith('text/html')) throw new Error();
      const page = new DOMParser().parseFromString(await response.text(), 'text/html');
      if (target !== frame || route !== path) return;
      const doc = target.contentDocument;
      const source = page.querySelector('.public-site');
      if (source?.getAttribute('data-organization') !== owner) throw new Error();
      const home = region === 'canonical-home-sections';
      if (!doc || !source || !order || !blocks?.firstElementChild) throw new Error();
      doc.body.inert = true;
      doc.documentElement.lang = 'el';
      // Carry public styles into the blank, scriptless canvas. Do not copy
      // external links, forms, inline event handlers or embedded documents.
      for (const style of page.head.querySelectorAll('style,link[rel="stylesheet"]')) {
        if (style.localName === 'style') {
          const css = doc.createElement('style');
          css.textContent = style.textContent;
          doc.head.append(css);
        } else {
          const href = new URL(style.getAttribute('href') ?? '', response.url);
          if (href.origin !== location.origin || !href.pathname.endsWith('.css')) continue;
          const link = doc.createElement('link');
          link.rel = 'stylesheet';
          link.href = href.href;
          doc.head.append(link);
        }
      }
      // Keep form geometry and labels visible without importing submit targets,
      // field values or editable inputs into the comparison document.
      for (const form of source.querySelectorAll('form')) {
        const box = page.createElement('div');
        box.className = form.className;
        box.append(...form.childNodes);
        form.replaceWith(box);
      }
      const allowed = new Set(('div span p section article aside nav main header footer h1 h2 h3 h4 h5 h6 ' +
        'a button label img picture figure figcaption ul ol li dl dt dd b strong em i small time br hr ' +
        'details summary fieldset legend input select option textarea ' +
        'table caption thead tbody tfoot tr th td svg g path rect circle line polyline polygon title').split(' '));
      for (const node of [source,...source.querySelectorAll('*')]) {
        if (!allowed.has(node.localName)) { node.remove(); continue; }
        if (node.localName==='input' && node.getAttribute('type')==='hidden') { node.remove(); continue; }
        if (node.localName==='textarea') node.textContent='';
        for (const attr of Array.from(node.attributes)) {
          if (node.localName==='input' && attr.name==='type' && /^(?:checkbox|radio|text|number|email|tel|date|search)$/.test(attr.value)) continue;
          if (node.localName==='img' && attr.name==='src' && /^(?:\/(?!\/)|https:\/\/)/i.test(attr.value)) continue;
          if (!/^(?:id|class|style|lang|alt|width|height|role|hidden|viewBox|d|fill|stroke|colspan|rowspan|aria-[\w-]+|data-[\w-]+)$/.test(attr.name))
            node.removeAttribute(attr.name);
        }
      }
      doc.body.replaceChildren(doc.importNode(source, true));
      const root = doc.querySelector(home ? '.club-home-inner' : region.startsWith('canonical-team-')
        ? '#public-main' : '[data-native-flow="'+region+'"]');
      if (!root) throw new Error();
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
          if (region.startsWith('canonical-team-')) section.classList.add('public-section', 'team-cms-region');
          if (region==='canonical-news-sections') section.classList.add('public-section', 'news-cms-region');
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
    } catch { if (target === frame) previewState = 'failed'; }
  }
  $effect(() => {
    if (frame) void project();
  });
  function show(original: boolean) {
    previewState = 'loading';
    published = original;
    reload++;
  }
</script>

{#if path && order}
  <div class="preview-tools">
    <button type="button" aria-pressed={!published} onclick={() => show(false)}>Πρόχειρο</button>
    <button type="button" aria-pressed={published} onclick={() => show(true)}>Δημοσιευμένη σελίδα</button>
    <button type="button" onclick={() => show(published)}>Ανανέωση</button>
  </div>
  <div hidden inert bind:this={blocks}><WebsitePageBlocks blocks={draft.blocks} pageLayout={draft.layout} editorial /></div>
  <p role="status">{previewState === 'failed' ? 'Δεν φορτώθηκε η προεπισκόπηση. Δοκίμασε ξανά.' :
    previewState === 'loading' ? 'Φόρτωση σελίδας…' : 'Στιγμιότυπο με δημόσια δεδομένα. Οι ενέργειες είναι απενεργοποιημένες.'}</p>
  {#if previewState === 'failed'}
    <div inert><WebsitePageBlocks blocks={draft.blocks} pageLayout={draft.layout} editorial /></div>
  {/if}
  {#if previewState === 'ready' && missing.length}
    <p>Δεν υπάρχουν διαθέσιμα δημοσιευμένα στοιχεία για {missing.join(', ')}.</p>
  {/if}
  {#key JSON.stringify([path, reload, published ? null : draft])}
    <iframe title="Ιδιωτική προεπισκόπηση σελίδας" data-testid="native-route-preview"
      bind:this={frame} sandbox="allow-same-origin" referrerpolicy="no-referrer"
      src="about:blank" class:ready={previewState==='ready'}></iframe>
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
