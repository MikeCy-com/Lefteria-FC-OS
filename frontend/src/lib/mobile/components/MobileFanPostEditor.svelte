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
    <div><h1 id={id+'-heading'}>{editing ? 'Επεξεργασία ανάρτησης' : 'Δημιουργία ανάρτησης'}</h1><p>Πρόσθεσε περιεχόμενο και έλεγξε την προεπισκόπηση</p></div>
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
      <span class="avatar" aria-hidden="true">{#if avatar}<img src={avatar} alt=""/>{:else}{initials}{/if}</span>
      <div class="editor-body">
        <label for={id+'-body'}>Γράψε μια ενημέρωση για τον αγώνα ή την ομάδα</label>
        <textarea id={id+'-body'} bind:value={body} rows="3" required maxlength="2000" disabled={busy}
          placeholder="Γράψε μια ενημέρωση, πρόσθεσε #hashtag για τον αγώνα ή την ομάδα…" aria-describedby={id+'-hint '+id+'-counter'}></textarea>
        <p class="hint" id={id+'-hint'}>Γράψε το # μέσα στη λεζάντα για να δημιουργηθεί hashtag.</p>
        <dl class="audience"><dt>Κοινό ανάρτησης</dt><dd>Μόνο εγώ <MobileIcon name="shield" size={14}/></dd></dl>
        {#if error}<p class="error" role="alert">{error}</p>{/if}
        <div class="editor-footer">
          <p class="counter" id={id+'-counter'}>{body.length}/2000</p>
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
  dialog { --composer-muted:#82828c; box-sizing:border-box; color:var(--lf-text); background:#080808; font:400 14px/1.5 'Manrope',-apple-system,BlinkMacSystemFont,sans-serif; overscroll-behavior:contain; }
  dialog::backdrop { background:rgb(0 0 0 /.8); }
  .composer { position:fixed; inset:0; width:100%; max-width:100%; height:100%; height:100dvh; max-height:100dvh; margin:0; padding:0 0 env(safe-area-inset-bottom,0px); border:0; overflow:auto; }
  .topbar,.preview-heading,.identity,.actions { display:flex; align-items:center; gap:12px; }
  .topbar { position:sticky; top:0; z-index:1; display:grid; grid-template-columns:44px minmax(0,1fr) 44px; padding:calc(12px + env(safe-area-inset-top,0px)) max(16px,env(safe-area-inset-right,0px)) 12px max(16px,env(safe-area-inset-left,0px)); border-bottom:1px solid #ffffff1a; background:#080808; text-align:center; }
  h1,h2,p { margin:0; }
  h1,h2 { font:700 32px/24px 'Bebas Neue',sans-serif; text-transform:uppercase; letter-spacing:-.025em; }
  .discard h2 { font-size:20px; }
  .editor-body { min-width:0; }
  .composer form { display:grid; grid-template-columns:44px minmax(0,1fr); align-items:start; gap:12px; }
  .preview-heading p { margin-top:8px; color:var(--composer-muted); font-size:12px; }
  .hint { margin-top:.975rem; color:var(--composer-muted); }
  .counter { color:var(--composer-muted); font-size:12px; line-height:16px; }
  .audience { margin:12px 0 0; font-size:12px; }
  .audience dt { font-weight:600; line-height:16px; }
  .audience dd { display:flex; align-items:center; justify-content:space-between; gap:8px; margin:4px 0 0; padding:12px; border:1px solid #ffffff1a; border-radius:12px; background:#111; font-size:14px; line-height:21px; }
  .topbar p,.identity p { font-size:12px; color:var(--composer-muted); }
  .topbar p,.preview-heading p,.hint,.identity p { font-size:11px; line-height:1.6; }
  .topbar p { margin-top:2px; }
  .composer form,.discard { box-sizing:border-box; width:min(100%,36rem); padding:16px; margin:auto; }
  .identity { margin-bottom:16px; }
  .avatar { display:grid; flex:none; width:44px; height:44px; place-items:center; overflow:hidden; border-radius:50%; background:var(--lf-accent); color:#080808; font-weight:800; }
  .avatar img { width:100%; height:100%; object-fit:cover; }
  label { display:block; margin-bottom:8px; font-weight:600; line-height:20px; }
  textarea { box-sizing:border-box; display:block; width:100%; min-height:86px; padding:12px; border:1px solid #ffffff1a; border-radius:12px; background:#0a0a0a; color:inherit; font:inherit; line-height:20px; resize:vertical; }
  button { min-height:44px; padding:8px 12px; border:1px solid #ffffff26; border-radius:10px; background:transparent; color:inherit; font:600 13px 'Manrope',sans-serif; cursor:pointer; }
  button:disabled { opacity:.5; cursor:default; }
  .audience dd :global(svg) { color:var(--composer-muted); }
  .icon { display:grid; place-items:center; flex:none; width:44px; border:0; border-radius:50%; padding:0; }
  .actions { flex-wrap:wrap; justify-content:flex-end; gap:8px; margin-top:12px; }
  .editor-footer { display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:12px; margin-top:12px; }
  .editor-footer .actions { margin:0; margin-inline-start:auto; }
  .editor-footer button { position:relative; min-height:38px; padding:10px 12px; font-size:12px; font-weight:600; line-height:16px; }
  .editor-footer button::after { content:""; position:absolute; inset:-3px 0; }
  .editor-footer .primary { display:inline-flex; gap:8px; align-items:center; min-height:40px; padding:10px 16px; border:0; font-size:14px; font-weight:700; line-height:20px; }
  .primary { background:var(--lf-accent); color:#080808; border-color:transparent; }
  .error { color:#ffb8b0; margin:12px 0; }
  .preview { position:fixed; inset:auto 0 0; width:min(100%,36rem); max-width:100%; max-height:90dvh; margin:0 auto; padding:0 16px max(16px,env(safe-area-inset-bottom,0px)); border:1px solid #ffffff26; border-radius:16px 16px 0 0; background:#101010; }
  .preview-heading { justify-content:space-between; margin:0 -16px 16px; padding:12px 16px; border-bottom:1px solid #ffffff1a; }
  .preview-heading h2 { line-height:20px; }
  .preview-heading > div { min-width:0; flex:1; }
  .preview-heading p { margin-top:2px; }
  .preview-heading button { flex:none; border-radius:0; border-color:#ffffff1a; font-size:12px; font-weight:400; }
  .preview footer { display:flex; justify-content:flex-end; padding-top:12px; }
  .preview footer button { position:relative; min-height:40px; padding:10px 16px; border:0; border-radius:12px; font-size:14px; font-weight:700; line-height:20px; }
  .preview footer button::after { content:""; position:absolute; inset:-2px 0; }
  .preview article { min-width:0; padding:16px 0 0; overflow:hidden; border:1px solid #ffffff1a; border-radius:16px; background:#171717; overflow-wrap:anywhere; }
  .preview .identity,.post-body { padding-inline:16px; }
  .identity strong { display:block; font-size:14px; font-weight:600; line-height:20px; }
  .post-body { color:#f4f4f5; padding-bottom:16px; white-space:pre-wrap; line-height:1.625; }
  .preview-note { padding:12px 16px; border-top:1px solid #ffffff0d; color:var(--composer-muted); font-size:10px; line-height:1.625; }
  @media(prefers-contrast:more) {
    dialog { --composer-muted:var(--lf-muted); }
  }
  @media(max-width:359px) {
    .topbar { grid-template-columns:44px minmax(0,1fr) 24px; }
    .preview-heading h2 { font-size:26px; }
  }
  @media(min-width:840px) {
    .composer,.preview { inset:0; width:min(100% - 48px,42rem); height:fit-content; max-height:90dvh; margin:auto; border:1px solid #ffffff26; border-radius:16px; }
    .preview { width:min(100% - 64px,36rem); }
  }
</style>
