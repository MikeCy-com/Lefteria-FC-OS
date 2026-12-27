<script lang="ts">
  import ContextHint from '../../../lib/ui/ContextHint.svelte';
  import {getContext} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import {scopedAdminOrganization} from '../../../lib/admin/admin-organization.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminStatTile from '../../../lib/admin/AdminStatTile.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';

  type Organization='lefteria_fc'|'lefteria_fc_academy';
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  // Web-admin cookie and exact organization grants only. This is a control
  // centre, not an administrative backdoor into private member conversations.
  const permitted=$derived($auth.status==='authenticated' && $auth.session &&
    ['manager','super_admin'].includes($auth.session.user.role)
    ? $auth.session.user.organizations.filter((org):org is typeof org & {id:Organization} =>
        (org.id==='lefteria_fc' &&
          hasAdminPermission($auth.session!.user.permissions,'teams:write')) ||
        (org.id==='lefteria_fc_academy' &&
          hasAdminPermission($auth.session!.user.permissions,'academy:write')))
    : []);
  let organization=$state<Organization|null>(null);
  let counts=$state<{drafts:number;published:number}|null>(null);
  let loading=$state(false);
  let error=$state<string|null>(null);
  let reload=$state(0);

  $effect(()=>{
    if(browser && $auth.status==='anonymous')void goto('/admin/login',{replace:true});
  });
  $effect(()=>{
    const selected=scopedAdminOrganization($auth.session?.user??null,permitted.map(o=>o.id));
    if(organization!==selected)organization=selected;
  });
  $effect(()=>{
    const owner=organization,actor=$auth.session?.user.id;
    const grants=permitted.map(o=>o.id).join('|');
    void grants;void reload;
    counts=null;error=null;loading=false;
    if(!browser||!owner||!permitted.some(org=>org.id===owner))return;
    const controller=new AbortController();
    loading=true;
    void(async()=>{
      try{
        const query=new URLSearchParams({organization_id:owner});
        const [draftReply,publishedReply]=await Promise.all([
          fetch('/api/admin/communications/announcement-drafts?'+query,{
            credentials:'same-origin',cache:'no-store',signal:controller.signal
          }),
          fetch('/api/admin/communications/app-announcements?'+query,{
            credentials:'same-origin',cache:'no-store',signal:controller.signal
          })
        ]);
        if(controller.signal.aborted)return;
        if(draftReply.status===401||publishedReply.status===401){
          auth.invalidateSession();return;
        }
        if(draftReply.status===403||publishedReply.status===403){
          void auth.bootstrap();return;
        }
        if(!draftReply.ok||!publishedReply.ok)throw new Error('unavailable');
        const draftRaw:unknown=await draftReply.json();
        const publishedRaw:unknown=await publishedReply.json();
        if(!draftRaw||typeof draftRaw!=='object'||Array.isArray(draftRaw)||
           !publishedRaw||typeof publishedRaw!=='object'||Array.isArray(publishedRaw))
          throw new Error('invalid');
        const drafts=draftRaw as Record<string,unknown>;
        const announcements=publishedRaw as Record<string,unknown>;
        if(drafts.organization_id!==owner||announcements.organization_id!==owner||
           !Array.isArray(drafts.drafts)||drafts.drafts.length>100||
           !Array.isArray(announcements.announcements)||announcements.announcements.length>100||
           !drafts.drafts.every((x:unknown)=>x!==null&&typeof x==='object'&&
             !Array.isArray(x)&&(x as Record<string,unknown>).organization_id===owner&&
             (x as Record<string,unknown>).status==='draft')||
           !announcements.announcements.every((x:unknown)=>x!==null&&typeof x==='object'&&
             !Array.isArray(x)&&(x as Record<string,unknown>).organization_id===owner&&
             (x as Record<string,unknown>).status==='published'))
          throw new Error('invalid');
        if(!controller.signal.aborted&&organization===owner&&actor===$auth.session?.user.id)
          counts={drafts:drafts.drafts.length,published:announcements.announcements.length};
      }catch{
        if(!controller.signal.aborted&&organization===owner&&actor===$auth.session?.user.id)
          error='Δεν είναι διαθέσιμη η σύνοψη ανακοινώσεων. Η διαχείριση παραμένει προσβάσιμη.';
      }finally{if(!controller.signal.aborted)loading=false;}
    })();
    return ()=>controller.abort();
  });
</script>

<svelte:head><title>Εφαρμογή · Επικοινωνία | Λευτεριά FC</title></svelte:head>

{#if $auth.status==='authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="communications" busy={$auth.busy}
    onLogout={()=>void auth.logout()}>
    <header class="comms-intro admin-workspace-intro" data-testid="app-communications-centre">
      <h1>Επικοινωνία μελών</h1>
      {#if $auth.session.user.role==='super_admin' && $auth.session.user.organizations.some(org=>org.id==='lefteria_fc'||org.id==='lefteria_fc_academy')}
        <p class="comms-website" data-testid="website-contact-relocation">
          <a href="/admin/marketing/contact-inbox" class="admin-secondary">Μηνύματα ιστοσελίδας <span aria-hidden="true">→</span></a>
        </p>
      {/if}
    </header>

    {#if permitted.length===0}
      <section class="admin-panel" data-testid="communications-access-denied">
        <h2>Δεν υπάρχει άδεια διαχείρισης</h2>
        <p class="admin-muted">Απαιτείται ενεργός ρόλος Manager ή Super Admin και δικαίωμα
          επεξεργασίας του αντίστοιχου οργανισμού.</p>
      </section>
    {:else}
      <div data-testid="communications-four-areas">
        <section class="admin-panel comms-announcements" aria-labelledby="comms-announcements">
          <div class="comms-context">
            <h2 id="comms-announcements">Ανακοινώσεις · {organization==='lefteria_fc_academy'?'Ακαδημία':organization==='lefteria_fc'?'Πρώτη ομάδα':'Δεν επιλέχθηκε οργανισμός'}</h2>
            <button class="admin-secondary" type="button" disabled={loading||!organization}
              data-testid="communications-refresh" onclick={()=>reload++}>{error?'Δοκιμή ξανά':'Ανανέωση σύνοψης'}</button>
          </div>
          {#if loading}
            <p class="comms-count" role="status">Φόρτωση σύνοψης…</p>
          {:else if counts}
            <div class="admin-stat-grid" role="status" data-testid="communications-announcement-counts">
              <AdminStatTile icon="file" value={counts.drafts} label="Πρόχειρα"/>
              <AdminStatTile icon="bell" value={counts.published} label="Δημοσιευμένες"/>
            </div>
          {:else if error}
            <p class="comms-count" role="status">{error}</p>
          {/if}
          <a href="/admin/announcements" class="admin-primary">Διαχείριση ανακοινώσεων <span aria-hidden="true">→</span></a>
        </section>
        <details class="admin-task-disclosure">
          <summary>Συνημμένα, συνομιλίες και ειδοποιήσεις</summary>
          <section aria-labelledby="comms-attachments">
            <div class="admin-hint-row">
              <h2 id="comms-attachments">Συνημμένα ανακοινώσεων</h2>
              <ContextHint label="Όρια συνημμένων" context={organization??''}
                text="Προσθέστε μία εικόνα και έως τρία PDF σε κάθε πρόχειρη ανακοίνωση."/>
            </div>
            <p>Μόνο οι παραλήπτες βλέπουν τα αρχεία. Τα αρχεία δεν δημοσιεύονται στον δημόσιο ιστότοπο.</p>
          </section>
          <section aria-labelledby="comms-messages">
            <div class="admin-hint-row">
              <h2 id="comms-messages">Συνομιλίες μελών</h2>
              <ContextHint label="Τρόποι συνομιλίας" context={organization??''}
                text="Τα μέλη συνομιλούν σε ομάδες ή ιδιωτικά με αποδοχή αιτήματος."/>
            </div>
            <p>Καμία προβολή ιδιωτικού ιστορικού τρίτων από τη διαχείριση.</p>
          </section>
          <section aria-labelledby="comms-notifications">
            <div class="admin-hint-row">
              <h2 id="comms-notifications">Ειδοποιήσεις</h2>
              <ContextHint label="Παράδοση Web Push" context={organization??''}
                text="Η παράδοση Web Push απαιτεί συγκατάθεση στη συσκευή και ενεργό πάροχο."/>
            </div>
            <p>Η χειροκίνητη αποστολή και οι επαναλήψεις δεν έχουν ενεργοποιηθεί.</p>
            <p>Διαχειριστικό API σε ανάπτυξη για συνομιλίες και ειδοποιήσεις.</p>
          </section>
          <section aria-labelledby="comms-security-heading">
            <h2 id="comms-security-heading">Προστασία επικοινωνίας</h2>
            <p>Κάθε ανάγνωση και ενέργεια απαιτεί ενεργή εξουσιοδότηση για τον οργανισμό, την πόλη, την τοποθεσία και την ομάδα. Ισχύουν οι αναθέσεις προπονητών και οι συνδέσεις γονέα και παιδιού.</p>
          </section>
        </details>
      </div>
    {/if}
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}

<style>
  .comms-intro,.comms-context{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:12px}
  .comms-intro h1,.comms-website,.comms-context h2,.comms-count{margin:0}
  .comms-announcements{display:grid;grid-template-columns:minmax(0,1fr);gap:14px}
  .comms-announcements a{justify-self:start;max-width:100%;overflow-wrap:anywhere}
  .comms-announcements+details{margin-top:12px}
  details section{padding:10px 14px;border-top:1px solid var(--admin-line)}
  details h2{margin:0}
  details p{margin:0;color:var(--admin-muted);font-size:.9375rem;line-height:1.5}
</style>
