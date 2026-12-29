<script lang="ts">
  import {followPublications} from '../public/publication-updates';
  import NativeLayoutHandles from './NativeLayoutHandles.svelte';
  import { paintRouteSnapshot, readRouteSnapshot, type RouteSnapshot } from './website-route-snapshot';
  import WebsitePageBlocks from '../public/WebsitePageBlocks.svelte';
  import { nativeEditorialPublicPath, NATIVE_SECTION_CATALOG, resolveNativeSectionLayout,
    type NativeEditorialRegion, type WebsitePageContent } from '../public/website-pages';
  import type { PublicOrganization } from '../public/types';

  let { region, owner, draft, design=false, onMove, writable=false }: {
    design?: boolean; writable?: boolean; onMove?: (from:number,to:number)=>void;
    region: NativeEditorialRegion; owner: PublicOrganization; draft: WebsitePageContent
  } = $props();
  const path = $derived(NATIVE_SECTION_CATALOG[region] && nativeEditorialPublicPath(region, owner));
  const order = $derived(resolveNativeSectionLayout(region, draft.native_sections)?.placements);
  let frame = $state<HTMLIFrameElement>();
  let blocks = $state<HTMLDivElement>();
  let showPublished = $state(false);
  const published=$derived(!design && showPublished);
  const rows=$derived.by(()=>{
    const definitions=NATIVE_SECTION_CATALOG[region]??[];
    return order?.map(item=>definitions.find(definition=>definition.id===item.id)!)??[];
  });
  let reload = $state(0);
  let previewState = $state<'loading'|'ready'|'failed'|'offline'>('loading');
  let missing = $state<string[]>([]);
  let section = $state('');
  let rendered = $state<string[]>([]);
  const selectable=$derived((NATIVE_SECTION_CATALOG[region]??[]).filter(row=>rendered.includes(row.id)));

  let snapshot = $state.raw<RouteSnapshot|null>(null);

  // The public route is the only input to both views. Switching views or
  // editing layout never re-requests the route or submits draft content.
  $effect(() => {
    const target=frame;
    const requestedOwner=owner;
    const requestedRegion=region;
    section='';
    void reload;
    if (!target || !path) return;
    let active:AbortController|undefined;
    let timer:number|undefined;
    let suspended=false;
    let stopped=false;
    function clear() {
      active?.abort();
      active=undefined;
      window.clearTimeout(timer);
      snapshot=null;
      missing=[];
      rendered=[];
      target?.contentDocument?.body?.replaceChildren();
      target?.contentDocument?.head?.replaceChildren();
    }
    function hide() {
      suspended=true;
      clear();
      previewState=navigator.onLine?'loading':'offline';
    }
    function read() {
      if (stopped) return;
      if (document.hidden || !navigator.onLine) { hide(); return; }
      clear();
      suspended=false;
      previewState='loading';
      const controller=new AbortController();
      active=controller;
      const signal=AbortSignal.any([controller.signal,AbortSignal.timeout(10000)]);
      void readRouteSnapshot(requestedOwner,requestedRegion,signal).then(value=>{
        if (stopped || active!==controller || document.hidden) return;
        const doc=target?.contentDocument;
        if (!doc?.body || !doc.head) throw new Error('Canvas unavailable');
        doc.documentElement.lang='el';
        doc.body.inert=true;
        const policy=doc.createElement('meta');
        policy.httpEquiv='Content-Security-Policy';
        policy.content="default-src 'none'; script-src 'none'; style-src 'self' 'unsafe-inline'; font-src 'self' data:; img-src 'self' https:; form-action 'none'; base-uri 'none'";
        doc.head.replaceChildren(policy,...value.styles.map(style=>doc.importNode(style,true)));
        snapshot=value;
        timer=window.setTimeout(read,60_000);
      }).catch(()=>{
        if (stopped || active!==controller) return;
        clear();
        previewState='failed';
      });
    }
    function resume() {
      if (suspended && !document.hidden && navigator.onLine) read();
    }
    function visibility() { if (document.hidden) hide(); else resume(); }
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('pagehide',hide);
    window.addEventListener('pageshow',resume);
    window.addEventListener('offline',hide);
    window.addEventListener('online',resume);
    const stopUpdates=followPublications(read);
    read();
    return ()=>{
      stopUpdates();
      stopped=true;
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('pagehide',hide);
      window.removeEventListener('pageshow',resume);
      window.removeEventListener('offline',hide);
      window.removeEventListener('online',resume);
      clear();
    };
  });

  $effect(()=>{
    const doc=frame?.contentDocument;
    if (!doc || !snapshot || snapshot.owner!==owner || snapshot.region!==region || !order) return;
    const editorial=!published && draft.blocks.length ? blocks?.firstElementChild : null;
    // Read the nested values so a text-only edit also updates the preview.
    if (!published) JSON.stringify([draft.blocks,draft.layout]);
    try {
      if (editorial===undefined) throw new Error('Draft unavailable');
      missing=paintRouteSnapshot(doc,snapshot,published,order,editorial);
      rendered=Array.from(doc.querySelectorAll<HTMLElement>('[data-native-section]'),node=>node.dataset.nativeSection??'');
      previewState='ready';
    } catch {
      doc.body.replaceChildren();
      doc.head.replaceChildren();
      snapshot=null;
      previewState='failed';
    }
  });
  // Follow a chosen module across the two layouts. Never scroll the admin
  // page or leave a stale positional marker on a section that disappeared.
  $effect(()=>{
    const doc=frame?.contentDocument;
    const selected=section;
    if(!doc || previewState!=='ready' || !selected || !rendered.includes(selected))return;
    const target=Array.from(doc.querySelectorAll<HTMLElement>('[data-native-section]'))
      .find(node=>node.dataset.nativeSection===selected);
    if(!target)return;
    const align=()=>{
      const visible=[target,...target.querySelectorAll<HTMLElement>('*')].find(node=>node.getClientRects().length);
      const scroll=doc.scrollingElement;
      if(visible && scroll)scroll.scrollTop+=visible.getBoundingClientRect().top-64;
    };
    const animation=window.requestAnimationFrame(align);
    const styles=Array.from(doc.head.querySelectorAll('link[rel=stylesheet]'));
    for(const style of styles)style.addEventListener('load',align);
    return ()=>{
      window.cancelAnimationFrame(animation);
      for(const style of styles)style.removeEventListener('load',align);
    };
  });

  function show(original:boolean) {
    showPublished=original;
  }
</script>

{#if path && order}
  <div class="preview-tools">
    {#if design}
      <strong>Σχεδίαση προχείρου</strong>
    {:else}
    <button type="button" aria-pressed={!published} onclick={() => show(false)}>Πρόχειρο</button>
    <button type="button" aria-pressed={published} onclick={() => show(true)}>Δημοσιευμένη σελίδα</button>
    {/if}
    {#if previewState==='ready' && selectable.length}
      <label>Εστίαση σε ενότητα
        <select bind:value={section}>
          <option value="">Ελεύθερη κύλιση</option>
          {#each selectable as row (row.id)}<option value={row.id}>{row.label}</option>{/each}
          {#if section && !rendered.includes(section)}
            <option value={section} disabled>Δεν εμφανίζεται σε αυτή την προβολή</option>
          {/if}
        </select>
      </label>
    {/if}
    <button type="button" disabled={previewState==='loading' || previewState==='offline'} onclick={() => reload++}>Ανανέωση δεδομένων</button>
  </div>
  <div hidden inert bind:this={blocks}><WebsitePageBlocks blocks={draft.blocks} pageLayout={draft.layout} editorial /></div>
  <p role="status">{previewState === 'failed' ? 'Δεν φορτώθηκε η προεπισκόπηση. Δοκίμασε ξανά.' :
    previewState === 'offline' ? 'Η προεπισκόπηση θα ανανεωθεί μόλις συνδεθείς.' :
    previewState === 'loading' ? 'Φόρτωση σελίδας…' :
    design ? 'Σύρε τη λαβή μιας ενότητας πάνω σε άλλη ή χρησιμοποίησε τα βέλη ↑ και ↓. Για κρυφές ενότητες άνοιξε τις Ιδιότητες.' :
    'Οι δύο προβολές χρησιμοποιούν τα ίδια δημόσια δεδομένα. Οι ενέργειες είναι απενεργοποιημένες.'}</p>
  {#if previewState === 'failed'}
    <div inert><WebsitePageBlocks blocks={draft.blocks} pageLayout={draft.layout} editorial /></div>
  {/if}
  {#if previewState === 'ready' && missing.length}
    <p>Δεν εμφανίζονται στην τρέχουσα προβολή οι ενότητες {missing.join(', ')}.</p>
  {/if}
  <div class="page-frame">
  {#key path}
    <iframe title="Ιδιωτική προεπισκόπηση σελίδας" data-testid="native-route-preview"
      bind:this={frame} sandbox="allow-same-origin" referrerpolicy="no-referrer"
      src="about:blank" class:ready={previewState==='ready'}></iframe>
  {/key}
  {#if design && writable && onMove && frame && previewState==='ready' && snapshot?.region===region && snapshot.owner===owner}
    <NativeLayoutHandles {frame} {rendered} {rows} {onMove} onSelect={id=>section=id}/>
  {/if}
  </div>
{/if}
<style>
  .page-frame {position:relative}
  iframe {display:block;width:100%;height:72vh;border:0;visibility:hidden;background:var(--lf-color-bg)}
  iframe.ready {visibility:visible}
  .preview-tools {display:flex;flex-wrap:wrap;gap:8px}
  .preview-tools label {display:flex;align-items:center;gap:8px;flex-wrap:wrap;font-size:.875rem;min-width:0}
  .preview-tools select {max-width:100%;min-height:44px;background:var(--lf-color-surface);color:inherit;border:1px solid var(--lf-color-border);padding:6px}
  .preview-tools :is(select,button):focus-visible {outline:2px solid var(--lf-color-accent);outline-offset:2px}
  .preview-tools button {min-height:44px;padding:8px 12px;color:inherit;background:transparent;border:1px solid currentColor}
  .preview-tools button[aria-pressed=true] {border-color:var(--lf-color-accent);font-weight:700}
  p {font-size:14px;line-height:1.5}
</style>
