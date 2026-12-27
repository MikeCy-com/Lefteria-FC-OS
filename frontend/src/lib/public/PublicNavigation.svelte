<script lang="ts">
  import { tick, onDestroy, onMount } from 'svelte';
  import { page } from '$app/state';
  import { publicNavigation, categoryLinks, navigationActive, navigationLinkCurrent, matchNavigationKey, type PublicMenuLink, type PublicNavigationItem } from './navigation';
  import type { PublicClub, PublicGroup, PublicOrganization, PublicTeam } from './types';
  import Icon from './PublicIcon.svelte';
  import type { PublicIconName } from './icon-types';
  import PublicImage from './PublicImage.svelte';
  import AcademyCover from './AcademyCover.svelte';
  import SiteSearch from './SiteSearch.svelte';
  import { lockPageScroll } from './dialog-scroll';
  let { club, groups = [], teams = [], websiteNavigation = publicNavigation, organization = 'lefteria_fc' }: { club: PublicClub | null; groups?: PublicGroup[]; teams?: PublicTeam[]; websiteNavigation?: readonly PublicNavigationItem[]; organization?: PublicOrganization } = $props();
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
  const activeMatchItem = $derived(matchNavigationKey(page.url, teams) ? websiteNavigation.find(item =>
    item.path ? navigationLinkCurrent(item.path,page.url,groups,teams) :
      item.items?.some(([, , path])=>navigationLinkCurrent(path,page.url,groups,teams))) : undefined);
  const isCurrent=(item:(typeof websiteNavigation)[number])=>activeMatchItem ?
    activeMatchItem.id===item.id : navigationActive(item,page.url,organization);
  const category = $derived(websiteNavigation.find(item => item.id === selectedCategory));
  const items = $derived(category ? categoryLinks(category, groups) : []);
  const sectionIcons: Record<string, PublicIconName> = {
    about:'info', join:'heart', seasons:'calendar', partners:'users', 'sponsors-team':'star',
    'sponsors-academy':'star', overview:'shield', roster:'users', staff:'user', schedule:'calendar',
    results:'event', standings:'trophy', statistics:'target', gallery:'news', venues:'pin',
    trials:'zap', vote:'star', polls:'file', philosophy:'heart', groups:'users', registration:'file'
  };
  function currentChild(item: (typeof websiteNavigation)[number]) {
    if (!item.items || !isCurrent(item)) return;
    const child = categoryLinks(item, groups).find(([, , href]) => navigationLinkCurrent(href, page.url, groups, teams));
    return child && child[1] !== item.label ? child[1] : undefined;
  }
  async function stepThroughSection(event: KeyboardEvent) {
    const target = event.target;
    if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey ||
      !(target instanceof HTMLElement) || !rail?.contains(target)) return;
    const panel = target.closest<HTMLElement>('.club-rail-children');
    const trigger = target.closest<HTMLElement>('.club-rail-links > .public-menu-row');
    if (!panel && !trigger) return;
    if (event.key === 'ArrowLeft' && railCategory) {
      event.preventDefault();
      closeRail();
      return;
    }
    const controls = trigger?.getAttribute('aria-controls');
    const expanded = trigger?.getAttribute('aria-expanded') === 'true';
    if (controls && (event.key === 'ArrowRight' || (expanded && ['ArrowDown','ArrowUp'].includes(event.key)))) {
      event.preventDefault();
      railCategory = controls.slice('rail-links-'.length);
      await tick();
      if (document.activeElement !== trigger || trigger?.getAttribute('aria-expanded') !== 'true') return;
      const links = Array.from(document.getElementById(controls)?.querySelectorAll('a') ?? []);
      const current = event.key === 'ArrowRight' ? links.find(link => link.hasAttribute('aria-current')) : null;
      (current ?? links[event.key === 'ArrowUp' ? links.length - 1 : 0])?.focus();
      return;
    }
    if (!['ArrowUp','ArrowDown','Home','End'].includes(event.key)) return;
    const links = Array.from((panel ?? rail).querySelectorAll<HTMLElement>(panel ? 'a' : '.club-rail-links > .public-menu-row'));
    if (!links.length) return;
    event.preventDefault();
    if (!panel) railCategory = null;
    const index = links.indexOf(trigger ?? target);
    const next = event.key === 'Home' ? 0 : event.key === 'End' ? links.length - 1 :
      event.key === 'ArrowUp' ? (index <= 0 ? links.length - 1 : index - 1) : (index + 1) % links.length;
    links[next].focus();
  }
  // Use the published destination and label even if the club has moved it to another group.
  const shortcuts = $derived.by(() => {
    const destinations = websiteNavigation.flatMap<PublicMenuLink>(item => item.items ?? [[item.id,item.label,item.path]]);
    const actions = organization === 'lefteria_fc_academy'
      ? [['/academy/groups','users'],['/academy/registration','academy']] as const
      : [['/team?tab=schedule','calendar'],['/team/standings','trophy'],['/academy/registration','academy']] as const;
    return actions.flatMap(([target,icon]) => {
      const key = matchNavigationKey(target, teams);
      const link = destinations.find(([, ,href]) => key ? matchNavigationKey(href,teams) === key : href === target);
      return link ? [{label:link[1],href:link[2],icon}] : [];
    });
  });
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
<svelte:window onkeydown={(event) => { closeRailOnEscape(event); stepThroughSection(event); }} onclick={closeRailOutside} onfocusin={closeRailOutside} />
{#snippet itemTitle(item: (typeof websiteNavigation)[number])}
  {@const child = currentChild(item)}
  <span class="menu-destination">{item.label}{#if child}<small>{child}</small>{/if}</span>
{/snippet}
{#snippet sectionLinks(section: string, links: readonly PublicMenuLink[], compact = false)}
  {#each links as [id, label, href], position (href + ':' + id)}
    {@const groupStart = section === 'academy' && groups.length > 0 && position === links.length - groups.length}
    {#if groupStart}<span class="section-break">Τμήματα Ακαδημίας</span>{/if}
    <a {href} class="section-link" class:primary-action={href === '/academy/registration' || href === '/join' || href === '/trials'}
      aria-current={navigationLinkCurrent(href, page.url, groups, teams)}
      onclick={followLink} data-testid={compact ? `public-submenu-${section}-${id}` : `rail-link-${section}-${id}`}>
      <span class="section-symbol"><Icon name={Object.hasOwn(sectionIcons,id) ? sectionIcons[id] : section === 'academy' ? 'academy' : 'file'} size={18} /></span>
      <span>{label}</span><Icon name="arrow" size={15} />
    </a>
  {/each}
{/snippet}
<a href="#public-main" class="public-skip" data-testid="public-skip-content">Μετάβαση στο περιεχόμενο</a>
<div class="club-navigation-frame">
<nav bind:this={rail} class="club-main-navigation" aria-label="Κύρια πλοήγηση" data-testid="public-sidebar">
  <a class="club-rail-brand" href="/" aria-label={`${name} · Αρχική`} onclick={followLink} data-testid="public-rail-logo">
    <PublicImage src={mastheadCrest} alt="" eager />
    <strong>{name}</strong>
    <small lang="en">LIMASSOL · CYPRUS</small>
  </a>
  <div class="club-rail-links">
    {#each websiteNavigation as item (item.id)}
      {#if item.items}
        <button type="button" class="public-menu-row" class:is-current={isCurrent(item)} aria-expanded={railCategory === item.id}
          aria-controls={`rail-links-${item.id}`} onclick={() => railCategory = railCategory === item.id ? null : item.id} data-testid={`public-rail-${item.id}`}>
          <Icon name={item.icon} size={21} />{@render itemTitle(item)}<Icon name="chevron" size={16} />
        </button>
        <div id={`rail-links-${item.id}`} class="club-rail-children" hidden={railCategory !== item.id}>
          <div class="club-menu-heading section-banner" data-section={item.id}>
            {#if item.id === 'academy' && railCategory === item.id}<AcademyCover {groups} compact/>{/if}
            <h2 class="public-menu-title"><span lang="el">ΛΕΥΤΕΡΙΑ FC</span>{item.label}</h2>
            <button type="button" class="public-icon-button" onclick={closeRail} aria-label="Κλείσιμο υπομενού"><Icon name="close" size={18} /></button>
          </div>
          <div class="club-menu-body">
            <div class="public-submenu public-submenu-only">
              {@render sectionLinks(item.id, categoryLinks(item, groups))}
            </div>
          </div>
        </div>
      {:else}
        <a href={item.path} aria-current={navigationLinkCurrent(item.path, page.url, groups, teams)}
          class="public-menu-row" class:is-current={isCurrent(item)} data-testid={`public-rail-${item.id}`}>
          <Icon name={item.icon} size={21} />{@render itemTitle(item)}
        </a>
      {/if}
    {/each}
  </div>
  {#if shortcuts.length}
    <div class="club-rail-fast">
      <span>ΓΡΗΓΟΡΗ ΠΡΟΣΒΑΣΗ</span>
      {#each shortcuts as {label,href,icon} (href)}
        <a {href} aria-current={navigationLinkCurrent(href,page.url,groups,teams)} onclick={followLink}><Icon name={icon} size={18} />{label}</a>
      {/each}
    </div>
  {/if}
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
      <a href="/shop?tab=merchandise" class="public-icon-button public-cart" aria-label="Ρουχισμός και προϊόντα" title="Ρουχισμός και προϊόντα" data-testid="public-cart-link"><Icon name="bag" size={19} /></a>
      {#if organization==='lefteria_fc'}<a href="/shop" class="public-button club-ticket-link" data-testid="stadium-ticket-shortcut">Εισιτήρια <Icon name="arrow" size={15} /></a>
      {:else}<a href="/academy/registration" class="public-button club-register-link" data-testid="stadium-register-shortcut">Εγγραφές <Icon name="external" size={15} /></a>{/if}
    </div>
  </div>
</header>
</div>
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
      {#if !category && shortcuts.length}
        <nav class="drawer-destinations" aria-label="Γρήγορη πρόσβαση">
          {#each shortcuts as {href, icon, label} (href)}
            <a {href} aria-current={navigationLinkCurrent(href, page.url, groups, teams)} onclick={followLink}>
              <Icon name={icon} size={19} /><span>{label}</span>
            </a>
          {/each}
        </nav>
      {/if}
      <nav class="club-menu-level" class:is-category={!!category} aria-label={category?.label || 'Όλες οι σελίδες'} data-testid="public-menu-navigation">
        {#if category}
          <button class="public-menu-back" type="button" onclick={() => void backToCategories()}>
            <Icon name="back" size={16} />Όλες οι ενότητες
          </button>
          <h3 class="club-menu-category">{category.label}</h3>
          <div class="public-submenu public-submenu-only" data-testid={`public-submenu-${category.id}`}>
            {@render sectionLinks(category.id, items, true)}
          </div>
        {:else}
          {#each websiteNavigation as item (item.id)}
            <div class="public-menu-group">
              {#if item.items}
                <button type="button" onclick={() => void open(item.id)} class="public-menu-row"
                  class:is-current={isCurrent(item)}
                  id={`public-menu-category-${item.id}`} data-testid={`public-menu-${item.id}`}>
                  <Icon name={item.icon} size={21} />{@render itemTitle(item)}<Icon name="chevron" size={18} />
                </button>
              {:else}
                <a href={item.path} aria-current={navigationLinkCurrent(item.path, page.url, groups, teams)}
                  onclick={followLink} class="public-menu-row" class:is-current={isCurrent(item)}
                  data-testid={`public-menu-${item.id}`}><Icon name={item.icon} size={21} />{@render itemTitle(item)}</a>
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
        <a href="/shop?tab=merchandise" onclick={followLink} data-testid="public-menu-cart">Ρουχισμός και προϊόντα</a>
      </div>
    {/if}
  </div>
</dialog>


<style>
  .public-menu-row .menu-destination { min-width:0; text-align:start; overflow-wrap:anywhere; white-space:normal; }
  .menu-destination small { display:block; font:500 .8125rem/1.3 var(--club-font-body); margin-block-start:4px; text-transform:none; }
  .drawer-destinations { display:grid; grid-auto-flow:column; grid-auto-columns:minmax(0,1fr); gap:8px; margin-block-end:16px; }
  .drawer-destinations a {
    display:flex; flex-direction:column; justify-content:center; align-items:center; gap:4px; min-height:56px;
    background:var(--lf-color-surface); border-block-end:2px solid var(--lf-color-border); padding:8px 4px;
    font:600 1rem/1.15 var(--club-display); text-align:center; overflow-wrap:anywhere;
  }
  .drawer-destinations a :global(svg) { color:var(--lf-color-accent); }
  .drawer-destinations a:is(:hover,:focus-visible,[aria-current]) { color:var(--lf-color-accent); border-color:currentColor; }
  .public-menu-dialog :is(a,button):focus-visible { outline:2px solid currentColor; outline-offset:-3px; }
  .club-menu-category { margin: 0 0 8px; font: 700 19px/1.2 var(--club-font-display); }
  .club-rail-children .section-banner {
    margin: 0;
    min-height: clamp(76px,11vh,104px);
    padding: 12px 16px;
    align-items: end;
    background: linear-gradient(90deg, var(--lf-color-bg), transparent 130%),
      linear-gradient(0deg, var(--lf-color-bg), transparent 100%),
      var(--cover, repeating-linear-gradient(-55deg,var(--lf-color-border) 0 24px,transparent 24px 44px)) center / cover;
    border-bottom: 3px solid var(--lf-color-accent);
  }
  .section-banner[data-section="academy"] {
    position:relative; isolation:isolate;
    --cover-shade:linear-gradient(90deg,var(--lf-color-bg),transparent 125%),linear-gradient(0deg,var(--lf-color-bg),transparent);
  }
  .section-banner[data-section="club"] { --cover:url('/club/sideline-background.webp'); }
  .section-banner button { align-self:start; background:var(--lf-color-bg); border:1px solid var(--lf-color-border); }
  .section-banner h2.public-menu-title { display:block; font-style:italic; }
  .section-banner h2 span,.section-break {
    display:block; font:700 12px/1.4 var(--club-display); color:var(--lf-color-accent);
    letter-spacing:.14em; text-transform:uppercase; margin-bottom:5px;
  }
  .section-break { margin:24px 10px 6px; }
  .club-rail-children .club-menu-body { padding-inline:16px; }
  .public-submenu a.section-link {
    display:grid; grid-template-columns:24px minmax(0,1fr) 16px; gap:10px; align-items:center;
    min-height:48px; padding-block:10px; border-radius:0; font-size:16px; line-height:1.35;
  }
  .section-symbol { display:grid; place-items:center; color:var(--lf-color-accent); }
  .public-submenu .section-link.primary-action {
    background:var(--lf-color-accent); color:var(--lf-color-on-accent); border-color:transparent;
    margin-block:8px;
  }
  .primary-action .section-symbol { color:inherit; }
  .public-submenu .section-link.primary-action:is(:hover,:focus-visible) {
    background:var(--lf-color-text); color:var(--lf-color-bg);
  }
  @media(max-width:767px) {
    .public-menu-dialog .club-menu-body .public-menu-account {
      display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px;
      margin-top:12px;padding:12px 0;
    }
    .public-menu-dialog .stadium-menu-account-label {grid-column:1/-1;margin:0}
    .public-menu-dialog .public-menu-account a {
      display:flex;align-items:center;justify-content:center;min-height:44px;
      margin:0;padding:8px;text-align:center;line-height:1.2;overflow-wrap:anywhere;
    }
    .public-menu-dialog .public-menu-row {min-height:44px;padding-block:8px}
    .public-menu-dialog .public-submenu a.section-link {min-height:44px;padding-block:8px}
  }
</style>
