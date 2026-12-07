<script lang="ts">
  import { getContext, untrack } from 'svelte';
  import { browser } from '$app/env';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  import CoachFamilyReports from '../../../lib/admin/CoachFamilyReports.svelte';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import { scopedAdminOrganization } from '../../../lib/admin/admin-organization.ts';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';

  type Row = {
    id:string; created_at:string; edit_until:string; revision:number;
    summary:string|null; notes:string|null;
    technical:Record<string,number>; tactical:Record<string,number>;
    physical:Record<string,number>; character:Record<string,number>;
    overall:Record<string,unknown>;
  };
  type Timeline = {
    organization_id:'lefteria_fc'|'lefteria_fc_academy';
    player_id:string; total:number; evaluations:Row[];
  };
  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const isUnavailable=$derived($auth.status === 'unavailable');
  type Organization='lefteria_fc'|'lefteria_fc_academy';
  const availableOrgs=$derived($auth.status==='authenticated' && $auth.session &&
    ['manager','super_admin'].includes($auth.session.user.role)
      ? $auth.session.user.organizations.filter(o=>
        o.id==='lefteria_fc'
          ? hasAdminPermission($auth.session!.user.permissions,'teams:read')
          : o.id==='lefteria_fc_academy' &&
            hasAdminPermission($auth.session!.user.permissions,'academy:read')
        ).map(o=>o.id as Organization) : []);
  let organization=$state<Organization>('lefteria_fc_academy');
  $effect(()=>{
    const context=scopedAdminOrganization($auth.session?.user??null,availableOrgs);
    if(context && organization!==context){
      organization=context;
      selected='';
      timeline=null;
    }
  });
  const allowed=$derived($auth.status==='authenticated' && !!$auth.session &&
    ['manager','super_admin'].includes($auth.session.user.role) &&
    availableOrgs.includes(organization));
  let playerId=$state('');
  let selected=$state('');
  let timeline=$state<Timeline|null>(null);
  let loading=$state(false);
  let error=$state('');
  let requestKey=$state(0);
  const validId=(x:unknown):x is string =>
    typeof x==='string' && x.length>=1 && x.length<=128 &&
    !/[\x00-\x1f\x7f]/.test(x);
  function validRow(value:unknown):value is Row {
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const row=value as Record<string,unknown>;
    return typeof row.id==='string' && /^[0-9a-f-]{36}$/.test(row.id) &&
      typeof row.created_at==='string' && !Number.isNaN(Date.parse(row.created_at)) &&
      typeof row.edit_until==='string' && !Number.isNaN(Date.parse(row.edit_until)) &&
      Number.isInteger(row.revision) && (row.revision as number)>=1 &&
      (row.revision as number)<=10000 &&
      (row.summary===null||typeof row.summary==='string'&&row.summary.length<=500) &&
      (row.notes===null||typeof row.notes==='string'&&row.notes.length<=4000) &&
      ['technical','tactical','physical','character','overall'].every(k=>
        row[k]!==null && typeof row[k]==='object' && !Array.isArray(row[k]));
  }
  function validTimeline(value:unknown,expected:string,owner:Organization):value is Timeline {
    if(!value||typeof value!=='object'||Array.isArray(value))return false;
    const x=value as Record<string,unknown>;
    return x.organization_id===owner &&
      x.player_id===expected && Number.isInteger(x.total) &&
      (x.total as number)>=0 && (x.total as number)<=200 &&
      Array.isArray(x.evaluations) && x.evaluations.length<201 &&
      x.evaluations.every(validRow);
  }
  function selectPlayer(){
    if(!validId(playerId)){error='Εισάγετε έγκυρο αναγνωριστικό αθλητή.';return;}
    selected=playerId;
    requestKey++;
  }
  $effect(()=>{
    const user=$auth.session?.user.id;
    const activePermission=allowed;
    const player=selected;const owner=organization;
    void requestKey;void user;
    let active=true;
    timeline=null;
    if(!browser||!activePermission||!validId(player))return;
    loading=true;error='';
    untrack(()=>{void(async()=>{
      try{
        const q=new URLSearchParams({organization_id:owner});
        const response=await fetch('/api/admin/club/players/'+encodeURIComponent(player)+
          '/evaluations?'+q.toString(),{
          credentials:'same-origin',cache:'no-store',headers:{Accept:'application/json'}
        });
        if(!active)return;
        if(response.status===401||response.status===403){
          void auth.bootstrap();throw new Error('Η πρόσβαση δεν επιτρέπεται.');
        }
        if(!response.ok)throw new Error('Οι αξιολογήσεις δεν είναι διαθέσιμες.');
        const result:unknown=await response.json();
        if(!validTimeline(result,player,owner))throw new Error('Μη επαληθευμένη απόκριση.');
        if(active)timeline=result;
      }catch(e){
        if(active){timeline=null;error=e instanceof Error?e.message:'Σφάλμα ανάγνωσης.';}
      }finally{if(active)loading=false;}
    })();});
    return()=>{active=false;};
  });
</script>

<svelte:head><title>Αξιολογήσεις αθλητών | Λευτεριά FC OS</title></svelte:head>
{#if $auth.status==='authenticated' && $auth.session}
<AdminFrame user={$auth.session.user} active="evaluations" busy={$auth.busy} onLogout={() => void auth.logout()}>
  <section class="admin-record-workspace">
    <header class="admin-workspace-intro">
      <h1>{$auth.session.user.role==='coach'?'Αναφορές αθλητών':'Αξιολογήσεις αθλητών'}</h1>
      {#if $auth.session.user.role!=='coach'}<p class="admin-muted">Προβολή καταχωρισμένων αξιολογήσεων. Μόνο ανάγνωση.</p>{/if}
    </header>
    {#if $auth.session.user.role==='coach' && hasAdminPermission($auth.session.user.permissions,'messages:write_assigned')}
      {#key $auth.session.user.id}<CoachFamilyReports user={$auth.session.user}/>{/key}
    {:else if allowed}
      <p class="admin-organization-context-label" data-testid="admin-evaluations-organization">{organization==='lefteria_fc'?'Σύλλογος / Ομάδες':'Ακαδημία'}</p>
      <form class="admin-panel admin-record-filter" onsubmit={(event)=>{event.preventDefault();selectPlayer();}}>
        <label>
          Αναγνωριστικό αθλητή
          <input maxlength="128" required bind:value={playerId}
            placeholder="Αναγνωριστικό από τον κατάλογο αθλητών" />
        </label>
        <button class="admin-primary" type="submit">
          Προβολή
        </button>
      </form>
      {#if loading}<p role="status">Φόρτωση αξιολογήσεων…</p>{/if}
      {#if error}<p role="alert" class="admin-error">{error}</p>{/if}
      {#if timeline}
        <p class="admin-muted">Καταχωρήσεις: {timeline.total}</p>
        {#each timeline.evaluations as evaluation (evaluation.id)}
          <article class="admin-panel admin-record-panel">
            <div class="admin-record-header">
              <h2>{evaluation.summary||'Αξιολόγηση χωρίς τίτλο'}</h2>
              <span class="admin-muted">
                {new Date(evaluation.created_at).toLocaleDateString('el-CY')} · Έκδοση {evaluation.revision}
              </span>
            </div>
            {#if evaluation.notes}<p class="whitespace-pre-wrap text-sm">{evaluation.notes}</p>{/if}
            {#each ['technical','tactical','physical','character'] as section}
              <details class="rounded-lg border border-zinc-700 p-3">
                <summary class="cursor-pointer text-sm font-medium">{section}</summary>
                <dl class="mt-2 grid grid-cols-2 gap-2 text-sm">
                  {#each Object.entries(evaluation[section as 'technical'|'tactical'|'physical'|'character']) as [key,value]}
                    <div><dt class="text-zinc-400">{key}</dt><dd>{value}/100</dd></div>
                  {/each}
                </dl>
              </details>
            {/each}
          </article>
        {/each}
        {#if timeline.total===0}<p>Δεν υπάρχουν ακόμη αξιολογήσεις για αυτόν τον αθλητή.</p>{/if}
      {/if}
    {:else}
      <p class="rounded-xl border border-zinc-700 p-5">Απαιτείται εξουσιοδοτημένη συνεδρία διαχείρισης ομάδας.</p>
    {/if}
  </section>
</AdminFrame>
{:else}
  <AdminSessionStatus unavailable={isUnavailable} busy={$auth.busy} error={$auth.error}
    onRetry={() => void auth.bootstrap()} onLogout={() => void auth.logout()}/>
{/if}
