<script lang="ts">
  import { tick, onDestroy } from 'svelte';
  import { lockPageScroll } from './dialog-scroll';
  import Icon from './PublicIcon.svelte';

  let { src, name }: { src: string; name: string } = $props();
  const id = $props.id();
  let dialog = $state<HTMLDialogElement>();
  let failed = $state<string | null>(null);
  let expanded = $state(false);
  let release: (() => void) | null = null;

  function dismiss() {
    if (dialog?.open) dialog.close();
    release?.();
    release = null;
    expanded = false;
  }
  async function enlarge(event: MouseEvent) {
    if (expanded || failed === src) return;
    if (event.currentTarget instanceof HTMLElement) event.currentTarget.focus({preventScroll:true});
    expanded = true;
    await tick();
    if (!expanded || !dialog?.isConnected) return;
    dialog.showModal();
    release = lockPageScroll(document);
  }
  function backdrop(event: MouseEvent) {
    if (event.target !== dialog || !dialog) return;
    const rect = dialog.getBoundingClientRect();
    if (event.clientX < rect.left || event.clientX > rect.right || event.clientY < rect.top || event.clientY > rect.bottom) dismiss();
  }
  onDestroy(() => release?.());
</script>

{#if failed === src}
  <span class="unavailable"><Icon name="bag" size={24}/>Η φωτογραφία δεν είναι διαθέσιμη</span>
{:else}
  <button class="product-photo" type="button" aria-label={'Μεγέθυνση φωτογραφίας · ' + name}
    aria-haspopup="dialog" onclick={enlarge}>
    <img {src} alt={name} loading="lazy" decoding="async" onerror={() => { failed = src; dismiss(); }}/>
    <span><Icon name="search" size={19}/></span>
  </button>
  {#if expanded}
    <dialog bind:this={dialog} class="photo-viewer" aria-labelledby={id} onclose={dismiss} onclick={backdrop}>
      <div class="photo-bar">
        <strong {id}>{name}</strong>
        <button type="button" aria-label="Κλείσιμο φωτογραφίας" onclick={dismiss}><Icon name="close" size={20}/></button>
      </div>
      <img {src} alt={name} onerror={() => { failed = src; dismiss(); }}/>
    </dialog>
  {/if}
{/if}

<style>
  .product-photo,.photo-viewer,.unavailable {
    --ink:var(--lf-color-bg,var(--lf-bg));
    --paper:var(--lf-color-text,var(--lf-paper));
    --accent:var(--lf-color-accent,var(--lf-accent));
  }
  .product-photo {
    display:block;position:relative;min-width:0;width:100%;height:100%;padding:0;
    background:var(--paper);border:0;cursor:zoom-in;
  }
  .product-photo img {display:block;width:100%;height:100%;object-fit:contain;}
  .product-photo span,.photo-bar button {
    display:grid;place-items:center;min-width:44px;min-height:44px;
    background:var(--ink);color:var(--paper);
  }
  .product-photo span {position:absolute;inset:auto 8px 8px auto;border-radius:50%;}
  .product-photo:is(:hover,:focus-visible) span {color:var(--accent);}
  .product-photo:focus-visible,.photo-bar button:focus-visible {outline:3px solid var(--accent);outline-offset:-3px;}
  .unavailable {display:flex;justify-content:center;align-items:center;gap:8px;min-height:100%;padding:16px;background:var(--ink);color:var(--paper);}
  .photo-viewer {
    position:fixed;inset:0;margin:auto;padding:0;width:min(94vw,56rem);max-width:100%;
    max-height:calc(100dvh - 32px - env(safe-area-inset-top,0px) - env(safe-area-inset-bottom,0px));
    border:0;background:var(--paper);color:var(--paper);overscroll-behavior:contain;
  }
  .photo-viewer::backdrop {background:rgb(0 0 0 / .88);}
  .photo-bar {
    display:grid;grid-template-columns:minmax(0,1fr) 44px;gap:12px;align-items:center;padding:8px 8px 8px 16px;
    background:var(--ink);border-block-end:3px solid var(--accent);overflow-wrap:anywhere;line-height:1.3;
  }
  .photo-bar button {border:1px solid currentColor;cursor:pointer;}
  .photo-viewer[open] img {display:block;width:100%;height:min(72dvh,56rem);object-fit:contain;background:var(--paper);}
</style>
