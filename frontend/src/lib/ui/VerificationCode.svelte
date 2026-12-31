<script lang="ts">
  import { pasteCode } from './verification-code.ts';

  let {
    id, name, testId, describedBy, disabled = false,
    value = $bindable(''), input = $bindable<HTMLInputElement>()
  }: {
    id: string; name?: string; testId?: string; describedBy?: string; disabled?: boolean;
    value: string; input?: HTMLInputElement;
  } = $props();

  let start = $state(0);
  let end = $state(0);
  // A retry can clear the value before the browser updates the selection.
  const from = $derived(Math.min(start, value.length));
  const to = $derived(Math.min(end, value.length));

  function selection() {
    start = input?.selectionStart ?? value.length;
    end = input?.selectionEnd ?? start;
  }

  // This step follows an explicit request. Don't move focus away from another control.
  $effect(() => {
    if (input && !disabled && document.activeElement === document.body) input.focus();
  });

  function edit() {
    if (!input || disabled) return;
    const clean = input.value.replace(/[^0-9]/g, '').slice(0, 6);
    if (input.value !== clean) {
      const caret = input.value.slice(0, input.selectionStart ?? 0).replace(/[^0-9]/g, '').length;
      input.value = clean;
      input.setSelectionRange(caret, caret);
    }
    value = clean;
    selection();
  }

  function paste(event: ClipboardEvent) {
    if (!input || disabled || !event.clipboardData) return;
    event.preventDefault();
    const next = pasteCode(value, input.selectionStart ?? 0, input.selectionEnd ?? 0,
      event.clipboardData.getData('text/plain'));
    if (!next) return;
    input.value = next.value;
    value = next.value;
    input.setSelectionRange(next.caret, next.caret);
    selection();
  }

  // The text box covers all six cells. Make a tap select the digit it lands on.
  function point(event: MouseEvent) {
    if (!input || disabled || event.detail !== 1 || event.shiftKey ||
        input.selectionStart !== input.selectionEnd || matchMedia('(forced-colors: active)').matches) return;
    const rect = input.getBoundingClientRect();
    const slot = Math.max(0, Math.min(5, Math.floor(6 * (event.clientX - rect.left) / rect.width)));
    input.setSelectionRange(slot, slot + 1);
    selection();
  }
</script>

<div class="otp-entry" dir="ltr">
  <input {id} {name} type="text" inputmode="numeric" autocomplete="one-time-code"
    pattern={'[0-9]{6}'} minlength="6" maxlength="6" required {disabled} {value}
    aria-describedby={describedBy} data-testid={testId} bind:this={input}
    oninput={edit} onpaste={paste} onclick={point} onfocus={selection}
    onselectionchange={selection} onselect={selection} onkeyup={selection} />
  <div class="otp-cells" aria-hidden="true">
    {#each Array(6) as _, i}
      <span class:current={from === to && i === Math.min(from, 5)}
        class:selected={i >= from && i < to}>{value[i] ?? ''}</span>
    {/each}
  </div>
</div>

<style>
  .otp-entry {
    --code-accent: var(--admin-gold, var(--lf-accent));
    display:block; min-width:0; position:relative; isolation:isolate;
  }
  .otp-entry input {
    position:absolute; inset:0; z-index:1; width:100%; min-width:0; height:100%;
    margin:0; padding:0; font-size:1rem; opacity:0; cursor:text; transition-property:none;
  }
  .otp-cells { display:grid; grid-template-columns:repeat(6,minmax(0,1fr)); gap:clamp(5px,1vw,10px); }
  .otp-cells span {
    display:grid; place-items:center; min-height:52px; border-radius:var(--admin-radius,8px);
    border:1px solid var(--admin-border, var(--lf-brand-edge)); background:var(--admin-canvas, var(--lf-bg));
    color:var(--admin-text, var(--lf-text)); font-size:1.25rem; font-weight:700; font-variant-numeric:tabular-nums;
  }
  input:focus + .otp-cells .current { border-color:var(--code-accent); outline:2px solid var(--code-accent); outline-offset:1px; }
  input:focus + .otp-cells .selected { color:var(--admin-ink, var(--lf-on-accent)); background:var(--code-accent); }
  input:disabled + .otp-cells { opacity:.65; }
  @media(forced-colors:active) {
    .otp-cells { display:none; }
    .otp-entry input { position:static; opacity:1; font-size:1.25rem; min-height:52px; }
  }
</style>
