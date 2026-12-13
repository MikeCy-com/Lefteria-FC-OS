<script lang="ts">
  import { page } from '$app/state';
  import { onMount, type Snippet } from 'svelte';
  import { lockPageScroll } from '../public/dialog-scroll.ts';
  import { footballNavigationFor } from './football-navigation.ts';
  import type { WebAdminSession } from './controller.ts';
  import AdminProfilePhoto from './AdminProfilePhoto.svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import { canViewFirstTeamTrials } from './trials-access.ts';
  import { adminSectionsFor } from './module-catalog.ts';
  import { workspaceDirectoryFor } from './workspace-directory.ts';
  import { workspaceLinkMatches } from './workspace-sections.ts';
  import { ADMIN_ROLE_NAMES,isAdminRole,hasAdminPermission } from './permissions.ts';
  import { ADMIN_AREAS, type AdminWorkspaceId } from './workspace-areas.ts';

  let {user,active='account',busy=false,workspaceOwner=null,playerView=false,archiveView=false,onLogout,children}:{
    user:WebAdminSession['user'];
    active?:AdminWorkspaceId;
    busy?:boolean;workspaceOwner?:'lefteria_fc'|'lefteria_fc_academy'|null;playerView?:boolean;archiveView?:boolean;onLogout:()=>void;children:Snippet;
  }=$props();
  let navigationOpen = $state(false);
  let navigationToggle: HTMLButtonElement;
  let drawer = $state<HTMLDialogElement>();
  let compactNavigation = $state(false);
  let releaseScroll: (() => void) | undefined;
  let profileMenu: HTMLDetailsElement;
  let filter = $state('');
  let matchCount = $state(0);
  let navigationSearch: HTMLInputElement;
  let sectionHash = $state('');

  function syncSection() {
    sectionHash = window.location.hash;
    if (drawer?.open) drawer.close();
  }

  function dismissProfile(event: Event) {
    if (profileMenu.open && event.target instanceof Node && !profileMenu.contains(event.target))
      profileMenu.open = false;
  }

  function menuSearchKey(event: KeyboardEvent) {
    if (event.isComposing || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    if (event.key === 'Escape' && filter) {
      event.preventDefault();
      filter = '';
    } else if (event.key === 'ArrowDown' || (event.key === 'Enter' && filter.trim())) {
      const links = navigationSearch.closest('nav')?.querySelectorAll('a:not([hidden])');
      const first = Array.from(links ?? []).find((link): link is HTMLAnchorElement =>
        link instanceof HTMLAnchorElement && link.getClientRects().length > 0);
      if (!first) return;
      event.preventDefault();
      if (event.key === 'Enter' && matchCount === 1) first.click();
      else first.focus();
    }
  }

  // Search only the links already rendered for this user. Keep their original
  // hrefs, reload rules and native disclosure state when the filter clears.
  function filterNavigation(nav: HTMLElement) {
    const normalize = (text: string) => text.normalize('NFD').replace(/\p{M}/gu,'')
      .toLocaleLowerCase('el-GR').replaceAll('ς','σ');
    $effect(() => {
      void user;
      const query = normalize(filter.trim());
      if (!query) return;
      const words = query.split(/\s+/);
      const matches = (text: string) => words.every(word => normalize(text).includes(word));
      const groups = [...nav.querySelectorAll('details')];
      const original = groups.map(group => group.open);
      const links = [...nav.querySelectorAll('a')];
      let count = 0;
      for (const link of links) {
        const category = link.closest('details')?.querySelector('summary')?.textContent ?? '';
        link.hidden = !matches(category + ' ' + link.textContent);
        if (!link.hidden) count++;
      }
      for (const group of groups) {
        group.hidden = !group.querySelector('a:not([hidden])');
        group.open = !group.hidden;
      }
      matchCount = count;
      nav.scrollTop = 0;
      return () => {
        for (const link of links) link.hidden = false;
        groups.forEach((group,index) => {
          group.hidden = false;
          group.open = original[index];
        });
      };
    });
  }

  function releaseDrawer() {
    filter = '';
    navigationOpen = false;
    releaseScroll?.();
    releaseScroll = undefined;
  }

  onMount(() => {
    const compact = window.matchMedia('(max-width: 1023px)');
    function syncViewport() {
      if (!compact.matches) {
        drawer?.close();
        releaseDrawer();
      }
      compactNavigation = compact.matches;
    }
    syncViewport();
    compact.addEventListener('change', syncViewport);
    return () => {
      compact.removeEventListener('change', syncViewport);
      releaseDrawer();
    };
  });

  $effect(() => {
    void page.url.href;
    filter = '';
    syncSection();
    if (profileMenu?.open) profileMenu.open = false;
  });

  function openDrawer() {
    if (!drawer || drawer.open) return;
    profileMenu.open = false;
    drawer.showModal();
    navigationOpen = true;
    releaseScroll = lockPageScroll(document);
  }

  function dismissDrawer(event: MouseEvent) {
    if (!drawer || event.target !== drawer) return;
    const rect = drawer.getBoundingClientRect();
    if (event.clientX < rect.left || event.clientX >= rect.right ||
        event.clientY < rect.top || event.clientY >= rect.bottom) drawer.close();
  }

  function navigationKey(event: KeyboardEvent) {
    if (event.defaultPrevented || event.isComposing || !(event.target instanceof Node)) return;
    if (event.code === 'KeyK' && (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey) {
      if (event.target instanceof Element && event.target.closest('input,textarea,select,[contenteditable="true"]')) return;
      if (!drawer?.open && document.querySelector('dialog[open]')) return;
      event.preventDefault();
      if (compactNavigation) openDrawer();
      navigationSearch.focus();
      navigationSearch.select();
      return;
    }
    if (event.key !== 'Escape') return;
    if (profileMenu.open && profileMenu.contains(event.target)) {
      profileMenu.open = false;
      profileMenu.querySelector('summary')?.focus();
    }
  }
  const roleName=$derived(isAdminRole(user.role)?ADMIN_ROLE_NAMES[user.role]:'—');
  const sections=$derived(adminSectionsFor(user));
  const workspaceAreas=$derived(workspaceDirectoryFor(user));
  function linksFor(area:string,ids:string[]) {
    return workspaceAreas.find(item=>item.id===area)?.links.filter(link=>ids.includes(link.id))??[];
  }
  function isCurrentLink(href:string) {
    return workspaceLinkMatches(href,page.url,sectionHash);
  }
  const currentTool = $derived(workspaceAreas.flatMap(area=>area.links)
    .find(link=>link.href.includes('#') && isCurrentLink(link.href))?.id);
  const liveIds=$derived(new Set(sections.flatMap(section=>section.modules)
    .filter(module=>module.status==='live').map(module=>module.id)));
  const initials=$derived((user.name || user.username).trim().split(/\s+/u)
    .slice(0,2).map(part=>part.slice(0,1).toLocaleUpperCase('el-GR')).join('') || 'FC');
  const hasGroupHub=$derived(liveIds.has('groups'));
  const footballNav=$derived(footballNavigationFor(user));
  const firstTeamGroups=$derived(hasGroupHub&&footballNav.firstTeamGroups);
  const academyGroups=$derived(hasGroupHub&&footballNav.academyGroups);
  const firstTeamTrials=$derived(canViewFirstTeamTrials(user));
  const academyCoachTools=$derived(footballNav.academyCoachTools&&liveIds.has('assigned_groups'));
  const academyDrills=$derived(footballNav.academyDrills&&liveIds.has('drills'));
  const canManagePlayerCrm=$derived(academyGroups&&hasAdminPermission(user.permissions,'academy:write'));
  const canManageFirstTeamPlayers=$derived(firstTeamGroups&&user.role==='super_admin'&&hasAdminPermission(user.permissions,'teams:write'));
  const selectedOwner=$derived(workspaceOwner??user.organizations.find(org=>(org.id==='lefteria_fc'&&firstTeamGroups)||(org.id==='lefteria_fc_academy'&&academyGroups))?.id??null);
  const footballActive=$derived(['groups','territories','matches','evaluations','documents'].includes(active));
  const area=$derived(playerView ? ADMIN_AREAS.leads : ADMIN_AREAS[active]);
  const workspaceName=$derived(workspaceOwner && user.organizations.find(organization=>organization.id===workspaceOwner)?.name);
  // The club profile is reachable from Settings. An editorial menu is shown
  // only when it contains at least one real, authorized editorial destination.
  const hasWebsite=$derived(liveIds.has('pages')||liveIds.has('news')||liveIds.has('media')||liveIds.has('sponsors'));
</script>

<svelte:window onkeydown={navigationKey} onpointerdown={dismissProfile} onfocusin={dismissProfile}
  onhashchange={syncSection} onpopstate={syncSection}/>

<div class="admin-workspace" data-admin-workspace={active}>
  <a class="admin-skip" href="#admin-main">Μετάβαση στο περιεχόμενο</a>
  <a class="admin-brand" href="/admin" aria-label="Λευτεριά FC · Κέντρο διαχείρισης">
    <img src="/mobile/club-logo.png" alt="" width="36" height="42" />
    <span>Λευτεριά FC</span>
  </a>
  <header class="admin-header">
    <button class="admin-navigation-toggle" type="button" aria-haspopup="dialog" aria-controls="admin-navigation" aria-expanded={navigationOpen}
      bind:this={navigationToggle} onclick={openDrawer}>
      <PublicIcon name={navigationOpen ? 'close' : 'menu'} size={21}/><span>Μενού</span>
    </button>
    <div class="admin-header-context">
      <span class="admin-header-title"><PublicIcon name={area.icon} size={19}/>{area.title}</span>
      {#if workspaceName}<span class="admin-header-scope">{workspaceName}</span>{/if}
    </div>
    <div class="admin-actions">
      <details class="admin-profile-menu" data-testid="admin-profile-menu" bind:this={profileMenu}>
        <summary aria-label="Άνοιγμα προφίλ λογαριασμού" data-testid="admin-profile-menu-toggle">
          <AdminProfilePhoto actorId={user.id} {initials}/>
          <span class="admin-profile-menu-text"><strong>{user.name || user.username}</strong><small class="admin-role-label">{roleName}</small></span>
          <span class="admin-disclosure-arrow"><PublicIcon name="chevron" size={13}/></span>
        </summary>
        <div class="admin-profile-dropdown" role="group" aria-label="Λογαριασμός διαχειριστή">
          <p class="admin-profile-dropdown-name">{user.name || user.username}<small class="admin-role-label">{roleName}</small></p>
          <a href="/admin/profile" data-testid="admin-profile-link">Το προφίλ μου</a>
          <a href="/admin/profile#security">Ασφάλεια & σύνδεση</a>
          <a href="/admin/profile#access" data-testid="admin-my-access-link">Οι αναθέσεις & τα δικαιώματά μου</a>
          <a href="/admin/settings" data-testid="admin-settings-header-link">Ρυθμίσεις</a>
          <div class="admin-account-shortcuts">
            <a href="/">Δημόσια ιστοσελίδα <PublicIcon name="external" size={16}/></a>
            <a href="/app">Εφαρμογή μελών <PublicIcon name="external" size={16}/></a>
          </div>
          <button type="button" disabled={busy} onclick={onLogout} data-testid="admin-logout">Αποσύνδεση</button>
        </div>
      </details>
    </div>
  </header>
  <div class="admin-workspace-body">
    {#snippet workspaceNavigation()}
    <nav class="admin-sidebar" use:filterNavigation
      aria-label="Διαχείριση συλλόγου" data-testid="admin-structured-navigation">
      <label class="admin-nav-search">
        <PublicIcon name="search" size={16}/>
        <input type="search" aria-label="Αναζήτηση στο μενού" placeholder="Αναζήτηση μενού"
          aria-keyshortcuts="Control+k Meta+k" title="Αναζήτηση στο μενού · Ctrl+K / ⌘K"
          autocomplete="off" bind:this={navigationSearch} bind:value={filter} onkeydown={menuSearchKey} />
      </label>
      <div class="admin-navigation-heading" role="status">
        {filter.trim() ? (matchCount ? 'Αποτελέσματα · ' + matchCount : 'Δεν βρέθηκαν επιλογές') : 'Χώροι εργασίας'}
      </div>
      <!-- Only the work areas are visible by default. A native disclosure
           reveals one flat level of real, permission-scoped destinations.
           Group operations remain embedded inside the selected group. -->
      <a class="admin-nav-home" href="/admin" aria-current={active==='account'?'page':undefined}>
        <PublicIcon name="home" size={19}/> <span>Επισκόπηση</span>
      </a>
      {#if user.role==='coach' && hasAdminPermission(user.permissions,'messages:write_assigned') && user.organizations.some(o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy')}
        <a class="admin-nav-home" href="/admin/family-reports" aria-current={active==='evaluations'?'page':undefined}
          data-testid="admin-coach-family-reports-link"><PublicIcon name="users" size={19}/><span>Αναφορές προς οικογένειες</span></a>
      {/if}
      {#if liveIds.has('products') || liveIds.has('registers')}
        <details class="admin-nav-disclosure" open={active==='pos'} data-testid="admin-pos-navigation">
          <summary class="admin-nav-category"><PublicIcon name="bag" size={19}/><span>POS & Κατάστημα</span><PublicIcon name="chevron" size={13}/></summary>
          <div class="admin-nav-links">
            <a class="admin-nav-section" href="/admin/pos" aria-current={active==='pos'&&!currentTool?'page':undefined}
              data-testid="admin-pos-link">{user.role === 'cashier' ? 'Το ταμείο μου' : 'POS'}</a>
            {#each linksFor('pos',['pos-install','pos-catalog','pos-sites','pos-shifts','pos-stock']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} aria-current={isCurrentLink(link.href)?'page':undefined}
                data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
          </div>
        </details>
      {/if}

      {#if canManagePlayerCrm || canManageFirstTeamPlayers || liveIds.has('registrations') || liveIds.has('leads')}
        <details class="admin-nav-disclosure" open={['academy-office','leads','referrals','campaigns'].includes(active)||(active==='groups'&&playerView)}
          data-testid="admin-crm-navigation">
          <summary class="admin-nav-category" data-testid="admin-crm-category">
            <PublicIcon name="users" size={19}/><span>Παίκτες & εγγραφές</span><PublicIcon name="chevron" size={13}/>
          </summary>
          <div class="admin-nav-links">
              {#if canManagePlayerCrm}
                <a class="admin-nav-tool" href="/admin/groups?organization_id=lefteria_fc_academy&view=players" data-sveltekit-reload
                  aria-current={active==='groups'&&selectedOwner==='lefteria_fc_academy'&&playerView&&!archiveView?'page':undefined}
                  data-testid="admin-player-crm-link">Παίκτες Ακαδημίας</a>
              {/if}
              {#if canManageFirstTeamPlayers}
                <a class="admin-nav-tool" href="/admin/groups?organization_id=lefteria_fc&view=players" data-sveltekit-reload
                  aria-current={active==='groups'&&selectedOwner==='lefteria_fc'&&playerView?'page':undefined}
                  data-testid="admin-first-team-players-link">Παίκτες Πρώτης Ομάδας</a>
              {/if}
            {#if liveIds.has('registrations')}
              <a class="admin-nav-section" href="/admin/academy-office"
                aria-current={active==='academy-office'?'page':undefined}>Εγγραφές Ακαδημίας</a>
            {/if}
            {#if liveIds.has('leads')}
              <a class="admin-nav-tool" href="/admin/leads" aria-current={active==='leads'?'page':undefined}
                data-testid="admin-crm-leads-link">Ενδιαφερόμενοι Ακαδημίας</a>
            {/if}
            {#if liveIds.has('referrals')}
              <a class="admin-nav-tool" href="/admin/referrals" aria-current={active==='referrals'?'page':undefined} data-testid="admin-crm-referrals-link">Συστάσεις συνεργατών</a>
            {/if}
            {#if liveIds.has('campaigns')}
              <a class="admin-nav-tool" href="/admin/campaigns" aria-current={active==='campaigns'?'page':undefined} data-testid="admin-crm-campaigns-link">Σχεδιασμός καμπάνιας</a>
            {/if}
            {#each linksFor('crm',['archive']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} data-sveltekit-reload aria-current={active==='groups'&&archiveView?'page':undefined} data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
          </div>
        </details>
      {/if}

      {#if firstTeamGroups || firstTeamTrials}
        <details class="admin-nav-disclosure"
          open={active==='trials'||(footballActive && !playerView && selectedOwner==='lefteria_fc')}
          data-testid="admin-first-team-navigation">
          <summary class="admin-nav-category" data-testid="admin-first-team-category">
            <PublicIcon name="shield" size={19}/><span>Πρώτη ομάδα</span><PublicIcon name="chevron" size={13}/>
          </summary>
          <div class="admin-nav-links">
            {#if firstTeamGroups}
              <a class="admin-nav-section" href="/admin/groups?organization_id=lefteria_fc" data-sveltekit-reload
                aria-current={active==='groups'&&selectedOwner==='lefteria_fc'&&!playerView?'page':undefined}
                data-testid="admin-first-team-direct">Ομάδες & τμήματα</a>

              {#if liveIds.has('territories')}
                <a class="admin-nav-tool" href="/admin/territories?organization_id=lefteria_fc" data-sveltekit-reload
                  aria-current={active==='territories'&&selectedOwner==='lefteria_fc'?'page':undefined}
                  data-testid="admin-first-team-territories-link">Αντίπαλοι & γήπεδα</a>
              {/if}
            {/if}
            {#if firstTeamTrials}
              <a class="admin-nav-tool" href="/admin/trials" aria-current={active==='trials'?'page':undefined}
                data-testid="admin-trials-link">Δοκιμαστικά</a>
            {/if}
          </div>
        </details>
      {/if}

      {#if academyGroups || academyCoachTools || academyDrills}
        <details class="admin-nav-disclosure"
          open={['drills','schedule','attendance'].includes(active)||(footballActive&&!playerView&&selectedOwner==='lefteria_fc_academy')}
          data-testid="admin-academy-navigation">
          <summary class="admin-nav-category" data-testid="admin-academy-category">
            <PublicIcon name="academy" size={19}/><span>Ακαδημία</span><PublicIcon name="chevron" size={13}/>
          </summary>
          <div class="admin-nav-links">
            {#if academyGroups}
              <a class="admin-nav-section" href="/admin/groups?organization_id=lefteria_fc_academy" data-sveltekit-reload
                aria-current={active==='groups'&&selectedOwner==='lefteria_fc_academy'&&!playerView?'page':undefined}
                data-testid="admin-groups-link">Τμήματα Ακαδημίας</a>

              {#if liveIds.has('territories')}
                <a class="admin-nav-tool" href="/admin/territories?organization_id=lefteria_fc_academy" data-sveltekit-reload
                  aria-current={active==='territories'&&selectedOwner==='lefteria_fc_academy'?'page':undefined}
                  data-testid="admin-territories-link">Πόλεις, τοποθεσίες & γήπεδα</a>
              {/if}
            {/if}
            {#each linksFor('finance',['site-finance']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} aria-current={isCurrentLink(link.href)?'page':undefined}
                data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
            {#if academyCoachTools}
              <a class="admin-nav-tool" href="/admin/schedule" aria-current={active==='schedule'?'page':undefined} data-testid="admin-coach-workspace-link">Τα τμήματά μου</a>
              <a class="admin-nav-tool" href="/admin/attendance" aria-current={active==='attendance'?'page':undefined}>Παρουσίες τμημάτων</a>
            {/if}
            {#if academyDrills}
              <a class="admin-nav-tool" href="/admin/drills" aria-current={active==='drills'?'page':undefined} data-testid="admin-drills-link">Βιβλιοθήκη ασκήσεων</a>
            {/if}
          </div>
        </details>
      {/if}

      {#if hasWebsite}
        <details class="admin-nav-disclosure"
          open={['pages','news','media','sponsors'].includes(active)}
          data-testid="admin-website-navigation">
          <summary class="admin-nav-category" data-testid="admin-website-category">
            <PublicIcon name="news" size={19}/><span>Ιστοσελίδα & περιεχόμενο</span><PublicIcon name="chevron" size={13}/>
          </summary>
          <div class="admin-nav-links">
            {#if liveIds.has('pages')}
              <a class="admin-nav-section" href="/admin/website-pages" aria-current={active==='pages'?'page':undefined}>
                Σελίδες & Visual Builder</a>
            {/if}
            {#if liveIds.has('news')}
              <a class="admin-nav-tool" href="/admin/news" aria-current={active==='news'&&page.url.pathname!=='/admin/fan-reels'?'page':undefined}
                data-testid="admin-news-link">Άρθρα & νέα</a>
              <a class="admin-nav-tool" href="/admin/fan-reels" aria-current={page.url.pathname==='/admin/fan-reels'?'page':undefined}>Επίσημα Reels</a>
            {/if}
            {#if liveIds.has('media')}
              <a class="admin-nav-tool" href="/admin/media" aria-current={active==='media'?'page':undefined}
                data-testid="admin-media-link">Εικόνες & αρχεία</a>
            {/if}
            {#if liveIds.has('sponsors')}
              <a class="admin-nav-tool" href="/admin/sponsors" aria-current={active==='sponsors'?'page':undefined}
                data-testid="admin-sponsors-link">Χορηγοί & συνεργάτες</a>
            {/if}
            <!-- Public club identity is configured in Settings, not repeated here. -->
          </div>
        </details>
      {/if}

      {#if liveIds.has('hub_editorial') || liveIds.has('hub_subscriptions') || liveIds.has('announcements') || liveIds.has('communications') || liveIds.has('fan_network') || liveIds.has('polls')}
        <details class="admin-nav-disclosure"
          open={['communications','announcements','hub','hub-subscriptions','polls'].includes(active)}
          data-testid="admin-member-app-navigation">
          <summary class="admin-nav-category" data-testid="admin-member-app-category">
            <PublicIcon name="phone" size={19}/><span>Εφαρμογή & HUB</span><PublicIcon name="chevron" size={13}/>
          </summary>
          <div class="admin-nav-links">
            {#if liveIds.has('communications')}
              <a class="admin-nav-section" href="/admin/communications"
                aria-current={active==='communications' && isCurrentLink('/admin/communications')?'page':undefined}
                data-testid="admin-communications-link">Επικοινωνία</a>
            {/if}
            {#if liveIds.has('announcements')}
              <a class="admin-nav-tool" href="/admin/announcements"
                aria-current={active==='announcements'?'page':undefined}
                data-testid="admin-announcements-link">Ανακοινώσεις</a>
            {/if}
            {#if liveIds.has('hub_editorial')}
              <a class="admin-nav-tool" href="/admin/hub" aria-current={isCurrentLink('/admin/hub')?'page':undefined}
                data-testid="admin-hub-link">Εκπαιδευτικό HUB & εγκρίσεις</a>
            {/if}
            {#each linksFor('app',['fan_network','hub-quizzes','polls']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} aria-current={isCurrentLink(link.href)?'page':undefined}
                data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
            {#if liveIds.has('hub_subscriptions')}
              <a class="admin-nav-tool" href="/admin/hub/subscriptions"
                aria-current={active==='hub-subscriptions'?'page':undefined}
                data-testid="admin-hub-subscriptions-link">Συνδρομές HUB</a>
            {/if}
          </div>
        </details>
      {/if}

      {#if liveIds.has('payabl')}
        <details class="admin-nav-disclosure" open={active==='finance'||isCurrentLink('/admin/settings/pos-vat')}
          data-testid="admin-commerce-navigation">
          <summary class="admin-nav-category" data-testid="admin-commerce-category">
            <PublicIcon name="scale" size={19}/><span>Οικονομικά</span><PublicIcon name="chevron" size={13}/>
          </summary>
          <div class="admin-nav-links">
            {#if liveIds.has('payabl')}
              <a class="admin-nav-section" href="/admin/finance" aria-current={active==='finance'&&(!currentTool||currentTool==='finance-overview')?'page':undefined}
                data-testid="admin-payabl-link">Οικονομική επισκόπηση</a>
              {#each linksFor('finance',['academy-fees','supplier-bills','supplier-payments','vat','provider']) as link (link.id)}
                <a class="admin-nav-tool" href={link.href} aria-current={isCurrentLink(link.href)?'page':undefined}
                  data-testid={'workspace-link-'+link.id}>{link.name}</a>
              {/each}
            {/if}

          </div>
        </details>
      {/if}

      {#if liveIds.has('staff') || liveIds.has('users') || liveIds.has('club') || linksFor('management',['providers','onboarding']).length}
        <details class="admin-nav-disclosure" open={['staff','users','club','onboarding','settings'].includes(active) && !isCurrentLink('/admin/settings/pos-vat')}>
          <summary class="admin-nav-category"><PublicIcon name="lock" size={19}/><span>Διαχείριση & ρυθμίσεις</span><PublicIcon name="chevron" size={13}/></summary>
          <div class="admin-nav-links">
            {#if liveIds.has('staff')}<a href="/admin/staff" aria-current={active==='staff'?'page':undefined}>Προσωπικό & προπονητές</a>{/if}
            {#if liveIds.has('users')}<a href="/admin/users" aria-current={active==='users'?'page':undefined}>Χρήστες & δικαιώματα</a>{/if}
            {#if liveIds.has('club')}<a href="/admin/club" aria-current={active==='club'?'page':undefined} data-testid="admin-club-link">Ταυτότητα συλλόγου</a>{/if}
            {#each linksFor('management',['providers','onboarding']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} aria-current={isCurrentLink(link.href)?'page':undefined}
                data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
          </div>
        </details>
      {/if}
      <!-- Settings remains the entry point for infrastructure and configuration. -->
      <a class="admin-nav-settings-home" href="/admin/settings"
        aria-current={isCurrentLink('/admin/settings')?'page':undefined}
        data-testid="admin-settings-link"><PublicIcon name="file" size={19}/> <span>Ρυθμίσεις & πρόσβαση</span></a>
      <div class="admin-site-links">
        <a class="admin-public-link" href="/" aria-label="Δημόσια ιστοσελίδα">Δημόσια ιστοσελίδα <PublicIcon name="external" size={15}/></a>
        <a class="admin-public-link" href="/app" aria-label="Εφαρμογή μελών">Εφαρμογή μελών <PublicIcon name="external" size={15}/></a>
      </div>
    </nav>
    {/snippet}
    {#if compactNavigation}
      <dialog id="admin-navigation" class="admin-drawer" bind:this={drawer} aria-labelledby="admin-drawer-title"
        onclick={dismissDrawer} onclose={() => {
          releaseDrawer();
          if (compactNavigation && document.activeElement === document.body) navigationToggle.focus();
        }}>
        <div class="admin-drawer-heading">
          <img src="/mobile/club-logo.png" alt="" width="44" height="44" />
          <h2 id="admin-drawer-title">Μενού</h2>
          <button type="button" aria-label="Κλείσιμο μενού" onclick={() => drawer?.close()}>
            <PublicIcon name="close" size={20}/>
          </button>
        </div>
        {@render workspaceNavigation()}
      </dialog>
    {:else}
      {@render workspaceNavigation()}
    {/if}
    <main class="admin-content" id="admin-main" tabindex="-1">{@render children()}</main>
  </div>
</div>
