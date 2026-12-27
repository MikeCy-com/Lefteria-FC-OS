<script lang="ts">
  import { getContext, tick } from 'svelte';
  import { FOOTVERS_CONTEXT, type FootVersClient } from '../footvers/client';
  import FootVersShell from '../footvers/FootVersShell.svelte';
  const client = getContext<FootVersClient|null>(FOOTVERS_CONTEXT);
  import type { Snippet } from 'svelte';
  import { ROLE_NAMES, TAB_NAMES, tabNameFor, primaryTabs, contextualBottomTabFor, desktopSecondaryTabs, canComposePost } from '../navigation.ts';
  import { GUEST_PRIMARY_TABS, GUEST_PUBLIC_LINKS } from '../guest-navigation.ts';
  import { filterSectionGroups, guestSectionGroups, mobileSectionGroups, normalizeSectionQuery, sectionLabelFor } from '../section-directory.ts';
  import type { MobileRole, MobileTab } from '../navigation.ts';
  import type { UiAction } from './component-types.ts';
  import MobileIcon from './MobileIcon.svelte';
  import { mobileTabIcon } from './mobile-tab-icon.ts';
  import './mobile-theme.css';

  interface Props {
    role: MobileRole;
    guest?: boolean;
    activeTab: MobileTab;
    primaryDetail?: boolean;
    availableRoles: readonly MobileRole[];
    userName: string;
    avatarUrl?: string | null;
    clubName?: string;
    locationTitle?: string;
    clubLogoUrl?: string | null;
    hasClubContact?: boolean;
    notificationCount?: number;
    busy?: boolean;
    children?: Snippet;
    workspace?: Snippet<[Snippet]>;
    onTabChange: (tab: MobileTab) => UiAction;
    onRoleChange: (role: MobileRole) => UiAction;
    onNotifications: () => UiAction;
    onProfile: () => UiAction;
    playerFootVers?: string;
    onCreatePost?: () => UiAction;
    onBack?: () => UiAction;
  }

  let { role, guest = false, activeTab, primaryDetail = false, availableRoles, userName, avatarUrl = null, clubName = 'ΛΕΥΤΕΡΙΑ FC', locationTitle, clubLogoUrl = null, notificationCount = 0,
    playerFootVers, busy = false, hasClubContact = false, children, workspace, onTabChange, onRoleChange, onNotifications, onProfile, onCreatePost, onBack }: Props = $props();
  const id = $props.id();
  let roleDialog = $state<HTMLDialogElement>();
  let menuDialog = $state<HTMLDialogElement>();
  let rail = $state<HTMLElement>();
  let menuQuery = $state('');
  let menuOpen = $state(false);
  let roleMenuOpen = $state(false);
  let avatarFailed = $state(false);
  let failedCrest = $state<string | null>(null);
  const crestUrl = $derived(clubLogoUrl && failedCrest !== clubLogoUrl ? clubLogoUrl : '/mobile/club-logo.png');
  let mainContent = $state<HTMLElement>();
  let keyboardDestination = $state<MobileTab | null>(null);
  let paintedTab: MobileTab | undefined;
  const roles = $derived(guest ? [] : [...new Set(availableRoles)]);
  const canSwitchRoles = $derived(roles.some(option => option !== role));
  const workspaceTitle = $derived(locationTitle ?? (activeTab === 'home' && role !== 'fan' ? clubName : tabNameFor(activeTab, role)));
  const tabs = $derived(guest ? GUEST_PRIMARY_TABS : primaryTabs(role));
  const desktopTabs = $derived(guest ? GUEST_PUBLIC_LINKS.map(link=>link.tab).filter(tab=>!GUEST_PRIMARY_TABS.includes(tab)) : desktopSecondaryTabs(role));
  const desktopGroups = $derived(guest ? guestSectionGroups() : mobileSectionGroups(role, 'desktop'));
  const hasComposer = $derived(!guest && canComposePost(role) && !!onCreatePost);
  const playerCommunityAction = $derived(hasComposer && role === 'player' && (activeTab === 'home' || activeTab === 'social' || activeTab === 'more'));
  const selectedPrimaryTab = $derived.by(() => {
    if (role==='fan' && activeTab==='contact' && primaryDetail) return 'shop';
    if (!guest) return contextualBottomTabFor(activeTab, role);
    if (contextualBottomTabFor(activeTab, 'fan') === 'matches') return 'matches';
    return GUEST_PRIMARY_TABS.includes(activeTab) ? activeTab : desktopTabs.includes(activeTab) ? 'more' : null;
  });
  const initial = $derived(userName.trim().slice(0, 1).toLocaleUpperCase('el-GR') || '?');
  const menuFilter = $derived(normalizeSectionQuery(menuQuery));
  const matches = $derived.by(() => {
    const allowed = [...tabs, ...desktopTabs];
    if (!menuFilter) return allowed;
    const terms = menuFilter.split(/\s+/);
    const groups = filterSectionGroups(desktopGroups, menuFilter, guest ? undefined : role);
    const results = new Set(groups.flatMap(group => group.tabs));
    return allowed.filter(tab => {
      const label = normalizeSectionQuery(menuLabel(tab) + (tab === 'more' && !guest ? ' Αναζήτηση ενοτήτων' : ''));
      return results.has(tab) || terms.every(term => label.includes(term));
    });
  });
  const visibleGroups = $derived(desktopGroups.map(group => ({
    ...group, tabs: group.tabs.filter(tab => matches.includes(tab))
  })).filter(group => group.tabs.length));

  function menuLabel(tab: MobileTab) {
    if (guest && tab === 'more') return 'Σύλλογος';
    // The coach shortcut opens the roster, while a direct squad URL opens feedback.
    return role === 'coach' && tab === 'squad' ? TAB_NAMES.squad : tabNameFor(tab, role);
  }

  async function openMenu(event: MouseEvent) {
    if (!menuDialog || menuDialog.open || busy) return;
    if (event.currentTarget instanceof HTMLElement) event.currentTarget.focus({preventScroll:true});
    menuOpen = true;
    menuDialog.showModal();
    await tick();
    if (!menuDialog?.open) return;
    menuDialog.scrollTop = 0;
    if (event.detail === 0) {
      const selected = menuDialog.querySelector<HTMLButtonElement>('[aria-current="page"]') ??
        menuDialog.querySelector<HTMLButtonElement>('[aria-current="location"]');
      selected?.focus();
      selected?.scrollIntoView({block:'nearest'});
    }
  }

  function clearSearch(event: MouseEvent) {
    menuQuery = '';
    if (event.currentTarget instanceof HTMLElement) {
      event.currentTarget.parentElement?.querySelector('input')?.focus();
    }
  }

  function moveInMenu(event: KeyboardEvent) {
    if (event.isComposing || event.altKey || event.metaKey || event.ctrlKey || event.shiftKey || event.defaultPrevented) return;
    const target = event.target;
    if (!(target instanceof HTMLElement)) return;
    const container = target.closest('.app-drawer, .bottom-nav');
    if (!container || (container === rail && !window.matchMedia('(min-width:1024px)').matches)) return;
    const input = target instanceof HTMLInputElement;
    if (input && !['ArrowUp','ArrowDown'].includes(event.key)) return;
    if (!input && (!target.matches('[data-menu-item]') || !['ArrowUp','ArrowDown','Home','End','Escape'].includes(event.key))) return;
    if (event.key === 'Escape') {
      if (menuFilter || container === rail) {
        event.preventDefault();
        event.stopPropagation();
        menuQuery = '';
        container.querySelector<HTMLInputElement>('.menu-filter input')?.focus();
      }
      return;
    }
    const items = Array.from(container.querySelectorAll<HTMLButtonElement>('[data-menu-item]:enabled'));
    if (!items.length) return;
    event.preventDefault();
    const index = items.findIndex(item => item === target);
    if (event.key === 'ArrowUp' && index === 0) {
      container.querySelector<HTMLInputElement>('.menu-filter input')?.focus();
      return;
    }
    const next = event.key === 'Home' ? 0 : event.key === 'End' ? items.length - 1 :
      event.key === 'ArrowUp' ? (index < 0 ? items.length - 1 : index - 1) : (index + 1) % items.length;
    items[next].focus();
  }

  function filterKey(event: KeyboardEvent) {
    if (event.isComposing) return;
    moveInMenu(event);
    if (event.key === 'Escape' && menuQuery) {
      event.preventDefault();
      event.stopPropagation();
      menuQuery = '';
    } else if (event.key === 'Enter' && menuFilter && matches.length === 1 && !busy) {
      event.preventDefault();
      void selectTab(matches[0], true);
    }
  }

  $effect(() => {
    // A role or route change invalidates any search of the previous menu.
    const current = activeTab;
    const choices = desktopTabs;
    menuQuery = '';
    void tick().then(() => {
      if (!rail || current !== activeTab || choices !== desktopTabs || !window.matchMedia('(min-width:1024px)').matches) return;
      const selected = rail.querySelector('[aria-current="page"]') ?? rail.querySelector('[aria-current="location"]');
      if (!selected || current === 'home') { rail.scrollTop = 0; return; }
      const row = selected.getBoundingClientRect();
      const bounds = rail.getBoundingClientRect();
      if (row.bottom > bounds.bottom - 8) rail.scrollTop += row.bottom - bounds.bottom + 8;
      else if (row.top < bounds.top + 8) rail.scrollTop += row.top - bounds.top - 8;
    });
  });

  $effect(() => { if (avatarUrl) avatarFailed = false; });
  $effect(() => {
    if (busy) {
      roleDialog?.close();
      closeMenu();
    }
  });
  $effect(() => {
    const wide = window.matchMedia('(min-width:1024px)');
    const sync = () => closeMenu();
    wide.addEventListener('change', sync);
    return () => wide.removeEventListener('change', sync);
  });

  function closeMenu() {
    menuDialog?.close();
    menuOpen = false;
    menuQuery = '';
  }

  function closeRoles() {
    roleDialog?.close();
    roleMenuOpen = false;
  }

  async function openRoles() {
    if (busy || guest || !roleDialog || roleDialog.open) return;
    roleMenuOpen = true;
    await tick();
    if (!roleDialog || busy || guest) { roleMenuOpen = false; return; }
    roleDialog.showModal();
    roleDialog.querySelector<HTMLButtonElement>('[aria-pressed="true"]')?.focus();
  }
  $effect(() => {
    const region = mainContent;
    const tab = activeTab;
    if (!region || paintedTab === tab) return;
    const hasPreviousTab = paintedTab !== undefined;
    paintedTab = tab;
    if (!hasPreviousTab || !region.animate || window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    const animation = region.animate([{ opacity: .8 }, { opacity: 1 }], { duration: 160, easing: 'ease-out' });
    return () => animation.cancel();
  });
  $effect(() => {
    const destination=keyboardDestination;
    if(!destination||activeTab!==destination||!mainContent)return;
    void tick().then(()=>{
      if(keyboardDestination!==destination)return;
      mainContent?.focus({preventScroll:true});
      keyboardDestination=null;
    });
  });

  async function selectTab(tab: MobileTab, keyboard: boolean) {
    closeMenu();
    closeRoles();
    keyboardDestination=keyboard?tab:null;
    await onTabChange(tab);
    if(!keyboard)keyboardDestination=null;
  }

</script>

{#snippet identity()}
  <span class="brand-lockup">
    <span class="brand-role">{guest ? 'Επισκέπτης' : ROLE_NAMES[role]}{#if canSwitchRoles}<MobileIcon name="chevron" size={14}/>{/if}</span>
    <span class="brand-name" id={`${id}-location`} data-testid="mobile-club-brand-name">{workspaceTitle}</span>
  </span>
{/snippet}

{#snippet filterMenu(compact: boolean)}
  <div class="menu-filter app-search-frame">
    <MobileIcon name="search" size={17} />
    <input type="search" autocomplete="off" placeholder="Βρες ενότητα" aria-label="Αναζήτηση στο μενού"
      data-testid={compact ? 'drawer-menu-search' : 'rail-menu-search'} maxlength="60"
      bind:value={menuQuery} onkeydown={filterKey} />
    {#if menuQuery}
      <button type="button" class="clear-search" onclick={clearSearch} aria-label="Καθαρισμός αναζήτησης">
        <MobileIcon name="close" size={17} />
      </button>
    {/if}
  </div>
  {#if menuFilter}
    <p class="filter-results" role="status">{matches.length ? `Αποτελέσματα: ${matches.length}` : 'Δεν βρέθηκε ενότητα.'}</p>
  {/if}
{/snippet}

{#snippet primaryItem(tab: MobileTab, compact: boolean)}
  <button type="button" data-menu-item onkeydown={moveInMenu} class:active={selectedPrimaryTab === tab}
    aria-current={selectedPrimaryTab === tab ? (activeTab === tab && !primaryDetail ? 'page' : 'location') : undefined}
    disabled={busy} onclick={(event) => void selectTab(tab, event.detail === 0)}
    data-testid={compact ? `drawer-tab-${tab}` : `bottom-tab-${tab}`}>
    <span class="nav-icon"><MobileIcon name={mobileTabIcon(guest && tab === 'more' ? 'team' : tab)} size={23} /></span>
    <span class="nav-label" class:school-label={tab === 'traininghub'}>{menuLabel(tab)}</span>
  </button>
{/snippet}

{#snippet railBrand()}
  <div class="rail-brand">
    <img src={crestUrl} onerror={() => { failedCrest = clubLogoUrl; }} alt="" width="76" height="76" />
    <strong>{clubName}</strong>
  </div>
{/snippet}

{#snippet sections(compact: boolean)}
  {#if !guest && desktopTabs.includes('more') && matches.includes('more')}
    <button type="button" data-menu-item onkeydown={moveInMenu} class="directory-launch"
      aria-current={activeTab === 'more' ? 'page' : undefined} disabled={busy}
      onclick={(event) => void selectTab('more', event.detail === 0)}
      data-testid={compact ? 'drawer-tab-more' : 'desktop-tab-more'}>
      <span class="nav-icon"><MobileIcon name="search" size={19}/></span>
      <span class="nav-label">{compact ? menuLabel('more') : 'Αναζήτηση ενοτήτων'}</span>
    </button>
  {/if}
  {#each visibleGroups as group (group.id)}
    {@const groupId = id + (compact ? '-drawer-' : '-rail-') + group.id}
    <section class="rail-group" aria-labelledby={groupId}>
      <h2 id={groupId}>{group.title}</h2>
      {#each group.tabs as tab (tab)}
        <button type="button" data-menu-item onkeydown={moveInMenu}
          aria-current={activeTab === tab ? 'page' : undefined} disabled={busy}
          onclick={(event) => void selectTab(tab, event.detail === 0)}
          data-testid={(compact ? 'drawer' : 'desktop') + '-tab-' + tab}>
          <span class="nav-icon"><MobileIcon name={mobileTabIcon(tab)} size={20} /></span>
          <span class="nav-label">{sectionLabelFor(tab, guest ? undefined : role)}</span>
        </button>
      {/each}
    </section>
  {/each}
{/snippet}

<!-- Only the content snippet is shared. FootVers does not mount the OS role switcher or navigation. -->
{#if client}
  {#if role==='fan'}
    {#snippet noPlayerActions()}{/snippet}
    <FootVersShell {client} {guest} {activeTab} {busy} {onBack} {onCreatePost}>
      {#if workspace}{@render workspace(noPlayerActions)}{:else}{@render children?.()}{/if}
    </FootVersShell>
  {/if}
{:else}
<div class="lf-mobile-theme mobile-shell" data-mobile-role={guest ? undefined : role} data-mobile-tab={activeTab} data-testid={guest ? "mobile-guest-app" : "mobile-app"} aria-busy={busy}>
  <a class="skip-link" href={`#${id}-content`}>Μετάβαση στο περιεχόμενο</a>
  <header class="mobile-header">
    <div class="header-inner">
      <button type="button" class="header-action menu-trigger" disabled={busy} aria-label="Μενού εφαρμογής"
        aria-haspopup="dialog" aria-expanded={menuOpen} aria-controls={`${id}-menu`} data-testid="mobile-menu-toggle"
        onclick={openMenu}>
        <MobileIcon name="menu" size={24} />
      </button>
      {#if onBack}
        <button type="button" class="header-action back-action" aria-label="Πίσω" disabled={busy}
          onclick={onBack} data-testid="mobile-header-back"><MobileIcon name="back" size={23} /></button>
      {/if}
      <div class="brand">
        {#if guest}
          {@render identity()}
        {:else}
          <button type="button" class="role-trigger" disabled={busy}
            aria-label={canSwitchRoles ? 'Αλλαγή ρόλου' : `Ο ρόλος μου · ${ROLE_NAMES[role]}`}
            aria-describedby={`${id}-location`} title={canSwitchRoles ? 'Αλλαγή ρόλου' : 'Ο ρόλος μου'}
            aria-haspopup="dialog" aria-expanded={roleMenuOpen} onclick={openRoles} data-testid="role-switcher">
            {@render identity()}
          </button>
        {/if}
      </div>
      <div class="header-actions">
        {#if !guest}
          <button type="button" class="header-action" disabled={busy} aria-label="Ενότητες συλλόγου" title="Ενότητες συλλόγου"
            aria-current={activeTab === 'more' ? 'page' : selectedPrimaryTab === null && desktopTabs.includes(activeTab) ? 'location' : undefined}
            onclick={(event) => void selectTab('more', event.detail === 0)} data-mobile-directory
            data-testid={role === 'player' ? 'mobile-player-directory' : 'mobile-directory'}>
            <MobileIcon name="grid" size={21} />
            <span class="directory-label" aria-hidden="true">Ενότητες</span>
          </button>
        {/if}
        <button type="button" class="header-action" disabled={busy} aria-current={activeTab === 'notifications' ? 'page' : undefined}
          aria-label={notificationCount > 0 ? `Ειδοποιήσεις: ${notificationCount} μη αναγνωσμένες` : 'Ειδοποιήσεις'}
          onclick={onNotifications} data-testid="mobile-notifications">
          <MobileIcon name="bell" size={23} />
          {#if notificationCount > 0}<span class="notification-count" aria-hidden="true">{notificationCount > 99 ? '99+' : notificationCount}</span>{/if}
        </button>
        <button type="button" class="profile-action" disabled={busy} aria-current={activeTab === 'profile' ? 'page' : undefined} aria-label={guest ? 'Σύνδεση / Εγγραφή' : 'Το προφίλ μου'}
          onclick={onProfile} data-testid="mobile-profile">
          {#if avatarUrl && !avatarFailed}
            <img src={avatarUrl} alt="" onerror={() => { avatarFailed = true; }} />
          {:else if guest}
            <MobileIcon name="user" size={21} />
          {:else}
            <span aria-hidden="true">{initial}</span>
          {/if}
        </button>
      </div>
    </div>
  </header>
  {#if !guest}
    <dialog bind:this={roleDialog} class="role-sheet" aria-labelledby={`${id}-roles-title`}
      onclose={() => { roleMenuOpen = false; }}
      onkeydown={event => { if (event.key === 'Escape') { event.preventDefault(); closeRoles(); } }}
      onclick={event => { if (event.target === roleDialog) closeRoles(); }}>
      {#if roleMenuOpen}
      <section class="role-menu">
        <header><h2 id={`${id}-roles-title`} data-testid="mobile-role-title">{canSwitchRoles ? 'Αλλαγή ρόλου' : 'Ο ρόλος μου'}</h2>
          <button type="button" aria-label="Κλείσιμο" onclick={closeRoles}><MobileIcon name="close" size={18} /></button>
        </header>
        <div class="role-options">
          {#each roles as option (option)}
            <button type="button" aria-pressed={option === role} disabled={busy}
              onclick={() => { closeRoles(); if (option !== role) void onRoleChange(option); }} data-testid={`switch-role-${option}`}>
              <span>{ROLE_NAMES[option]}</span>
              {#if option === role}<small data-testid="mobile-current-role">Ενεργός ρόλος</small>{/if}
              <MobileIcon name={option === role ? 'check' : 'arrow'} size={18} />
            </button>
          {/each}
        </div>
      </section>
      {/if}
    </dialog>
  {/if}

  <dialog class="app-drawer" bind:this={menuDialog} id={`${id}-menu`} aria-labelledby={`${id}-menu-title`}
    onclose={() => { menuOpen = false; menuQuery = ''; }}
    onkeydown={event => { if (event.key === 'Escape') { event.preventDefault(); closeMenu(); } }}
    onclick={event => { if (event.target === menuDialog) closeMenu(); }}>
    <div class="drawer-panel">
      {@render railBrand()}
      <div class="drawer-tools">
        <div>{@render filterMenu(true)}</div>
        <button class="header-action drawer-close" type="button" aria-label="Κλείσιμο μενού" onclick={closeMenu}>
          <MobileIcon name="close" size={22} />
        </button>
      </div>
      <h2 class="nav-caption" class:filtering={!!menuFilter} id={`${id}-menu-title`}>Κύρια πλοήγηση</h2>
      {#if menuOpen}
        <div class="section-items">
          {#each tabs as tab (tab)}
            {#if matches.includes(tab)}{@render primaryItem(tab, true)}{/if}
          {/each}
        </div>
        <div class="section-items">{@render sections(true)}</div>
      {/if}
    </div>
  </dialog>

  <nav class="bottom-nav" class:secondary-current={desktopTabs.includes(activeTab)} bind:this={rail} aria-label="Κύρια πλοήγηση" data-testid="bottom-nav">
    <div class="rail-heading" data-testid="mobile-club-brand-logo">
      {@render railBrand()}
      {@render filterMenu(false)}
      {#if !menuFilter}<p class="nav-caption">Κύρια πλοήγηση</p>{/if}
    </div>
    <div class="bottom-items">
      {#each tabs as tab, index (tab)}
        {#if menuOpen || matches.includes(tab)}{@render primaryItem(tab, false)}{/if}
        {#if hasComposer && role === 'fan' && index === 1 && (menuOpen || !menuFilter)}
          <button type="button" class="fan-create-action desktop-composer-action" aria-label="Δημιουργία ανάρτησης"
            title="Δημιουργία ανάρτησης" disabled={busy} onclick={() => void onCreatePost?.()}
            data-testid="mobile-create-post">
            <span class="nav-icon" aria-hidden="true"><MobileIcon name="plus" size={26} /></span>
            <span class="desktop-composer-label">Δημιουργία ανάρτησης</span>
          </button>
        {/if}
      {/each}
    </div>
    {#if desktopTabs.length}
      <div class="desktop-extra-nav" data-testid="desktop-extra-nav">
        {@render sections(false)}
      </div>
    {/if}
    {#if !menuFilter && (guest || role === 'fan' || hasClubContact)}
      <a class="desktop-website" href={guest || role === 'fan' ? '/app?tab=about' : '/app?tab=more#mobile-club-contact-heading'}>Πληροφορίες συλλόγου <MobileIcon name="arrow" size={17} /></a>
    {/if}
  </nav>

  <main bind:this={mainContent} class="mobile-content" id={`${id}-content`} tabindex="-1">
    {#snippet playerPost()}
      {#if playerCommunityAction && playerFootVers}
        <a href={playerFootVers} class="player-post" aria-label="Άνοιγμα FootVers" rel="noreferrer" data-sveltekit-reload>
          <img src="/footvers/icon-192.png" width="27" height="27" alt=""/> <span>Άνοιγμα FootVers</span>
        </a>
      {:else if playerCommunityAction}
        <button type="button" id="player-post-info" class="player-post" disabled={busy} onclick={() => void onCreatePost?.()}
          aria-label="Πληροφορίες για τις αναρτήσεις παικτών" title="Αναρτήσεις παικτών · Υπό ανάπτυξη" data-testid="mobile-create-post">
          <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true">
            <circle cx="12" cy="12" r="9"/><path d="M12 16v-5m0-3h.01"/>
          </svg>
          <span>Αναρτήσεις</span>
        </button>
      {/if}
    {/snippet}
    {#if workspace}
      {@render workspace(playerPost)}
    {:else}
      {@render playerPost()}
      {@render children?.()}
    {/if}
  </main>
</div>
{/if}

<style>
  .mobile-shell { --app-bar:72px; --app-bottom-bar:60px; min-height:100dvh; }
  .mobile-header { position:sticky; top:0; z-index:50; height:calc(var(--app-bar) + env(safe-area-inset-top,0px)); border-bottom:1px solid var(--lf-line); background:var(--lf-bg); }
  .header-inner { display:flex; align-items:center; gap:12px; height:100%; padding:env(safe-area-inset-top,0px) max(16px,env(safe-area-inset-right,0px)) 0 max(16px,env(safe-area-inset-left,0px)); }
  .brand { flex:1; min-width:0; }
  .role-trigger { display:flex; align-items:center; width:fit-content; min-width:44px; max-width:100%; min-height:44px; padding:0; border:0; border-radius:4px; background:none; color:inherit; text-align:start; cursor:pointer; }
  .brand-lockup { display:block; width:100%; min-width:0; }
  .brand-role { display:flex; align-items:center; gap:5px; color:var(--lf-accent); font:600 13px/1.5 var(--lf-heading); }
  .brand-role :global(svg) { flex:none; }
  .brand-name { display:block; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; font:700 var(--lf-workspace-title)/1.1 var(--lf-heading); }
  .header-actions { display:flex; align-items:center; flex:none; gap:4px; }
  .header-action, .profile-action { display:grid; position:relative; place-items:center; flex:none; width:44px; height:44px; padding:0; border:0; border-radius:8px; background:transparent; color:var(--lf-accent); cursor:pointer; }
  .back-action { color:var(--lf-text); }
  .header-action[data-mobile-directory] { width:auto; min-width:48px; gap:2px; align-content:center; padding-inline:4px; }
  .directory-label { font:600 12px/1.1 var(--lf-heading); }
  .header-action:hover:not(:disabled), .header-action[aria-current='page'], .header-action[aria-current='location'] { background:var(--lf-elevated); }
  .profile-action { overflow:hidden; border:1px solid color-mix(in srgb,var(--lf-accent) 40%,transparent); border-radius:50%; background:var(--lf-elevated); color:var(--lf-text); font-size:18px; font-weight:600; }
  .profile-action[aria-current='page'] { border-color:var(--lf-accent); }
  .profile-action img { width:100%; height:100%; object-fit:cover; }
  .notification-count { position:absolute; top:0; right:0; min-width:16px; padding:2px 4px; border:1px solid var(--lf-bg); border-radius:12px; background:var(--lf-accent); color:var(--lf-on-accent); font-size:10px; font-weight:700; line-height:1.15; text-align:center; }
  .role-sheet { position:fixed; inset:auto 0 max(16px,env(safe-area-inset-bottom,0px)); width:min(448px,calc(100% - 32px)); max-height:80dvh; margin:0 auto; padding:0; border:0; border-radius:var(--lf-radius); background:transparent; color:var(--lf-text); }
  .role-sheet::backdrop { background:rgb(0 0 0 / .8); backdrop-filter:blur(4px); }
  .role-menu { border:1px solid var(--lf-line); border-top:3px solid var(--lf-accent); border-radius:12px; background:var(--lf-surface); }
  .role-menu header { display:flex; justify-content:space-between; align-items:center; padding:8px 10px 8px 18px; border-bottom:1px solid var(--lf-line); }
  .role-menu h2 { margin:0; font:700 20px/1.2 var(--lf-heading); }
  .role-menu button { display:flex; align-items:center; justify-content:space-between; min-width:44px; min-height:44px; padding:8px 12px; border:0; background:transparent; color:inherit; cursor:pointer; }
  .role-options { display:grid; gap:6px; padding:12px; }
  .role-options button { gap:8px; min-height:50px; border:1px solid var(--lf-line); border-radius:6px; background:var(--lf-bg); font:600 17px/1.25 var(--lf-heading); text-align:start; }
  .role-options small { margin-inline-start:auto; font:500 12px/1.3 var(--lf-body); color:var(--lf-text); }
  .role-options button[aria-pressed='true'] { border-color:var(--lf-accent); background:var(--lf-accent-wash); color:var(--lf-accent); }
  @media(min-width:640px) { .role-sheet { inset:0; margin:auto; height:fit-content; } }
  .mobile-content { display:block; width:100%; min-width:0; min-height:calc(100dvh - var(--app-bar)); padding:16px clamp(16px,2vw,24px) calc(94px + env(safe-area-inset-bottom,0px)); outline:none; }
  .mobile-content:focus-visible { outline:2px solid var(--lf-accent); outline-offset:-2px; }
  .player-post { display:inline-flex; flex:none; align-items:center; justify-content:center; gap:8px; min-height:44px; min-width:44px; margin-inline-start:auto; padding:8px 12px; border:1px solid var(--lf-brand-edge); border-radius:var(--lf-radius); background:var(--lf-surface); color:var(--lf-accent); font:600 14px/1.25 var(--lf-heading); cursor:pointer; }
  .player-post:hover:not(:disabled) { color:var(--lf-accent-bright); background:var(--lf-elevated); }
  .bottom-nav { position:fixed; z-index:40; inset:auto 0 0; padding-bottom:env(safe-area-inset-bottom,0px); border-top:1px solid var(--lf-line); background:var(--lf-bg); }
  .bottom-items { display:grid; grid-template-columns:repeat(5,minmax(0,1fr)); min-height:var(--app-bottom-bar); padding:0 max(8px,env(safe-area-inset-right,0px)) 0 max(8px,env(safe-area-inset-left,0px)); }
  .bottom-items > button { position:relative; display:flex; flex-direction:column; justify-content:center; align-items:center; gap:4px; min-width:0; min-height:var(--app-bottom-bar); padding:8px 0 5px; border:0; background:transparent; color:var(--lf-muted); cursor:pointer; }
  .nav-icon { display:grid; place-items:center; }
  .bottom-items > button:not(.fan-create-action) .nav-icon { width:42px; height:30px; border-radius:8px; }
  .nav-label { max-width:100%; white-space:normal; overflow-wrap:anywhere; font:600 14px/1.15 var(--lf-heading); color:var(--lf-muted); }
  .bottom-items > button:hover:not(:disabled) { background:var(--lf-surface); }
  .bottom-items > button.active, .bottom-items > button.active .nav-label { color:var(--lf-accent); }
  .bottom-items > button.active .nav-icon { background:var(--lf-accent-wash); }
  .bottom-items > button.active::before { content:''; position:absolute; top:0; width:20px; height:2px; border-radius:2px; background:var(--lf-accent); }
  @media(max-width:767px) {
    [data-mobile-role='player'] .bottom-items { grid-template-columns:.85fr 1.14fr 1.25fr .88fr .88fr; }
    [data-mobile-role='parent'] .bottom-items { grid-template-columns:.76fr 1.08fr 1.24fr .92fr 1fr; }
    :is([data-mobile-role='coach'],[data-mobile-role='management']) .bottom-items { grid-template-columns:.86fr 1.14fr 1fr 1fr 1fr; }
    .bottom-items .nav-label { font-size:clamp(12px,3.55vw,14px); }
    .bottom-items .school-label { line-height:1.1; }
  }
  .fan-create-action .nav-icon { width:48px; height:48px; border-radius:50%; background:var(--lf-accent); color:var(--lf-on-accent); }
  .desktop-composer-label { display:none; }
  .desktop-extra-nav, .desktop-website, .rail-heading { display:none; }
  .menu-trigger { border:1px solid var(--lf-line); background:var(--lf-surface); }
  .app-drawer { position:fixed; inset:0 auto 0 0; width:min(340px,90vw); max-width:none; height:100dvh; max-height:none; margin:0; border:0; padding:0; background:var(--lf-bg); color:var(--lf-text); overflow:auto; overscroll-behavior:contain; }
  .app-drawer::backdrop { background:rgb(0 0 0 / .78); }
  .drawer-panel { min-height:100%; padding:calc(16px + env(safe-area-inset-top,0px)) 14px calc(28px + env(safe-area-inset-bottom,0px)) max(14px,env(safe-area-inset-left,0px)); }
  .drawer-panel .rail-brand {
    display:flex;align-items:center;gap:12px;padding:0 4px 8px;text-align:start;font-size:1.25rem;
  }
  .drawer-panel .rail-brand img { width:48px;height:48px;flex:none; }
  .drawer-panel .rail-brand strong { border:0;padding:0; }
  .drawer-tools {
    display:grid;grid-template-columns:minmax(0,1fr) 44px;gap:8px;
    z-index:1;background:var(--lf-bg);padding-block:4px;
  }
  .drawer-tools .menu-filter { margin:0; }
  .drawer-close { border:1px solid var(--lf-line);border-radius:var(--lf-radius); }
  @media(min-height:440px) {
    .drawer-tools { position:sticky;top:env(safe-area-inset-top,0px); }
    .drawer-tools::before { content:'';position:absolute;inset:auto 0 100%;height:env(safe-area-inset-top,0px);background:var(--lf-bg); }
    .app-drawer { scroll-padding-block-start:calc(104px + env(safe-area-inset-top,0px)); }
  }
  .section-items .rail-group {
    display:grid;grid-template-columns:minmax(0,1fr);gap:4px;padding-top:12px;margin-top:8px;
    border-top:1px solid var(--lf-line);
  }
  .section-items .rail-group h2 {
    margin:0 8px 4px;font:700 .9375rem/1.3 var(--lf-heading);color:var(--lf-accent);overflow-wrap:anywhere;
  }
  .section-items .directory-launch {border:1px solid var(--lf-line);margin-block-start:8px;}
  .section-items button:focus-visible,.bottom-nav button:focus-visible {
    outline:2px solid currentColor;outline-offset:-3px;
  }
  .menu-filter .clear-search {
    display:grid;place-items:center;flex:0 0 44px;min-height:44px;padding:0;margin-inline-end:-8px;
    color:var(--lf-text);background:transparent;border:0;cursor:pointer;
  }
  .menu-filter input::-webkit-search-cancel-button { display:none; }
  .rail-brand { display:grid; justify-items:center; gap:5px; padding:2px 6px 10px; text-align:center; font:700 var(--lf-workspace-section)/1.12 var(--lf-heading); overflow-wrap:anywhere; }
  .rail-brand img { object-fit:contain; }
  .menu-filter { margin:0 0 6px; color:var(--lf-muted); }
  .menu-filter input { padding:0; border:none; background:none; color:var(--lf-text); font:500 16px/1.2 var(--lf-heading); }
  .menu-filter input::placeholder { color:var(--lf-muted); }
  .menu-filter input:focus-visible { outline:none; box-shadow:none; }
  .filter-results { margin:10px 6px; color:var(--lf-muted); font-size:14px; }
  .filtering { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
  .rail-brand strong { border-inline-start:var(--lf-title-mark) solid var(--lf-accent); padding-inline-start:8px; }
  .nav-caption { margin:0 0 6px; padding:14px 8px 4px; border-top:1px solid var(--lf-line); color:var(--lf-muted); font:600 12px/1.3 var(--lf-heading); letter-spacing:.075em; text-transform:uppercase; }
  .section-items { display:grid; grid-template-columns:minmax(0,1fr);gap:4px; }
  .section-items button { display:flex; align-items:center; gap:12px; min-width:0;min-height:48px; padding:8px 10px; border:0; border-radius:var(--lf-radius); background:transparent; color:var(--lf-text); text-align:start; cursor:pointer; }
  .section-items button:not([aria-current]):hover:not(:disabled) { background:var(--lf-elevated); }
  .section-items button[aria-current='location'] { color:var(--lf-accent); }
  .section-items button[aria-current='page'] { background:var(--lf-accent); color:var(--lf-on-accent); }
  .section-items .nav-label { min-width:0;white-space:normal;font-size:16px;color:inherit;line-height:1.25; }
  .section-items .nav-icon { flex:0 0 26px; }
  .skip-link { position:fixed; z-index:100; top:8px; left:12px; padding:10px 14px; transform:translateY(-150%); border-radius:8px; background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700; }
  .skip-link:focus { transform:none; }
  @media(max-width:1023px) {
    .mobile-shell { --app-bar:60px; }
    .bottom-items > button { padding:4px 0; gap:2px; }
    .bottom-items > button:not(.fan-create-action) .nav-icon { height:26px; }
    .header-inner { gap:8px; padding-inline:max(14px,env(safe-area-inset-left,0px)) max(14px,env(safe-area-inset-right,0px)); }
    .player-post { padding:8px; }
    .player-post span { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); }
    .brand-lockup { font-size:16px; line-height:1.5; }
    .brand-role { font-size:12px;line-height:1.2;overflow-wrap:anywhere; }
    .brand-name {line-height:1.15;}
    .header-inner:has(.back-action) .directory-label { display:none; }
    .header-inner:has(.back-action) .header-action[data-mobile-directory] {min-width:44px;}
    .header-actions .notification-count {font-variant-numeric:tabular-nums;min-width:18px;font-size:11px;}
    .bottom-items .nav-label {text-wrap:balance;}
    .bottom-items > button.active .nav-icon {border-radius:16px;}
    .bottom-items > button.active::before {width:32px;height:3px;}
    .brand-name { display:-webkit-box; -webkit-box-orient:vertical; -webkit-line-clamp:2; line-clamp:2; white-space:normal; overflow-wrap:anywhere; font-size:17px; }
    .header-inner:has(.back-action) { gap:4px; padding-inline:max(8px,env(safe-area-inset-left,0px)) max(8px,env(safe-area-inset-right,0px)); }
    .profile-action span { color:var(--lf-accent); font:600 13px/28px var(--lf-body); }
    .mobile-content { padding:12px max(14px,env(safe-area-inset-right,0px)) calc(var(--app-bottom-bar) + 18px + env(safe-area-inset-bottom,0px)) max(14px,env(safe-area-inset-left,0px)); }
    :is([data-mobile-tab='calendar'],[data-mobile-tab='matches'],[data-mobile-tab='chat']) .mobile-content { padding-top:4px; }
    [data-mobile-tab='home'] .mobile-content { padding-top:10px; }
  }
  @media(max-width:389px) {
    .directory-label {display:none;}
    .header-action[data-mobile-directory] {min-width:44px;}
    .header-inner:has(.back-action) .brand-name {font-size:15px;}
    .header-inner:has(.back-action) .brand-role {overflow:hidden;white-space:nowrap;text-overflow:ellipsis;}
    .header-inner { gap:6px; padding-inline:max(10px,env(safe-area-inset-left,0px)) max(10px,env(safe-area-inset-right,0px)); }
    .header-actions { gap:0; }
    .brand-name { font-size:16px; }
  }
  @media(min-width:768px) {
    .header-action[data-mobile-directory] { display:flex; gap:7px; padding-inline:10px; }
    .directory-label { font-size:16px; }
  }
  @media(min-width:1024px) {
    .mobile-shell { --app-bar:64px; display:grid; grid-template-columns:248px minmax(0,1fr); grid-template-rows:auto 1fr; align-items:start; }
    .mobile-header { grid-column:2; grid-row:1; }
    .header-inner { padding-inline:clamp(16px,2vw,24px); }
    .menu-trigger { display:none; }
    .rail-heading { display:block; flex:none; }
    .mobile-content { grid-column:2; grid-row:2; padding-bottom:48px; }
    .bottom-nav { position:sticky; grid-column:1; grid-row:1/-1; inset:0 auto auto; display:flex; flex-direction:column; height:100dvh; overflow:auto; overscroll-behavior:contain; scrollbar-width:thin; scrollbar-color:var(--lf-line) transparent; border-top:0; border-right:1px solid var(--lf-line); padding:calc(18px + env(safe-area-inset-top,0px)) 12px calc(16px + env(safe-area-inset-bottom,0px)); }
    .bottom-items { display:flex; flex:none; flex-direction:column; gap:4px; padding:0; }
    .bottom-items > button, .desktop-website { display:flex; flex-direction:row; justify-content:flex-start; align-items:center; gap:8px; min-height:44px; padding:5px 9px; border-radius:6px; }
    .nav-icon { flex:0 0 32px; width:32px; height:32px; }
    .bottom-items > button:not(.fan-create-action) .nav-icon { width:32px; height:32px; border-radius:6px; }
    .nav-label { width:auto; font-size:16px; text-align:start; }
    .bottom-items > button.active { background:var(--lf-surface); }
    .fan-create-action .nav-icon { width:36px; height:34px; border-radius:3px; }
    .bottom-items > button.active::before { inset:10px auto 10px 0; width:2px; height:auto; }
    /* A subpage has its own rail entry on desktop. Keep the parent context on phones. */
    .secondary-current .bottom-items > button.active { background:transparent; color:var(--lf-muted); }
    .secondary-current .bottom-items > button.active::before { display:none; }
    .secondary-current .bottom-items > button.active .nav-icon { background:transparent; }
    .secondary-current .bottom-items > button.active .nav-label { color:var(--lf-muted); }
    .desktop-composer-action { display:flex; align-items:center; gap:10px; min-height:46px; margin:9px 0 0; padding:8px 10px; border:1px solid var(--lf-line); border-radius:3px; background:var(--lf-surface); color:var(--lf-accent-bright); font-weight:700; text-align:start; cursor:pointer; }
    .desktop-composer-label { display:inline; }
    .desktop-extra-nav { display:grid; flex:none; gap:16px; margin-top:14px; padding-top:14px; border-top:1px solid var(--lf-line); }
    .rail-group { display:grid;grid-template-columns:minmax(0,1fr);gap:4px; }
    .rail-group h2 { margin:0 8px 4px; color:var(--lf-accent);font:700 .9375rem/1.3 var(--lf-heading); }
    .desktop-extra-nav button { display:flex; align-items:center; gap:10px; min-height:44px; min-width:0; padding:7px 9px; border:1px solid transparent; border-radius:6px; background:transparent; color:var(--lf-muted); text-align:start; cursor:pointer; }
    .desktop-extra-nav .nav-label { font-size:15px; line-height:1.25; white-space:normal; overflow-wrap:anywhere; }
    .desktop-extra-nav button:hover:not(:disabled), .desktop-extra-nav button[aria-current='page'] { background:var(--lf-surface); color:var(--lf-text); }
    .desktop-extra-nav button[aria-current='page'] { border-color:var(--lf-brand-edge); }
    .desktop-extra-nav button[aria-current='page'] .nav-icon { border-radius:6px; background:var(--lf-accent-wash); color:var(--lf-accent); }
    .desktop-extra-nav button[aria-current='page'] .nav-label { color:var(--lf-accent); }
    .desktop-extra-nav .directory-launch { border-color:var(--lf-line); background:var(--lf-surface); }
    .desktop-extra-nav .directory-launch:not([aria-current]) .nav-label { color:var(--lf-text); }
    .desktop-website { flex:none; justify-content:space-between; gap:8px; margin-top:24px; padding-top:16px; border-top:1px solid var(--lf-line); border-radius:0; color:var(--lf-muted); font-size:12px; text-decoration:none; }
    .desktop-website:hover { color:var(--lf-accent); }
  }
</style>
