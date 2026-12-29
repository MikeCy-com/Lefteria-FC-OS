<script lang="ts">
  import { getContext, tick } from 'svelte';
  import { browser } from '$app/env';
  import { goto } from '$app/navigation';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import GuidedSetup from '../../../lib/onboarding/GuidedSetup.svelte';
  import {adminGuide} from '../../../lib/onboarding/guides.ts';
  import {ADMIN_ROLE_NAMES,isAdminRole} from '../../../lib/admin/permissions.ts';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  $effect(()=>{if(browser && $auth.status==='anonymous')void goto('/admin/login',{replace:true});});

  // On narrow screens the selected step can sit below a long list of role-specific options.
  function revealStep(node:HTMLElement){
    async function select(event:MouseEvent){
      if(!(event.target instanceof Element)||!event.target.closest('.setup-steps button'))return;
      await tick();
      const current=node.querySelector<HTMLElement>('[data-testid="onboarding-current"]');
      if(!current||current.getBoundingClientRect().bottom<=window.innerHeight)return;
      current.tabIndex=-1;
      current.focus({preventScroll:true});
      current.scrollIntoView({block:'start'});
    }
    node.addEventListener('click',select);
    return {destroy:()=>node.removeEventListener('click',select)};
  }
</script>

<svelte:head><title>Οδηγός διαχείρισης | Λευτεριά FC</title></svelte:head>

{#if $auth.status==='authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="onboarding" busy={$auth.busy}
    onLogout={()=>void auth.logout()}>
    <header class="admin-page-heading">
      <h1>Οδηγός διαχείρισης</h1>
      {#if isAdminRole($auth.session.user.role)}<span class="admin-organization-context-label">{ADMIN_ROLE_NAMES[$auth.session.user.role]}</span>{/if}
    </header>
    <nav class="admin-section-links" aria-label="Ενότητες οδηγού">
      <a href="#guide-steps">Βήματα</a>
      <a href="#guide-account">Λογαριασμός</a>
    </nav>
    <div class="guide admin-section-target" id="guide-steps" tabindex="-1" role="group" aria-label="Βήματα οδηγού" use:revealStep>
    {#key $auth.session.user.id+':'+$auth.session.user.role+':'+$auth.session.user.organizations.map(o=>o.id).join(',')+':'+$auth.session.user.permissions.join(',')}
      <GuidedSetup
        steps={adminGuide($auth.session.user)}
        scope={'admin:'+$auth.session.user.id+':'+$auth.session.user.role+':'+$auth.session.user.organizations.map(o=>o.id).join(',')}
        title="Βήματα για τον ρόλο σας"
        onNavigate={async href=>{await goto(href);}}/>
    {/key}
    </div>
    <p class="admin-muted">Η πρόοδος δεν αλλάζει τα δικαιώματά σας.</p>
    <section class="admin-panel guide-account">
      <div>
        <h2 class="admin-section-target" id="guide-account" tabindex="-1">Προσωπικός λογαριασμός</h2>
        <p class="admin-muted">Το email επικοινωνίας δεν χρησιμοποιείται για σύνδεση ή ανάκτηση κωδικού.</p>
      </div>
      <a class="admin-secondary" href="/admin/profile">Προφίλ</a>
      <a class="admin-secondary" href="/admin/profile#security">Ασφάλεια</a>
      <a class="admin-secondary" href="/admin/profile#access">Αναθέσεις</a>
    </section>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}

<style>
  .guide :global(.setup){
    display:grid;grid-template-columns:minmax(0,1.1fr) minmax(0,1fr);column-gap:20px;
    background:var(--admin-surface);border:1px solid var(--admin-line);border-radius:var(--admin-radius);padding:16px
  }
  .guide :global(.setup-head),.guide :global(.setup-progress),.guide :global(.setup-bar){grid-column:1/-1}
  .guide :global(.setup-head){align-items:center;gap:8px}
  .guide :global(.setup-eyebrow),.guide :global(.setup-desc){display:none}
  .guide :global(.setup-steps){grid-template-columns:minmax(0,1fr);margin:0}
  .guide :global(.setup button){min-height:44px;border-radius:var(--admin-radius);font-size:.9375rem}
  .guide :global(.setup-steps button){padding:8px;flex-wrap:wrap;border-color:var(--admin-line);background:var(--admin-canvas)}
  .guide :global(.setup-steps button>span:nth-child(2)){flex:1 1 152px;overflow-wrap:anywhere}
  .guide :global(.setup-steps button.current){background:var(--admin-tint);border-color:var(--admin-accent)}
  .guide :global(.setup-steps button.current .number){background:var(--admin-gold);color:var(--admin-ink);font-weight:750}
  .guide :global(.setup-current){
    align-self:start;position:sticky;top:calc(var(--admin-header-height) + 16px);scroll-margin-top:calc(var(--admin-header-height) + 16px);
    padding:18px;border:1px solid var(--admin-line);border-top:3px solid var(--admin-gold);background:var(--admin-canvas)
  }
  .guide :global(.setup-current h3){margin:6px 0}
  .guide :global(.setup-current p){font-size:.9375rem}
  .guide :global(.setup-current .setup-count){color:var(--admin-accent);font-size:.8125rem;font-weight:700}
  .guide :global(.setup-actions button){flex-grow:1}
  .guide-account{display:flex;align-items:center;gap:10px;flex-wrap:wrap}
  .guide-account>div{flex:1 1 360px}
  .guide-account a{min-height:44px}
  @media(max-width:900px){
    .guide :global(.setup){grid-template-columns:minmax(0,1fr);gap:0;padding:12px}
    .guide :global(.setup-current){margin-top:16px;padding:12px;position:static}
    .guide-account a{flex-grow:1}
  }
  @media(max-height:540px){.guide :global(.setup-current){position:static}}
</style>
