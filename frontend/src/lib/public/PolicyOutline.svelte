<script lang="ts">
  const searchId = $props.id();
  import { onMount } from 'svelte';
  import { normalizeSearch } from './navigation';
  import PublicIcon from './PublicIcon.svelte';

  let { contents }: { contents: ReadonlyArray<readonly [id: string, label: string]> } = $props();
  let active = $state('');
  let ready = $state(false);
  let expanded = $state(false);
  let query = $state('');
  let search = $state<HTMLInputElement>();
  let contentsButton: HTMLButtonElement;
  let indexList: HTMLOListElement;
  let sectionText = $state<string[]>([]);
  const term = $derived(normalizeSearch(query));
  const links = $derived(contents.map(([id,label], i) => ({id, label, number:i+1}))
    .filter(link => !term || sectionText[link.number-1]?.includes(term)));
  const current = $derived(contents.findIndex(([id]) => id === active));
  const label = $derived(contents[current]?.[1] ?? 'Περιεχόμενα');

  function resetSearch() {
    query = '';
    search?.focus();
  }

  function closeOrReset(event: KeyboardEvent) {
    if (event.key !== 'Escape') return;
    if (query) {
      event.preventDefault();
      resetSearch();
    } else if (expanded) {
      expanded = false;
      contentsButton.focus();
    }
  }

  function follow(link: MouseEvent) {
    if (link.button !== 0 || link.metaKey || link.ctrlKey || link.shiftKey || link.altKey) return;
    // Keep native fragment navigation, including focus and browser history.
    expanded = false;
    query = '';
  }

  onMount(() => {
    const sections = contents.map(([id]) => document.getElementById(id));
    // Keep the search on this page. Index the published sections, including
    // words missing from the shorter labels, without copying their content.
    sectionText = contents.map(([,title], i) =>
      normalizeSearch(title + ' ' + (sections[i]?.textContent ?? '')));
    ready = true;
    // Use the same offset that native fragment navigation uses. The sticky
    // mobile bar and the desktop rail have different scroll margins.
    let threshold = 0;
    const update = () => {
      const atEnd = window.scrollY + window.innerHeight >= document.documentElement.scrollHeight - 1;
      const currentSection = sections.findLast(section => section && (atEnd || section.getBoundingClientRect().top <= threshold));
      const id = currentSection?.id ?? '';
      if (id === active) return;
      active = id;
      if (expanded || query || indexList.contains(document.activeElement)) return;
      const link = indexList.querySelector<HTMLAnchorElement>('a[href="#' + id + '"]');
      if (!link) return;
      const top = link.offsetTop;
      if (top < indexList.scrollTop) indexList.scrollTop = top;
      else if (top + link.offsetHeight > indexList.scrollTop + indexList.clientHeight)
        indexList.scrollTop = top + link.offsetHeight - indexList.clientHeight;
    };
    const measure = () => {
      const first = sections.find(section => section !== null);
      threshold = first ? (parseFloat(getComputedStyle(first).scrollMarginTop) || 0) + 2 : 0;
      update();
    };
    measure();
    const frame = requestAnimationFrame(measure);
    window.addEventListener('scroll', update, {passive:true});
    window.addEventListener('resize', measure);
    return () => {
      cancelAnimationFrame(frame);
      window.removeEventListener('scroll', update);
      window.removeEventListener('resize', measure);
    };
  });
</script>

<nav class="policy-outline" class:ready aria-label="Περιεχόμενα εγγράφου">
  <button type="button" class="toggle" bind:this={contentsButton} aria-controls="policy-index" aria-expanded={expanded}
    aria-label={active ? 'Περιεχόμενα / ' + label : 'Περιεχόμενα'}
    onclick={() => expanded = !expanded} onkeydown={closeOrReset}>
    <PublicIcon name="menu" size={18}/>{label}
    <span class="counter">{current < 0 ? contents.length : (current+1) + ' / ' + contents.length}</span>
    <span class="symbol" aria-hidden="true">{expanded ? '−' : '+'}</span>
  </button>
  <div class="panel" class:expanded>
    <div class="tools">
      <div class="index-title">
        <h2 data-section-title>Περιεχόμενα</h2>
        <span class="counter">{current < 0 ? contents.length : (current+1) + ' / ' + contents.length}</span>
      </div>
      {#if ready}
        <label for={searchId}>Αναζήτηση στις ενότητες</label>
        <form role="search" aria-label="Αναζήτηση στο έγγραφο" onsubmit={event=>{
          event.preventDefault();
          indexList.querySelector('a')?.click();
        }}>
          <PublicIcon name="search" size={16}/>
          <input id={searchId} type="search" bind:this={search} bind:value={query} onkeydown={closeOrReset}
            aria-label="Αναζήτηση στις ενότητες" aria-controls="policy-index" placeholder="π.χ. Απόρρητο" />
          {#if query}
            <button type="button" class="clear" aria-label="Καθαρισμός αναζήτησης" onclick={resetSearch} onkeydown={closeOrReset}>
              <PublicIcon name="close" size={16}/>
            </button>
          {/if}
        </form>
      {/if}
    </div>
    <p class="status" role="status">{#if term}{links.length ? links.length + ' από ' + contents.length + ' ενότητες' : 'Δεν βρέθηκε ενότητα. Δοκίμασε άλλη λέξη.'}{/if}</p>
    <ol id="policy-index" bind:this={indexList}>
      {#each links as link (link.id)}
        <li value={link.number}>
          <a href={'#'+link.id} aria-current={active === link.id ? 'location' : undefined}
            onclick={follow} onkeydown={closeOrReset}>
            <span aria-hidden="true">{String(link.number).padStart(2,'0')}</span>{link.label}
          </a>
        </li>
      {/each}
    </ol>
  </div>
</nav>

<style>
  .policy-outline {position:sticky;top:calc(var(--public-header,76px) + 18px);min-width:0;background:var(--policy-surface);border-block-start:2px solid var(--policy-accent)}
  .toggle {display:none}
  .panel {display:flex;flex-direction:column;max-height:calc(100dvh - var(--public-header,76px) - 36px)}
  .tools {padding:16px 14px 12px}
  .index-title,.toggle,form,.clear {align-items:center;gap:10px}
  .index-title,form,.clear {display:flex}
  .index-title {justify-content:space-between}
  h2 {margin:0;color:var(--lf-color-text);font:800 21px/1.1 var(--club-display);text-transform:uppercase}
  .counter {font-size:14px;font-weight:650;font-variant-numeric:tabular-nums;color:var(--policy-accent);white-space:nowrap;margin-inline-start:auto}
  form {margin-top:14px;padding-inline-start:10px;gap:6px;min-height:44px;background:var(--lf-color-bg);border:1px solid var(--policy-line)}
  form:focus-within {border-color:var(--policy-accent)}
  form :global(svg),.toggle :global(svg) {flex-shrink:0;color:var(--policy-accent)}
  input {min-width:0;flex:1;background:transparent;color:inherit;padding:8px 0;border:none;font:inherit;font-size:16px}
  input::-webkit-search-cancel-button {display:none}
  button {color:inherit;background:transparent;border:0;min-height:44px;cursor:pointer}
  .clear {justify-content:center;min-width:44px}
  .status {margin:0;color:var(--policy-muted);font-size:14px}
  .status:not(:empty) {padding:0 14px 10px}
  ol {position:relative;min-height:0;overflow:auto;list-style:none;padding:0;margin:0;font-size:15px}
  li {border-top:1px solid var(--policy-line)}
  a {display:flex;align-items:center;gap:10px;min-height:44px;padding:8px 14px;color:inherit;line-height:1.28;text-decoration:none;overflow-wrap:anywhere}
  a span {color:var(--policy-muted);font-size:13px;font-variant-numeric:tabular-nums}
  a[aria-current] {background:color-mix(in srgb,var(--policy-accent) 9%,transparent);box-shadow:inset 3px 0 var(--policy-accent);font-weight:700}
  a[aria-current],a[aria-current] span,a:hover {color:var(--policy-accent)}
  a:hover {text-decoration:underline}
  :is(a,button,input):focus-visible {outline:2px solid var(--policy-accent);outline-offset:-3px}
  @media(max-width:849px) {
    .policy-outline {top:var(--public-header,64px);z-index:2;border-block-end:1px solid var(--policy-line)}
    .ready .toggle {display:flex;width:100%;min-height:48px;padding:6px 12px;text-align:left;font:700 17px/1.2 var(--club-display)}
    .symbol {font-size:22px;color:var(--policy-accent)}
    .ready .index-title,.ready .panel:not(.expanded) {display:none}
    .ready .panel {max-height:calc(90dvh - var(--public-header,64px) - 56px)}
    .tools {padding:8px 12px 12px}
    form {margin-top:0}
    .policy-outline:not(.ready) {position:static}
    .policy-outline:not(.ready) .panel {max-height:none}
  }
  @media print {.policy-outline {display:none}}
</style>
