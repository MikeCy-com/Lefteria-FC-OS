<script lang="ts">
  import {publicationChanged} from '../public/publication-updates';
  import {page} from '$app/state';
  import {goto} from '$app/navigation';
  import {resolveWorkspaceSection} from './workspace-sections.ts';
  import {groupWorkspaceHref} from './group-workspace-navigation.ts';
  import {hasAdminPermission} from './permissions.ts';
  import {groupWorkspaceAccess} from './workspace-access.ts';
  import type {WebAdminSession} from './controller.ts';
  import AdminAcademyTrainingPlans from './AdminAcademyTrainingPlans.svelte';
  import AdminGroupCalendar from './AdminGroupCalendar.svelte';
  import AdminGroupAttendancePanel from './AdminGroupAttendancePanel.svelte';
  import AdminGroupPublishedInsights from './AdminGroupPublishedInsights.svelte';
  import AdminGroupPublishedFixtures from './AdminGroupPublishedFixtures.svelte';
  import AdminGroupMatchSettings from './AdminGroupMatchSettings.svelte';
  import AdminGroupNameEditor from './AdminGroupNameEditor.svelte';
  import AdminGroupMatchDraftPanel from './AdminGroupMatchDraftPanel.svelte';
  import AdminRosterPlayersPanel from './AdminRosterPlayersPanel.svelte';
  import AdminAcademyGroupProfilePanel from './AdminAcademyGroupProfilePanel.svelte';
  import AdminFirstTeamProfilePanel from './AdminFirstTeamProfilePanel.svelte';
  import AdminCoachDirectoryPanel from './AdminCoachDirectoryPanel.svelte';
  import {academyMonthWindow} from './academy-schedule.ts';

  type Owner='lefteria_fc'|'lefteria_fc_academy';
  type Group={id:string;name:string;kind:'team'|'academy_group';active_players:number};
  type Tab='players'|'calendar'|'training'|'attendance'|'matches'|'coaches'|'insights'|'settings';
  let {group,groups,organization,user,canCreate,canReadAttendance,onExpired,onRevoked,onChanged}:{
    group:Group;groups:Group[];organization:Owner;user:WebAdminSession['user'];
    canCreate:boolean;canReadAttendance:boolean;
    onExpired:()=>void;onRevoked:()=>void;onChanged:()=>void;
  }=$props();
  let matchRevision=$state(0),seriesWriting=$state(false);
  let month=$state(new Intl.DateTimeFormat('en-CA',{
    timeZone:'Asia/Nicosia',year:'numeric',month:'2-digit'
  }).format(new Date()).slice(0,7));
  const range=$derived(academyMonthWindow(month));
  const access=$derived(groupWorkspaceAccess(user,organization,canCreate,canReadAttendance));
  const canTrainingWrite=$derived(access.trainingWrite);
  const canAttendanceWrite=$derived(access.attendanceWrite);
  const canEvaluate=$derived(access.profileWrite);
  const canPrivate=$derived(access.profileWrite);
  const canAnnounce=$derived(access.announcements);
  const canFinance=$derived(access.finance);
  const visibleTabs=$derived((['players','calendar','training','attendance','matches','coaches','insights','settings'] as Tab[]).filter(item=>item==='insights'?access.matches||access.settings:access[item]));
  // URL is the single source of truth for navigation. Access is still
  // checked independently on every data request.
  const tab=$derived(resolveWorkspaceSection(page.url.searchParams.get('tab')??'',visibleTabs,'players'));
  function tabHref(next:Tab){return groupWorkspaceHref(organization,group.id,next);}
  function openTab(next:Tab){
    if(!visibleTabs.includes(next)||next===tab)return;
    void goto(tabHref(next));
  }
</script>

<section class="group-operating-space" data-testid="admin-group-embedded-workspace">
  <nav class="group-operation-tabs admin-workspace-tabs" aria-label={'Ενότητες '+group.name}
    data-testid="admin-group-tabs">
    {#if access.players}<a href={tabHref('players')} aria-current={tab==='players'?'page':undefined} data-testid="admin-group-players-link">Ρόστερ ({group.active_players})</a>{/if}
    {#if access.calendar}<a href={tabHref('calendar')} aria-current={tab==='calendar'?'page':undefined} data-testid="admin-group-calendar-link">Ημερολόγιο</a>{/if}
    {#if access.training}
      <a href={tabHref('training')} aria-current={tab==='training'?'page':undefined} data-testid="admin-group-training-link">Προπονήσεις</a>
    {/if}
    {#if access.attendance}
      <a href={tabHref('attendance')} aria-current={tab==='attendance'?'page':undefined} data-testid="admin-group-attendance-link">Παρουσίες</a>
    {/if}
    {#if access.matches}<a href={tabHref('matches')} aria-current={tab==='matches'?'page':undefined} data-testid="admin-group-matches-link">Αγώνες & αποτελέσματα</a>{/if}
    {#if access.matches||access.settings}<a href={tabHref('insights')} aria-current={tab==='insights'?'page':undefined} data-testid="admin-group-insights-link">Στατιστικά & γκαλερί</a>{/if}
    {#if access.coaches}
      <a href={tabHref('coaches')} aria-current={tab==='coaches'?'page':undefined} data-testid="admin-group-coaches-link">Προπονητές</a>
    {/if}
    {#if canAnnounce}
      <a class="group-notice-link" data-testid="admin-group-app-announcements-link"
        href={'/admin/announcements?organization_id='+encodeURIComponent(organization)+
          '&group_id='+encodeURIComponent(group.id)}>
        Ανακοινώσεις εφαρμογής <span aria-hidden="true">↗</span>
      </a>
    {/if}
    {#if access.settings}
      <a href={tabHref('settings')} aria-current={tab==='settings'?'page':undefined} data-testid="admin-group-settings-link">Ρυθμίσεις</a>
    {/if}
  </nav>

  {#key organization+':'+group.id+':'+user.id+':'+tab}
    <div class="group-operation-content" data-testid="admin-group-tab-content">
      {#if !visibleTabs.length}
        <p role="status">Δεν υπάρχουν διαθέσιμες ενέργειες για αυτό το τμήμα.</p>
      {:else if tab==='players' && access.players}

        {#if access.players}
          <AdminRosterPlayersPanel owner={organization} actorId={user.id} {groups} focusGroupId={group.id}
            allowPrivate={canPrivate} allowEvaluationWrite={canEvaluate} allowFinance={canFinance} allowFinanceWrite={canFinance&&hasAdminPermission(user.permissions,'finance:write')} allowAssignments={access.profileWrite}
            canReadAttendance={access.attendance} canWriteAttendance={canAttendanceWrite}
            allowAttendanceHistory={organization==='lefteria_fc_academy'&&user.role==='super_admin'&&hasAdminPermission(user.permissions,'attendance:read')}
            allowTrainingProgress={organization==='lefteria_fc_academy'&&user.role==='super_admin'}
            allowScopedTrainingProgress={organization==='lefteria_fc_academy'&&user.role==='manager'&&access.training}
            allowGuardianReview={organization==='lefteria_fc_academy'&&user.role==='super_admin'&&canEvaluate}
            allowGoalManagement={user.role==='super_admin'}
            allowGoalRead={user.role==='manager' && organization==='lefteria_fc_academy'}
            {onExpired} {onRevoked} {onChanged}/>
        {:else}
          <p role="status">Η διαχείριση ατομικών φακέλων απαιτεί επαληθευμένα δικαιώματα.</p>
        {/if}
      {:else if tab==='calendar' && access.calendar}
        <AdminGroupCalendar {organization} groupId={group.id} actorId={user.id} training={access.training} attendance={access.attendance} matches={access.matches} matchDrafts={access.matchWrite} {month}
          onMonthChanged={value=>month=value} onTraining={()=>openTab(access.training?'training':'attendance')} onMatches={()=>openTab('matches')} {onExpired} {onRevoked}/>
      {:else if tab==='training' && access.training && range}
        {#if organization==='lefteria_fc_academy'&&(hasAdminPermission(user.permissions,'training:read')||hasAdminPermission(user.permissions,'training:read_assigned'))}
          <a href="/admin/drills">Βιβλιοθήκη ασκήσεων · Κεντρική Ακαδημίας</a>
        {/if}
        <label class="group-month">Μήνας προπονήσεων
          <input type="month" bind:value={month} disabled={seriesWriting} min="2024-01" max="2032-12"/>
        </label>
        <AdminAcademyTrainingPlans onSeriesWrite={active=>seriesWriting=active} groupId={group.id} groupName={group.name}
          from={range.start} to={range.end} actor={user.id}
          allowed={access.training} canWrite={canTrainingWrite}/>
      {:else if tab==='attendance' && access.attendance}
        <AdminGroupAttendancePanel groupId={group.id} actorId={user.id}
          canRead={canReadAttendance} canWrite={canAttendanceWrite}/>
      {:else if tab==='matches' && access.matches}
        {#if access.matchWrite}
          <AdminGroupMatchDraftPanel groupId={group.id} {organization}
            actorId={user.id} canWrite={access.matchWrite} groupName={group.name} onPublished={()=>{matchRevision++;publicationChanged();}}/>
        {/if}
        <AdminGroupPublishedFixtures groupId={group.id} {organization} actorId={user.id} publicationRevision={matchRevision}/>
      {:else if tab==='insights' && (access.matches||access.settings)}
        <AdminGroupPublishedInsights {organization} groupId={group.id} actorId={user.id}/>
      {:else if tab==='coaches' && access.coaches}
        <AdminCoachDirectoryPanel owner={organization} actorId={user.id}
          {groups} focusGroupId={group.id} {onExpired} {onRevoked}/>
      {:else if tab==='settings' && access.settings}
        <AdminGroupNameEditor owner={organization} groupId={group.id} groupName={group.name}
          actorId={user.id} allowed={access.settings} {onExpired} {onRevoked} {onChanged}/>
        {#if organization==='lefteria_fc'}
          <AdminFirstTeamProfilePanel actorId={user.id} groups={[group]}
            canPublish={['manager','super_admin'].includes(user.role) && user.organizations.some(org=>org.id==='lefteria_fc') &&
              hasAdminPermission(user.permissions,'teams:write') && hasAdminPermission(user.permissions,'news:write')}
            {onExpired} {onRevoked}/>
        {:else}
          <AdminAcademyGroupProfilePanel actorId={user.id} groups={[group]}
            {onExpired} {onRevoked}/>
        {/if}
        <AdminGroupMatchSettings {organization} groupId={group.id}/>
      {/if}
    </div>
  {/key}
</section>
<style>
  .group-operating-space{min-width:0;max-width:100%}
  .group-operation-tabs{margin:12px 0}
  .group-operation-tabs a{gap:4px;justify-content:center;text-align:center}
  .group-operation-tabs .group-notice-link{border:1px dashed var(--admin-border)}
  .group-operation-content{display:grid;gap:15px;min-width:0}
  .group-operation-content>.admin-muted{margin:0}
  .group-month{display:grid;gap:6px;justify-self:start;font-size:12px;color:var(--admin-accent)}
  .group-month input{min-width:180px;min-height:43px}
  @media(max-width:650px){
    .group-operating-space .group-operation-tabs{display:grid;grid-template-columns:repeat(2,minmax(0,1fr))}
    .group-operation-tabs a:last-child:nth-child(odd){grid-column:1/-1}
  }
  @media(min-width:390px) and (max-width:650px){
    .group-operating-space .group-operation-tabs{grid-template-columns:repeat(3,minmax(0,1fr))}
    .group-operation-tabs a:last-child:nth-child(odd){grid-column:auto}
    .group-operation-tabs a:last-child:nth-child(3n+1){grid-column:1/-1}
  }
</style>
