<script lang="ts">
  import type { Snippet } from 'svelte';
  import { footballNavigationFor } from './football-navigation.ts';
  import type { WebAdminSession } from './controller.ts';
  import AdminProfilePhoto from './AdminProfilePhoto.svelte';
  import { canViewFirstTeamTrials } from './trials-access.ts';
  import { adminSectionsFor } from './module-catalog.ts';
  import { ADMIN_ROLE_NAMES,isAdminRole,hasAdminPermission } from './permissions.ts';

  let {user,active='account',busy=false,workspaceOwner=null,playerView=false,onLogout,children}:{
    user:WebAdminSession['user'];
    active?:'drills'|'account'|'profile'|'settings'|'club'|'news'|'pos'|'trials'|'groups'|'announcements'|'communications'|
      'onboarding'|'leads'|'finance'|'attendance'|'evaluations'|'documents'|'academy-office'|
      'schedule'|'hub'|'hub-subscriptions'|'matches'|'staff'|'users'|'territories'|'pages'|'media'|'sponsors'|'polls';
    busy?:boolean;workspaceOwner?:'lefteria_fc'|'lefteria_fc_academy'|null;playerView?:boolean;onLogout:()=>void;children:Snippet;
  }=$props();
  const roleName=$derived(isAdminRole(user.role)?ADMIN_ROLE_NAMES[user.role]:'—');
  const sections=$derived(adminSectionsFor(user));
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
  // The club profile is reachable from Settings. An editorial menu is shown
  // only when it contains at least one real, authorized editorial destination.
  const hasWebsite=$derived(liveIds.has('pages')||liveIds.has('news')||liveIds.has('media')||liveIds.has('sponsors'));
</script>

<div class="admin-workspace">
  <a class="admin-skip" href="#admin-main">Μετάβαση στο περιεχόμενο</a>
  <header class="admin-header">
    <a class="admin-brand" href="/admin" aria-label="Λευτεριά FC · Κέντρο διαχείρισης">
      <img src="/mobile/club-logo.png" alt="" width="42" height="48"/>
      <span>ΛΕΥΤΕΡΙΑ FC <small>OS</small></span>
    </a>
    <div class="admin-actions">
      <a class="admin-public-link" href="/" aria-label="Δημόσια ιστοσελίδα">Ιστοσελίδα <span aria-hidden="true">↗</span></a>
      <a class="admin-public-link" href="/app" aria-label="Εφαρμογή μελών">Εφαρμογή <span aria-hidden="true">↗</span></a>
      <details class="admin-profile-menu" data-testid="admin-profile-menu">
        <summary aria-label="Άνοιγμα προφίλ λογαριασμού" data-testid="admin-profile-menu-toggle">
          <AdminProfilePhoto actorId={user.id} {initials}/>
          <span class="admin-profile-menu-text"><strong>{user.name || user.username}</strong><small>{roleName}</small></span>
          <span aria-hidden="true">⌄</span>
        </summary>
        <div class="admin-profile-dropdown" role="group" aria-label="Λογαριασμός διαχειριστή">
          <p class="admin-profile-dropdown-name">{user.name || user.username}<small>{roleName}</small></p>
          <a href="/admin/profile" data-testid="admin-profile-link">Το προφίλ μου</a>
          <a href="/admin/profile#security">Ασφάλεια & σύνδεση</a>
          <a href="/admin/profile#access" data-testid="admin-my-access-link">Οι αναθέσεις & τα δικαιώματά μου</a>
          <a href="/admin/settings" data-testid="admin-settings-header-link">Ρυθμίσεις</a>
          <button type="button" disabled={busy} onclick={onLogout} data-testid="admin-logout">Αποσύνδεση</button>
        </div>
      </details>
    </div>
  </header>
  <div class="admin-workspace-body">
    <nav class="admin-sidebar" aria-label="Διαχείριση συλλόγου" data-testid="admin-structured-navigation">
      <!-- Only the work areas are visible by default. A native disclosure
           reveals one flat level of real, permission-scoped destinations.
           Group operations remain embedded inside the selected group. -->
      <a class="admin-nav-home" href="/admin" aria-current={active==='account'?'page':undefined}>Πίνακας</a>
      {#if liveIds.has('products') || liveIds.has('registers')}
        <a class="admin-nav-home" href="/admin/pos" aria-current={active==='pos'?'page':undefined}
          data-testid="admin-pos-link">{user.role === 'cashier' ? 'Το ταμείο μου' : 'POS'}</a>
      {/if}

      {#if canManagePlayerCrm || canManageFirstTeamPlayers || liveIds.has('registrations') || liveIds.has('leads')}
        <details class="admin-nav-disclosure" open={['academy-office','leads'].includes(active)||(active==='groups'&&playerView)}
          data-testid="admin-crm-navigation">
          <summary class="admin-nav-category" data-testid="admin-crm-category">
            CRM · Παίκτες & εγγραφές <span aria-hidden="true">⌄</span>
          </summary>
          <div class="admin-nav-links">
              {#if canManagePlayerCrm}
                <a class="admin-nav-tool" href="/admin/groups?organization_id=lefteria_fc_academy&view=players" data-sveltekit-reload
                  aria-current={active==='groups'&&selectedOwner==='lefteria_fc_academy'&&playerView?'page':undefined}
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
                data-testid="admin-crm-leads-link">Ενδιαφερόμενοι</a>
            {/if}
          </div>
        </details>
      {/if}

      {#if firstTeamGroups || firstTeamTrials}
        <details class="admin-nav-disclosure"
          open={active==='trials'||(footballActive && !playerView && selectedOwner==='lefteria_fc')}
          data-testid="admin-first-team-navigation">
          <summary class="admin-nav-category" data-testid="admin-first-team-category">
            Πρώτη ομάδα <span aria-hidden="true">⌄</span>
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
            Ακαδημία <span aria-hidden="true">⌄</span>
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
            Ιστοσελίδα <span aria-hidden="true">⌄</span>
          </summary>
          <div class="admin-nav-links">
            {#if liveIds.has('pages')}
              <a class="admin-nav-section" href="/admin/website-pages" aria-current={active==='pages'?'page':undefined}>
                Σελίδες & Visual Builder</a>
            {/if}
            {#if liveIds.has('news')}
              <a class="admin-nav-tool" href="/admin/news" aria-current={active==='news'?'page':undefined}
                data-testid="admin-news-link">Άρθρα & νέα</a>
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

      {#if liveIds.has('hub_editorial') || liveIds.has('hub_subscriptions') || liveIds.has('announcements') || liveIds.has('communications')}
        <details class="admin-nav-disclosure"
          open={['communications','announcements','hub','hub-subscriptions'].includes(active)}
          data-testid="admin-member-app-navigation">
          <summary class="admin-nav-category" data-testid="admin-member-app-category">
            Εφαρμογή & HUB <span aria-hidden="true">⌄</span>
          </summary>
          <div class="admin-nav-links">
            {#if liveIds.has('communications')}
              <a class="admin-nav-section" href="/admin/communications"
                aria-current={active==='communications'?'page':undefined}
                data-testid="admin-communications-link">Επικοινωνία</a>
            {/if}
            {#if liveIds.has('announcements')}
              <a class="admin-nav-tool" href="/admin/announcements"
                aria-current={active==='announcements'?'page':undefined}
                data-testid="admin-announcements-link">Ανακοινώσεις</a>
            {/if}
            {#if liveIds.has('hub_editorial')}
              <a class="admin-nav-tool" href="/admin/hub" aria-current={active==='hub'?'page':undefined}
                data-testid="admin-hub-link">Εκπαιδευτικό HUB & εγκρίσεις</a>
            {/if}
            {#if liveIds.has('hub_subscriptions')}
              <a class="admin-nav-tool" href="/admin/hub/subscriptions"
                aria-current={active==='hub-subscriptions'?'page':undefined}
                data-testid="admin-hub-subscriptions-link">Συνδρομές HUB</a>
            {/if}
          </div>
        </details>
      {/if}

      {#if liveIds.has('payabl')}
        <details class="admin-nav-disclosure" open={active==='finance'}
          data-testid="admin-commerce-navigation">
          <summary class="admin-nav-category" data-testid="admin-commerce-category">
            Οικονομικά <span aria-hidden="true">⌄</span>
          </summary>
          <div class="admin-nav-links">
            {#if liveIds.has('payabl')}
              <a class="admin-nav-section" href="/admin/finance" aria-current={active==='finance'?'page':undefined}
                data-testid="admin-payabl-link">Χρεώσεις & εισπράξεις</a>
            {/if}

          </div>
        </details>
      {/if}

      {#if liveIds.has('staff') || liveIds.has('users') || liveIds.has('club')}
        <details class="admin-nav-disclosure" open={['staff','users','club'].includes(active)}>
          <summary class="admin-nav-category">Διαχείριση <span aria-hidden="true">⌄</span></summary>
          <div class="admin-nav-links">
            {#if liveIds.has('staff')}<a href="/admin/staff" aria-current={active==='staff'?'page':undefined}>Προσωπικό & προπονητές</a>{/if}
            {#if liveIds.has('users')}<a href="/admin/users" aria-current={active==='users'?'page':undefined}>Χρήστες & δικαιώματα</a>{/if}
            {#if liveIds.has('club')}<a href="/admin/club" aria-current={active==='club'?'page':undefined}>Ταυτότητα συλλόγου</a>{/if}
          </div>
        </details>
      {/if}
      <!-- Settings remains the entry point for infrastructure and configuration. -->
      <a class="admin-nav-settings-home" href="/admin/settings"
        aria-current={['settings','club','staff','users','onboarding'].includes(active)?'page':undefined}
        data-testid="admin-settings-link">Ρυθμίσεις & πρόσβαση</a>
    </nav>
    <main class="admin-content" id="admin-main" tabindex="-1">{@render children()}</main>
  </div>
</div>
