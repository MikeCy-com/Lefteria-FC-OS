<script lang="ts">
  import { tick } from 'svelte';
  import type { Snippet } from 'svelte';
  import { ROLE_NAMES, TAB_NAMES, tabNameFor, primaryTabs, contextualBottomTabFor, desktopSecondaryTabs, canComposePost } from '../navigation.ts';
  import { GUEST_PRIMARY_TABS, GUEST_PUBLIC_LINKS } from '../guest-navigation.ts';
  import { guestSectionGroups, mobileSectionGroups, sectionLabelFor } from '../section-directory.ts';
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
    notificationCount?: number;
    busy?: boolean;
    children: Snippet;
    onTabChange: (tab: MobileTab) => UiAction;
    onRoleChange: (role: MobileRole) => UiAction;
    onNotifications: () => UiAction;
    onProfile: () => UiAction;
    onCreatePost?: () => UiAction;
    onBack?: () => UiAction;
  }

  let { role, guest = false, activeTab, primaryDetail = false, availableRoles, userName, avatarUrl = null, clubName = 'ΛΕΥΤΕΡΙΑ FC', locationTitle, clubLogoUrl = null, notificationCount = 0,
    busy = false, children, onTabChange, onRoleChange, onNotifications, onProfile, onCreatePost, onBack }: Props = $props();
  const id = $props.id();
  let roleDialog = $state<HTMLDialogElement>();
  let roleMenuOpen = $state(false);
  let avatarFailed = $state(false);
  let failedCrest = $state<string | null>(null);
  const crestUrl = $derived(clubLogoUrl && failedCrest !== clubLogoUrl ? clubLogoUrl : '/mobile/club-logo.png');
  let mainContent = $state<HTMLElement>();
  let keyboardDestination = $state<MobileTab | null>(null);
  let paintedTab: MobileTab | undefined;
  const roles = $derived(guest ? [] : [...new Set(availableRoles)]);
  const canSwitchRoles = $derived(roles.some(option => option !== role));
  const tabs = $derived(guest ? GUEST_PRIMARY_TABS : primaryTabs(role));
  const desktopTabs = $derived(guest ? GUEST_PUBLIC_LINKS.map(link=>link.tab).filter(tab=>!GUEST_PRIMARY_TABS.includes(tab)) : desktopSecondaryTabs(role));
  const desktopGroups = $derived(guest ? guestSectionGroups() : mobileSectionGroups(role, 'desktop'));
  const hasComposer = $derived(!guest && canComposePost(role) && !!onCreatePost);
  const playerCommunityAction = $derived(hasComposer && role === 'player' && (activeTab === 'home' || activeTab === 'social' || activeTab === 'more'));
  const selectedPrimaryTab = $derived(guest ? (GUEST_PRIMARY_TABS.includes(activeTab) ? activeTab : desktopTabs.includes(activeTab)?'more':null) : contextualBottomTabFor(activeTab, role));
  const initial = $derived(userName.trim().slice(0, 1).toLocaleUpperCase('el-GR') || '?');

  $effect(() => { if (avatarUrl) avatarFailed = false; });
  $effect(() => { if (busy) roleDialog?.close(); });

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
    closeRoles();
    keyboardDestination=keyboard?tab:null;
    await onTabChange(tab);
    if(!keyboard)keyboardDestination=null;
  }

</script>

{#snippet identity()}
  <span class="brand-lockup">
    <span class="brand-role">{guest ? 'Επισκέπτης' : ROLE_NAMES[role]}{#if canSwitchRoles}<MobileIcon name="chevron" size={14}/>{/if}</span>
    <span class="brand-name" id={`${id}-location`} data-testid="mobile-club-brand-name">{locationTitle ?? (activeTab === 'home' ? clubName : tabNameFor(activeTab, role))}</span>
  </span>
{/snippet}

<div class="lf-mobile-theme mobile-shell" data-mobile-role={guest ? undefined : role} data-mobile-tab={activeTab} data-testid={guest ? "mobile-guest-app" : "mobile-app"} aria-busy={busy}>
  <a class="skip-link" href={`#${id}-content`}>Μετάβαση στο περιεχόμενο</a>
  <header class="mobile-header">
    <div class="header-inner">
      {#if onBack}
        <button type="button" class="header-action back-action" aria-label="Πίσω" disabled={busy}
          onclick={onBack} data-testid="mobile-header-back"><MobileIcon name="back" size={23} /></button>
      {:else}
        <img class="club-crest" src={crestUrl} onerror={() => { failedCrest = clubLogoUrl; }} alt="" width="35" height="44" data-testid="mobile-club-brand-logo" />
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

  <nav class="bottom-nav" class:secondary-current={desktopTabs.includes(activeTab)} aria-label="Κύρια πλοήγηση" data-testid="bottom-nav">
    <p class="rail-heading">Κύριες ενότητες</p>
    <div class="bottom-items">
      {#each tabs as tab, index (tab)}
        <button type="button" class:active={selectedPrimaryTab === tab}
          aria-current={selectedPrimaryTab === tab ? (activeTab === tab && !primaryDetail ? 'page' : 'location') : undefined}
          disabled={busy} onclick={(event) => void selectTab(tab, event.detail === 0)} data-testid={`bottom-tab-${tab}`}>
          <span class="nav-icon"><MobileIcon name={mobileTabIcon(guest && tab === 'more' ? 'team' : tab)} size={23} /></span>
          <span class="nav-label" class:school-label={tab === 'traininghub'}>{guest && tab === 'more' ? 'Σύλλογος' : role === 'parent' || role === 'player' ? tabNameFor(tab,role) : TAB_NAMES[tab]}</span>
        </button>
        {#if hasComposer && role === 'fan' && index === 1}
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
        {#if !guest}
          <button type="button" class="directory-launch" aria-current={activeTab === 'more' ? 'page' : undefined} disabled={busy}
            onclick={(event) => void selectTab('more', event.detail === 0)} data-testid="desktop-tab-more">
            <span class="nav-icon"><MobileIcon name="search" size={19}/></span>
            <span class="nav-label">Αναζήτηση ενοτήτων</span>
          </button>
        {/if}
        {#each desktopGroups as group (group.id)}
          <section class="rail-group" aria-labelledby={`${id}-rail-${group.id}`}>
            <h2 id={`${id}-rail-${group.id}`}>{group.title}</h2>
            {#each group.tabs as tab (tab)}
              <button type="button" aria-current={activeTab === tab ? 'page' : undefined} disabled={busy}
                onclick={(event) => void selectTab(tab, event.detail === 0)} data-testid={`desktop-tab-${tab}`}>
                <span class="nav-icon"><MobileIcon name={mobileTabIcon(tab)} size={19} /></span>
                <span class="nav-label">{sectionLabelFor(tab, guest ? undefined : role)}</span>
              </button>
            {/each}
          </section>
        {/each}
      </div>
    {/if}
    <a class="desktop-website" href={guest || role === 'fan' ? '/app?tab=about' : '/app?tab=more#mobile-club-contact-heading'}>Πληροφορίες συλλόγου <MobileIcon name="arrow" size={17} /></a>
  </nav>

  <main bind:this={mainContent} class="mobile-content" id={`${id}-content`} tabindex="-1">
    {#if playerCommunityAction}
      <div class="player-community-tools">
        <button type="button" disabled={busy} onclick={() => void onCreatePost?.()}
          aria-label="Δημιουργία ανάρτησης" data-testid="mobile-create-post">
          <MobileIcon name="plus" size={18} /><span>Νέα ανάρτηση</span>
        </button>
      </div>
    {/if}
    {@render children()}
  </main>
</div>

<style>
  .mobile-shell { --app-bar:72px; min-height:100dvh; }
  .mobile-header { position:sticky; top:0; z-index:50; height:calc(var(--app-bar) + env(safe-area-inset-top,0px)); border-bottom:1px solid var(--lf-line); background:var(--lf-bg); }
  .header-inner { display:flex; align-items:center; gap:12px; height:100%; padding:env(safe-area-inset-top,0px) max(16px,env(safe-area-inset-right,0px)) 0 max(16px,env(safe-area-inset-left,0px)); }
  .brand { flex:1; min-width:0; }
  .role-trigger { display:flex; align-items:center; width:fit-content; max-width:100%; min-height:44px; padding:0; border:0; border-radius:4px; background:none; color:inherit; text-align:start; cursor:pointer; }
  .club-crest { flex:none; width:35px; height:44px; object-fit:contain; }
  .brand-lockup { display:block; width:100%; min-width:0; }
  .brand-role { display:flex; align-items:center; gap:5px; color:var(--lf-accent); font:600 13px/1.5 var(--lf-heading); }
  .brand-role :global(svg) { flex:none; }
  .brand-name { display:block; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; font:700 24px/1.1 var(--lf-heading); }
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
  .role-sheet { position:fixed; inset:auto 0 max(16px,env(safe-area-inset-bottom,0px)); width:min(448px,calc(100% - 32px)); max-height:80dvh; margin:0 auto; padding:0; border:0; border-radius:12px; background:transparent; color:var(--lf-text); }
  .role-sheet::backdrop { background:rgb(0 0 0 / .8); backdrop-filter:blur(4px); }
  .role-menu { border:1px solid var(--lf-line); border-radius:12px; background:var(--lf-surface); }
  .role-menu header { display:flex; justify-content:space-between; align-items:center; padding:8px 10px 8px 18px; border-bottom:1px solid var(--lf-line); }
  .role-menu h2 { margin:0; font:700 20px/1.2 var(--lf-heading); }
  .role-menu button { display:flex; align-items:center; justify-content:space-between; min-width:44px; min-height:44px; padding:8px 12px; border:0; background:transparent; color:inherit; cursor:pointer; }
  .role-options { display:grid; gap:6px; padding:12px; }
  .role-options button { gap:8px; min-height:50px; border:1px solid var(--lf-line); border-radius:6px; background:var(--lf-bg); font:600 17px/1.25 var(--lf-heading); text-align:start; }
  .role-options small { margin-inline-start:auto; font:500 12px/1.3 var(--lf-body); color:var(--lf-text); }
  .role-options button[aria-pressed='true'] { border-color:var(--lf-accent); background:var(--lf-accent-wash); color:var(--lf-accent); }
  @media(min-width:640px) { .role-sheet { inset:0; margin:auto; height:fit-content; } }
  .mobile-content { display:block; width:100%; min-width:0; min-height:calc(100dvh - var(--app-bar)); padding:clamp(13px,3vw,32px) clamp(13px,3vw,38px) calc(94px + env(safe-area-inset-bottom,0px)); outline:none; }
  .mobile-content:focus-visible { outline:2px solid var(--lf-accent); outline-offset:-2px; }
  .player-community-tools { display:flex; justify-content:flex-end; margin-bottom:12px; }
  .player-community-tools button { display:inline-flex; align-items:center; justify-content:center; gap:8px; min-height:44px; max-width:100%; padding:8px 12px; border:1px solid var(--lf-line); border-radius:var(--lf-radius); background:var(--lf-surface); color:var(--lf-text); font:600 13px/1.3 var(--lf-body); cursor:pointer; }
  .player-community-tools button:hover:not(:disabled) { color:var(--lf-accent); border-color:var(--lf-brand-edge); }
  .bottom-nav { position:fixed; z-index:40; inset:auto 0 0; padding-bottom:env(safe-area-inset-bottom,0px); border-top:1px solid var(--lf-line); background:var(--lf-bg); }
  .bottom-items { display:grid; grid-template-columns:repeat(5,minmax(0,1fr)); min-height:68px; padding:0 max(8px,env(safe-area-inset-right,0px)) 0 max(8px,env(safe-area-inset-left,0px)); }
  .bottom-items > button { position:relative; display:flex; flex-direction:column; justify-content:center; align-items:center; gap:4px; min-width:0; min-height:68px; padding:8px 0 5px; border:0; background:transparent; color:var(--lf-muted); cursor:pointer; }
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
  .fan-create-action .nav-icon { width:48px; height:48px; border-radius:50%; background:var(--lf-accent); color:#080808; }
  .desktop-composer-label { display:none; }
  .desktop-extra-nav, .desktop-website, .rail-heading { display:none; }
  .skip-link { position:fixed; z-index:100; top:8px; left:12px; padding:10px 14px; transform:translateY(-150%); border-radius:8px; background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700; }
  .skip-link:focus { transform:none; }
  @media(max-width:1023px) {
    .brand-lockup { font-size:16px; line-height:1.5; }
    .brand-role { font-size:12px; }
    .brand-name { display:-webkit-box; -webkit-box-orient:vertical; -webkit-line-clamp:2; line-clamp:2; white-space:normal; overflow-wrap:anywhere; font-size:17px; }
    .profile-action span { color:var(--lf-accent); font:600 13px/28px var(--lf-body); }
    .mobile-content { padding:18px max(16px,env(safe-area-inset-right,0px)) calc(92px + env(safe-area-inset-bottom,0px)) max(16px,env(safe-area-inset-left,0px)); }
    :is([data-mobile-tab='calendar'],[data-mobile-tab='matches'],[data-mobile-tab='chat']) .mobile-content { padding-top:4px; }
    [data-mobile-tab='profile'] .mobile-content { padding-top:16px; }
    [data-mobile-tab='home'] .mobile-content { padding:14px max(14px,env(safe-area-inset-right,0px)) calc(92px + env(safe-area-inset-bottom,0px)) max(14px,env(safe-area-inset-left,0px)); }
  }
  @media(max-width:389px) {
    .header-inner { gap:6px; padding-inline:max(10px,env(safe-area-inset-left,0px)) max(10px,env(safe-area-inset-right,0px)); }
    .header-actions { gap:0; }
    .brand-name { font-size:16px; }
  }
  @media(min-width:768px) {
    .header-action[data-mobile-directory] { display:flex; gap:7px; padding-inline:10px; }
    .directory-label { font-size:16px; }
  }
  @media(min-width:1024px) {
    .mobile-shell { --app-bar:72px; display:grid; grid-template-columns:248px minmax(0,1fr); grid-template-rows:auto 1fr; align-items:start; }
    .mobile-header { grid-column:1/-1; }
    .mobile-content { grid-column:2; grid-row:2; padding-bottom:48px; }
    .bottom-nav { position:sticky; grid-column:1; grid-row:2; inset:var(--app-bar) auto auto; top:calc(var(--app-bar) + env(safe-area-inset-top,0px)); display:flex; flex-direction:column; min-height:calc(100dvh - var(--app-bar) - env(safe-area-inset-top,0px)); max-height:calc(100dvh - var(--app-bar) - env(safe-area-inset-top,0px)); overflow:auto; overscroll-behavior:contain; scrollbar-width:thin; border-top:0; border-right:1px solid var(--lf-line); padding:20px 14px; }
    .rail-heading { display:block; margin:0 10px 8px; color:var(--lf-muted); font:600 14px/1.3 var(--lf-heading); }
    .bottom-items { display:flex; flex:none; flex-direction:column; gap:4px; padding:0; }
    .bottom-items > button, .desktop-website { display:flex; flex-direction:row; justify-content:flex-start; align-items:center; gap:10px; min-height:48px; padding:7px 9px; border-radius:6px; }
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
    .rail-group { display:grid; gap:2px; }
    .rail-group h2 { margin:0 10px 4px; color:var(--lf-muted); font:600 14px/1.3 var(--lf-heading); }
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
