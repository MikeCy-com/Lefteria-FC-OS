<script lang="ts">
  import { tick } from 'svelte';
  import type { Snippet } from 'svelte';
  import { ROLE_NAMES, TAB_NAMES, tabNameFor, primaryTabs, contextualBottomTabFor, desktopSecondaryTabs, canComposePost } from '../navigation.ts';
  import { GUEST_PUBLIC_LINKS } from '../guest-navigation.ts';
  import type { MobileRole, MobileTab } from '../navigation.ts';
  import type { MobileIconName, UiAction } from './component-types.ts';
  import MobileIcon from './MobileIcon.svelte';
  import './mobile-theme.css';

  interface Props {
    role: MobileRole;
    guest?: boolean;
    activeTab: MobileTab;
    availableRoles: readonly MobileRole[];
    userName: string;
    avatarUrl?: string | null;
    clubName?: string;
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

  let { role, guest = false, activeTab, availableRoles, userName, avatarUrl = null, clubName = 'ΛΕΥΤΕΡΙΑ FC', clubLogoUrl = null, notificationCount = 0,
    busy = false, children, onTabChange, onRoleChange, onNotifications, onProfile, onCreatePost, onBack }: Props = $props();
  const id = $props.id();
  let roleMenuOpen = $state(false);
  let avatarFailed = $state(false);
  let roleTrigger = $state<HTMLButtonElement>();
  let roleMenu = $state<HTMLDivElement>();
  let mainContent = $state<HTMLElement>();
  let keyboardDestination = $state<MobileTab | null>(null);
  let paintedTab: MobileTab | undefined;
  function dismissRoles(event: PointerEvent) {
    if (!roleMenuOpen) return;
    const target = event.target;
    if (!(target instanceof Node)) return;
    if (roleMenu?.contains(target) || roleTrigger?.contains(target)) return;
    roleMenuOpen = false;
  }
  const guestTabs: readonly MobileTab[] = ['home', 'matches', 'news', 'shop', 'more'];
  const roles = $derived(guest ? [] : [...new Set(availableRoles)]);
  const tabs = $derived(guest ? guestTabs : primaryTabs(role));
  const desktopTabs = $derived(guest ? GUEST_PUBLIC_LINKS.map(link=>link.tab).filter(tab=>!guestTabs.includes(tab)) : desktopSecondaryTabs(role));
  const hasComposer = $derived(!guest && canComposePost(role) && !!onCreatePost);
  const selectedPrimaryTab = $derived(guest ? (guestTabs.includes(activeTab) ? activeTab : desktopTabs.includes(activeTab)?'more':null) : contextualBottomTabFor(activeTab, role));
  const initial = $derived(userName.trim().slice(0, 1).toLocaleUpperCase('el-GR') || '?');

  $effect(() => { if (avatarUrl) avatarFailed = false; });
  $effect(() => { if (busy) roleMenuOpen = false; });
  $effect(() => {
    if (roleMenuOpen) void tick().then(() => roleMenu?.querySelector('button')?.focus());
  });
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
    roleMenuOpen = false;
    keyboardDestination=keyboard?tab:null;
    await onTabChange(tab);
    if(!keyboard)keyboardDestination=null;
  }

  function closeRoles(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      roleMenuOpen = false;
      roleTrigger?.focus();
    }
  }

  function iconForTab(tab: MobileTab): MobileIconName {
    if (tab === 'home') return 'home';
    if (tab === 'calendar' || tab === 'fixtures') return 'calendar';
    if (tab === 'chat') return 'messages';
    if (tab === 'more') return 'menu';
    if (tab === 'financials') return 'wallet';
    if (tab === 'shop') return 'cart';
    if (tab === 'matches' || tab === 'gamehub' || tab === 'potm') return 'trophy';
    if (tab === 'profile') return 'user';
    if (tab === 'announcements') return 'bell';
    if (tab === 'hub' || tab === 'traininghub' || tab === 'education' || tab === 'news') return 'grid';
    return 'users';
  }
</script>

{#snippet brandLockup()}
  {#if clubLogoUrl}
    <img class="club-crest" src={clubLogoUrl} alt="" width="34" height="42" data-testid="mobile-club-brand-logo" />
  {/if}
  <span class="brand-lockup">
    <span class="brand-name" data-testid="mobile-club-brand-name">{clubName}</span>
    <span class="brand-role">
      {guest ? 'Επισκέπτης' : ROLE_NAMES[role]}
      {#if !guest}<MobileIcon name="chevron" size={14} />{/if}
    </span>
  </span>
{/snippet}

<svelte:window onpointerdown={dismissRoles} />
<div class="lf-mobile-theme mobile-shell" data-mobile-role={guest ? undefined : role} data-mobile-tab={activeTab} data-testid={guest ? "mobile-guest-app" : "mobile-app"} aria-busy={busy}>
  <a class="skip-link" href={`#${id}-content`}>Μετάβαση στο περιεχόμενο</a>
  <header class="mobile-header">
    <div class="header-inner">
      {#if onBack}
        <button type="button" class="header-action" aria-label="Πίσω" disabled={busy}
          onclick={() => { roleMenuOpen = false; void onBack?.(); }} data-testid="mobile-header-back">
          <MobileIcon name="back" size={21} />
        </button>
      {/if}
      <div class="brand">
        {#if guest}
          {@render brandLockup()}
        {:else}
          <button bind:this={roleTrigger} type="button" class="role-trigger"
            aria-label={`${clubName} · ${ROLE_NAMES[role]} · Αλλαγή ρόλου`}
            aria-expanded={roleMenuOpen} aria-controls={roleMenuOpen ? `${id}-roles` : undefined} disabled={busy}
            onclick={() => { roleMenuOpen = !roleMenuOpen; }} onkeydown={closeRoles} data-testid="role-switcher">
            {@render brandLockup()}
          </button>
        {/if}
      </div>
      <div class="header-actions">
        <button type="button" class="header-action" disabled={busy} aria-current={activeTab === 'notifications' ? 'page' : undefined}
          aria-label={notificationCount > 0 ? `Ειδοποιήσεις: ${notificationCount} μη αναγνωσμένες` : 'Ειδοποιήσεις'}
          onclick={() => { roleMenuOpen = false; void onNotifications(); }} data-testid="mobile-notifications">
          <MobileIcon name="bell" size={21} />
          {#if notificationCount > 0}<span class="notification-count" aria-hidden="true">{notificationCount > 99 ? '99+' : notificationCount}</span>{/if}
        </button>
        <button type="button" class="profile-action" disabled={busy} aria-current={activeTab === 'profile' ? 'page' : undefined} aria-label={guest ? 'Σύνδεση / Εγγραφή' : 'Το προφίλ μου'}
          onclick={() => { roleMenuOpen = false; void onProfile(); }} data-testid="mobile-profile">
          {#if avatarUrl && !avatarFailed}
            <img src={avatarUrl} alt="" onerror={() => { avatarFailed = true; }} />
          {:else if guest}
            <MobileIcon name="user" size={21} />
          {:else}
            <span aria-hidden="true">{initial}</span>
          {/if}
        </button>
      </div>
      {#if roleMenuOpen && !guest}
        <div bind:this={roleMenu} class="role-menu" id={`${id}-roles`}>
          <p>Διαθέσιμοι ρόλοι</p>
          {#each roles as option (option)}
            <button type="button" aria-pressed={option === role} disabled={busy} onkeydown={closeRoles}
              onclick={() => { roleMenuOpen = false; roleTrigger?.focus(); void onRoleChange(option); }} data-testid={`switch-role-${option}`}>
              <span>{ROLE_NAMES[option]}</span>
              <MobileIcon name={option === role ? 'check' : 'arrow'} size={18} />
            </button>
          {/each}
        </div>
      {/if}
    </div>
  </header>

  <nav class="bottom-nav" aria-label="Κύρια πλοήγηση" data-testid="bottom-nav">
    <div class="bottom-items">
      {#each tabs as tab, index (tab)}
        <button type="button" class:active={selectedPrimaryTab === tab}
          aria-current={selectedPrimaryTab === tab ? (activeTab === tab ? 'page' : 'location') : undefined}
          disabled={busy} onclick={(event) => void selectTab(tab, event.detail === 0)} data-testid={`bottom-tab-${tab}`}>
          <span class="nav-icon"><MobileIcon name={iconForTab(tab)} size={21} /></span>
          <span class="nav-label">{tabNameFor(tab, role)}</span>
        </button>
        {#if hasComposer && index === 2}
          <button type="button" class="fan-create-action desktop-composer-action" aria-label="Δημιουργία ανάρτησης"
            title="Δημιουργία ανάρτησης" disabled={busy} onclick={() => void onCreatePost?.()}
            data-testid="mobile-create-post">
            <span class="nav-icon" aria-hidden="true"><MobileIcon name="plus" size={23} /></span>
            <span class="desktop-composer-label">Δημιουργία ανάρτησης</span>
          </button>
        {/if}
      {/each}
    </div>
    {#if desktopTabs.length}
      <div class="desktop-extra-nav" data-testid="desktop-extra-nav">
        <p>Περισσότερες ενότητες</p>
        {#each desktopTabs as tab (tab)}
          <button type="button" aria-current={activeTab === tab ? 'page' : undefined} disabled={busy}
            onclick={(event) => void selectTab(tab, event.detail === 0)} data-testid={`desktop-tab-${tab}`}>
            <span class="nav-icon"><MobileIcon name={iconForTab(tab)} size={20} /></span>
            <span class="nav-label">{tabNameFor(tab, role)}</span>
          </button>
        {/each}
      </div>
    {/if}
    <a class="desktop-website" href="/">Ιστοσελίδα συλλόγου <MobileIcon name="arrow" size={17} /></a>
  </nav>

  <main bind:this={mainContent} class="mobile-content" id={`${id}-content`} tabindex="-1">{@render children()}</main>
</div>

<style>
  .mobile-shell { --app-bar: 68px; min-height:100dvh; }
  .mobile-header { position:sticky; top:0; z-index:50; height:calc(var(--app-bar) + env(safe-area-inset-top,0px)); border-bottom:1px solid var(--lf-line); background:var(--lf-bg); box-shadow:inset 0 2px var(--lf-accent); }
  .header-inner { position:relative; display:flex; align-items:center; gap:10px; height:100%; margin-inline:auto; padding:env(safe-area-inset-top,0px) clamp(12px,3vw,34px) 0; }
  .brand { display:flex; flex:1; align-items:center; gap:10px; min-width:0; }
  .role-trigger { display:flex; align-items:center; gap:8px; max-width:100%; min-width:0; min-height:48px; padding:3px 4px; border:1px solid transparent; border-radius:9px; background:none; color:inherit; text-align:start; cursor:pointer; }
  .role-trigger:hover:not(:disabled), .role-trigger[aria-expanded='true'] { border-color:var(--lf-line); background:var(--lf-surface); }
  .club-crest { flex:0 0 34px; width:34px; height:42px; object-fit:contain; }
  .brand-lockup { display:block; min-width:0; }
  .brand-name { display:-webkit-box; -webkit-box-orient:vertical; -webkit-line-clamp:2; line-clamp:2; overflow:hidden; font:800 clamp(16px,5vw,25px)/1 var(--lf-heading); overflow-wrap:anywhere; }
  .brand-role { display:flex; align-items:center; gap:5px; margin-top:3px; color:var(--lf-accent-bright); font-size:12px; line-height:1.15; font-weight:600; }
  .brand-role :global(svg) { flex-shrink:0; }
  .header-actions { display:flex; align-items:center; gap:6px; }
  .header-action, .profile-action { display:grid; position:relative; place-items:center; flex:0 0 auto; width:44px; height:44px; padding:0; border:1px solid var(--lf-line); border-radius:3px; background:var(--lf-surface); color:var(--lf-text); cursor:pointer; }
  .header-action:hover:not(:disabled), .profile-action:hover:not(:disabled), .header-action[aria-current='page'] { border-color:var(--lf-brand-edge); color:var(--lf-accent); }
  .profile-action { overflow:hidden; background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700; }
  .profile-action:hover:not(:disabled) { background:var(--lf-accent-bright); color:var(--lf-on-accent); }
  .profile-action[aria-current='page'] { border-color:var(--lf-accent-bright); box-shadow:0 0 0 2px var(--lf-accent-wash); }
  .profile-action img { width:100%; height:100%; object-fit:cover; }
  .notification-count { position:absolute; top:-4px; right:-4px; min-width:20px; padding:2px 4px; border:2px solid var(--lf-bg); border-radius:12px; background:var(--lf-accent); color:var(--lf-on-accent); font-size:10px; font-weight:700; line-height:1.15; text-align:center; }
  .role-menu { position:absolute; z-index:70; top:calc(61px + env(safe-area-inset-top,0px)); left:clamp(12px,3vw,34px); width:min(285px,calc(100vw - 24px)); padding:8px; border:1px solid var(--lf-line); border-radius:14px; background:var(--lf-surface); box-shadow:0 16px 40px #000000b0; }
  .role-menu > p { margin:7px 10px 6px; color:var(--lf-muted); font-size:12px; }
  .role-menu button { display:flex; align-items:center; justify-content:space-between; gap:12px; width:100%; min-height:46px; padding:10px; border:0; border-radius:8px; background:transparent; color:var(--lf-text); text-align:left; cursor:pointer; }
  .role-menu button:hover:not(:disabled) { background:var(--lf-elevated); }
  .role-menu button[aria-pressed='true'] { background:var(--lf-accent-wash); color:var(--lf-accent-bright); }
  .mobile-content { display:block; width:100%; min-width:0; min-height:calc(100dvh - var(--app-bar)); padding:clamp(13px,3vw,32px) clamp(13px,3vw,38px) calc(94px + env(safe-area-inset-bottom,0px)); outline:none; }
  .mobile-content:focus-visible { outline:2px solid var(--lf-accent); outline-offset:-2px; }
  .bottom-nav { position:fixed; z-index:40; inset:auto 0 0; padding-bottom:env(safe-area-inset-bottom,0px); border-top:1px solid var(--lf-line); background:#101010; }
  .bottom-items { display:grid; grid-template-columns:repeat(5,minmax(0,1fr)); gap:2px; min-height:68px; padding:5px max(5px,env(safe-area-inset-right,0px)) 5px max(5px,env(safe-area-inset-left,0px)); }
  .bottom-items > button { display:grid; justify-items:center; align-content:center; gap:4px; min-width:0; min-height:56px; padding:3px 1px; border:0; border-radius:0; border-top:2px solid transparent; background:transparent; color:var(--lf-muted); cursor:pointer; }
  .nav-icon { display:grid; place-items:center; width:42px; height:27px; }
  .nav-label { width:100%; font-size:clamp(11px,3vw,13px); font-weight:700; line-height:1.15; text-align:center; overflow-wrap:anywhere; }
  .bottom-items > button:hover:not(:disabled) { background:var(--lf-surface); color:var(--lf-text); }
  .bottom-items > button.active { border-top-color:var(--lf-accent); background:#231c12; color:var(--lf-accent-bright); }
  .composer-action { color:var(--lf-accent); }
  .mobile-more-action { color:var(--lf-muted); }
  .mobile-more-action[aria-current='page'] { color:var(--lf-accent); }
  .fan-create-action { display:grid; place-items:center; align-self:center; justify-self:center; width:48px; height:48px; margin-top:-13px; padding:0; border:1px solid #ffffff52; border-radius:50%; background:var(--lf-accent); color:var(--lf-on-accent); box-shadow:0 5px 22px color-mix(in srgb,var(--lf-accent) 24%,transparent); cursor:pointer; }
  .fan-create-action:hover:not(:disabled) { transform:translateY(-2px); }
  .fan-create-action:disabled, .desktop-composer-action:disabled { opacity:.55; cursor:wait; }
  .desktop-composer-action { display:none; }
  .fan-create-action.desktop-composer-action { display:grid; }
  .desktop-composer-label { display:none; }
  .desktop-extra-nav, .desktop-website { display:none; }
  .skip-link { position:fixed; z-index:100; top:8px; left:12px; padding:10px 14px; transform:translateY(-150%); border-radius:8px; background:var(--lf-accent); color:var(--lf-on-accent); font-weight:700; }
  .skip-link:focus { transform:none; }
  @media(max-width:359px) {
    .header-inner { gap:6px; padding-inline:8px; }
    .brand { gap:6px; }
    .role-trigger { gap:5px; padding-inline:1px; }
    .club-crest { flex-basis:28px; width:28px; }
    .header-actions { gap:3px; }
    .nav-label { font-family:var(--lf-heading); font-size:12px; white-space:nowrap; }
  }
  @media(min-width:1024px) {
    .mobile-shell { --app-bar:72px; display:grid; grid-template-columns:220px minmax(0,1fr); grid-template-rows:auto 1fr; align-items:start; }
    .mobile-header { grid-column:1/-1; }
    .mobile-content { grid-column:2; grid-row:2; padding-bottom:48px; }
    .mobile-more-action { display:none; }
    .bottom-nav { position:sticky; grid-column:1; grid-row:2; inset:var(--app-bar) auto auto; top:calc(var(--app-bar) + env(safe-area-inset-top,0px)); display:flex; flex-direction:column; min-height:calc(100dvh - var(--app-bar) - env(safe-area-inset-top,0px)); max-height:calc(100dvh - var(--app-bar) - env(safe-area-inset-top,0px)); overflow:auto; border-top:0; border-right:1px solid var(--lf-line); padding:22px 14px; }
    .bottom-items { display:flex; flex:none; flex-direction:column; gap:4px; padding:0; }
    .bottom-items > button, .desktop-website { display:flex; align-items:center; gap:10px; min-height:48px; padding:7px 9px; }
    .nav-icon { flex:0 0 36px; width:36px; height:34px; }
    .nav-label { width:auto; font-size:14px; text-align:start; }
    .fan-create-action { display:none; }
    .desktop-composer-action { display:flex; align-items:center; gap:10px; min-height:46px; margin:9px 0 0; padding:8px 10px; border:1px solid var(--lf-line); border-radius:3px; background:var(--lf-surface); color:var(--lf-accent-bright); font-weight:700; text-align:start; cursor:pointer; }
    .desktop-composer-label { display:inline; }
    .desktop-extra-nav { display:grid; flex:none; gap:4px; margin-top:18px; padding-top:12px; border-top:1px solid var(--lf-line); }
    .desktop-extra-nav > p { margin:2px 9px 5px; color:var(--lf-muted); font-weight:700; font-size:12px; }
    .desktop-extra-nav > button { display:flex; align-items:center; gap:10px; min-height:44px; padding:7px 9px; border:0; border-radius:10px; background:transparent; color:var(--lf-muted); text-align:start; cursor:pointer; }
    .desktop-extra-nav > button:hover:not(:disabled), .desktop-extra-nav > button[aria-current='page'] { background:var(--lf-surface); color:var(--lf-text); }
    .desktop-extra-nav > button[aria-current='page'] .nav-icon { background:var(--lf-accent); color:var(--lf-on-accent); }
    .desktop-website { flex:none; justify-content:space-between; margin-top:auto; color:var(--lf-muted); text-decoration:none; }
    .desktop-website:hover { color:var(--lf-accent); }
  }
</style>
