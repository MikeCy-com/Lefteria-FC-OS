<script lang="ts">
  import type {WebAdminSession} from './controller.ts';
  import {adminRoleActions, type AdminRoleAction} from './admin-role-workflows.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import type { PublicIconName } from '../public/icon-types.ts';

  let {user}:{user:WebAdminSession['user']}=$props();
  const actions=$derived(adminRoleActions(user));
  const assigned=$derived(user.organizations.filter(org=>
    org.id==='lefteria_fc'||org.id==='lefteria_fc_academy'));
  const areas: Record<AdminRoleAction['area'], { name: string; icon: PublicIconName }> = {
    academy: { name: 'Ακαδημία', icon: 'academy' },
    finance: { name: 'Οικονομικά', icon: 'scale' },
    content: { name: 'Περιεχόμενο', icon: 'news' },
    team: { name: 'Αγωνιστικό', icon: 'shield' },
    operations: { name: 'Λειτουργίες', icon: 'file' }
  };
</script>

<section class="admin-role-workboard" data-testid="admin-role-workboard"
  aria-label="Επιτρεπόμενες εργασίες" data-role={user.role}>
  <header class="admin-workboard-header">
    <div>
      <h2>Γρήγορες ενέργειες</h2>
      {#if assigned.length>0}
        <p class="admin-workboard-scopes">{assigned.map(org=>org.name).join(' · ')}</p>
      {/if}
    </div>
    <a href="/admin/profile#access" data-testid="admin-workboard-access">
      Οι αναθέσεις μου <PublicIcon name="arrow" size={17}/>
    </a>
  </header>
  {#if assigned.length===0}
    <p role="status" class="admin-workboard-notice">
      Δεν έχει αποδοθεί ενεργός οργανισμός. Ζήτησε εξουσιοδότηση από τον Super Admin.
    </p>
  {/if}
  {#if actions.length>0}
    <ul class="admin-workboard-actions" data-testid="admin-role-action-list">
      {#each actions as action (action.id)}
        <li>
          <a class="admin-workboard-action" href={action.href} data-testid={'admin-role-action-'+action.id}>
            <span class="admin-workboard-icon"><PublicIcon name={areas[action.area].icon} size={20}/></span>
            <strong>{action.title}</strong>
            <span class="admin-workboard-area">{areas[action.area].name}</span>
            <span class="admin-workboard-open"><PublicIcon name="arrow" size={18}/></span>
          </a>
        </li>
      {/each}
    </ul>
  {:else}
    <div class="admin-workboard-notice" role="status" data-testid="admin-role-no-assigned-actions">
      Δεν υπάρχουν ακόμη ενεργές λειτουργίες για αυτόν τον συνδυασμό ρόλου και δικαιωμάτων.
      Έλεγξε τις αναθέσεις ή επικοινώνησε με τον Super Admin.
    </div>
  {/if}
</section>

<style>
  .admin-role-workboard { container:workboard / inline-size;display:grid;min-width:0;gap:10px; }
  .admin-workboard-header { display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:3px 14px; }
  .admin-workboard-header h2 { margin:0; }
  .admin-workboard-header > a { display:inline-flex;align-items:center;gap:8px;min-height:44px;font-size:.875rem;font-weight:650; }
  .admin-workboard-scopes { margin:3px 0 0;font-size:.8125rem;color:var(--admin-muted); }
  .admin-workboard-actions { margin:0;padding:0;list-style:none;border:1px solid var(--admin-line);border-radius:var(--admin-radius);background:var(--admin-surface); }
  .admin-workboard-actions > li + li { border-block-start:1px solid var(--admin-line); }
  .admin-workboard-action { display:grid;grid-template:'icon action area arrow' auto / 37px minmax(0,1fr) auto auto;align-items:center;gap:10px;
    min-height:64px;padding:11px 14px;color:var(--admin-text);text-decoration:none; }
  .admin-workboard-action:is(:hover,:focus-visible) { background:var(--admin-tint); }
  .admin-workboard-icon { grid-area:icon;display:grid;place-items:center;width:36px;height:36px;border:1px solid var(--admin-line);
    border-radius:var(--admin-radius);color:var(--admin-gold); }
  .admin-workboard-area { grid-area:area;font-size:.76rem;color:var(--admin-muted); }
  .admin-workboard-action strong { grid-area:action;font-size:.95rem;line-height:1.24; }
  .admin-workboard-open { grid-area:arrow;display:flex;color:var(--admin-accent); }
  .admin-workboard-notice { margin:0;padding:16px;border:1px dashed var(--admin-border);
    color:var(--admin-muted);border-radius:var(--admin-radius);font-size:.875rem; }
  @container workboard (width < 400px) {
    .admin-workboard-action { grid-template:'icon action arrow' auto 'icon area arrow' auto / 34px minmax(0,1fr) auto;gap:2px 10px; }
    .admin-workboard-icon { width:32px;height:32px; }
  }
</style>
