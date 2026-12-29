<script lang="ts">
  import { onDestroy } from 'svelte';
  import { lockPageScroll } from './dialog-scroll';
  import type { PublicSections } from './sections-types';
  import Icon from './PublicIcon.svelte';
  import PublicImage from './PublicImage.svelte';

  let { gallery, label = 'Φωτογραφίες παίκτη', editorial=false }: { gallery: PublicSections['gallery']; label?: string;editorial?:boolean } = $props();
  let dialog = $state<HTMLDialogElement>();
  let index = $state<number | null>(null);
  const photo = $derived(index === null ? null : gallery[index]);
  let release: (() => void) | undefined;

  function open(i: number) {
    if (!dialog || dialog.open || !gallery[i]) return;
    index = i;
    dialog.showModal();
    release = lockPageScroll(document);
  }

  function reset() {
    release?.();
    release = undefined;
    index = null;
  }
  onDestroy(reset);

  function move(delta: number) {
    if (index !== null && gallery.length > 1)
      index = (index + delta + gallery.length) % gallery.length;
  }

  let origin:{x:number;y:number}|null=null;
  function start(event:TouchEvent){
    origin=event.touches.length===1?{x:event.touches[0].clientX,y:event.touches[0].clientY}:null;
  }
  function finish(event:TouchEvent){
    const from=origin;
    origin=null;
    if(!from||event.touches.length||event.changedTouches.length!==1)return;
    const dx=event.changedTouches[0].clientX-from.x;
    const dy=event.changedTouches[0].clientY-from.y;
    if(Math.abs(dx)>48&&Math.abs(dx)>Math.abs(dy)*1.5)move(dx<0?1:-1);
  }
  function navigate(event: KeyboardEvent) {
    if (!dialog?.open || event.altKey || event.ctrlKey || event.metaKey) return;
    if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
      event.preventDefault();
      move(event.key === 'ArrowRight' ? 1 : -1);
    }
  }
</script>

<svelte:window onkeydown={navigate} />
<div class="photos" class:editorial class:collection={gallery.length>=3}>
  {#each gallery as item, i (item.id)}
    <figure>
      <PublicImage src={item.image_url} alt={item.title}/>
      <button type="button" aria-haspopup="dialog" aria-label={'Μεγέθυνση φωτογραφίας ' + (i + 1) + ' · ' + item.title}
        onclick={() => open(i)}>
        <span><Icon name="search" size={18}/></span>
      </button>
      <figcaption>
        {#if editorial&&item.category}<small>{item.category}</small>{/if}
        <strong>{item.title}</strong>
        {#if editorial&&item.description}<p>{item.description}</p>{/if}
      </figcaption>
    </figure>
  {/each}
</div>

<dialog ontouchstart={start} ontouchend={finish} ontouchcancel={()=>origin=null} bind:this={dialog} onclose={reset} aria-label={label} data-testid="profile-viewer">
  <header>
    <strong>Φωτογραφίες</strong>
    <button type="button" aria-label="Κλείσιμο φωτογραφίας" onclick={() => dialog?.close()}><Icon name="close"/></button>
  </header>
  {#if photo && index !== null}
    {#key photo.id}
      <PublicImage src={photo.image_url} alt={photo.title} eager/>
    {/key}
    <footer>
      {#if gallery.length > 1}
        <button type="button" aria-label="Προηγούμενη φωτογραφία" onclick={() => move(-1)}><Icon name="back"/></button>
      {/if}
      <p role="status" aria-atomic="true"><span>{index + 1} / {gallery.length}</span>{photo.title}</p>
      {#if gallery.length > 1}
        <button type="button" aria-label="Επόμενη φωτογραφία" onclick={() => move(1)}><Icon name="arrow"/></button>
      {/if}
    </footer>
  {/if}
</dialog>

<style>
  .photos {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,260px),1fr));gap:16px}
  figure {position:relative;margin:0;background:var(--lf-color-surface)}
  figure :global(img) {display:block;width:100%;aspect-ratio:4/3;object-fit:cover}
  figcaption {padding:12px 16px;line-height:1.4;overflow-wrap:anywhere}
  button {display:grid;place-items:center;min-width:44px;min-height:44px;cursor:pointer;background:var(--lf-color-surface);border:1px solid var(--lf-color-border);color:var(--lf-color-text)}
  figure button {position:absolute;inset:0;width:100%;height:100%;background:transparent;place-items:start end;padding:12px}
  figure button span {display:grid;place-items:center;width:36px;height:36px;background:var(--lf-color-bg);color:var(--lf-color-accent)}
  button:hover {border-color:var(--lf-color-accent);color:var(--lf-color-accent)}
  button:focus-visible {outline:3px solid var(--lf-color-accent);outline-offset:-3px}
  dialog {width:min(980px,94vw);max-height:94dvh;margin:auto;padding:0;border:1px solid var(--lf-color-border);color:var(--lf-color-text);background:var(--lf-color-bg);overscroll-behavior:contain}
  dialog::backdrop {background:color-mix(in srgb,var(--lf-color-bg) 92%,transparent)}
  dialog :global(img) {display:block;width:100%;max-height:calc(94dvh - 160px);object-fit:contain}
  :is(dialog,figure) :global(img[data-fallback="true"]) {object-fit:contain;max-height:180px;padding:24px}
  header,footer {display:flex;align-items:center;justify-content:space-between;gap:12px;padding:10px 12px}
  header {border-top:3px solid var(--lf-color-accent);font:700 20px/1.2 var(--club-display)}
  footer p {margin:0 auto;text-align:center;overflow-wrap:anywhere}
  footer span {display:block;color:var(--lf-color-accent);font-variant-numeric:tabular-nums}
  @media(scripting:none) {button {display:none}}
  figure{border-radius:var(--club-card-radius);overflow:hidden}
  figcaption{border-top:2px solid var(--lf-color-accent)}
  figcaption strong,figcaption small{display:block;font:700 21px/1.15 var(--club-display)}
  figcaption small{font-size:14px;color:var(--lf-color-accent);margin-bottom:6px}
  figcaption p{margin-bottom:0}
  dialog :global(img){touch-action:pan-y pinch-zoom}
  @media(min-width:960px){
    .photos.collection{grid-template-columns:repeat(3,minmax(0,1fr));align-items:start}
    .collection figure:first-child{grid-column:span 2;grid-row:span 2}
    .collection figure:first-child :global(img){aspect-ratio:5/4}
    .editorial figure:first-child figcaption strong{font-size:clamp(26px,3vw,42px)}
  }
</style>
