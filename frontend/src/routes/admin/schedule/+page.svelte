<script lang="ts">
  import {getContext,untrack} from 'svelte';
  import {browser} from '$app/env';
  import {goto} from '$app/navigation';
  import {page} from '$app/state';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import AdminAcademyTrainingPlans from '../../../lib/admin/AdminAcademyTrainingPlans.svelte';
  import {academyCoachWeek,academyMonthWindow,isAcademyScheduleGroupList,isAcademyTrainingList,upcomingAcademySessions}
    from '../../../lib/admin/academy-schedule.ts';
  import type {AdminRosterGroup,AcademyTrainingList} from '../../../lib/admin/academy-schedule.ts';

  const auth=getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  $effect(()=>{if(browser&&$auth.status==='anonymous')void goto('/admin/login',{replace:true});});
  const coachMode=$derived($auth.session?.user.role==='coach');
  const permitted=$derived($auth.status==='authenticated'&&!!$auth.session&&
    (['manager','super_admin'].includes($auth.session.user.role)||coachMode)&&
    $auth.session.user.organizations.some(org=>org.id==='lefteria_fc_academy')&&
    hasAdminPermission($auth.session.user.permissions,coachMode?'training:read_assigned':'training:read'));
  const canWritePlans=$derived(permitted&&!!$auth.session&&
    hasAdminPermission($auth.session.user.permissions,coachMode?'training:write_assigned':'training:write'));
  let month=$state(new Intl.DateTimeFormat('en-CA',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit'})
    .format(new Date()).slice(0,7));
  let groups=$state<AdminRosterGroup[]>([]);
  let groupId=$state('');
  let sessions=$state<AcademyTrainingList|null>(null);
  let loadingGroups=$state(false);
  let loadingSessions=$state(false);
  let error=$state('');
  let refresh=$state(0);
  const window=$derived.by(()=>{if(coachMode){void refresh;return academyCoachWeek();}return academyMonthWindow(month);});
  const upcoming=$derived(sessions?upcomingAcademySessions(sessions,
    new Intl.DateTimeFormat('en-CA',{timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date())):[]);
  const sessionDate=new Intl.DateTimeFormat('el-CY',{timeZone:'Asia/Nicosia',weekday:'short',day:'numeric',month:'short'});
  const allSessions=$derived([...(sessions?.sessions??[])].sort((a,b)=>a.day.localeCompare(b.day)||a.id.localeCompare(b.id)));
  const sessionViews=$derived([
    {label:'Όλες',rows:allSessions},
    {label:'Από σήμερα',rows:upcoming},
    {label:'Ακυρωμένες ή στο αρχείο',rows:allSessions.filter(s=>s.is_cancelled||s.is_archived)}
  ]);
  let view=$state(0);

  $effect(()=>{
    const allowed=permitted,actor=$auth.session?.user.id,coach=coachMode;
    const requestedGroup=page.url.searchParams.get('group_id');
    void actor;void refresh;
    groups=[];groupId='';sessions=null;
    if(!browser||!allowed)return;
    const ctrl=new AbortController();loadingGroups=true;error='';
    untrack(()=>{void(async()=>{
      try{
        const res=await fetch((coach?'/api/admin/academy/training/plans/assigned-groups':'/api/admin/football/audiences')+'?organization_id=lefteria_fc_academy',{
          credentials:'same-origin',cache:'no-store',signal:ctrl.signal});
        if(ctrl.signal.aborted)return;
        if(res.status===401||res.status===403){void auth.bootstrap();throw Error('Η εξουσιοδότηση άλλαξε.');}
        if(!res.ok)throw Error('Δεν φορτώθηκαν τα τμήματα.');
        const data:unknown=await res.json();
        if(!isAcademyScheduleGroupList(data))throw Error('Μη επαληθευμένη λίστα τμημάτων.');
        if(!ctrl.signal.aborted){
          groups=data.groups;
          groupId=data.groups.find(g=>g.id===requestedGroup)?.id??data.groups[0]?.id??'';
        }
      }catch(e){if(!ctrl.signal.aborted)error=e instanceof Error?e.message:'Πρόβλημα σύνδεσης.';}
      finally{if(!ctrl.signal.aborted)loadingGroups=false;}
    })();});
    return()=>ctrl.abort();
  });
  $effect(()=>{
    const allowed=permitted,actor=$auth.session?.user.id,group=groupId,dates=window;
    void actor;void refresh;sessions=null;view=0;loadingSessions=false;
    if(!browser||!allowed||!group||!groups.some(g=>g.id===group)||!dates)return;
    const ctrl=new AbortController();loadingSessions=true;error='';
    untrack(()=>{void(async()=>{
      try{
        const params=new URLSearchParams({organization_id:'lefteria_fc_academy',
          group_id:group,start:dates.start,end:dates.end});
        const res=await fetch('/api/admin/academy/training?'+params,{
          credentials:'same-origin',cache:'no-store',signal:ctrl.signal});
        if(ctrl.signal.aborted)return;
        if(res.status===401||res.status===403){void auth.bootstrap();throw Error('Τα δικαιώματα άλλαξαν.');}
        if(!res.ok)throw Error('Το επιλεγμένο πρόγραμμα δεν είναι διαθέσιμο.');
        const data:unknown=await res.json();
        if(!isAcademyTrainingList(data,group,dates.start,dates.end))
          throw Error('Μη επαληθευμένο πρόγραμμα προπονήσεων.');
        if(!ctrl.signal.aborted)sessions=data;
      }catch(e){if(!ctrl.signal.aborted)error=e instanceof Error?e.message:'Σφάλμα προπονήσεων.';}
      finally{if(!ctrl.signal.aborted)loadingSessions=false;}
    })();});
    return()=>ctrl.abort();
  });
</script>

<svelte:head><title>Πρόγραμμα προπονήσεων Ακαδημίας | Λευτεριά FC OS</title><meta name="robots" content="noindex"/></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="schedule" busy={$auth.busy} onLogout={()=>void auth.logout()}>
    <section class="academy-schedule" aria-labelledby="academy-schedule-title" data-testid="admin-academy-schedule">
      <header class="admin-workspace-intro">
        <h1 id="academy-schedule-title">{coachMode?'Τα τμήματά μου':'Πρόγραμμα προπονήσεων'}</h1>
        <p class="intro">{coachMode?'Προετοιμάστε προπονήσεις, ασκήσεις και παρουσίες μόνο για τα ανατεθειμένα τμήματά σας.':'Εγκεκριμένο ημερολόγιο και ιδιωτικός σχεδιασμός προπονήσεων.'}</p>
      </header>
      {#if !permitted}
        <p role="alert">Η προβολή επιτρέπεται μόνο στην εξουσιοδοτημένη διαχείριση της Ακαδημίας.</p>
      {:else}
        {#if coachMode}<a class="go-attendance" href="/admin/drills">Κεντρική βιβλιοθήκη ασκήσεων ›</a>{/if}
        <div class="filters">
          <label>Τμήμα
            <select bind:value={groupId} disabled={loadingGroups||loadingSessions}>
              {#if !groups.length}<option value="">Χωρίς διαθέσιμα τμήματα</option>{/if}
              {#each groups as group (group.id)}
                <option value={group.id}>{group.name}</option>
              {/each}
            </select>
          </label>
          {#if coachMode}<div class="notice" data-testid="coach-week-window"><strong>Επόμενες 7 ημέρες</strong> · {window?.start} – {window?.end}</div>
          {:else}<label>Μήνας
            <input type="month" bind:value={month} min="2024-01" max="2032-12"/>
          </label>{/if}
          <button type="button" onclick={()=>refresh++} disabled={loadingGroups||loadingSessions}>Ανανέωση</button>
        </div>
        {#if error}<p class="notice error" role="alert">{error}</p>{/if}
        {#if loadingGroups||loadingSessions}
          <p role="status">Φόρτωση εγκεκριμένου προγράμματος…</p>
        {:else if sessions}
          <div class="schedule-head">
            <h2>{groups.find(g=>g.id===groupId)?.name}</h2>
            {#if hasAdminPermission($auth.session.user.permissions,coachMode?'attendance:read_assigned':'attendance:read')}
              <a class="go-attendance" href={`/admin/attendance?group_id=${encodeURIComponent(groupId)}`}>
                Παρουσιολόγιο τμήματος ›
              </a>
            {/if}
          </div>
          {#if sessions.sessions.length===0}
            <p class="notice">Δεν υπάρχουν καταχωρημένες προπονήσεις για αυτό το τμήμα και την επιλεγμένη περίοδο.</p>
          {:else}
            <div class="admin-workspace-tabs session-tabs" role="group" aria-label="Προβολή προπονήσεων">
              {#each sessionViews as item,i (item.label)}
                <button type="button" aria-pressed={i===view} onclick={()=>view=i}>{item.label} · {item.rows.length}</button>
              {/each}
            </div>
            <p class="notice" role="status">
              {sessionViews[view].rows.length} από {allSessions.length} στη λίστα
              {#if allSessions.length<sessions.total} · Σύνολο περιόδου {sessions.total}{/if}
              {#if view===1} · Μόνο ενεργές προπονήσεις{/if}
            </p>
            {#if !sessionViews[view].rows.length}<p>Καμία προπόνηση σε αυτή την προβολή.</p>{/if}
            <ol class="schedule-list">
              {#each sessionViews[view].rows as session (session.id)}
                <li class:cancelled={session.is_cancelled||session.is_archived}>
                  <time datetime={session.day}>{sessionDate.format(new Date(session.day+'T12:00:00Z'))}</time>
                  <strong>{session.title}</strong>
                  <span>{session.is_archived?'Αρχειοθετημένη':session.is_cancelled?'Ακυρωμένη':'Καταχωρισμένη'}</span>
                </li>
              {/each}
            </ol>
          {/if}
        {:else if !loadingGroups&&!loadingSessions&&groups.length===0}
          <p class="notice">Δεν υπάρχουν διαθέσιμα τμήματα για τον συγκεκριμένο οργανισμό.</p>
        {/if}
        {#if window && groupId && groups.some(g=>g.id===groupId)}
          {#key $auth.session.user.id+':'+groupId+':'+window.start+':'+window.end}
            <AdminAcademyTrainingPlans {groupId}
              from={window.start} to={window.end}
              actor={$auth.session.user.id} allowed={permitted}
              canWrite={canWritePlans} {coachMode}/>
          {/key}
        {/if}
      {/if}
    </section>
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status==='unavailable'} busy={$auth.busy}
    error={$auth.error} onRetry={()=>void auth.bootstrap()} onLogout={()=>void auth.logout()}/>
{/if}
<style>
  .academy-schedule{width:100%;max-width:none;min-width:0;margin:0 auto;padding-bottom:60px}
  .schedule-head{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;margin-block:16px 8px;overflow-wrap:anywhere}
  .schedule-head h2{margin:0}
  .session-tabs button{min-height:44px}
  h1{font-family:'Fira Sans Extra Condensed',sans-serif}
  .intro,.notice{color:var(--admin-muted);font-size:13px;line-height:1.7}
  .filters{display:flex;flex-wrap:wrap;align-items:end;gap:12px;margin:12px 0;padding:14px;background:var(--admin-soft);border:1px solid var(--admin-line)}
  .filters label{display:grid;gap:7px;color:var(--admin-accent);font-size:12px;min-width:0;flex:1 1 190px}
  .filters label:first-child{flex-grow:2}
  .filters select,.filters input,.filters button{min-height:44px;background:var(--admin-soft);color:var(--admin-text);border:1px solid var(--admin-line);border-radius:7px;padding:9px}
  .filters button{color:var(--admin-accent)}
  .schedule-list{list-style:none;padding:0;display:grid;gap:9px}
  .schedule-list li{display:grid;grid-template-columns:minmax(105px,.5fr) minmax(140px,2fr) auto;gap:10px;align-items:center;background:var(--admin-soft);border:1px solid var(--admin-line);border-left:3px solid var(--admin-accent);padding:13px}
  .schedule-list time{font-size:13px;color:var(--admin-accent);font-weight:700}
  .schedule-list strong{overflow-wrap:anywhere;font-size:14px}
  .schedule-list span{font-size:11px;color:var(--admin-muted)}
  .schedule-list li.cancelled{border-left-color:var(--admin-muted)}
  .cancelled time,.cancelled strong{color:var(--admin-muted)}
  .go-attendance{display:inline-flex;align-items:center;color:var(--admin-accent);min-height:44px;font-weight:700}
  .error{color:var(--admin-error-ink)}
  @media(max-width:640px){
    .schedule-list li{grid-template-columns:1fr auto;gap:5px}
    .schedule-list strong{grid-column:1/-1;grid-row:2}
    .session-tabs{display:grid;grid-template-columns:1fr 1fr}
    .session-tabs button:last-child{grid-column:1/-1}
    .filters label:first-child{flex-basis:100%}
    .filters button{flex:1 0 max-content;white-space:nowrap}
  }
</style>
