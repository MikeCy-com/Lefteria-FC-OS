<script lang="ts">
  import ChoiceSearch from '../../../lib/ui/ChoiceSearch.svelte';
  import AdminListControls from '../../../lib/admin/AdminListControls.svelte';
  import {orderRecords,type ListOrder} from '../../../lib/admin/records-table.ts';
  import ContextHint from '../../../lib/ui/ContextHint.svelte';
  import {getContext,untrack} from 'svelte';
  import {browser} from '$app/env';
  import {beforeNavigate,goto} from '$app/navigation';
  import {page} from '$app/state';
  import {ADMIN_AUTH_CONTEXT,type AdminAuthController} from '../../../lib/admin/controller.ts';
  import {hasAdminPermission} from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import AdminAcademyTrainingPlans from '../../../lib/admin/AdminAcademyTrainingPlans.svelte';
  import MatchAnalysisStudio from '../../../lib/football/MatchAnalysisStudio.svelte';
  import {academyCoachWeek,academyMonthWindow,isAcademyScheduleGroupList,isAcademyTrainingList,upcomingAcademySessions}
    from '../../../lib/admin/academy-schedule.ts';
  import type {AdminRosterGroup,AcademyTrainingList,AcademyTrainingSession} from '../../../lib/admin/academy-schedule.ts';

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
  let analysisSessionId=$state<string|null>(null);
  let loadingGroups=$state(false);
  let loadingSessions=$state(false);
  let groupError=$state(''),error=$state('');
  let refresh=$state(0);
  const requestedGroup=$derived(page.url.searchParams.get('group_id'));
  const duplicateGroup=$derived(page.url.searchParams.getAll('group_id').length>1);
  const task=$derived(page.url.searchParams.get('view'));
  let plansEngaged=$state(false);
  let planBusy=$state(false),seriesWriting=$state(false);
  const showingPlans=$derived(task==='plans'||(task===null&&sessions?.sessions.length===0));
  const confirmLeave=()=>!planBusy||globalThis.confirm('Θέλετε να φύγετε από το πλάνο; Τυχόν μη αποθηκευμένες αλλαγές θα χαθούν.');
  beforeNavigate(navigation=>{
    if(seriesWriting){navigation.cancel();return;}
    if(!browser||!permitted||!planBusy)return;
    if(navigation.willUnload||!confirmLeave())navigation.cancel();
  });
  function selectGroup(id:string){
    if(!groups.some(group=>group.id===id)||planBusy)return;
    const destination=new URL(page.url.href);
    destination.searchParams.set('group_id',id);
    void goto(destination,{reset:false});
  }
  function selectTask(next:'calendar'|'plans'){
    if(!permitted||!groupId||!window||planBusy||task===next)return;
    const destination=new URL(page.url.href);
    destination.searchParams.set('view',next);
    void goto(destination,{replace:true,reset:false});
  }
  function planTaskChanged(busy:boolean){
    planBusy=busy;
    if(busy)plansEngaged=true;
  }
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
  let view=$state(0),sessionQuery=$state(''),sessionOrder=$state(-1);
  const sessionOrders:ListOrder<AcademyTrainingSession>[]=[
    {label:'Πιο πρόσφατες',by:row=>row.day,descending:true},
    {label:'Τίτλος',by:row=>row.title}
  ];
  const sessionLabel=(day:string)=>sessionDate.format(new Date(day+'T12:00:00Z'));
  const listed=$derived(orderRecords(sessionViews[view].rows,sessionOrders[sessionOrder],sessionQuery,
    row=>[row.title,row.day,row.day.split('-').reverse().join('/'),sessionLabel(row.day)].join(' ')));

  $effect(()=>{
    const allowed=permitted,actor=$auth.session?.user.id,coach=coachMode;
    void requestedGroup;void duplicateGroup;void actor;void refresh;
    groups=[];groupId='';sessions=null;analysisSessionId=null;
    groupError='';loadingGroups=false;
    if(!browser||!allowed)return;
    const ctrl=new AbortController();loadingGroups=true;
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
          groupId=requestedGroup===null?(data.groups[0]?.id??''):
            duplicateGroup?'':(data.groups.find(g=>g.id===requestedGroup)?.id??'');
        }
      }catch(e){if(!ctrl.signal.aborted)groupError=e instanceof Error?e.message:'Πρόβλημα σύνδεσης.';}
      finally{if(!ctrl.signal.aborted)loadingGroups=false;}
    })();});
    return()=>ctrl.abort();
  });
  $effect(()=>{
    const allowed=permitted,actor=$auth.session?.user.id,group=groupId,dates=window;
    void actor;void refresh;sessions=null;view=0;analysisSessionId=null;sessionQuery='';sessionOrder=-1;
    loadingSessions=false;error='';plansEngaged=false;
    if(!browser||!allowed||!group||!groups.some(g=>g.id===group)||!dates||task==='plans')return;
    const ctrl=new AbortController();loadingSessions=true;
    untrack(()=>{void(async()=>{
      try{
        const params=new URLSearchParams({organization_id:'lefteria_fc_academy',
          group_id:group,start:dates.start,end:dates.end});
        const res=await fetch('/api/admin/academy/training?'+params,{
          credentials:'same-origin',cache:'no-store',signal:ctrl.signal});
        if(ctrl.signal.aborted)return;
        if(res.status===401||res.status===403){
          groups=[];groupId='';groupError='Τα δικαιώματα άλλαξαν.';
          void auth.bootstrap();return;
        }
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

<svelte:head><title>Πρόγραμμα προπονήσεων Ακαδημίας | Λευτεριά FC</title><meta name="robots" content="noindex"/></svelte:head>
{#if $auth.status==='authenticated'&&$auth.session}
  <AdminFrame user={$auth.session.user} active="schedule" busy={$auth.busy} onLogout={()=>{if(confirmLeave())void auth.logout();}}>
    <section class="academy-schedule admin-route-workspace" aria-labelledby="academy-schedule-title" data-testid="admin-academy-schedule">
      <header class="admin-workspace-intro">
        <h1 class="admin-repeat-title" id="academy-schedule-title">{coachMode?'Τα τμήματά μου':'Πρόγραμμα προπονήσεων'}</h1>
      </header>
      {#if !permitted}
        <p role="alert">Η προβολή επιτρέπεται μόνο στην εξουσιοδοτημένη διαχείριση της Ακαδημίας.</p>
      {:else}
        <div class="filters">
          <ChoiceSearch title="Τμήμα">
            <div class="group-label">
              <label for="schedule-group">Τμήμα</label>
              <select id="schedule-group" value={groupId} onchange={event=>selectGroup(event.currentTarget.value)} disabled={loadingGroups||loadingSessions||planBusy||!groups.length}>
                {#if !groupId}<option value="" disabled>{loadingGroups?'Φόρτωση…':'Επιλέξτε τμήμα'}</option>{/if}
                {#each groups as group (group.id)}
                  <option value={group.id}>{group.name}</option>
                {/each}
              </select>
            </div>
          </ChoiceSearch>
          {#if coachMode}<div class="notice" data-testid="coach-week-window"><strong>Επόμενες 7 ημέρες</strong> · {window?.start} – {window?.end}</div>
          {:else}<label>Μήνας
            <input type="month" bind:value={month} min="2024-01" max="2032-12" disabled={planBusy}/>
          </label>{/if}
          <button type="button" onclick={()=>refresh++} disabled={loadingGroups||loadingSessions||planBusy}>Ανανέωση</button>
          <ContextHint label="Πού θα βρω την προπόνησή μου;" context={[$auth.session?.user.id,groupId,month,coachMode].join(":")}>
            <p>Το ημερολόγιο δείχνει τις δημοσιευμένες προπονήσεις. Για πρόχειρα και εγκρίσεις ανοίξτε τα πλάνα του ίδιου τμήματος και της ίδιας περιόδου.</p>
            {#if coachMode}<p>Βλέπετε μόνο τα τμήματά σας για τις επόμενες 7 ημέρες.</p>{/if}
          </ContextHint>
        </div>
        {#if groupId&&window}
          <div class="admin-workspace-tabs" role="group" aria-label="Προπονήσεις τμήματος">
            <button type="button" aria-pressed={!showingPlans} disabled={planBusy} onclick={()=>selectTask('calendar')}>Ημερολόγιο</button>
            <button type="button" aria-pressed={showingPlans} disabled={planBusy} onclick={()=>selectTask('plans')}>Πλάνα προπόνησης</button>
            {#if hasAdminPermission($auth.session.user.permissions,coachMode?'attendance:read_assigned':'attendance:read')}
              <a class="go-attendance" href={`/admin/attendance?group_id=${encodeURIComponent(groupId)}`}>Παρουσίες</a>
            {/if}
            <a class="go-attendance" href="/admin/drills">Βιβλιοθήκη ασκήσεων</a>
          </div>
        {:else if !loadingGroups}
          <a class="go-attendance" href="/admin/drills">Βιβλιοθήκη ασκήσεων</a>
        {/if}
        {#if loadingGroups||loadingSessions}
          <p role="status">Φόρτωση εγκεκριμένου προγράμματος…</p>
        {:else if groupError||error}
          <p class="notice error" role="alert">{groupError||error}</p>
          <button class="admin-secondary" type="button" onclick={()=>refresh++}>Δοκιμή ξανά</button>
        {:else if !groups.length}
          <p class="notice" role="status">{coachMode?'Δεν σας έχει ανατεθεί τμήμα της Ακαδημίας.':'Δεν υπάρχουν διαθέσιμα τμήματα στην Ακαδημία.'}</p>
        {:else if !groupId}
          <p class="notice error" role="alert">Το τμήμα του συνδέσμου δεν είναι διαθέσιμο. Επιλέξτε τμήμα από τη λίστα.</p>
        {:else if !window}
          <p class="notice error" role="alert">Επιλέξτε έγκυρο μήνα.</p>
        {:else if sessions}
          {#if !sessions.sessions.length&&task!=='plans'&&!plansEngaged}
            <p class="notice" role="status">Δεν υπάρχουν δημοσιευμένες προπονήσεις για αυτό το τμήμα και την επιλεγμένη περίοδο.</p>
          {:else if !showingPlans}
            <div class="admin-workspace-tabs session-tabs" role="group" aria-label="Προβολή προπονήσεων">
              {#each sessionViews as item,i (item.label)}
                <button type="button" aria-pressed={i===view} disabled={!!analysisSessionId} onclick={()=>view=i}>{item.label} · {item.rows.length}</button>
              {/each}
            </div>
            <AdminListControls label="Φίλτρα προγράμματος" searchLabel="Τίτλος ή ημερομηνία"
              bind:query={sessionQuery} orders={sessionOrders} bind:order={sessionOrder}
              disabled={!!analysisSessionId} filtered={view!==0} reset={()=>view=0}/>
            <p class="notice" role="status">
              {listed.length} από {allSessions.length} στη λίστα
              {#if allSessions.length<sessions.total} · Σύνολο περιόδου {sessions.total}{/if}
              {#if view===1} · Μόνο ενεργές προπονήσεις{/if}
            </p>
            {#if !listed.length}<p>{sessionQuery?'Δεν βρέθηκε προπόνηση με αυτά τα φίλτρα.':'Καμία προπόνηση σε αυτή την προβολή.'}</p>{/if}
            <ol class="schedule-list">
              {#each listed as session (session.id)}
                <li class:cancelled={session.is_cancelled||session.is_archived}>
                  <time datetime={session.day}>{sessionLabel(session.day)}</time>
                  <strong>{session.title}</strong>
                  <span>{session.is_archived?'Αρχειοθετημένη':session.is_cancelled?'Ακυρωμένη':'Καταχωρισμένη'}</span>
                  {#if !session.is_archived&&!session.is_cancelled}
                    <div class="session-analysis">
                      <button type="button" class="analysis-toggle" data-testid="admin-training-analysis-open" aria-expanded={analysisSessionId===session.id}
                        onclick={()=>analysisSessionId=analysisSessionId===session.id?null:session.id}>Ανάλυση βίντεο προπόνησης</button>
                      {#if analysisSessionId===session.id}
                        {#key JSON.stringify([$auth.session.user.id,$auth.session.user.role,groupId,session.id,session.day])}
                          <MatchAnalysisStudio trainingContext={{title:session.title,date:session.day}} onClose={()=>analysisSessionId=null}/>
                        {/key}
                      {/if}
                    </div>
                  {/if}
                </li>
              {/each}
            </ol>
          {/if}
        {/if}
        {#if permitted && !loadingGroups && !groupError && showingPlans && window && groupId && groups.some(g=>g.id===groupId)}
          {#key $auth.session.user.id+':'+groupId+':'+window.start+':'+window.end}
            <AdminAcademyTrainingPlans onSeriesWrite={active=>seriesWriting=active} {groupId} groupName={groups.find(g=>g.id===groupId)?.name??''}
              from={window.start} to={window.end}
              actor={$auth.session.user.id} allowed={permitted}
              canWrite={canWritePlans} {coachMode} onTaskChange={planTaskChanged}/>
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
  .session-tabs button{min-height:44px}
  h1{font-family:'Fira Sans Extra Condensed',sans-serif}
  .notice{color:var(--admin-muted);font-size:13px;line-height:1.7}
  .filters{display:flex;flex-wrap:wrap;align-items:end;gap:12px;margin:12px 0;padding:14px;background:var(--admin-soft);border:1px solid var(--admin-line)}
  .filters > label,.filters .group-label{display:grid;gap:7px;color:var(--admin-accent);font-size:12px;min-width:0;flex:1 1 190px}
  .filters .group-label,.filters > :global(.choice-search.available){flex-grow:2}
  .filters select,.filters input{min-width:0;max-width:100%;box-sizing:border-box}
  .filters select,.filters input,.filters button{min-height:44px;background:var(--admin-soft);color:var(--admin-text);border:1px solid var(--admin-line);border-radius:7px;padding:9px}
  .filters button{color:var(--admin-accent)}
  .schedule-list{list-style:none;padding:0;display:grid;gap:9px}
  .schedule-list li{display:grid;grid-template-columns:minmax(105px,.5fr) minmax(140px,2fr) auto;gap:10px;align-items:center;background:var(--admin-soft);border:1px solid var(--admin-line);border-left:3px solid var(--admin-accent);padding:13px}
  .schedule-list time{font-size:13px;color:var(--admin-accent);font-weight:700}
  .schedule-list strong{overflow-wrap:anywhere;font-size:14px}
  .schedule-list span{font-size:11px;color:var(--admin-muted)}
  .session-analysis{grid-column:1/-1;min-width:0;display:grid;gap:8px}.analysis-toggle{justify-self:start;min-height:44px;padding:8px 12px;color:var(--admin-text);background:var(--admin-soft);border:1px solid var(--admin-line);border-radius:7px;cursor:pointer}
  .schedule-list li.cancelled{border-left-color:var(--admin-muted)}
  .cancelled time,.cancelled strong{color:var(--admin-muted)}
  .go-attendance{display:inline-flex;align-items:center;color:var(--admin-accent);min-height:44px;font-weight:700}
  .error{color:var(--admin-error-ink)}
  @media(max-width:640px){
    .schedule-list li{grid-template-columns:1fr auto;gap:6px 12px}
    .schedule-list strong{grid-row:2;grid-column:1/-1;font-size:1rem}
    .schedule-list span{font-size:.8125rem}
    .filters{display:grid;grid-template-columns:minmax(0,1fr) auto 44px;gap:10px 8px;padding:10px}
    .filters > :global(.choice-search){display:grid;grid-column:1/-1;min-width:0}
    .filters .notice{min-width:0;overflow-wrap:anywhere}
    .filters input,.filters select{width:100%;padding-inline:5px}
    .filters button{padding-inline:8px}
    .filters > :global([data-context-hint]){justify-self:end}
    .academy-schedule .admin-workspace-tabs{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:2px}
    .academy-schedule .admin-workspace-tabs :is(a,button){font-size:.875rem;text-align:center;padding:8px 4px}
    .session-tabs button:last-child{grid-column:1/-1}
  }
</style>
