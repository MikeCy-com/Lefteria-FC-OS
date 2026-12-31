<script lang="ts">
  import { onMount, tick, type Snippet } from 'svelte';
  import { searchKey } from '../public/fixture-month.ts';
  import Icon from '../public/PublicIcon.svelte';

  // Wrap one labelled, single-select field. The caller still owns the original
  // options, typed binding, validation, change handler and form submission.
  let { title, children }: { title: string; children: Snippet } = $props();
  const id = $props.id();
  let field: HTMLDivElement, select: HTMLSelectElement | undefined;
  let dialog = $state<HTMLDialogElement>(), search = $state<HTMLInputElement>(), list = $state<HTMLDivElement>();
  let available = $state(false), disabled = $state(false), query = $state('');
  type Choice = { node: HTMLOptionElement; label: string; key: string; selected: boolean; value: string };
  let choices = $state.raw<Choice[] | null>(null);
  const words = $derived(searchKey(query).split(/\s+/));
  const results = $derived((choices ?? []).filter(row => words.every(word => row.key.includes(word))));

  function selectable(option: HTMLOptionElement) {
    return !option.matches(':disabled, [hidden], [hidden] option') && !!option.label.trim();
  }

  function refresh() {
    // Drop the snapshot when an account, dependent field or page changes.
    if (dialog?.open) dialog.close();
    choices = null;
    available = !!select && !select.multiple && select.size <= 1 && select.options.length >= 8;
    disabled = !select || select.matches(':disabled');
  }

  onMount(() => {
    const observer = new MutationObserver(refresh);
    function bindControl() {
      const control = field.querySelector('select') ?? undefined;
      if (control === select) return;
      observer.disconnect();
      select = control;
      refresh();
      if (!control) return;
      observer.observe(control, { childList: true, subtree: true, characterData: true,
        attributes: true, attributeFilter: ['disabled', 'hidden', 'value', 'label', 'multiple', 'size'] });
      for (let parent = control.parentElement; parent; parent = parent.parentElement) {
        if (parent instanceof HTMLFieldSetElement) observer.observe(parent, { attributes:true, attributeFilter:['disabled'] });
      }
    }
    // A caller can replace its select while retaining this wrapper. Observe
    // identity changes without invalidating the dialog on its own DOM updates.
    const wrapperObserver = new MutationObserver(bindControl);
    wrapperObserver.observe(field, { childList:true, subtree:true });
    bindControl();
    return () => { wrapperObserver.disconnect(); observer.disconnect(); };
  });

  async function open() {
    const control = select;
    if (!available || !control || control !== field.querySelector('select') || control.matches(':disabled')) return;
    query = '';
    choices = Array.from(control.options).filter(selectable).map(node => ({
      node, label: node.label, key: searchKey(node.label), selected: node.selected, value: node.value
    }));
    await tick();
    if (!choices || !search || !list || !dialog?.isConnected || control !== select ||
      control !== field.querySelector('select') || !control.isConnected || control.matches(':disabled')) return;
    dialog.showModal();
    search.focus();
    list.querySelector('[aria-current=true]')?.scrollIntoView({ block: 'nearest' });
  }

  function choose(row: Choice) {
    const { node } = row;
    const control = select;
    if (!dialog?.open || !control || control !== field.querySelector('select') || !control.isConnected ||
      control.matches(':disabled') || !results.includes(row) || control.options[node.index] !== node ||
      !selectable(node) || node.label !== row.label || node.value !== row.value) return;
    dialog.close();
    if (node.selected) return;
    control.selectedIndex = node.index;
    control.dispatchEvent(new Event('input', { bubbles: true }));
    control.dispatchEvent(new Event('change', { bubbles: true }));
  }

  function move(event: KeyboardEvent) {
    if (!list || !search || event.isComposing) return;
    if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      dialog?.close();
      return;
    }
    // Typing or pressing Enter in the filter must never commit a choice or submit its parent form.
    if (event.target === search && event.key === 'Enter') { event.preventDefault(); return; }
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;
    const buttons = Array.from(list.querySelectorAll('button'));
    const index = buttons.findIndex(button => button === event.target);
    if (event.target !== search && index < 0) return;
    event.preventDefault();
    const next = index + (event.key === 'ArrowDown' ? 1 : -1);
    if (next < 0) search.focus();
    else buttons[next]?.focus();
  }
</script>

<div class="choice-search" class:available bind:this={field}>
  {@render children()}
  {#if available}
    <button class="find" type="button" aria-haspopup="dialog" aria-controls={choices ? id : undefined}
      aria-label={'Αναζήτηση · ' + title} title={'Αναζήτηση · ' + title} {disabled} onclick={open}>
      <Icon name="search" size={19}/>
    </button>
  {/if}
  {#if available && choices}
    <dialog {id} bind:this={dialog} aria-labelledby={id+'-heading'} onkeydown={move}
      onclose={() => { if (!dialog?.open) { choices = null; query = ''; } }}>
      <div class="top">
        <strong id={id+'-heading'}>Επιλογή · {title}</strong>
        <button type="button" class="close" onclick={() => dialog?.close()}>Ακύρωση</button>
      </div>
      <label class="filter">Αναζήτηση στη λίστα
        <input bind:this={search} bind:value={query} type="search" form={id+'-filter'}
          maxlength="120" autocomplete="off" spellcheck="false" aria-controls={id+'-results'}
          oninput={() => { if (list) list.scrollTop = 0; }}/>
      </label>
      <small role="status">{results.length ? results.length+' από '+choices.length : 'Δεν βρέθηκαν επιλογές'}</small>
      <div class="results" id={id+'-results'} bind:this={list}>
        {#each results as row (row.node)}
          <button type="button" aria-current={row.selected ? 'true' : undefined} onclick={() => choose(row)}>
            <span>{row.label}</span>{#if row.selected}<span aria-hidden="true">✓</span>{/if}
          </button>
        {:else}
          <button type="button" onclick={() => { query=''; search?.focus(); }}>Καθαρισμός αναζήτησης</button>
        {/each}
      </div>
    </dialog>
  {/if}
</div>

<style>
  .choice-search {
    --accent:var(--admin-accent,var(--lf-accent,var(--lf-color-accent,var(--club-accent))));
    --panel:var(--admin-surface,var(--lf-surface,var(--lf-color-surface,var(--club-ink))));
    --edge:var(--admin-border,var(--lf-line,var(--lf-color-border,currentColor)));
    --ink:var(--admin-text,var(--lf-text,var(--lf-color-text,var(--club-paper))));
    --radius:var(--admin-radius,var(--lf-radius,var(--club-card-radius,8px)));
    display:contents
  }
  .choice-search.available {display:grid;grid-template-columns:minmax(0,1fr) 44px;align-items:end;gap:8px;min-width:0;max-width:100%;flex:1 1 14rem}
  .available > :global(label) {min-width:0;overflow-wrap:anywhere}
  .available :global(select) {min-width:0;width:100%;max-width:100%}
  .choice-search button,.choice-search input {min-height:44px;min-width:0;font:inherit;color:var(--ink);background:var(--panel);
    border:1px solid var(--edge);border-radius:max(0px,calc(var(--radius) - 3px));padding:8px 12px}
  .choice-search button {cursor:pointer;overflow-wrap:anywhere}
  .choice-search button:disabled {cursor:default}
  .choice-search button.find {display:grid;place-items:center;width:44px;height:44px;color:var(--accent);padding:0}
  dialog {width:min(30rem,calc(100vw - 24px));max-width:none;max-height:calc(100dvh - 24px);margin:auto;padding:16px;
    background:var(--panel);color:var(--ink);border:1px solid var(--edge);border-radius:var(--radius);
    font:400 1rem/1.35 var(--admin-type,var(--lf-body,var(--club-font-body)));overflow-wrap:anywhere;overscroll-behavior:contain}
  dialog[open] {display:flex;flex-direction:column;gap:8px}
  dialog::backdrop {background:color-mix(in srgb,var(--club-ink) 70%,transparent)}
  .top,.results button {display:flex;align-items:center;justify-content:space-between;gap:12px}
  .filter {display:grid;gap:4px;min-width:0}
  .filter input {width:100%;font-size:1rem}
  .results {min-height:52px;max-height:45dvh;overflow:auto;overscroll-behavior:contain}
  .results button {width:100%;text-align:start;border-color:transparent;border-block-end-color:var(--edge)}
  .results button[aria-current=true] {color:var(--accent);font-weight:700}
  .choice-search :is(button,input):focus-visible {outline:2px solid var(--accent);outline-offset:-3px}
  .choice-search button:not(:disabled):hover {border-color:var(--accent)}
</style>
