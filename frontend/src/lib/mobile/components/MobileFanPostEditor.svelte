<script lang="ts">
  import { onMount, tick, type Snippet } from 'svelte';
  import { beforeNavigate } from '$app/navigation';
  import MobileIcon from './MobileIcon.svelte';

  let { body = $bindable(), author, avatar, editing, busy, error, onSave, onDismiss, images }: {
    body: string; author: string; avatar?: string | null; editing: boolean; busy: boolean; error: string;
    onSave: (event: SubmitEvent) => void; onDismiss: () => void; images?: Snippet;
  } = $props();
  const id = $props.id();
  let dialog: HTMLDialogElement;
  let preview: HTMLDialogElement;
  let previewOpen = $state(false);
  let closeButton: HTMLButtonElement;
  let footerCancel = $state<HTMLButtonElement>();
  let discardTrigger: 'header' | 'footer' = 'header';
  let previewButton = $state<HTMLButtonElement>();
  let confirmingDiscard = $state(false);
  let keepButton = $state<HTMLButtonElement>();
  let initialBody = $state('');
  let pendingHistoryDelta: number | undefined;
  let leaving = false;
  const initials = $derived(author.trim().split(/\s+/).slice(0, 2).map(part => Array.from(part)[0]).join('').toLocaleUpperCase('el-GR'));

  onMount(() => {
    initialBody = body;
    dialog.showModal();
    closeButton.focus();
  });

  beforeNavigate(navigation => {
    if (leaving || busy) return;
    if (navigation.type === 'leave' && body !== initialBody) navigation.cancel();
    if (navigation.type !== 'popstate') return;
    if (previewOpen) {
      navigation.cancel();
      preview.close();
    } else if (body !== initialBody) {
      navigation.cancel();
      pendingHistoryDelta = navigation.delta;
      void askToDiscard();
    }
  });

  function discard() {
    leaving = true;
    if (pendingHistoryDelta !== undefined) {
      window.history.go(pendingHistoryDelta);
    } else {
      onDismiss();
    }
  }

  async function askToDiscard(trigger: 'header' | 'footer' = 'header') {
    discardTrigger = trigger;
    confirmingDiscard = true;
    await tick();
    keepButton?.focus();
  }

  function dismiss(trigger: 'header' | 'footer' = 'header') {
    if (busy) return;
    if (body === initialBody) discard();
    else void askToDiscard(trigger);
  }

  async function keepEditing() {
    pendingHistoryDelta = undefined;
    confirmingDiscard = false;
    await tick();
    (discardTrigger === 'footer' ? footerCancel : closeButton)?.focus();
  }
</script>

<dialog bind:this={dialog} class="composer" aria-labelledby={id+'-heading'}
  oncancel={event => { event.preventDefault(); if (confirmingDiscard) void keepEditing(); else void dismiss(); }}>
  <header class="topbar">
    <button class="icon" bind:this={closeButton} type="button" aria-label="Κλείσιμο δημιουργίας ανάρτησης" disabled={busy} onclick={() => dismiss()}><MobileIcon name="close" size={20} /></button>
    <div><h1 id={id+'-heading'}>{editing ? 'Επεξεργασία ανάρτησης' : 'Δημιουργία ανάρτησης'}</h1><p>{body!==initialBody ? 'Μη αποθηκευμένες αλλαγές' : 'Ιδιωτική ανάρτηση'}</p></div>
  </header>
  {#if confirmingDiscard}
    <section class="discard" aria-labelledby={id+'-discard'}>
      <h2 id={id+'-discard'}>Να απορριφθούν οι αλλαγές;</h2>
      <div class="actions">
        <button type="button" bind:this={keepButton} onclick={keepEditing}>Συνέχεια επεξεργασίας</button>
        <button type="button" onclick={discard}>Απόρριψη</button>
      </div>
    </section>
  {:else}
    <form onsubmit={onSave}>
      <div class="identity">
        <span class="avatar" aria-hidden="true">{#if avatar}<img src={avatar} alt=""/>{:else}{initials}{/if}</span>
        <strong>{author}</strong>
        <dl class="audience"><dt>Κοινό ανάρτησης</dt><dd><MobileIcon name="shield" size={16}/> Μόνο εγώ</dd></dl>
      </div>
      <div class="editor-body">
        <label for={id+'-body'}>Γράψε μια ενημέρωση για τον αγώνα ή την ομάδα</label>
        <textarea id={id+'-body'} bind:value={body} rows="3" required maxlength="2000" disabled={busy}
          placeholder="Γράψε μια ενημέρωση, πρόσθεσε #hashtag για τον αγώνα ή την ομάδα…" aria-describedby={id+'-hint '+id+'-counter'}></textarea>
        <div class="meta"><p class="hint" id={id+'-hint'}>Γράψε το # μέσα στη λεζάντα για να δημιουργηθεί hashtag.</p>
        <p class="counter" class:limit={body.length>=1900} id={id+'-counter'}>{body.length}/2000</p></div>
        {#if error}<p class="error" role="alert">{error}</p>{/if}
        <div class="editor-footer">
          <div class="actions">
            <button bind:this={previewButton} type="button" disabled={busy || !body.trim()} onclick={() => { previewOpen = true; preview.showModal(); }}>Προεπισκόπηση</button>
            <button bind:this={footerCancel} type="button" disabled={busy} onclick={() => dismiss('footer')}>{editing ? 'Ακύρωση επεξεργασίας' : 'Ακύρωση δημιουργίας'}</button>
            <button type="submit" class="primary" disabled={busy || !body.trim()}><MobileIcon name="check" size={16}/>{busy ? 'Αποθήκευση…' : 'Αποθήκευση'}</button>
          </div>
        </div>
      </div>
    </form>
  {/if}
  <dialog class="preview" bind:this={preview} aria-labelledby={id+'-preview'} onclose={() => { previewOpen = false; previewButton?.focus(); }}>
    <header class="preview-heading"><div><h2 id={id+'-preview'}>Προεπισκόπηση ανάρτησης</h2><p>{editing ? (body === initialBody ? 'Αποθηκευμένη ιδιωτική ανάρτηση' : 'Μόνο για εσένα · οι αλλαγές δεν έχουν αποθηκευτεί') : 'Μόνο για εσένα · δεν έχει αποθηκευτεί ή δημοσιευτεί'}</p></div>
      <button type="button" aria-label="Κλείσιμο προεπισκόπησης" onclick={() => preview.close()}>Κλείσιμο</button>
    </header>
    <article><div class="identity">
      <span class="avatar" aria-hidden="true">{#if avatar}<img src={avatar} alt=""/>{:else}{initials}{/if}</span>
      <div><strong>{author}</strong><p>Προεπισκόπηση · Μόνο εγώ</p></div>
    </div><p class="post-body">{body.trim()}</p>
    {#if previewOpen && images}{@render images()}{/if}
    <p class="preview-note">Η προεπισκόπηση δεν αλλάζει το κοινό ή την κατάσταση της ανάρτησης.</p></article>
    <footer><button type="button" class="primary" onclick={() => preview.close()}>Επιστροφή στην επεξεργασία</button></footer>
  </dialog>
</dialog>

<style>
  dialog { box-sizing:border-box; width:min(100%,42rem); max-width:100%; max-height:94dvh; padding:0 0 env(safe-area-inset-bottom,0px); border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent); overflow:auto; overflow-wrap:anywhere; overscroll-behavior:contain; background:#0b0b0b; color:var(--lf-text); font:400 16px/1.45 var(--lf-body); }
  dialog::backdrop { background:#000c; }
  .topbar,.preview-heading,.identity,.actions,.meta,dd { display:flex; align-items:center; gap:12px; }
  .topbar,.preview-heading { padding:18px; background:linear-gradient(112deg,#161616 73%,#211d11 73% 76%,#101010 76% 79%,#211d11 79% 82%,#101010 82%); border-bottom:1px solid var(--lf-line); }
  .topbar p,.preview-heading p,.preview-note,.meta,dt,.identity p { font:400 14px/1.4 var(--lf-body); color:var(--lf-muted); }
  h1,h2,p,dl,dd { margin:0; }
  h1,h2 { font:700 clamp(22px,4vw,28px)/1.12 var(--lf-heading); }
  form,article,.discard,footer { padding:clamp(16px,4vw,28px); }
  .identity { margin-bottom:18px; }
  .identity strong { font:700 19px/1.2 var(--lf-heading); }
  .avatar { display:grid; place-items:center; flex:none; width:44px; height:44px; border-radius:50%; overflow:hidden; background:var(--lf-accent); color:var(--lf-on-accent); font:700 18px var(--lf-heading); }
  img { width:100%; height:100%; object-fit:cover; }
  .audience { flex:none; margin-inline-start:auto; }
  dt { font-size:13px; }
  dd,.limit { color:var(--lf-accent); font-weight:700; gap:5px; }
  label { display:block; font-weight:600; }
  textarea { box-sizing:border-box; width:100%; min-height:clamp(8rem,22dvh,15rem); margin:10px 0 4px; padding:14px; resize:vertical; border:1px solid var(--lf-line); color:inherit; background:var(--lf-surface); font:inherit; }
  textarea::placeholder { color:var(--lf-muted); }
  .meta { align-items:flex-start; justify-content:space-between; }
  .counter { font-variant-numeric:tabular-nums; }
  .actions { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,9rem),1fr)); gap:8px; padding-top:16px; margin-top:20px; border-top:1px solid var(--lf-line); }
  button { display:flex; align-items:center; justify-content:center; gap:6px; min-height:44px; padding:8px 12px; border:1px solid var(--lf-line); color:var(--lf-text); background:var(--lf-surface); font:700 16px/1.15 var(--lf-heading); cursor:pointer; }
  button:not(:disabled):hover { border-color:var(--lf-accent); }
  button:disabled { opacity:.55; cursor:default; }
  button.icon { flex:none; width:44px; }
  .primary,.discard button:first-child { background:var(--lf-accent); color:var(--lf-on-accent); }
  .error { color:#ffada5; margin-top:12px; }
  .preview-heading { justify-content:space-between; flex-wrap:wrap; }
  .preview-heading div { flex:1 1 11rem; }
  .post-body { white-space:pre-wrap; font-size:18px; }
  .preview-note { margin-top:20px; border-left:3px solid var(--lf-accent); padding-inline-start:10px; }
  footer { padding-top:0; }
  footer button { width:100%; }
  :focus-visible { outline:2px solid var(--lf-accent); outline-offset:3px; }
  @media(max-width:600px){
    .composer { margin:0; height:100dvh; max-height:100dvh; border-inline:none; }
    .topbar { padding-top:calc(16px + env(safe-area-inset-top,0px)); }
    .actions { grid-template-columns:1fr 1fr; }
    .editor-footer .primary { grid-column:1/-1; }
  }
</style>
