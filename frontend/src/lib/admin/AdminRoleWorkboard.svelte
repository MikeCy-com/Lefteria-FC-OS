<script lang="ts">
  import type {WebAdminSession} from './controller.ts';
  import {adminRoleActions, type AdminRoleAction} from './admin-role-workflows.ts';
  import PublicIcon from '../public/PublicIcon.svelte';
  import type {PublicIconName} from '../public/icon-types.ts';

  let {user}:{user:WebAdminSession['user']}=$props();
  const actions=$derived(adminRoleActions(user));
  const assigned=$derived(user.organizations.filter(org=>
    org.id==='lefteria_fc'||org.id==='lefteria_fc_academy'));
  const areas: Record<AdminRoleAction['area'], string> = {
    academy: 'Ακαδημία', finance: 'Οικονομικά', content: 'Περιεχόμενο',
    team: 'Αγωνιστικό', operations: 'Λειτουργίες'
  };
  const icons: Record<AdminRoleAction['area'], PublicIconName> = {
    academy:'academy', finance:'bag', content:'news', team:'users', operations:'file'
  };
</script>

<section class="admin-role-workboard" data-testid="admin-role-workboard"
  aria-label="Επιτρεπόμενες εργασίες" data-role={user.role}>
  <header class="admin-workboard-header">
    <h2>Γρήγορες ενέργειες</h2>
    <a href="/admin/profile#access" data-testid="admin-workboard-access">
      Οι αναθέσεις μου <PublicIcon name="arrow" size={17}/>
    </a>
    {#if assigned.length>0}
      <ul class="admin-workboard-scopes" aria-label="Ενεργοί οργανισμοί">
        {#each assigned as org}<li>{org.name}</li>{/each}
      </ul>
    {/if}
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
            <span class="admin-workboard-area">
              <PublicIcon name={icons[action.area]} size={18}/>{areas[action.area]}
            </span>
            <strong>{action.title}</strong>
            <span class="admin-workboard-open" aria-hidden="true"><PublicIcon name="arrow" size={17}/></span>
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
  .admin-role-workboard { display: grid; min-width: 0; gap: 12px; }
  .admin-workboard-header { display: flex; align-items: center; flex-wrap: wrap; gap: 0 18px; }
  .admin-workboard-header h2 { margin: 0; }
  .admin-workboard-header > a {
    display:inline-flex; align-items:center; gap:6px; min-height:44px; margin-inline-start:auto;
    font:600 1rem/1.2 var(--admin-display); text-decoration:none;
  }
  .admin-workboard-header > a:hover { text-decoration:underline; }
  .admin-workboard-scopes {
    display:flex; flex-wrap:wrap; gap:6px 12px; margin:0; padding:0;
    font-size:.8125rem; color:var(--admin-muted); list-style:none;
  }
  .admin-workboard-scopes li { display:flex; align-items:center; gap:8px; }
  .admin-workboard-scopes li::before {
    content:''; width:4px; height:10px; transform:skewX(-22deg); background:var(--admin-gold);
  }
  @media(min-width:1000px){
    .admin-workboard-header > a { order:1; }
  }
  .admin-workboard-actions {
    display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 11rem), 1fr));
    gap: 8px; padding: 0; margin: 0; list-style: none;
  }
  .admin-workboard-actions li { display: grid; min-width: 0; }
  .admin-workboard-action {
    display: grid; grid-template-columns: minmax(0,1fr) auto; grid-template-rows:auto 1fr;
    align-items:start; gap:14px 4px; min-height:118px; padding:14px;
    background:linear-gradient(115deg, transparent 76%, #ffffff04 76% 84%, transparent 84%) var(--admin-surface);
    border:1px solid var(--admin-line); border-radius:var(--admin-radius);
    color: var(--admin-text); text-decoration: none; overflow-wrap: anywhere;
  }
  .admin-workboard-action:is(:hover, :focus-visible) { border-color: var(--admin-gold); background: var(--admin-tint); }
  .admin-workboard-area {
    display:flex; align-items:center; gap:7px; min-height:24px; color:var(--admin-gold);
    font:600 .8125rem/1.2 var(--admin-display); letter-spacing:.055em; text-transform:uppercase;
  }
  .admin-workboard-action strong { grid-column:1 / -1; color: var(--admin-text); font: 700 1.1875rem/1.15 var(--admin-display); }
  .admin-workboard-open {
    grid-column:2; grid-row:1; display:grid; width:24px; height:24px; place-items:center;
    background:var(--admin-elevated); color:var(--admin-text);
  }
  .admin-workboard-action:is(:hover, :focus-visible) .admin-workboard-open {
    background:var(--admin-gold); color:var(--admin-ink);
  }
  .admin-workboard-notice {
    margin: 0; padding: 16px; border: 1px dashed var(--admin-border);
    color: var(--admin-muted); border-radius: var(--admin-radius); font-size: .875rem;
  }
  @media (max-width: 600px) {
    .admin-workboard-actions {
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 9rem), 1fr));
      gap: 8px;
    }
    .admin-workboard-action { padding:10px; min-height:100px; gap:9px 4px; }
    .admin-workboard-action strong { font-size:1.125rem; }
    .admin-workboard-scopes { flex-basis:100%; }
  }
  @media (prefers-reduced-motion: no-preference) {
    .admin-workboard-action { transition: background-color .16s ease, border-color .16s ease; }
  }
</style>
