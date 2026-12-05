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
    <div>
      <p class="admin-dashboard-kicker">Επισκόπηση</p>
      <h1>Καλώς ήρθες, {user.name || user.username}</h1>
    </div>
    <button type="button" class="admin-secondary" disabled={busy}
      onclick={onRefresh} data-testid="admin-dashboard-refresh"><span aria-hidden="true">↻</span> Ανανέωση</button>
  </div>
  <AdminRoleWorkboard {user}/>
  {#if canSeeOverviewMetrics}
    <section class="admin-dashboard-metrics" aria-label="Επιβεβαιωμένα στοιχεία οργανισμών">
      <header class="admin-dashboard-metrics-title"><PublicIcon name="file" size={21}/><h2>Στοιχεία οργανισμών</h2></header>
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
</AdminFrame>

<style>
  .admin-dashboard-top {
    display:flex;align-items:end;justify-content:space-between;gap:16px 24px;flex-wrap:wrap;
    padding-block:8px 26px;margin-block-end:26px;border-block-end:1px solid var(--admin-line);
  }
  .admin-dashboard-top h1 { margin:0;overflow-wrap:anywhere; }
  .admin-dashboard-kicker { color:var(--admin-muted);font-size:.875rem;font-weight:750;margin:0 0 6px; }
  .admin-dashboard-top button { display:inline-flex;align-items:center;gap:7px; }
  .admin-dashboard-top button span { font-size:1.15rem;line-height:1; }
  .admin-dashboard-metrics { display:grid;gap:16px; }
  .admin-dashboard-metrics-title { display:flex;align-items:center;gap:9px; }
  .admin-dashboard-metrics-title h2 { margin:0; }
  .admin-dashboard-metrics-list { display:grid;gap:13px; }
</style>
