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
    <div class="admin-workboard-actions" data-testid="admin-role-action-list">
      {#each actions as action (action.id)}
        <a class="admin-workboard-action" href={action.href}
          data-testid={'admin-role-action-'+action.id}>
          <span class="admin-workboard-icon"><PublicIcon name={areas[action.area].icon} size={22}/></span>
          <span class="admin-workboard-copy">
            <span class="admin-workboard-area">{areas[action.area].name}</span>
            <strong>{action.title}</strong>
          </span>
          <span class="admin-workboard-open"><PublicIcon name="chevron" size={18}/></span>
        </a>
      {/each}
    </div>
  {:else}
    <div class="admin-workboard-notice" role="status" data-testid="admin-role-no-assigned-actions">
      Δεν υπάρχουν ακόμη ενεργές λειτουργίες για αυτόν τον συνδυασμό ρόλου και δικαιωμάτων.
      Έλεγξε τις αναθέσεις ή επικοινώνησε με τον Super Admin.
    </div>
  {/if}
</section>

<style>
  .admin-role-workboard { display:grid;gap:16px;margin-block-end:32px; }
  .admin-workboard-header { display:flex;align-items:end;justify-content:space-between;flex-wrap:wrap;gap:6px 16px; }
  .admin-workboard-header h2 { margin:0; }
  .admin-workboard-header > a { display:inline-flex;align-items:center;gap:8px;min-height:44px;font-size:.875rem;font-weight:750; }
  .admin-workboard-scopes { margin:3px 0 0;font-size:.8125rem;color:var(--admin-muted); }
  .admin-workboard-actions { display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,18rem),1fr));gap:11px; }
  .admin-workboard-action { display:grid;grid-template-columns:auto minmax(0,1fr) auto;align-items:center;gap:13px;
    min-height:84px;padding:13px 15px;border:1px solid var(--admin-line);border-radius:var(--admin-radius);
    color:var(--admin-text);text-decoration:none;background:var(--admin-surface); }
  .admin-workboard-action:is(:hover,:focus-visible) { border-color:var(--admin-accent);background:var(--admin-tint); }
  .admin-workboard-icon { display:grid;place-items:center;width:42px;height:42px;border-radius:var(--admin-radius);
    background:var(--admin-tint);color:var(--admin-gold); }
  .admin-workboard-action:is(:hover,:focus-visible) .admin-workboard-icon { background:var(--admin-gold);color:var(--admin-ink); }
  .admin-workboard-copy { display:grid;gap:2px; }
  .admin-workboard-area { font-size:.75rem;font-weight:700;color:var(--admin-muted); }
  .admin-workboard-action strong { font-size:.9375rem;line-height:1.3; }
  .admin-workboard-open { display:flex;color:var(--admin-accent); }
  .admin-workboard-notice { margin:0;padding:16px;border:1px dashed var(--admin-border);
    color:var(--admin-muted);border-radius:var(--admin-radius);font-size:.875rem; }
</style>
