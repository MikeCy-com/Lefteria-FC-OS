<script lang="ts">
  import { onDestroy, tick } from 'svelte';

  // Callers supply a snapshot of the account, revision and form values. A
  // changed snapshot cancels the review. Only the named button returns true.
  let { context, disabled }: { context: string; disabled: boolean } = $props();
  const id = $props.id();
  let dialog: HTMLDialogElement;
  let pending = $state.raw<{
    title:string; message:string; action:string; snapshot:string; resolve:(accepted:boolean)=>void
  } | null>(null);

  export async function ask(title:string, message:string, action:string) {
    if (pending || disabled || !dialog?.isConnected) return false;
    const result = new Promise<boolean>(resolve => {
      pending = { title, message, action, snapshot:context, resolve };
    });
    await tick();
    if (dialog?.isConnected && pending) dialog.showModal();
    else finish(false);
    return result;
  }

  function finish(accepted:boolean) {
    if (!pending) return;
    const review = pending;
    pending = null;
    dialog?.close();
    review.resolve(accepted && !disabled && context === review.snapshot);
  }

  $effect(() => {
    if (pending && (disabled || context !== pending.snapshot)) finish(false);
  });
  onDestroy(() => finish(false));
</script>

<dialog bind:this={dialog} aria-labelledby={id+'-heading'} aria-describedby={id+'-message'}
  oncancel={event=>{ event.preventDefault(); finish(false); }}
  onclose={()=>{ if (!dialog?.open) finish(false); }}>
  {#if pending}
    <h2 id={id+'-heading'}>{pending.title}</h2>
    <p id={id+'-message'}>{pending.message}</p>
    <div class="actions">
      <button type="button" class="admin-secondary" onclick={()=>finish(false)}>Ακύρωση</button>
      <button type="button" class="admin-primary" {disabled} onclick={()=>finish(true)}>{pending.action}</button>
    </div>
  {/if}
</dialog>

<style>
  dialog {
    width:min(30rem,calc(100vw - 24px));max-width:none;max-height:calc(100dvh - 24px);margin:auto;
    padding:clamp(16px,4vw,24px);color:var(--admin-text);background:var(--admin-surface);
    border:1px solid var(--admin-border);border-radius:var(--admin-radius);overflow-wrap:anywhere;overscroll-behavior:contain
  }
  dialog::backdrop {background:color-mix(in srgb,var(--admin-ink) 70%,transparent)}
  h2 {margin:0}
  p {white-space:pre-line;margin:12px 0 20px;line-height:1.55}
  .actions {display:flex;gap:8px;align-items:stretch;justify-content:end;flex-wrap:wrap}
  .actions button {min-width:0;min-height:44px;max-width:100%;white-space:normal;overflow-wrap:anywhere}
  @media(max-width:480px) {.actions button{flex:1 1 100%}}
</style>
