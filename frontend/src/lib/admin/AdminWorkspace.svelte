<script lang="ts">
  import type {WebAdminSession} from './controller.ts';
  import {overviewAccess} from './admin-overview-data.ts';
  import AdminFrame from './AdminFrame.svelte';
  import AdminClubMetrics from './AdminClubMetrics.svelte';
  import AdminRoleWorkboard from './AdminRoleWorkboard.svelte';
  import {adminRoleActions} from './admin-role-workflows.ts';
  import {adminOrganizationsFor} from './admin-organization.ts';

  let {session,busy=false,onLogout,onRefresh}:{
    session:WebAdminSession;busy?:boolean;onLogout:()=>void;onRefresh:()=>void;
  }=$props();
  const user=$derived(session.user);
  const availableTasks=$derived(adminRoleActions(user));
  const owners=$derived(adminOrganizationsFor(user).filter(owner=>overviewAccess(user,owner).visible));
  let refreshAll=$state(0);
</script>

<AdminFrame {user} {busy} {onLogout}>
  <div class="admin-dashboard-top" data-testid="admin-dashboard-heading">
    <h1>Επισκόπηση</h1>
    <button type="button" class="admin-secondary" disabled={busy}
      onclick={() => { onRefresh(); refreshAll++; }} data-testid="admin-dashboard-refresh">
      <span aria-hidden="true">↻</span> Ανανέωση όλων
    </button>
  </div>
  <div class="admin-dashboard-body">
    <AdminRoleWorkboard {user}/>
    {#if owners.length}
      <section class="admin-dashboard-metrics" aria-label="Επιβεβαιωμένα στοιχεία οργανισμών">
        {#each owners as organization (organization)}
          <AdminClubMetrics {user} {organization} {refreshAll}/>
        {/each}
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
    padding-block:0 12px;margin-block-end:14px;border-block-end:1px solid var(--admin-line);
  }
  .admin-dashboard-top h1 { margin:0;overflow-wrap:anywhere; }
  .admin-dashboard-top button { display:inline-flex;align-items:center;gap:7px; }
  .admin-dashboard-top button span { font-size:1.15rem;line-height:1; }
  .admin-dashboard-body { display: grid; align-items: start; gap: clamp(20px, 2vw, 32px); }
  .admin-dashboard-metrics { display: grid; min-width: 0; gap: 22px; }
  @media (max-width:480px) {
    .admin-dashboard-top { gap:8px; margin-block-end:8px; }
    .admin-dashboard-top button { font:600 .9375rem/1.2 var(--admin-display);padding:6px 10px; }
  }
  .admin-dashboard-metrics :global(.admin-panel + .admin-panel) { margin-block-start: 0; }
</style>
