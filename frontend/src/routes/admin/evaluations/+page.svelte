<script lang="ts">
  import { getContext, untrack } from 'svelte';
  import { browser } from '$app/env';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  import CoachFamilyReports from '../../../lib/admin/CoachFamilyReports.svelte';
  import PlayerEvaluationReadout from '../../../lib/admin/PlayerEvaluationReadout.svelte';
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
  let notesOnly=$state(false);
  let order=$state('recent');
  const dateLabel=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',day:'numeric',month:'long',year:'numeric'});
  const rows=$derived((timeline?.evaluations??[])
    .filter(row=>!notesOnly||row.notes?.trim())
    .sort((a,b)=>(order==='recent'?-1:1)*(Date.parse(a.created_at)-Date.parse(b.created_at))));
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
    timeline=null;notesOnly=false;order='recent';loading=false;error='';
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

<svelte:head><title>Αξιολογήσεις αθλητών | Λευτεριά FC</title></svelte:head>
{#if $auth.status==='authenticated' && $auth.session}
<AdminFrame user={$auth.session.user} active="evaluations" busy={$auth.busy} onLogout={() => void auth.logout()}>
  <section class="admin-record-workspace">
    <header class="admin-workspace-intro">
      <h1>{$auth.session.user.role==='coach'?'Αναφορές αθλητών':'Αξιολογήσεις αθλητών'}</h1>
      {#if $auth.session.user.role!=='coach'}<p class="admin-muted">Μόνο ανάγνωση.</p>{/if}
    </header>
    {#if $auth.session.user.role==='coach' && hasAdminPermission($auth.session.user.permissions,'messages:write_assigned')}
      {#key $auth.session.user.id}<CoachFamilyReports user={$auth.session.user}/>{/key}
    {:else if allowed}
      <p class="admin-organization-context-label" data-testid="admin-evaluations-organization">{organization==='lefteria_fc'?'Σύλλογος / Ομάδες':'Ακαδημία'}</p>
      <form class="admin-panel admin-record-filter" onsubmit={(event)=>{event.preventDefault();selectPlayer();}}>
        <label>
          Αναγνωριστικό αθλητή
          <input maxlength="128" required autocomplete="off" spellcheck="false" bind:value={playerId}
            placeholder="Αναγνωριστικό από τον κατάλογο αθλητών" />
        </label>
        <button class="admin-primary" type="submit" disabled={loading&&selected===playerId}>
          Προβολή
        </button>
      </form>
      {#if loading&&selected===playerId}<p role="status">Φόρτωση αξιολογήσεων…</p>{/if}
      {#if error}<p role="alert" class="admin-error">{error}</p>{/if}
      {#if timeline&&timeline.player_id!==playerId}
        <div class="admin-panel history-tools">
          <p role="status">Επιλέξτε «Προβολή» για να δείτε τον νέο αθλητή.</p>
          <button type="button" class="admin-secondary" onclick={()=>playerId=selected}>Επιστροφή στον προηγούμενο αθλητή</button>
        </div>
      {:else if timeline}
        <div class="history-tools">
          <div>
            <h2>Ιστορικό αξιολογήσεων</h2>
            <p class="admin-muted" role="status">{rows.length} από {timeline.evaluations.length} στη λίστα{#if timeline.total>timeline.evaluations.length} · Σύνολο {timeline.total}{/if}</p>
          </div>
          {#if timeline.evaluations.length>1}
            <button type="button" class="admin-secondary" aria-pressed={notesOnly} onclick={()=>notesOnly=!notesOnly}>Μόνο με σημειώσεις</button>
            <label>Σειρά αξιολογήσεων
            <select aria-label="Σειρά αξιολογήσεων" bind:value={order}>
              <option value="recent">Νεότερες πρώτα</option>
              <option value="oldest">Παλαιότερες πρώτα</option>
            </select>
            </label>
          {/if}
        </div>
        {#if !rows.length&&notesOnly}<p>Καμία από τις αξιολογήσεις της λίστας δεν έχει σημειώσεις.</p>{/if}
        {#each rows as evaluation (evaluation.id)}
          <article class="admin-panel admin-record-panel">
            <div class="admin-record-header">
              <h2>{evaluation.summary||'Αξιολόγηση χωρίς τίτλο'}</h2>
              <span class="admin-muted">
                <time datetime={evaluation.created_at}>{dateLabel.format(new Date(evaluation.created_at))}</time> · Έκδοση {evaluation.revision}
              </span>
            </div>
            {#if evaluation.notes}<p class="whitespace-pre-wrap text-sm">{evaluation.notes}</p>{/if}
            <PlayerEvaluationReadout {evaluation}/>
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

<style>
  .history-tools{display:flex;align-items:center;gap:12px;flex-wrap:wrap;margin-block:8px}
  .history-tools>div{margin-right:auto}
  .history-tools h2{margin:0 0 4px}
  .history-tools :is(button,select){min-height:44px;width:auto}
  .history-tools button[aria-pressed=true]{color:var(--admin-accent);background:var(--admin-tint);border-color:var(--admin-accent)}
  article.admin-record-panel{border-left:3px solid var(--admin-accent-border);overflow-wrap:anywhere}
  .admin-record-header time{color:var(--admin-accent);font-weight:600}
  @media(max-width:640px){
    .history-tools>div{width:100%}
    .history-tools :is(button,select){flex:1 1 auto}
  }
</style>
