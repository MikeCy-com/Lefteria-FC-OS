<script lang="ts">
  import { tick, onDestroy, onMount } from 'svelte';
  import { page } from '$app/state';
  import { publicNavigation, categoryLinks, navigationActive, navigationLinkCurrent, matchNavigationKey } from './navigation';
  import { withWebsitePages, type WebsiteNavigationData } from './website-pages';
  import {publishedNavigationDesign,withNavigationDesign} from './navigation-design';
  import type { PublicClub, PublicGroup, PublicOrganization, PublicTeam } from './types';
  import Icon from './PublicIcon.svelte';
  import PublicImage from './PublicImage.svelte';
  import SiteSearch from './SiteSearch.svelte';
  import { lockPageScroll } from './dialog-scroll';
  let { club, groups = [], teams = [], organization = 'lefteria_fc' }: { club: PublicClub | null; groups?: PublicGroup[]; teams?: PublicTeam[]; organization?: PublicOrganization } = $props();
  let menu: HTMLDialogElement;
  let title: HTMLHeadingElement;
  let menuBody: HTMLDivElement;
  let railCategory = $state<string | null>(null);
  let rail: HTMLElement;
  let menuOpen = $state(false); let selectedCategory = $state<string | null>(null);
  let drawerReady = $state(false);
  onMount(() => {
    drawerReady = true;
    const desktop = window.matchMedia('(min-width: 1024px)');
    function resetNavigation() {
      railCategory = null;
      if (desktop.matches) close(false);
    }
    desktop.addEventListener('change', resetNavigation);
    return () => desktop.removeEventListener('change', resetNavigation);
  });
  let unlockScroll: (() => void) | null = null;
  const publishedPages = $derived(((page.data as {websitePages?: WebsiteNavigationData} | undefined)?.websitePages ??
    {lefteria_fc:[],lefteria_fc_academy:[]})[organization] ?? []);
  const websiteNavigation = $derived(withNavigationDesign(
    withWebsitePages(publicNavigation, publishedPages, organization),
    publishedNavigationDesign(publishedPages,organization), teams));
  const activeMatchItem = $derived(matchNavigationKey(page.url, teams) ? websiteNavigation.find(item =>
    item.path ? navigationLinkCurrent(item.path,page.url,groups,teams) :
      item.items?.some(([, , path])=>navigationLinkCurrent(path,page.url,groups,teams))) : undefined);
  const isCurrent=(item:(typeof websiteNavigation)[number])=>activeMatchItem ?
    activeMatchItem.id===item.id : navigationActive(item,page.url,organization);
  const category = $derived(websiteNavigation.find(item => item.id === selectedCategory));
  const items = $derived(category ? categoryLinks(category, groups) : []);
  const name = 'ΛΕΥΤΕΡΙΑ FC';
  const mastheadCrest = $derived((page.data as {mastheadCrest?:string|null})?.mastheadCrest ??
    (club?.organization_id === 'lefteria_fc' ? club.logo_url : null));
  let route = '';
  $effect(() => { const next = page.url.pathname + page.url.search; if (next !== route) { route = next; close(false); selectedCategory = null; railCategory = null; } });
  async function open(id: string | null = null) {
    if (!drawerReady || !menu?.isConnected) return;
    selectedCategory = id; menuOpen = true;
    if (!menu.open) {
      const active = document.activeElement;
      returnFocus = active instanceof HTMLElement ? active : null;
      menu.showModal(); unlockScroll = lockPageScroll(document);
    }
    await tick(); title.focus();
    menuBody.scrollTop = 0;
  }
  async function backToCategories() {
    const previousCategory = selectedCategory;
    await open();
    document.getElementById(`public-menu-category-${previousCategory}`)?.focus();
  }
  function followLink(event: MouseEvent) {
    if (event.button === 0 && !event.metaKey && !event.ctrlKey && !event.shiftKey && !event.altKey) {
      railCategory = null;
      close(false);
    }
  }
  // A native dialog restores focus in most browsers, but explicit restoration
  // prevents the drawer losing its keyboard trigger on narrow/desktop layouts.
  let returnFocus: HTMLElement | null = null;
  function restoreFocus() {
    const focus = returnFocus;
    returnFocus = null;
    if (focus?.isConnected) focus.focus({ preventScroll: true });
  }
  function releaseScroll() { unlockScroll?.(); unlockScroll = null; }
  function close(restore = true) {
    if (menu?.open) menu.close();
    menuOpen = false;
    releaseScroll();
    if (restore) restoreFocus();
    else returnFocus = null;
  }
  function closeRail() {
    const trigger = rail.querySelector<HTMLButtonElement>('button[aria-expanded="true"]');
    railCategory = null;
    trigger?.focus();
  }
  function closeRailOnEscape(event: KeyboardEvent) {
    if (event.key !== 'Escape' || !railCategory || !rail?.contains(document.activeElement)) return;
    closeRail();
    event.preventDefault();
  }
  function closeRailOutside(event: Event) {
    if (railCategory && event.target instanceof Node && !rail?.contains(event.target)) railCategory = null;
  }
  onDestroy(releaseScroll);
  function backdrop(event: MouseEvent) {
    if (event.target !== menu) return;
    const box = menu.getBoundingClientRect();
    if (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom) close();
  }
</script>
<svelte:window onkeydown={closeRailOnEscape} onclick={closeRailOutside} onfocusin={closeRailOutside} />
<a href="#public-main" class="public-skip" data-testid="public-skip-content">Μετάβαση στο περιεχόμενο</a>
<nav bind:this={rail} class="club-main-navigation" aria-label="Κύρια πλοήγηση" data-testid="public-sidebar">
  <div class="club-rail-links">
    {#each websiteNavigation as item (item.id)}
      {#if item.items}
        <button type="button" class="public-menu-row" class:is-current={isCurrent(item)} aria-expanded={railCategory === item.id}
          aria-controls={`rail-links-${item.id}`} onclick={() => railCategory = railCategory === item.id ? null : item.id} data-testid={`public-rail-${item.id}`}>
          <Icon name={item.icon} size={21} /><span>{item.label}</span><Icon name="chevron" size={16} />
        </button>
        <div id={`rail-links-${item.id}`} class="club-rail-children" hidden={railCategory !== item.id}>
          <div class="club-menu-heading">
            <h2 class="public-menu-title">{item.label}</h2>
            <button type="button" class="public-icon-button" onclick={closeRail} aria-label="Κλείσιμο υπομενού"><Icon name="close" size={18} /></button>
          </div>
          <div class="club-menu-body">
            <div class="public-submenu public-submenu-only">
              {#each categoryLinks(item, groups) as [id, label, href] (id)}
                <a {href} onclick={followLink} aria-current={navigationLinkCurrent(href, page.url, groups, teams)}>{label}<Icon name="arrow" size={14} /></a>
              {/each}
            </div>
          </div>
        </div>
      {:else}
        <a href={item.path} aria-current={navigationLinkCurrent(item.path, page.url, groups, teams)}
          class="public-menu-row" class:is-current={isCurrent(item)} data-testid={`public-rail-${item.id}`}>
          <Icon name={item.icon} size={21} /><span>{item.label}</span>
        </a>
      {/if}
    {/each}
  </div>
</nav>
<header class="public-header" data-testid="main-navigation">
  <div class="club-masthead">
    <button type="button" class="public-icon-button club-menu-trigger" aria-label="Άνοιγμα μενού" aria-haspopup="dialog"
      aria-controls="public-menu-drawer" aria-expanded={menuOpen}
      onclick={() => void open()} data-testid="public-menu-open"><Icon name="menu" size={22} /></button>
    <a href="/" class="public-header-brand" data-testid="public-header-logo">
      <PublicImage src={mastheadCrest} alt="" eager />
      <span class="club-wordmark-detail"><strong>{name}</strong><small>LIMASSOL · CYPRUS</small></span>
    </a>
    <div class="public-header-tools">
      <SiteSearch {groups} {organization} navigation={websiteNavigation} />
      <a href="/app?tab=notifications" class="public-icon-button" aria-label="Ειδοποιήσεις" title="Ειδοποιήσεις" data-testid="public-notifications-link"><Icon name="bell" size={19} /></a>
      <a href="/app" class="public-icon-button" aria-label="Άνοιγμα επίσημης εφαρμογής" title="Άνοιγμα επίσημης εφαρμογής" data-testid="public-account-link"><Icon name="user" size={20} /></a>
      <a href="/cart" class="public-icon-button public-cart" aria-label="Καλάθι" title="Καλάθι" data-testid="public-cart-link"><Icon name="bag" size={19} /></a>
      {#if organization==='lefteria_fc'}<a href="/shop" class="public-button club-ticket-link" data-testid="stadium-ticket-shortcut">Εισιτήρια <Icon name="arrow" size={15} /></a>
      {:else}<a href="/academy/registration" class="public-button club-register-link" data-testid="stadium-register-shortcut">Εγγραφές <Icon name="external" size={15} /></a>{/if}
    </div>
  </div>
</header>
<dialog bind:this={menu} id="public-menu-drawer" class="public-dialog public-menu-dialog" aria-labelledby="public-menu-heading" aria-describedby="public-menu-description" onclose={() => { menuOpen = false; releaseScroll(); restoreFocus(); }} onclick={backdrop} data-testid="public-menu-drawer">
  <div class="club-menu-heading">
    <h2 bind:this={title} tabindex="-1" class="public-menu-title" id="public-menu-heading" data-testid="public-menu-heading">
      <PublicImage src={mastheadCrest} alt="" />{name}
    </h2>
    <button type="button" class="public-dialog-close" onclick={() => close()} aria-label="Κλείσιμο μενού" data-testid="public-menu-close">
      <Icon name="close" size={18} />
    </button>
  </div>
  <p class="sr-only" id="public-menu-description">{category ? `Σύνδεσμοι ενότητας ${category.label}` : 'Πλοήγηση σε όλες τις σελίδες του συλλόγου'}</p>
  <div class="club-menu-body" bind:this={menuBody}>
    {#key category?.id}
      <nav class="club-menu-level" class:is-category={!!category} aria-label={category?.label || 'Όλες οι σελίδες'} data-testid="public-menu-navigation">
        {#if category}
          <button class="public-menu-back" type="button" onclick={() => void backToCategories()}>
            <Icon name="back" size={16} />Όλες οι ενότητες
          </button>
          <h3 class="club-menu-category">{category.label}</h3>
          <div class="public-submenu public-submenu-only" data-testid={`public-submenu-${category.id}`}>
            {#each items as [id, label, path] (id)}
              <a href={path} aria-current={navigationLinkCurrent(path, page.url, groups, teams)}
                onclick={followLink} data-testid={`public-submenu-${category.id}-${id}`}>{label}<Icon name="arrow" size={14} /></a>
            {/each}
          </div>
        {:else}
          {#each websiteNavigation as item (item.id)}
            <div class="public-menu-group">
              {#if item.items}
                <button type="button" onclick={() => void open(item.id)} class="public-menu-row"
                  class:is-current={navigationActive(item, page.url, organization)}
                  id={`public-menu-category-${item.id}`} data-testid={`public-menu-${item.id}`}>
                  <Icon name={item.icon} size={21} /><span>{item.label}</span><Icon name="chevron" size={18} />
                </button>
              {:else}
                <a href={item.path} aria-current={navigationLinkCurrent(item.path, page.url, groups, teams)}
                  onclick={followLink} class="public-menu-row" class:is-current={navigationActive(item, page.url, organization)}
                  data-testid={`public-menu-${item.id}`}><Icon name={item.icon} size={21} /><span>{item.label}</span></a>
              {/if}
            </div>
          {/each}
        {/if}
      </nav>
    {/key}
    {#if !category}
      <div class="public-menu-account">
        <p class="stadium-menu-account-label">Η ΚΟΙΝΟΤΗΤΑ ΜΑΣ</p>
        <a href="/app" onclick={followLink} data-testid="public-menu-account">Άνοιγμα εφαρμογής</a>
        <a href="/app?tab=notifications" onclick={followLink} data-testid="public-menu-notifications">Ειδοποιήσεις</a>
        <a href="/academy/registration" onclick={followLink} data-testid="public-menu-register">Εγγραφή αθλητή <Icon name="arrow" size={16} /></a>
        <a href="/cart" onclick={followLink} data-testid="public-menu-cart">Καλάθι</a>
      </div>
    {/if}
  </div>
</dialog>


<style>
  .club-menu-category { margin: 0 0 8px; font: 700 19px/1.2 var(--club-font-display); }
</style>
