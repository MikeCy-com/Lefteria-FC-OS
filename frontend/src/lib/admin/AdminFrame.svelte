<script lang="ts">
  import { page } from '$app/state';
  import { onMount, type Snippet } from 'svelte';
  import { lockPageScroll } from '../public/dialog-scroll.ts';
  import { footballNavigationFor } from './football-navigation.ts';
  import type { WebAdminSession } from './controller.ts';
  import PlayerXPanel from './PlayerXPanel.svelte';
  import AdminHealthCenter from './AdminHealthCenter.svelte';
  import {provideAdminInbox,useAdminInbox} from './admin-inbox.svelte.ts';
  import ZevMini from './ZevMini.svelte';
  import AdminInboxBell from './AdminInboxBell.svelte';
  import AdminProfilePhoto from './AdminProfilePhoto.svelte';
  import AdminToolSearch from './AdminToolSearch.svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import type { PublicIconName } from '../public/icon-types.ts';
  import { canViewFirstTeamTrials } from './trials-access.ts';
  import { adminSectionsFor } from './module-catalog.ts';
  import { workspaceDirectoryFor } from './workspace-directory.ts';
  import { currentWorkspaceDestination, workspaceLinkCurrent } from './workspace-navigation.ts';
  import { canOpenZev } from './zev-access.ts';
  import { ADMIN_ROLE_NAMES,isAdminRole,hasAdminPermission } from './permissions.ts';
  import { ADMIN_AREAS, type AdminWorkspaceId } from './workspace-areas.ts';

  let {user,active='account',busy=false,workspaceOwner=null,playerView=false,archiveView=false,onLogout,children}:{
    user:WebAdminSession['user'];
    active?:AdminWorkspaceId;
    busy?:boolean;workspaceOwner?:'lefteria_fc'|'lefteria_fc_academy'|null;playerView?:boolean;archiveView?:boolean;onLogout:()=>void;children:Snippet;
  }=$props();
  if(!useAdminInbox())provideAdminInbox(()=>user);
  const showHealth=$derived(['super_admin','manager'].includes(user.role)&&hasAdminPermission(user.permissions,'settings:read'));
  let navigationOpen = $state(false);
  let navigationToggle: HTMLButtonElement;
  let drawer = $state<HTMLDialogElement>();
  let compactNavigation = $state(false);
  let releaseScroll: (() => void) | undefined;
  let profileMenu: HTMLDetailsElement;
  let navigationHref=$state('');
  let filter = $state('');
  let matchCount = $state(0);
  let navigationSearch: HTMLInputElement;
  function dismissProfile(event: Event) {
    if (profileMenu?.open && event.target instanceof Node && !profileMenu.contains(event.target))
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
        const school = link.closest('[data-workspace-domain="education"]') ? ' Training Hub Football School' : '';
        link.hidden = !matches(category + ' ' + link.textContent + school);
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
    const syncLocation=()=>{navigationHref=window.location.href;drawer?.close();};
    syncLocation();
    window.addEventListener('hashchange',syncLocation);
    window.addEventListener('popstate',syncLocation);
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
      window.removeEventListener('hashchange',syncLocation);
      window.removeEventListener('popstate',syncLocation);
      compact.removeEventListener('change', syncViewport);
      releaseDrawer();
    };
  });

  $effect(() => {
    navigationHref=page.url.href;
    if (drawer?.open) drawer.close();
    filter = '';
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
    if (drawer?.open && event.code === 'KeyK' && (event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey) {
      if (event.target instanceof Element && event.target.closest('input,textarea,select,[contenteditable="true"]')) return;
      event.preventDefault();
      navigationSearch.focus();
      navigationSearch.select();
      return;
    }
    if (event.key !== 'Escape') return;
    if (profileMenu?.open && profileMenu.contains(event.target)) {
      profileMenu.open = false;
      profileMenu.querySelector('summary')?.focus();
    }
  }
  const roleName=$derived(isAdminRole(user.role)?ADMIN_ROLE_NAMES[user.role]:'—');
  const sections=$derived(adminSectionsFor(user));
  const zevAllowed=$derived(canOpenZev(user));
  const overviewHref=$derived(zevAllowed?'/admin?view=overview':'/admin');
  const workspaceAreas=$derived(active==='hub'||active==='hub-subscriptions'
    ?workspaceDirectoryFor(user,page.url.searchParams):workspaceDirectoryFor(user));
  // These three domains share the authorized directory used by search and
  // location breadcrumbs, on both the desktop rail and the compact drawer.
  const domains=$derived(workspaceAreas.filter(item=>['marketing','education','app'].includes(item.id)));
  const domainIcons:Record<string,PublicIconName>={marketing:'news',education:'academy',app:'phone'};
  const domainTestIds:Record<string,string>={marketing:'admin-marketing',education:'admin-education',app:'admin-member-app'};
  const linkTestIds:Record<string,string>={news:'admin-news-link',media:'admin-media-link',sponsors:'admin-sponsors-link',
    leads:'admin-marketing-leads-link',referrals:'admin-marketing-referrals-link',campaigns:'admin-marketing-campaigns-link',
    communications:'admin-communications-link',announcements:'admin-announcements-link',hub_editorial:'admin-hub-link',
    hub_subscriptions:'admin-hub-subscriptions-link','family-reports':'admin-coach-family-reports-link'};
  const navigationLocation=$derived.by(()=>{
    const url=new URL(navigationHref||page.url.href);
    // A settings-only account can still arrive through the original bare Hub URL.
    // Highlight the one panel the page resolves, without rewriting a bad hint.
    if(active==='hub'&&url.pathname==='/admin/hub'){
      const school=domains.find(domain=>domain.id==='education')?.links;
      const settings=school?.find(link=>link.id==='school-settings');
      if(settings&&!school?.some(link=>link.id==='hub_editorial')){
        const owners=url.searchParams.getAll('organization_id');
        if(!owners.length||(owners.length===1&&owners[0]==='lefteria_fc_academy'))return new URL(settings.href,url);
      }
    }
    if(workspaceOwner&&['groups','territories'].includes(active)&&!url.searchParams.has('organization_id'))
      url.searchParams.set('organization_id',workspaceOwner);
    if(active==='groups'&&archiveView){url.searchParams.set('view','archive');if(url.hash==='#archived-players')url.hash='';}
    return url;
  });
  const currentDestination=$derived(currentWorkspaceDestination(workspaceAreas,navigationLocation));
  const searchContext=$derived(JSON.stringify([user.id,user.role,[...user.permissions].sort(),user.organizations.map(org=>org.id).sort()]));
  function linksFor(area:string,ids:string[]) {
    return workspaceAreas.find(item=>item.id===area)?.links.filter(link=>ids.includes(link.id))??[];
  }
  const currentLink=(href:string)=>workspaceLinkCurrent(href,navigationLocation,workspaceAreas);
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
  const academyMethodology=$derived(workspaceAreas.find(area=>area.id==='football')?.links.some(link=>link.id==='academy-methodology')??false);
  const canManagePlayerCrm=$derived(academyGroups&&hasAdminPermission(user.permissions,'academy:write'));
  const canManageFirstTeamPlayers=$derived(firstTeamGroups&&user.role==='super_admin'&&hasAdminPermission(user.permissions,'teams:write'));
  const selectedOwner=$derived(workspaceOwner??user.organizations.find(org=>(org.id==='lefteria_fc'&&firstTeamGroups)||(org.id==='lefteria_fc_academy'&&academyGroups))?.id??null);
  const footballActive=$derived(['groups','territories','matches','evaluations','documents'].includes(active));
  const area=$derived(playerView ? ADMIN_AREAS['academy-office'] : ADMIN_AREAS[active]);
  const workspaceName=$derived(workspaceOwner && user.organizations.find(organization=>organization.id===workspaceOwner)?.name);
</script>

<svelte:window onkeydown={navigationKey} onpointerdown={dismissProfile} onfocusin={dismissProfile}
/>

{#if user.role==='school_manager'||page.url.pathname==='/admin/playerx'||page.url.pathname==='/admin/playerx/quizzes'}
  <PlayerXPanel {user} {busy} {onLogout}>{@render children()}</PlayerXPanel>
{:else}
<div class="admin-workspace" data-admin-workspace={active} data-admin-location={currentDestination?.link.id}>
  <a class="admin-skip" href={zevAllowed&&active==='account'?overviewHref+'#admin-main':'#admin-main'}>Μετάβαση στο περιεχόμενο</a>
  <a class="admin-brand" href="/admin" aria-label="Λευτεριά FC · Κέντρο διαχείρισης">
    <img src="/mobile/club-logo.png" alt="" width="36" height="42" />
    <span>Λευτεριά FC</span>
    {#if active==='account'}<span class="compact-title">Επισκόπηση</span>{/if}
  </a>
  <header class="admin-header">
    <button class="admin-navigation-toggle" type="button" aria-haspopup="dialog" aria-controls="admin-navigation" aria-expanded={navigationOpen}
      bind:this={navigationToggle} onclick={openDrawer}>
      <PublicIcon name={navigationOpen ? 'close' : 'menu'} size={21}/><span>Μενού</span>
    </button>
    <div class="admin-header-context">
      <span class="admin-header-title"><PublicIcon name={area.icon} size={20}/><span class="admin-location-copy">
        {#if currentDestination}<small>{currentDestination.area.name}</small>{/if}
        <strong data-testid="admin-current-location">{currentDestination?.link.name??area.title}</strong>
      </span></span>
      {#if workspaceName}<span class="admin-header-scope">{workspaceName}</span>{/if}
    </div>
    <div class="admin-actions">
      <AdminToolSearch areas={workspaceAreas} location={navigationLocation.href} contextKey={searchContext} {busy}
        onOpen={()=>{profileMenu.open=false;}}/>
      {#if showHealth}<AdminHealthCenter onOpen={()=>{profileMenu.open=false;}}/>{/if}
      {#if user.role!=='footvers_manager'}<AdminInboxBell onOpen={()=>{profileMenu.open=false;}}/>{/if}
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
          {#if user.role==='footvers_manager'}<a href="/footvers-admin">Διαχείριση FootVers</a>
          {:else}<a href="/admin/settings" data-testid="admin-settings-header-link">Ρυθμίσεις</a>{/if}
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
        Αναζήτηση στο μενού
        <PublicIcon name="search" size={16}/>
        <input type="search" aria-label="Αναζήτηση στο μενού" placeholder="π.χ. Ομάδες"
          autocomplete="off" bind:this={navigationSearch} bind:value={filter} onkeydown={menuSearchKey} />
      </label>
      <div class="admin-navigation-heading" role="status">
        {filter.trim() ? (matchCount ? 'Αποτελέσματα · ' + matchCount : 'Δεν βρέθηκαν επιλογές') : 'Χώροι εργασίας'}
      </div>
      <!-- Only the work areas are visible by default. A native disclosure
           reveals one flat level of real, permission-scoped destinations.
           Group operations remain embedded inside the selected group. -->
      {#if zevAllowed}
        <a class="admin-nav-home" href="/admin/zev" data-testid="admin-zev-entry" aria-current={active==='zev'?'page':undefined}>
          <PublicIcon name="zap" size={19}/> <span>Catreen · ZEV</span>
        </a>
      {/if}
      <a class="admin-nav-home" href={overviewHref} data-testid="admin-overview-entry" aria-current={active==='account'?'page':undefined}>
        <PublicIcon name="home" size={19}/> <span>Επισκόπηση</span>
      </a>
      {#if canManagePlayerCrm || canManageFirstTeamPlayers || liveIds.has('registrations')}
        <details class="admin-nav-disclosure" open={active==='academy-office'||(active==='groups'&&playerView)}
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
            {#each linksFor('crm',['archive']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} data-sveltekit-reload aria-current={active==='groups'&&archiveView?'page':undefined} data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
          </div>
        </details>
      {/if}

      {#if firstTeamGroups || firstTeamTrials || liveIds.has('published_fixtures')}
        <details class="admin-nav-disclosure"
          open={active==='trials'||currentDestination?.link.id==='published_fixtures'||(footballActive && !playerView && selectedOwner==='lefteria_fc')}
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
                  aria-current={active==='territories'&&selectedOwner==='lefteria_fc'?currentLink('/admin/territories?organization_id=lefteria_fc'):undefined}
                  data-testid="admin-first-team-territories-link">Αντίπαλοι & γήπεδα</a>
              {/if}
            {/if}
            {#each linksFor('football',['published_fixtures']) as link (link.id)}
              <a class="admin-nav-section" href={link.href} aria-current={currentLink(link.href)}>{link.name}</a>
            {/each}
            {#if firstTeamTrials}
              <a class="admin-nav-tool" href="/admin/trials" aria-current={active==='trials'?'page':undefined}
                data-testid="admin-trials-link">Δοκιμαστικά</a>
            {/if}
          </div>
        </details>
      {/if}

      {#if academyGroups || academyCoachTools || academyDrills || academyMethodology}
        <details class="admin-nav-disclosure"
          open={['drills','schedule','attendance','academy-methodology'].includes(active)||(footballActive&&!playerView&&selectedOwner==='lefteria_fc_academy'&&currentDestination?.area.id!=='finance')}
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
                  aria-current={active==='territories'&&selectedOwner==='lefteria_fc_academy'&&currentDestination?.area.id!=='finance'?currentLink('/admin/territories?organization_id=lefteria_fc_academy'):undefined}
                  data-testid="admin-territories-link">Πόλεις, τοποθεσίες & γήπεδα</a>
              {/if}
            {/if}
            {#if academyGroups && (academyDrills || academyMethodology || academyCoachTools)}
              <span class="admin-nav-group-label">Προπόνηση</span>
            {/if}
            {#each linksFor('football',['schedule']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} aria-current={currentLink(link.href)}
                data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
            {#if academyCoachTools}
              <a class="admin-nav-tool" href="/admin/schedule" aria-current={active==='schedule'?'page':undefined} data-testid="admin-coach-workspace-link">Τα τμήματά μου</a>
              {#if linksFor('football',['attendance']).length}
                <a class="admin-nav-tool" href="/admin/attendance" aria-current={active==='attendance'?'page':undefined}>Παρουσίες τμημάτων</a>
              {/if}
            {/if}
            {#if academyDrills}
              <a class="admin-nav-tool" href="/admin/drills" aria-current={active==='drills'?'page':undefined} data-testid="admin-drills-link">Βιβλιοθήκη ασκήσεων</a>
            {/if}
            {#each linksFor('football',['academy-methodology']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} aria-current={currentLink(link.href)} data-testid="workspace-link-academy-methodology">{link.name}</a>
            {/each}
          </div>
        </details>
      {/if}

      {#each domains as domain (domain.id)}
        <details class="admin-nav-disclosure"
          open={currentDestination?.area.id===domain.id}
          data-workspace-domain={domain.id} data-testid={domainTestIds[domain.id]+'-navigation'}>
          <summary class="admin-nav-category" data-testid={domainTestIds[domain.id]+'-category'}>
            <PublicIcon name={domainIcons[domain.id]} size={19}/><span>{domain.name}</span><PublicIcon name="chevron" size={13}/>
          </summary>
          <div class="admin-nav-links">
            {#each domain.links as link,index (link.id)}
              {#if domain.id==='marketing' && index===0 && ['pages','news','media','sponsors'].includes(link.id)}
                <span class="admin-nav-group-label">Ιστοσελίδα</span>
              {:else if domain.id==='marketing' && link.id===domain.links.find(item=>['campaigns','leads','referrals','website_contact'].includes(item.id))?.id}
                <span class="admin-nav-group-label">Καμπάνιες & επαφές</span>
              {/if}
              <a class={index===0?'admin-nav-section':'admin-nav-tool'} href={link.href} aria-current={currentLink(link.href)}
                data-testid={linkTestIds[link.id]??'workspace-link-'+link.id}>{link.name}</a>
            {/each}
          </div>
        </details>
      {/each}

      {#if liveIds.has('payabl') || linksFor('finance',['footvers','site-finance']).length}
        <details class="admin-nav-disclosure" open={active==='finance'||currentDestination?.area.id==='finance'}
          data-testid="admin-commerce-navigation">
          <summary class="admin-nav-category" data-testid="admin-commerce-category">
            <PublicIcon name="scale" size={19}/><span>Οικονομικά</span><PublicIcon name="chevron" size={13}/>
          </summary>
          <div class="admin-nav-links">
            {#if liveIds.has('payabl')}
              <a class="admin-nav-section" href="/admin/finance" aria-current={currentLink('/admin/finance')}
                data-testid="admin-payabl-link">Οικονομική επισκόπηση</a>
              {#each linksFor('finance',['academy-fees','supplier-bills','supplier-payments','vat','provider']) as link (link.id)}
                <a class="admin-nav-tool" href={link.href} aria-current={currentLink(link.href)}
                  data-testid={'workspace-link-'+link.id}>{link.name}</a>
              {/each}
            {/if}
            {#each linksFor('finance',['footvers','site-finance']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} aria-current={currentLink(link.href)}
                data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
          </div>
        </details>
      {/if}

      {#if liveIds.has('products') || liveIds.has('registers')}
        <details class="admin-nav-disclosure" open={active==='pos'||active==='shop-images'} data-testid="admin-pos-navigation">
          <summary class="admin-nav-category"><PublicIcon name="bag" size={19}/><span>POS & Κατάστημα</span><PublicIcon name="chevron" size={13}/></summary>
          <div class="admin-nav-links">
            <a class="admin-nav-section" href="/admin/pos" aria-current={currentLink('/admin/pos')}
              data-testid="admin-pos-link">{user.role === 'cashier' ? 'Το ταμείο μου' : 'POS'}</a>
            {#each linksFor('pos',['pos-install','pos-catalog','shop-images','pos-sites','pos-shifts','pos-stock']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} aria-current={currentLink(link.href)}
                data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
          </div>
        </details>
      {/if}

      {#if liveIds.has('staff') || liveIds.has('users') || liveIds.has('club') || linksFor('management',['providers','onboarding']).length}
        <details class="admin-nav-disclosure" open={['staff','users','club','onboarding','settings'].includes(active)&&currentDestination?.area.id!=='finance'}>
          <summary class="admin-nav-category"><PublicIcon name="lock" size={19}/><span>Διοίκηση συλλόγου</span><PublicIcon name="chevron" size={13}/></summary>
          <div class="admin-nav-links">
            {#if liveIds.has('staff')}<a href="/admin/staff" aria-current={active==='staff'?'page':undefined}>Προσωπικό & προπονητές</a>{/if}
            {#if liveIds.has('users')}<a href="/admin/users" aria-current={active==='users'?'page':undefined}>Χρήστες & δικαιώματα</a>{/if}
            {#if liveIds.has('club')}<a href="/admin/club" aria-current={active==='club'?'page':undefined} data-testid="admin-club-link">Ταυτότητα συλλόγου</a>{/if}
            {#each linksFor('management',['providers','onboarding']) as link (link.id)}
              <a class="admin-nav-tool" href={link.href} aria-current={currentLink(link.href)}
                data-testid={'workspace-link-'+link.id}>{link.name}</a>
            {/each}
          </div>
        </details>
      {/if}
      <!-- Settings remains the entry point for infrastructure and configuration. -->
      <a class="admin-nav-settings-home" href="/admin/settings"
        aria-current={currentLink('/admin/settings')}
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
          <div><h2 id="admin-drawer-title">Πλοήγηση</h2><p class="admin-drawer-location">{currentDestination?.link.name??area.title}</p></div>
          <button type="button" aria-label="Κλείσιμο μενού" onclick={() => drawer?.close()}>
            <PublicIcon name="close" size={20}/>
          </button>
        </div>
        {@render workspaceNavigation()}
        {#if zevAllowed&&navigationOpen}<ZevMini beforeOpen={()=>drawer?.close()}/>{/if}
      </dialog>
      {#if zevAllowed&&!navigationOpen}<div class="catreen-mobile-anchor"><ZevMini/></div>{/if}
    {:else}
      {#if zevAllowed}
        <div class="admin-navigation-rail">{@render workspaceNavigation()}<ZevMini/></div>
      {:else}{@render workspaceNavigation()}{/if}
    {/if}
    <main class="admin-content" id="admin-main" tabindex="-1">{@render children()}</main>
  </div>
</div>

{/if}
