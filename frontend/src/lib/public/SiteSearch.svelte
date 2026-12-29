<script lang="ts">
  import { onDestroy, onMount, tick } from 'svelte';
  import { createApiClient } from '../api/client';
  import { publicNavigation, publicSearch, type PublicNavigationItem } from './navigation';
  import type { PublicArticle, PublicGroup, PublicOrganization } from './types';
  import Icon from './PublicIcon.svelte';
  import { articleLink, greekDate } from './content';
  import type { PublicIconName } from './icon-types';
  import { lockPageScroll } from './dialog-scroll';
  let { groups = [], organization = 'lefteria_fc', navigation = publicNavigation }: { groups?: PublicGroup[]; organization?: PublicOrganization; navigation?: readonly PublicNavigationItem[] } = $props();
  let dialog: HTMLDialogElement; let input: HTMLInputElement;
  let query = $state(''); let news = $state<PublicArticle[]>([]); let loading = $state(false); let failed = $state(false);
  // Server-rendered controls must not accept clicks before hydration.
  let ready = $state(false);
  onMount(() => { ready = true; });
  let revision = 0;
  let request: AbortController | null = null;
  let unlockScroll: (() => void) | null = null;
  const results = $derived(publicSearch(query, groups, news, { organization, navigation }));
  const stories = $derived(new Map(news.filter(row => row.organization_id === organization)
    .map(row => [articleLink(row, organization), row] as const)));
  function destination(path: string): { icon: PublicIconName; detail: string } {
    const article = stories.get(path);
    if (article) return {icon:'news', detail:[article.category || 'Νέα', article.created_at && greekDate(article.created_at)].filter(Boolean).join(' · ')};
    const route = path.split('?')[0];
    const section = navigation.find(item => item.items?.some(([, , href]) => href === path));
    if (section) return { icon:section.icon, detail:section.label };
    if (route.startsWith('/academy/')) return {icon:'academy', detail:'Τμήμα Ακαδημίας'};
    const root = navigation.find(item => item.path?.split('?')[0] === route);
    return { icon:root?.icon ?? 'file', detail:'' };
  }
  function navigateResults(event: KeyboardEvent) {
    if (event.isComposing || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    const links = Array.from(dialog.querySelectorAll<HTMLAnchorElement>('#public-search-results a'));
    const position = links.findIndex(link => link === event.target);
    if (!links.length || (event.target !== input && position === -1)) return;
    if (event.key === 'Enter' && event.target === input && query.trim()) {
      event.preventDefault();
      links[0].click();
    } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      const next = position + (event.key === 'ArrowDown' ? 1 : -1);
      if (next === -2) links[links.length - 1].focus();
      else (links[next] ?? input).focus();
    }
  }
  function shortcut(event: KeyboardEvent) {
    if (event.defaultPrevented || event.repeat || event.shiftKey || event.altKey || !(event.ctrlKey || event.metaKey)
      || event.code !== 'KeyK' || document.querySelector('dialog[open]')) return;
    if (event.target instanceof HTMLElement &&
      (event.target.isContentEditable || event.target.closest('input,textarea,select'))) return;
    event.preventDefault();
    void open();
  }
  async function open() {
    if (!dialog.open) { query = ''; news = []; dialog.showModal(); unlockScroll = lockPageScroll(document); }
    await tick(); input.focus();
    request?.abort();
    const controller = new AbortController(); request = controller;
    const current = ++revision; const sourceOrganization = organization;
    loading = true; failed = false;
    try {
      const response = await createApiClient({ baseUrl: window.location.origin }).GET('/api/public/news',
        { credentials: 'omit', params: { query: { limit: 100, summaries:true, organization_id: sourceOrganization } },
          signal: AbortSignal.any([controller.signal, AbortSignal.timeout(10000)]) });
      if (current !== revision || sourceOrganization !== organization) return;
      if (!response.response.ok || !response.data) throw new Error('Search unavailable.');
      news = response.data.items.filter(article => article.organization_id === sourceOrganization);
    } catch { if (current === revision) { news = []; failed = true; } }
    finally { if (current === revision) { loading = false; request = null; } }
  }
  function releaseScroll() { unlockScroll?.(); unlockScroll = null; }
  function close() { ++revision; request?.abort(); request = null; loading = false; dialog?.close(); releaseScroll(); }
  function backdrop(event: MouseEvent) {
    if (event.target !== dialog) return;
    const box = dialog.getBoundingClientRect();
    if (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom) close();
  }
  onDestroy(() => { ++revision; request?.abort(); releaseScroll(); });
</script>
<svelte:window onkeydown={(event) => dialog?.open ? navigateResults(event) : shortcut(event)} />
<button class="public-search-trigger" type="button" disabled={!ready} onclick={() => void open()} aria-label="Αναζήτηση" aria-keyshortcuts="Control+k Meta+k" aria-haspopup="dialog" data-testid="public-search-open"><Icon name="search" size={19} /><span>Αναζήτηση</span><kbd>Ctrl K</kbd></button>
<dialog bind:this={dialog} class="public-dialog public-search-dialog" aria-labelledby="public-search-title" aria-describedby="public-search-description" data-testid="public-search-dialog" onclose={() => { ++revision; request?.abort(); request = null; loading = false; releaseScroll(); }} onclick={backdrop}>
  <div class="search-heading">
    <h2 id="public-search-title">Αναζήτηση</h2>
    <p id="public-search-description" data-testid="public-search-context">{organization === 'lefteria_fc_academy' ? 'Ακαδημία' : 'Πρώτη ομάδα'}</p>
  </div>
  <div class="search-field">
  <Icon name="search" size={20} />
  <label class="sr-only" for="public-search">Αναζήτηση</label><input bind:this={input} id="public-search" bind:value={query} placeholder="Τι αναζητάς;" enterkeyhint="go"
    aria-controls="public-search-results" aria-describedby="public-search-description" autocomplete="off"
    data-testid="public-search-input" />
  {#if query}<button type="button" aria-label="Καθαρισμός" onclick={() => { query = ''; input.focus(); }}><Icon name="close" size={16} /></button>{/if}
  </div>
  {#if failed}
    <div class="search-retry" data-testid="public-search-error">
      <p role="alert">Τα νέα δεν είναι διαθέσιμα στην αναζήτηση.</p>
      <button type="button" onclick={() => void open()}>Δοκιμή ξανά</button>
    </div>
  {/if}
  <p class="public-search-count" role="status" aria-live="polite" data-testid="public-search-count">
    {results.length} {results.length === 1 ? 'αποτέλεσμα' : 'αποτελέσματα'}{#if loading}<span data-testid="public-search-loading"> · Φόρτωση νέων…</span>{/if}
  </p>
  <nav id="public-search-results" class="public-search-results" aria-label="Αποτελέσματα αναζήτησης" data-testid="public-search-results">
    {#each results as item, index (item.path)}
      {@const entry = destination(item.path)}
      <a href={item.path} onclick={close} data-testid={`public-search-result-${item.id}`}>
        <span class="result-symbol" aria-hidden="true"><Icon name={entry.icon} size={19}/></span>
        <span class="result-title">
          {#if entry.detail && entry.detail !== item.label}<small>{entry.detail}</small>{/if}
          {item.label}
        </span>
        {#if index === 0 && query.trim()}<kbd aria-hidden="true">Enter ↵</kbd>{/if}
        <Icon name="arrow" size={17} />
      </a>
    {/each}
  </nav>
  {#if !loading && !results.length}<p data-testid="public-search-empty">Δεν βρέθηκαν αποτελέσματα.</p>{/if}
  <button type="button" class="public-dialog-close" aria-label="Κλείσιμο αναζήτησης" onclick={close} data-testid="public-search-close"><Icon name="close" size={16} /></button>
</dialog>

<style>
  .search-heading {display:flex;flex-wrap:wrap;align-items:baseline;gap:4px 10px;padding-inline-end:44px}
  .search-field { position:relative; display:flex; align-items:center; color:var(--lf-color-accent); }
  .search-field > :global(svg) { position:absolute; left:12px; pointer-events:none; }
  .search-field #public-search { padding-inline:40px 44px; }
  .search-field button { position:absolute; right:0; display:grid; place-items:center; width:44px; height:44px; color:inherit; }
  .search-retry {display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:8px}
  .search-retry p {margin:0;flex:1 1 12rem}
  .search-retry button {min-height:44px;padding-inline:12px;border:1px solid var(--lf-color-border);color:var(--lf-color-accent);font-weight:700}
  .search-retry button:focus-visible {outline:2px solid currentColor;outline-offset:2px}
  .public-search-results .result-title { display:grid;gap:4px;min-width:0;margin-inline-end:auto;line-height:1.3; }
  .result-title small { font:500 .8125rem/1.2 var(--club-font-body);color:var(--lf-color-muted); }
  .result-symbol { flex:none;display:grid;place-items:center;width:32px;height:32px;color:var(--lf-color-accent); }
  .public-search-dialog .public-search-results a {
    min-height:52px;padding:12px 8px;gap:8px;
    border:0;border-bottom:1px solid var(--lf-color-border);border-inline-start:3px solid transparent;
    border-radius:0;font-size:1rem;
  }
  .public-search-dialog .public-search-results a:is(:hover,:focus-visible) {border-inline-start-color:var(--lf-color-accent);}
  @media(max-width:380px) { .result-symbol {width:20px} .public-search-results kbd {display:none} }
  .public-search-results kbd { border:1px solid currentColor; padding:3px 6px; font-size:12px; white-space:nowrap; }
  .public-search-dialog:has(input:focus) .public-search-results a:has(kbd) { color:var(--lf-color-accent); border-inline-start-color:currentColor; }
  @media (pointer:coarse) { .public-search-results kbd { display:none; } }
</style>
