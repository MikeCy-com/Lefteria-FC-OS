<script lang="ts">
  import type {WebAdminSession} from './controller.ts';
  import {hasAdminPermission} from './permissions.ts';
  import AdminFrame from './AdminFrame.svelte';
  import AdminClubMetrics from './AdminClubMetrics.svelte';
  import AdminRoleWorkboard from './AdminRoleWorkboard.svelte';
  import PublicIcon from '../public/PublicIcon.svelte';
  import {adminRoleActions} from './admin-role-workflows.ts';
  import {adminOrganizationsFor} from './admin-organization.ts';

  let {session,busy=false,onLogout,onRefresh}:{
    session:WebAdminSession;busy?:boolean;onLogout:()=>void;onRefresh:()=>void;
  }=$props();
  const user=$derived(session.user);
  const availableTasks=$derived(adminRoleActions(user));
  const canSeeOverviewMetrics=$derived(
    ['teams:read','academy:read','news:read'].some(permission=>
      hasAdminPermission(user.permissions,permission)) ||
    (['manager','super_admin'].includes(user.role) &&
      hasAdminPermission(user.permissions,'marketing:read') &&
      user.organizations.some(org=>org.id==='lefteria_fc_academy'))
  );
</script>

<AdminFrame {user} {busy} {onLogout}>
  <div class="admin-dashboard-top" data-testid="admin-dashboard-heading">
    <h1>Επισκόπηση</h1>
    <button type="button" class="admin-secondary" disabled={busy}
      onclick={onRefresh} data-testid="admin-dashboard-refresh"><span aria-hidden="true">↻</span> Ανανέωση</button>
  </div>
  <div class="admin-dashboard-body" class:with-metrics={canSeeOverviewMetrics}>
    <AdminRoleWorkboard {user}/>
    {#if canSeeOverviewMetrics}
      <section class="admin-dashboard-metrics" aria-label="Επιβεβαιωμένα στοιχεία οργανισμών">
        <header class="admin-dashboard-metrics-title"><PublicIcon name="file" size={20}/><h2>Στοιχεία οργανισμών</h2></header>
        <div class="admin-dashboard-metrics-list">
          {#each adminOrganizationsFor(user) as organization (organization)}
            <AdminClubMetrics {user} {organization}/>
          {/each}
        </div>
      </section>
    {:else if availableTasks.length===0}
      <section class="admin-panel" data-testid="admin-no-modules">
        <p class="admin-muted">Δεν υπάρχουν διαθέσιμα στοιχεία επισκόπησης για τον ρόλο σας.</p>
      </section>
    {/if}
  </div>
</AdminFrame>

<style>
  .admin-dashboard-top {
    display:flex;align-items:center;justify-content:space-between;gap:12px 18px;flex-wrap:wrap;
    padding-block:0 15px;margin-block-end:18px;border-block-end:1px solid var(--admin-line);
  }
  .admin-dashboard-top h1 { margin:0;overflow-wrap:anywhere; }
  .admin-dashboard-top button { display:inline-flex;align-items:center;gap:7px; }
  .admin-dashboard-top button span { font-size:1.15rem;line-height:1; }
  .admin-dashboard-body { display:grid;align-items:start;gap:18px; }
  .admin-dashboard-body:not(.with-metrics) { max-width:52rem; }
  .admin-dashboard-metrics { display:grid;gap:0;min-width:0; }
  .admin-dashboard-metrics-title { display:flex;align-items:center;gap:9px;min-height:44px;padding:8px 0 10px; }
  .admin-dashboard-metrics-title h2 { margin:0; }
  .admin-dashboard-metrics-title :global(svg) { color:var(--admin-gold); }
  .admin-dashboard-metrics-list { display:grid;gap:10px; }
  .admin-dashboard-metrics-list :global(.admin-panel + .admin-panel) { margin-block-start:0; }
  @media (min-width:1100px) {
    .admin-dashboard-body.with-metrics { grid-template-columns:minmax(0,1.35fr) minmax(0,1fr); gap:22px; }
  }
</style>
