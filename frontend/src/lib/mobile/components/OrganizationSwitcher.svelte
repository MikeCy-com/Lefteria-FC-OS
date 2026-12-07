<script lang="ts">
  import type { OrganizationOption, UiAction } from './component-types.ts';
  import './mobile-theme.css';

  interface Props {
    organizations: readonly OrganizationOption[];
    selectedId: string | null;
    requiresSelection?: boolean;
    compact?:boolean;
    busy?: boolean;
    error?: string | null;
    onSelect: (organizationId: string) => UiAction;
  }
  let { organizations, selectedId, requiresSelection = false, compact=false, busy = false, error = null, onSelect }: Props = $props();
  const id = $props.id();
  const soleSelection=$derived(!requiresSelection && organizations.length===1 && organizations[0].id===selectedId);
  function changeOrganization(event:Event) {
    const select=event.currentTarget as HTMLSelectElement;
    const requested=select.value;
    select.value=selectedId??'';
    if(requested && requested!==selectedId)void onSelect(requested);
  }
</script>

{#if !compact || !soleSelection || error}
  <section class="organization-switcher" aria-busy={busy} data-testid="organization-switcher">
    <label for={id}>{requiresSelection?'Επίλεξε οργανισμό':'Οργανισμός'}</label>
    <select {id} value={selectedId??''} disabled={busy || (!requiresSelection && soleSelection)}
      onchange={changeOrganization}>
      {#if !selectedId}<option value="" disabled>Επιλογή οργανισμού</option>{/if}
      {#each organizations as organization (organization.id)}
        <option value={organization.id} data-testid={'organization-'+organization.id}>{organization.name}</option>
      {/each}
    </select>
    {#if busy}<p role="status">Ενημέρωση οργανισμού…</p>{/if}
    {#if error}<p class="error" role="alert">{error}</p>{/if}
  </section>
{/if}

<style>
  .organization-switcher { display:grid; gap:4px; margin-bottom:12px; min-width:0; }
  label { font:600 12px/1.2 var(--lf-body); color:var(--lf-muted); }
  select { width:100%; min-height:44px; padding:6px 10px; border:1px solid var(--lf-line); border-radius:4px;
    background:var(--lf-surface); color:var(--lf-text); font:700 14px/1.2 var(--lf-heading); }
  p { margin:3px 0; color:var(--lf-muted); font-size:12px; }
  .error { color:#fca5a5; }
</style>
