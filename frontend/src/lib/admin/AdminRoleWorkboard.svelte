<script lang="ts">
  import type {WebAdminSession} from './controller.ts';
  import {adminRoleActions, type AdminRoleAction} from './admin-role-workflows.ts';
  import PublicIcon from '../public/PublicIcon.svelte';

  let {user}:{user:WebAdminSession['user']}=$props();
  const actions=$derived(adminRoleActions(user));
  const assigned=$derived(user.organizations.filter(org=>
    org.id==='lefteria_fc'||org.id==='lefteria_fc_academy'));
  const areas: Record<AdminRoleAction['area'], string> = {
    academy: 'Ακαδημία', finance: 'Οικονομικά', marketing: 'Marketing',
    education: 'Σχολή Ποδοσφαίρου', app: 'Εφαρμογή & Επικοινωνία',
    team: 'Αγωνιστικό', operations: 'Λειτουργίες'
  };
</script>

<section class="admin-role-workboard" data-testid="admin-role-workboard"
  aria-label="Επιτρεπόμενες εργασίες" data-role={user.role}>
  <header class="admin-workboard-header">
    <div>
      <h2>Γρήγορες ενέργειες</h2>
      {#if assigned.length>0}
        <p class="admin-workboard-scopes"><strong>Ενεργοί οργανισμοί</strong> · {assigned.map(org=>org.name).join(' · ')}</p>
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
            <span class="admin-workboard-area">{areas[action.area]}</span>
            <strong>{action.title}</strong>
            <span class="admin-workboard-open" aria-hidden="true">Άνοιγμα <PublicIcon name="chevron" size={14}/></span>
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
  .admin-role-workboard { display: grid; min-width: 0; gap: 14px; }
  .admin-workboard-header { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 4px 14px; }
  .admin-workboard-header h2 { margin: 0; }
  .admin-workboard-header > a { display: inline-flex; align-items: center; gap: 8px; min-height: 44px; font-size: .875rem; font-weight: 650; }
  .admin-workboard-scopes { margin: 6px 0 0; font-size: .8125rem; color: var(--admin-muted); }
  .admin-workboard-actions {
    display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 11rem), 1fr));
    gap: 12px; padding: 0; margin: 0; list-style: none;
  }
  .admin-workboard-actions li { display: grid; min-width: 0; }
  .admin-workboard-action {
    display: flex; flex-direction: column; gap: 6px; min-height: 96px; padding: 12px;
    background: var(--admin-surface); border: 1px solid var(--admin-line); border-radius: 12px;
    color: var(--admin-text); text-decoration: none; overflow-wrap: anywhere;
  }
  .admin-workboard-action:is(:hover, :focus-visible) { border-color: var(--admin-gold); background: var(--admin-tint); }
  .admin-workboard-area { color: var(--admin-gold); font-size: .625rem; font-weight: 750; letter-spacing: .13em; text-transform: uppercase; }
  .admin-workboard-action strong { color: var(--admin-text); font: 700 1.0625rem/1.25 var(--admin-display); }
  .admin-workboard-open {
    display: flex; justify-content: space-between; align-items: center; gap: 8px; margin-block-start: auto;
    font-size: .75rem; font-weight: 650; color: var(--admin-gold);
  }
  .admin-workboard-notice {
    margin: 0; padding: 16px; border: 1px dashed var(--admin-border);
    color: var(--admin-muted); border-radius: var(--admin-radius); font-size: .875rem;
  }
  @media (max-width: 600px) {
    .admin-workboard-actions {
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 9.75rem), 1fr));
      gap: 8px;
    }
  }
  @media (prefers-reduced-motion: no-preference) {
    .admin-workboard-action { transition: background-color .16s ease, border-color .16s ease; }
  }
</style>
