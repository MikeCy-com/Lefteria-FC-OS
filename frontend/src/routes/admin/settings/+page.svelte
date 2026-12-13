<script lang="ts">
  import {getContext} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import {adminSectionsFor} from '../../../lib/admin/module-catalog.ts';
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  const granted=$derived($auth.session?.user.organizations ?? []);
  const organizations=$derived(granted.filter(o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'));
  const canClub=$derived(Boolean($auth.session && hasAdminPermission($auth.session.user.permissions,'settings:read') && granted.length));
  const canTerritories=$derived(Boolean($auth.session && ['manager','super_admin'].includes($auth.session.user.role) &&
    (hasAdminPermission($auth.session.user.permissions,'academy:read') && granted.some(x=>x.id==='lefteria_fc_academy') ||
     hasAdminPermission($auth.session.user.permissions,'teams:read') && granted.some(x=>x.id==='lefteria_fc'))));
  const canStaff=$derived(Boolean($auth.session && ['manager','super_admin'].includes($auth.session.user.role) &&
    (hasAdminPermission($auth.session.user.permissions,'academy:write') && granted.some(x=>x.id==='lefteria_fc_academy') ||
     hasAdminPermission($auth.session.user.permissions,'teams:write') && granted.some(x=>x.id==='lefteria_fc'))));
  const canUsers=$derived($auth.session?.user.role==='super_admin' &&
    hasAdminPermission($auth.session.user.permissions,'users:read'));
  const canPages=$derived(Boolean($auth.session && adminSectionsFor($auth.session.user)
    .some(section=>section.modules.some(module=>module.id==='pages'&&module.status==='live'))));
  const canOnboard=$derived(Boolean($auth.session && adminSectionsFor($auth.session.user)
    .some(section=>section.modules.some(module=>module.id==='onboarding'&&module.status==='live'))));
  let sectionSelect=$state<HTMLSelectElement>();
  function jumpToSection(select:HTMLSelectElement){
    const target=document.getElementById(select.value);
    if(!target)return;
    target.focus({preventScroll:true});
    target.scrollIntoView({block:'start'});
    select.value='';
  }
</script>
<svelte:head><title>Ρυθμίσεις | Λευτεριά FC OS</title></svelte:head>
{#if $auth.status==='authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="settings" busy={$auth.busy}
    onLogout={()=>void auth.logout()}>
    <div class="admin-settings-home" data-testid="admin-settings-home">
      <header class="admin-page-heading">
        <div>
          <p class="admin-eyebrow">ΟΡΓΑΝΩΣΗ · ΠΡΟΣΒΑΣΗ</p>
          <h1>Ρυθμίσεις συλλόγου</h1>
        </div>
        <form class="settings-jump" onsubmit={event=>{event.preventDefault();if(sectionSelect)jumpToSection(sectionSelect);}}>
          <label for="settings-section">Μετάβαση σε ενότητα</label>
          <select id="settings-section" required data-testid="admin-settings-jump" bind:this={sectionSelect}>
            <option value="">Επιλογή ενότητας…</option>
            {#if organizations.length}<option value="organization-settings">Οι οργανισμοί μου</option>{/if}
            {#if canClub}<option value="website-settings">Ταυτότητα & ιστοσελίδα</option>{/if}
            {#if canTerritories}<option value="football-settings">Τοποθεσίες & ομάδες</option>{/if}
            {#if canStaff || canUsers}<option value="access-settings">Χρήστες & αναθέσεις</option>{/if}
            {#if $auth.session.user.role==='super_admin'}
              {#if organizations.length}<option value="social-settings">Κοινωνικά δίκτυα</option>{/if}
              <option value="integration-settings">SMS / OTP & πληρωμές</option>
            {/if}
            {#if canOnboard}<option value="help-settings">Οδηγός διαχειριστή</option>{/if}
            <option value="personal-settings">Προφίλ & ασφάλεια</option>
          </select>
          <button type="submit" class="admin-primary" aria-label="Μετάβαση στην επιλεγμένη ενότητα">→</button>
        </form>
      </header>
      <div class="admin-settings-grid">
        {#if organizations.length}
          <section class="admin-panel" id="organization-settings" tabindex="-1" data-testid="admin-organization-settings">
            <p class="admin-eyebrow">ΟΡΓΑΝΙΣΜΟΙ · ΠΡΟΣΒΑΣΗ</p>
            <h2>Οι οργανισμοί μου</h2>
            <ul class="admin-organization-list" aria-label="Οργανισμοί με εξουσιοδοτημένη πρόσβαση">
              {#each organizations as org (org.id)}
                <li><strong>{org.name}</strong><small>{org.id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</small></li>
              {/each}
            </ul>
          </section>
        {/if}
        {#if canClub}
          <section class="admin-panel" id="website-settings" tabindex="-1">
            <p class="admin-eyebrow">ΙΣΤΟΣΕΛΙΔΑ</p>
            <h2>Ταυτότητα & στοιχεία οργανισμών</h2>
            <a class="admin-settings-link" href="/admin/club" data-testid="admin-settings-club">
              Επεξεργασία λογότυπου & επαφών <span aria-hidden="true">↗</span></a>
            {#if canPages}<a class="admin-settings-link" href="/admin/website-pages">
              Δημόσιες σελίδες & παρουσίαση <span aria-hidden="true">↗</span></a>{/if}
          </section>
        {/if}
        {#if canTerritories}
          <section class="admin-panel" id="football-settings" tabindex="-1">
            <p class="admin-eyebrow">ΟΡΓΑΝΩΣΗ · ΥΠΟΔΟΜΕΣ</p>
            <h2>Πόλεις, τοποθεσίες & εγκαταστάσεις</h2>
            <a class="admin-settings-link" href="/admin/territories" data-testid="admin-settings-territories">Άνοιγμα διαχείρισης υποδομών <span aria-hidden="true">↗</span></a>
            <a class="admin-settings-link" href="/admin/groups">Ομάδες & τμήματα <span aria-hidden="true">↗</span></a>
          </section>
        {/if}
        {#if canStaff || canUsers}
          <section class="admin-panel" id="access-settings" tabindex="-1">
            <p class="admin-eyebrow">ΡΟΛΟΙ & ΠΡΟΣΒΑΣΗ</p><h2>Χρήστες & αναθέσεις</h2>
            {#if canStaff}<a class="admin-settings-link" href="/admin/staff">Προσωπικό & προπονητές <span aria-hidden="true">↗</span></a>{/if}
            {#if canUsers}
              <a class="admin-settings-link" href="/admin/users">Χρήστες & δικαιώματα <span aria-hidden="true">↗</span></a>
              <a class="admin-settings-link" href="/admin/users?new=1"
                data-testid="admin-settings-new-user">Νέος χρήστης & ρόλος <span aria-hidden="true">＋</span></a>
              <details><summary>Ασφάλεια αλλαγής ρόλου</summary><p class="admin-settings-note">Ο Super Admin μπορεί να αλλάζει ρόλο αφού αφαιρεθούν οι αναθέσεις πόλης, τοποθεσίας, ομάδας, προσωπικού και οι ενεργές βάρδιες POS. Η αλλαγή ανακαλεί τις ενεργές συνεδρίες.</p></details>
            {/if}
          </section>
        {/if}
        {#if $auth.session.user.role==='super_admin'&&organizations.length}
          <section class="admin-panel" id="social-settings" tabindex="-1" data-testid="admin-social-settings-entry">
            <p class="admin-eyebrow">MARKETING · ΔΙΑΣΥΝΔΕΣΕΙΣ</p>
            <h2>Κοινωνικά δίκτυα</h2>
            <a class="admin-settings-link" href="/admin/settings/social">Σύνδεση λογαριασμών ανά οργανισμό <span aria-hidden="true">↗</span></a>
          </section>
        {/if}
        {#if $auth.session.user.role==='super_admin'}
          <section class="admin-panel" id="integration-settings" tabindex="-1" data-testid="admin-provider-settings-entry">
            <p class="admin-eyebrow">ΔΙΑΣΥΝΔΕΣΕΙΣ · ΠΑΡΟΧΟΙ</p>
            <h2>SMS / OTP & Πληρωμές</h2>
            <a class="admin-settings-link" href="/admin/settings/providers"
              data-testid="admin-settings-provider-link">Άνοιγμα ρυθμίσεων παρόχων <span aria-hidden="true">↗</span></a>
            <p class="admin-settings-note">Δεν ενεργοποιούνται πραγματικά SMS ή πληρωμές από αυτόν τον σύνδεσμο.</p>
          </section>
        {/if}
        {#if canOnboard}
          <section class="admin-panel" id="help-settings" tabindex="-1" data-testid="admin-settings-onboarding">
            <p class="admin-eyebrow">ΠΡΩΤΗ ΧΡΗΣΗ · ΛΕΙΤΟΥΡΓΙΕΣ</p>
            <h2>Οδηγός διαχειριστή</h2>
            <a class="admin-settings-link" href="/admin/onboarding" data-testid="admin-settings-guide">Οδηγός πρώτης χρήσης <span aria-hidden="true">↗</span></a>
          </section>
        {/if}
        <section class="admin-panel" id="personal-settings" tabindex="-1">
          <p class="admin-eyebrow">ΠΡΟΣΩΠΙΚΑ</p><h2>Προφίλ & ασφάλεια</h2>
          <p>Τα στοιχεία του δικού σας λογαριασμού δεν εμφανίζονται στον πίνακα εργασιών.</p>
          <a class="admin-settings-link" href="/admin/profile">Άνοιγμα προσωπικού προφίλ <span aria-hidden="true">↗</span></a>
        </section>
      </div>
    </div>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
<style>
  .admin-settings-home{display:grid;width:100%;min-width:0}
  .admin-settings-home header{gap:14px}
  .settings-jump{display:grid;grid-template-columns:minmax(0,1fr) 44px;gap:6px;width:min(100%,22rem);font-size:.875rem;margin:0}
  .settings-jump label{grid-column:1/-1}
  .settings-jump button{font-size:1.125rem;padding:0}
  .admin-settings-home header h1{margin:0}
  .admin-settings-grid{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px}
  .admin-settings-home .admin-settings-grid .admin-panel{margin:0;display:grid;gap:9px;align-content:start;scroll-margin-block-start:calc(var(--admin-header-height) + 18px);border-block-start:2px solid var(--admin-accent-border)}
  .admin-settings-grid .admin-panel:focus{outline:2px solid var(--admin-gold);outline-offset:3px}
  .admin-settings-grid summary{cursor:pointer;min-height:44px;padding:12px 0;color:var(--admin-muted)}
  .admin-settings-grid summary::marker{color:var(--admin-gold)}
  .admin-settings-grid .admin-panel .admin-eyebrow{color:var(--admin-gold)}
  .admin-settings-grid h2{margin:0}
  .admin-settings-grid p{margin:0;line-height:1.55;color:var(--admin-muted)}
  .admin-settings-grid .admin-settings-link{display:flex;align-items:center;justify-content:space-between;gap:12px;
    min-height:44px;padding:7px 3px;border-block-start:1px solid var(--admin-line);
    color:var(--admin-text);text-decoration:none;font-weight:600;background:transparent}
  .admin-settings-link span{color:var(--admin-accent)}
  .admin-settings-link:focus-visible{outline:3px solid var(--admin-accent-border);outline-offset:2px}
  .admin-settings-link:hover{border-color:var(--admin-accent-border);background:var(--admin-tint)}
  .admin-settings-note{font-size:12px!important;color:var(--admin-muted)!important}
  .admin-organization-list{list-style:none;padding:0;margin:0;display:grid;gap:8px}
  .admin-organization-list li{display:flex;justify-content:space-between;gap:12px;flex-wrap:wrap;
    padding:10px;border:1px solid var(--admin-line);background:var(--admin-ink);overflow-wrap:anywhere}
  .admin-organization-list strong{font-weight:750}
  .admin-organization-list small{color:var(--admin-accent);font-size:12px}
  @media(max-width:800px){.admin-settings-grid{grid-template-columns:1fr}}
  @media(min-width:1500px){.admin-settings-grid{grid-template-columns:repeat(3,minmax(0,1fr))}}
</style>
