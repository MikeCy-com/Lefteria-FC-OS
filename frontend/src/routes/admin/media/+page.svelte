<script lang="ts">
  import { getContext } from 'svelte';
  import { browser } from '$app/env';
  import { goto } from '$app/navigation';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import PublishedMediaBrowser from '../../../lib/admin/PublishedMediaBrowser.svelte';
  import type { PublicOrganization } from '../../../lib/public/types.ts';
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const permitted=$derived($auth.status==='authenticated'&&$auth.session&&
    hasAdminPermission($auth.session.user.permissions,'gallery:read')?
    $auth.session.user.organizations.filter(o=>o.id==='lefteria_fc'||o.id==='lefteria_fc_academy'):[]);
  let organization=$state<PublicOrganization|null>(null);
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  $effect(()=>{if(!permitted.some(o=>o.id===organization))
    organization=(permitted[0]?.id as PublicOrganization|undefined)??null;});
  function chooseOwner(next:PublicOrganization){if(permitted.some(o=>o.id===next))organization=next;}
</script>
<svelte:head><title>Βιβλιοθήκη εικόνων | Λευτεριά FC</title></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="media" busy={$auth.busy} onLogout={()=>void auth.logout()}>
    <div class="media-admin" data-testid="admin-media-library">
      <header class="media-head admin-workspace-intro">
        <p class="admin-eyebrow">ΙΣΤΟΣΕΛΙΔΑ · ΠΟΛΥΜΕΣΑ</p>
        <h1>Βιβλιοθήκη εικόνων</h1>
        <p class="admin-muted">Αντιγράψτε τον σύνδεσμο δημοσιευμένης εικόνας για τον σχεδιαστή ιστοσελίδας.</p>
      </header>
      {#if permitted.length&&organization}
        <section class="media-owner">
          <label>Οργανισμός <select value={organization} aria-label="Οργανισμός βιβλιοθήκης"
            onchange={e=>chooseOwner(e.currentTarget.value as PublicOrganization)}>
              {#each permitted as o (o.id)}<option value={o.id}>{o.id==='lefteria_fc'?'Πρώτη ομάδα':'Ακαδημία'}</option>{/each}
            </select>
          </label>
          <span class="admin-organization-context-label">Μόνο ανάγνωση</span>
        </section>
        <section class="admin-panel media-library"><PublishedMediaBrowser {organization}/></section>
      {:else}
        <section class="admin-panel"><p role="alert">Δεν έχετε δικαίωμα ανάγνωσης ή εγκεκριμένο οργανισμό.</p></section>
      {/if}
    </div>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
<style>
.media-admin{color:var(--admin-text);min-width:0}
.media-head h1{margin:6px 0}
.media-head .admin-muted{margin:0;font-size:.925rem}
.media-owner{display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap;margin-bottom:12px}
.media-owner label{display:grid;grid-template-columns:max-content minmax(0,1fr);align-items:center;gap:8px;flex:1;min-width:min(100%,14rem);max-width:24rem}
.media-admin .media-library{padding:clamp(12px,2vw,20px);margin:0;min-width:0}
.media-admin select:focus-visible{outline:3px solid var(--admin-accent-border);outline-offset:2px}
</style>
