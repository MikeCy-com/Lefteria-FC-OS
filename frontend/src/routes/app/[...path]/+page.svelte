<script lang="ts">
  import { getContext } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { browser } from '$app/env';
  import MobileShell from '../../../lib/mobile/components/MobileShell.svelte';
  import MobileGuestHome from '../../../lib/mobile/components/MobileGuestHome.svelte';
  import MobilePublicContent from '../../../lib/mobile/components/MobilePublicContent.svelte';
  import type {MobilePublicView} from '../../../lib/server/mobile-public-content';
  import { guestRequestedTab, isGuestPublicTab, guestLoginHref } from '../../../lib/mobile/guest-navigation.ts';
  import {brandOwnerForRole,readPublicBrand,type ClubBrand} from '../../../lib/mobile/club-branding.ts';
  import AppInstallButton from '../../../lib/public/AppInstallButton.svelte';
  import MobileProfile from '../../../lib/mobile/components/MobileProfile.svelte';
  import MobileMatchdayAwards from '../../../lib/mobile/components/MobileMatchdayAwards.svelte';
  import MobileAchievementCelebration from '../../../lib/mobile/components/MobileAchievementCelebration.svelte';
  import type {AchievementCode} from '../../../lib/mobile/matchday.ts';
  import MobileRecipientInvitations from '../../../lib/mobile/components/MobileRecipientInvitations.svelte';
  import MobileCalendar from '../../../lib/mobile/components/MobileCalendar.svelte';
  import MobileGroupChat from '../../../lib/mobile/components/MobileGroupChat.svelte';
  import MobilePrivateChat from '../../../lib/mobile/components/MobilePrivateChat.svelte';
  import MobileAppAnnouncements from '../../../lib/mobile/components/MobileAppAnnouncements.svelte';
  import MobileAppNotificationInbox from '../../../lib/mobile/components/MobileAppNotificationInbox.svelte';
  import MobileMemberActions from '../../../lib/mobile/components/MobileMemberActions.svelte';
  import MobileInvitationActions from '../../../lib/mobile/components/MobileInvitationActions.svelte';
  import MobileNotificationActivity from '../../../lib/mobile/components/MobileNotificationActivity.svelte';
  import {activityDestination,type NotificationActivity} from '../../../lib/mobile/notification-activity.ts';
  import MobileGroupUnreadActions from '../../../lib/mobile/components/MobileGroupUnreadActions.svelte';
  import {canOpenPrivateChat,privateChatMode} from '../../../lib/mobile/invitation-actions.ts';
  import type {AppNotification} from '../../../lib/mobile/notification-inbox.ts';
  import {createNotificationBadgeRefresher} from '../../../lib/mobile/notification-badge.ts';
  import MobileFamily from '../../../lib/mobile/components/MobileFamily.svelte';
  import MobileGuardianEducationalSharing from '../../../lib/mobile/components/MobileGuardianEducationalSharing.svelte';
  import MobileParentHome from '../../../lib/mobile/components/MobileParentHome.svelte';
  import MobileRoleHome from '../../../lib/mobile/components/MobileRoleHome.svelte';
  import MobileTrainingFees from '../../../lib/mobile/components/MobileTrainingFees.svelte';
  import MobileAcademyEducation from '../../../lib/mobile/components/MobileAcademyEducation.svelte';
  import MobileFanPayablHub from '../../../lib/mobile/components/MobileFanPayablHub.svelte';
  import MobilePotmBallot from '../../../lib/mobile/components/MobilePotmBallot.svelte';
  import MobilePolls from '../../../lib/mobile/components/MobilePolls.svelte';
  import MobilePersonalLearningJourney from '../../../lib/mobile/components/MobilePersonalLearningJourney.svelte';
  import MobilePlayerWeeklyQuiz from '../../../lib/mobile/components/MobilePlayerWeeklyQuiz.svelte';
  import MobileTrainingHub from '../../../lib/mobile/components/MobileTrainingHub.svelte';
  import MobilePlayerClassrooms from '../../../lib/mobile/components/MobilePlayerClassrooms.svelte';
  import MobilePlayerCoachFeedback from '../../../lib/mobile/components/MobilePlayerCoachFeedback.svelte';
  import MobileCoachFeedbackComposer from '../../../lib/mobile/components/MobileCoachFeedbackComposer.svelte';
  import MobileCoachFeedbackTargets from '../../../lib/mobile/components/MobileCoachFeedbackTargets.svelte';
  import OrganizationSwitcher from '../../../lib/mobile/components/OrganizationSwitcher.svelte';
  import GuidedSetup from '../../../lib/onboarding/GuidedSetup.svelte';
  import {mobileGuide} from '../../../lib/onboarding/guides.ts';
  import { MOBILE_AUTH_CONTEXT, type MobileAuthController } from '../../../lib/mobile/controller.ts';
  import { ROLE_NAMES, TAB_NAMES, allowedTabs, isMobileRole, tabFromLocation, fanPublicDestination, isPublicAppTab, type MobileRole, type MobileTab } from '../../../lib/mobile/navigation.ts';

  let {data}: {data:{publicView:MobilePublicView}}=$props();
  const controller = getContext<MobileAuthController>(MOBILE_AUTH_CONTEXT);
  let composing = $state(false);
  const user = $derived($controller.user);
  const role = $derived(user && isMobileRole(user.role) ? user.role : null);
  const guestTab = $derived(guestRequestedTab(page.url));
  const activeTab = $derived(role ? tabFromLocation(page.url, role) : guestTab);
  const chatMode=$derived(privateChatMode(role,page.url.searchParams.get('chat_mode')));
  const publicDestination = $derived(fanPublicDestination(activeTab, role));
  const brandOwner=$derived($controller.status==='anonymous' ? 'lefteria_fc' : brandOwnerForRole(role,
    $controller.organization?.organization_id??null));
  const brandActor=$derived($controller.status==='anonymous' ? 'guest' : user?.id);
  let publicClubBrand=$state<ClubBrand|null>(null);
  $effect(()=>{
    const owner=brandOwner,actor=brandActor;
    publicClubBrand=null;
    if(!browser||!owner||!actor)return;
    const request=new AbortController();
    void(async()=>{
      try{
        // Public organization data only. No mobile access token or account
        // details are passed to the branding request.
        const response=await fetch('/api/public/site?organization_id='+encodeURIComponent(owner),{
          credentials:'omit',cache:'no-store',signal:request.signal,
          headers:{Accept:'application/json'}
        });
        if(!response.ok)return;
        const raw:unknown=await response.json();
        const verified=readPublicBrand(raw,owner);
        if(!request.signal.aborted&&brandOwner===owner&&brandActor===actor)
          publicClubBrand=verified;
      }catch{/* An unavailable public profile must not block authenticated app use. */}
    })();
    return()=>request.abort();
  });
  const mobileClubName=$derived(publicClubBrand?.name ??
    (brandOwner==='lefteria_fc_academy'?'ΛΕΥΤΕΡΙΑ FC ACADEMY':'ΛΕΥΤΕΡΙΑ FC'));

  let notificationSnapshot=$state<{scope:string;count:number}|null>(null);
  const notificationScope=$derived(
    $controller.status==='authenticated'&&user?.current_role_available&&role&&role!=='fan'&&
    (role!=='management'||($controller.organization?.organization_id&&
      !$controller.organization.requires_organization_selection))
      ?JSON.stringify([user.id,role,role==='management'?$controller.organization?.organization_id:null])
      :null);
  const notificationCount=$derived(notificationSnapshot?.scope===notificationScope?notificationSnapshot?.count??0:0);
  let refreshNotificationBadge:()=>void=()=>{};
  $effect(()=>{
    const scope=notificationScope,tab=activeTab;
    void tab;
    notificationSnapshot=null;
    refreshNotificationBadge=()=>{};
    if(!browser||!scope)return;
    const badge=createNotificationBadgeRefresher(
      async()=>(await controller.getNotificationUnreadSummary()).unread_count,
      count=>{if(notificationScope===scope&&document.visibilityState==='visible')
        notificationSnapshot={scope,count};});
    const refresh=()=>{
      if(notificationScope===scope&&document.visibilityState==='visible')void badge.refresh();
    };
    function visibility(){
      if(document.visibilityState==='hidden')notificationSnapshot=null;
      else refresh();
    }
    refreshNotificationBadge=refresh;
    refresh();
    document.addEventListener('visibilitychange',visibility);
    window.addEventListener('focus',refresh);
    const timer=window.setInterval(refresh,60000);
    return()=>{
      badge.dispose();
      document.removeEventListener('visibilitychange',visibility);
      window.removeEventListener('focus',refresh);
      window.clearInterval(timer);
    };
  });
  function acceptInboxCount(scope:string|null,_count:number){
    // An announcement-page response is only an invalidation, never the total.
    if(scope&&scope===notificationScope)refreshNotificationBadge();
  }
  async function openActivity(item:NotificationActivity){
    if(!notificationScope||item.kind==='private_message'&&!canOpenPrivateChat(role))return;
    await goto(activityDestination(item),{reset:true});
  }
  async function openNotification(notice:AppNotification){
    const query=new URLSearchParams({tab:'announcements',
      organization_id:notice.organization_id,
      group:notice.group_id,notice:notice.announcement_id});
    await goto('/app?'+query.toString(),{reset:true});
  }
  let signingOut = $state(false);
  $effect(() => {
    if (browser && !signingOut && $controller.status === 'anonymous' && !isGuestPublicTab(guestTab))
      void goto(guestLoginHref(guestTab), { replace: true });
  });
  $effect(() => { void role; composing = false; });
  async function openChatMode(mode:'groups'|'private'){
    if(!role||role==='fan'||(mode==='private'&&!canOpenPrivateChat(role)))return;
    composing=false;
    await goto('/app?'+new URLSearchParams({tab:'chat',chat_mode:mode}).toString(),{reset:true});
  }

  async function openTab(tab: MobileTab, childId?: string) {
    composing = false;
    if(role&&!allowedTabs(role).includes(tab))return;
    // Caller-supplied child selection never replaces the server's current
    // guardian authorization check.
    const query = new URLSearchParams({ tab });
    if (role === 'parent' && tab === 'calendar' && childId) query.set('player_id', childId);
    await goto('/app?' + query.toString(), { reset: true });
  }
  async function openAchievements(code?:AchievementCode){
    composing=false;
    await goto('/app?'+new URLSearchParams({tab:'profile',achievement:code??'all'}).toString(),{reset:true});
  }
  async function changeRole(nextRole: MobileRole, destination: 'home' | 'profile' = 'home') {
    if (await controller.switchRole(nextRole)) await openTab(destination);
  }
  async function openProfile() {
    // Own-profile updates are supported for the current mobile identity.
    // Never switch a parent, player or coach into the fan identity to edit it.
    await openTab('profile');
  }
  async function logout() {
    signingOut = true;
    try {
      if (await controller.logout()) await goto('/app', { replace: true });
    } finally { signingOut = false; }
  }
</script>

<svelte:head><title>{TAB_NAMES[activeTab]} | Λευτεριά FC</title><meta name="robots" content="noindex" /></svelte:head>

{#if $controller.status === 'authenticated' && user && role}
  <MobileShell {role} {activeTab} availableRoles={user.current_role_available ? $controller.availableRoles : $controller.availableRoles.filter((option) => option === 'fan')} userName={user.name}
    avatarUrl={user.avatar_url} clubName={mobileClubName}
    clubLogoUrl={publicClubBrand?.logoUrl??null}
    notificationCount={notificationCount} busy={$controller.busy}
    onTabChange={openTab} onRoleChange={changeRole}
    onNotifications={async () => { await openTab('notifications'); }} onProfile={openProfile}
    onCreatePost={() => { composing = true; }}>
    {#if $controller.error && $controller.error !== $controller.organizationError && !(activeTab === 'profile' && role === 'fan' && user.current_role_available && !composing)}<p class="error" role="alert">{$controller.error}</p>{/if}
    {#if !user.current_role_available}
      <section class="content-card" aria-labelledby="revoked-title" data-testid="revoked-role">
        <h1 id="revoked-title">Ο ρόλος δεν είναι πλέον διαθέσιμος</h1>
        <p>Η πρόσβαση με αυτόν τον ρόλο έχει αφαιρεθεί.</p>
        {#if $controller.availableRoles.includes('fan')}
          <button class="primary" type="button" disabled={$controller.busy} onclick={() => void changeRole('fan')} data-testid="recover-fan">Συνέχεια ως φίλαθλος</button>
        {/if}
        <button class="secondary" type="button" disabled={$controller.busy} onclick={logout}>Αποσύνδεση</button>
      </section>
    {:else}
      {#if role==='player'}{#key user.id}<MobileAchievementCelebration {controller} onOpen={openAchievements}/>{/key}{/if}
      {#if role === 'management'}
        {#if $controller.organization}
          <OrganizationSwitcher organizations={$controller.organization.available_organizations}
            selectedId={$controller.organization.organization_id} requiresSelection={$controller.organization.requires_organization_selection}
            busy={$controller.busy} error={$controller.organizationError}
            onSelect={async (id) => { await controller.selectOrganization(id); }} />
        {:else if $controller.organizationError}
          <section class="content-card"><p class="error" role="alert">{$controller.organizationError}</p>
            <button class="secondary" type="button" disabled={$controller.busy} onclick={() => void controller.refreshOrganization()}>Δοκιμή ξανά</button>
          </section>
        {/if}
      {/if}
      {#if activeTab === 'home' && !composing}
        {#key user.id+':'+role}
          <GuidedSetup
            steps={mobileGuide({...user,role})}
            scope={'mobile:'+user.id+':'+role}
            title="Πρώτα βήματα στον ρόλο μου"
            onNavigate={async href=>{await goto(href);}}/>
        {/key}
      {/if}
      {#if activeTab === 'home' && role === 'parent' && !composing}
        {#key `${user.id}:${role}`}
          <MobileParentHome identityId={user.id} parentName={user.name}
            family={$controller.family} familyStatus={$controller.familyStatus} familyError={$controller.familyError}
            calendar={$controller.calendar} calendarStatus={$controller.calendarStatus}
            calendarError={$controller.calendarError} busy={$controller.busy}
            onLoadFamily={() => controller.loadFamily()}
            onLoadCalendar={(month, childId) => controller.loadCalendar(month, childId)}
            onChildren={() => openTab('children')}
            onEducation={() => openTab('hub')}
            onMessages={() => openTab('chat')}
            onFinancials={() => openTab('financials')}
            onRespond={(item,status)=>controller.submitAvailability(item,status)}
            onCalendar={(childId) => openTab('calendar', childId)} />
        {/key}
      {:else if activeTab === 'home' && role !== 'parent' && !composing}
        {#key user.id+':'+role+':'+(role==='management'?$controller.organization?.organization_id??'unselected':'')}
          <MobileRoleHome {role} identityId={user.id} userName={user.name}
            organizationId={role==='management' && !$controller.organization?.requires_organization_selection
              ? $controller.organization?.organization_id : null}
            calendar={$controller.calendar} calendarStatus={$controller.calendarStatus}
            calendarError={$controller.calendarError} busy={$controller.busy}
            onLoadCalendar={month=>controller.loadCalendar(month)}
            onNavigate={openTab}
            onRespond={role==='player'?(item,status)=>controller.submitAvailability(item,status):undefined}/>
          {#if role==='player'||role==='fan'}
            <MobileTrainingHub {controller} {role} compact={true} onOpen={()=>openTab('traininghub')} onLegacy={()=>openTab('hub')}/>
          {/if}
          {#if role==='player'}
            <MobilePlayerCoachFeedback {controller}/>
          {:else if role==='coach'}
            <MobileCoachFeedbackTargets {controller} onOpenFeedback={()=>openTab('squad')}/>
          {/if}
        {/key}
      {:else if activeTab === 'profile' && !composing}
        {#key user.id+':'+role}
        <MobileProfile {user} busy={$controller.busy} error={$controller.error}
          playerOptions={$controller.playerOptions} playerOptionsStatus={$controller.playerOptionsStatus} playerOptionsError={$controller.playerOptionsError}
          onLoadPlayerOptions={() => controller.loadPlayerOptions()}
          onSaveFavoriteTeam={(value) => controller.updateFavoriteTeam(value)}
          onSaveProfile={(changes) => controller.updateProfile(changes)}
          onUploadAvatar={(file) => controller.uploadAvatar(file)} onLogout={logout}
          onSwitchRole={(nextRole) => changeRole(nextRole, 'profile')} />
        {#if role==='player'||role==='parent'}<MobileMatchdayAwards {controller} focusCode={page.url.searchParams.get('achievement')}/>{/if}
        {/key}
        {#if role === 'fan'}
        {#key `${user.id}:${user.phone}`}
          <MobileRecipientInvitations
            inbox={$controller.recipientInvitations}
            status={$controller.recipientStatus}
            error={$controller.recipientError} busy={$controller.busy}
            decliningId={$controller.recipientDecliningId}
            declineError={$controller.recipientDeclineError}
            acceptingId={$controller.recipientAcceptingId}
            acceptError={$controller.recipientAcceptError}
            acceptSuccess={$controller.recipientAcceptSuccess}
            onAccept={(id) => controller.acceptRecipientInvitation(id)}
            onDecline={(id) => controller.declineRecipientInvitation(id)}
            delegationAvailability={$controller.delegationAvailability}
            delegationStatus={$controller.delegationStatus}
            delegationError={$controller.delegationError}
            delegatedCalendar={$controller.delegatedCalendar}
            delegatedCalendarStatus={$controller.delegatedCalendarStatus}
            delegatedCalendarError={$controller.delegatedCalendarError}
            delegatedCalendarLoadingMore={$controller.delegatedCalendarLoadingMore}
            onLoadCalendar={(month, append) => controller.loadDelegatedCalendar(month, append)}
            onRespondCalendar={(item, status) => controller.submitDelegatedAvailability(item, status)}
            calendarRespondingKey={$controller.delegatedRespondingKey}
            calendarRespondError={$controller.delegatedRespondError}
            calendarRespondSuccess={$controller.delegatedRespondSuccess}
            onLoadDelegation={() => controller.loadDelegationAvailability()}
            onLoad={() => controller.loadRecipientInvitations()} />
        {/key}
        {/if}
      {:else if activeTab === 'squad' && role === 'coach' && !composing}
        {#key user.id+':'+role}
          <MobileCoachFeedbackComposer {controller}/>
        {/key}
      {:else if activeTab === 'financials' && role === 'parent' && !composing}
        {#key user.id+':'+role}
          <MobileTrainingFees {controller}/>
        {/key}
      {:else if activeTab==='traininghub'&&(role==='player'||role==='fan')&&!composing}
        {#key user.id+':'+role}
          <MobileTrainingHub {controller} {role} learnerName={user.name} onOpen={()=>openTab('traininghub')} onLegacy={()=>openTab('hub')}/>
        {/key}
      {:else if (activeTab === 'hub' || (activeTab === 'education' && role === 'parent')) && (role === 'parent' || role === 'player' || role === 'fan') && !composing}
        {#key user.id+':'+role}
          {#if role==='player'||role==='fan'}
            <MobileTrainingHub {controller} {role} compact={true} onOpen={()=>openTab('traininghub')} onLegacy={()=>openTab('hub')}/>
          {/if}
          {#if role === 'player'}
            <MobilePlayerClassrooms {controller}/>
            <div id="hub-player-lesson" aria-hidden="true"></div>
          {/if}
          {#if role === 'parent' || role === 'player'}
            <MobilePersonalLearningJourney {controller} viewerRole={role}/>
          {/if}
          {#if role === 'fan'}
            <MobileAcademyEducation viewerRole={role} />
          {/if}
          {#if role === 'fan'}
            <MobileFanPayablHub {controller} />
          {/if}
          {#if role === 'player'}
            <div id="hub-player-quiz" aria-hidden="true"></div>
            <MobilePlayerWeeklyQuiz {controller} />
            <MobilePlayerCoachFeedback {controller} />
          {/if}
        {/key}
      {:else if activeTab === 'children' && role === 'parent' && !composing}
        {#key `${user.id}:${role}`}
          <MobileFamily family={$controller.family} status={$controller.familyStatus}
            error={$controller.familyError} busy={$controller.busy}
            outgoingInvitations={$controller.outgoingInvitations}
            outgoingStatus={$controller.outgoingStatus}
            outgoingError={$controller.outgoingError}
            outgoingCancellingId={$controller.outgoingCancellingId}
            outgoingCancelError={$controller.outgoingCancelError}
            activeDelegations={$controller.activeFamilyDelegations}
            activeStatus={$controller.activeFamilyStatus}
            activeError={$controller.activeFamilyError}
            guardianPermissions={$controller.guardianPermissions}
            guardianStatus={$controller.guardianStatus}
            guardianError={$controller.guardianError}
            guardianPending={$controller.guardianPending}
            guardianRevokingId={$controller.guardianRevokingId}
            onLoadGuardianPermissions={() => controller.loadGuardianPermissions()}
            onCreatePermission={(playerId,kind,phone,requestId) =>
              controller.createFamilyPermission(playerId,kind,phone,requestId)}
            onCreateManyGuardian={(children,phone) =>
              controller.createManyGuardianPermissions(children,phone)}
            onRevokeGuardianPermission={(id) => controller.revokeGuardianPermission(id)}
            onLoadActive={() => controller.loadActiveFamilyDelegations()}
            onRevokeDelegation={(id) => controller.revokeFamilyDelegation(id)}
            revokingPlayerId={$controller.familyRevokingPlayerId}
            revokeError={$controller.familyRevokeError}
            revokeSuccess={$controller.familyRevokeSuccess}
            onCancelOutgoing={(id) => controller.cancelOutgoingInvitation(id)}
            onLoadOutgoing={() => controller.loadOutgoingInvitations()}
            onLoad={() => controller.loadFamily()} onCalendar={(childId) => openTab('calendar', childId)} />
          {#if $controller.familyStatus==='ready'&&$controller.family}
            {#each $controller.family.children.filter(child=>child.organization_id==='lefteria_fc_academy'&&child.team_type==='Academy') as child (child.id)}
              <section class="content-card">
                <h2>{child.name}</h2>
                <MobileGuardianEducationalSharing {controller} playerId={child.id}/>
              </section>
            {/each}
          {/if}
        {/key}
      {:else if activeTab === 'announcements' && role !== 'fan' && !composing}
        {#if role==='management' && (!$controller.organization?.organization_id || $controller.organization.requires_organization_selection)}
          <section class="content-card" data-testid="announcements-organization-required">
            <h1>Ανακοινώσεις</h1><p>Επίλεξε πρώτα οργανισμό.</p>
          </section>
        {:else}
          {#key user.id+':'+role+':'+(role==='management'?$controller.organization?.organization_id:'')}
            {#key JSON.stringify([page.url.searchParams.get('organization_id'),page.url.searchParams.get('group'),page.url.searchParams.get('notice')])}
            <MobileAppAnnouncements {controller}
              onReadConfirmed={()=>refreshNotificationBadge()}
              initialOrganization={page.url.searchParams.get('organization_id')}
              initialGroup={page.url.searchParams.get('group')}
              initialAnnouncementId={page.url.searchParams.get('notice')}/>
            {/key}
          {/key}
        {/if}
      {:else if activeTab === 'notifications' && !composing}
        {#if role==='fan'}
          <section class="content-card" aria-labelledby="fan-notification-title">
            <h1 id="fan-notification-title">Ειδοποιήσεις</h1>
            <p>Οι ομαδικές ανακοινώσεις είναι διαθέσιμες μόνο στα ενεργά
              μέλη ομάδων και Ακαδημίας.</p>
          </section>
          {#key JSON.stringify([user.id,user.phone,role])}
            <MobileInvitationActions {controller} {role} onOpen={()=>openTab('profile')}/>
          {/key}
        {:else if role==='management' &&
            (!$controller.organization?.organization_id ||
             $controller.organization.requires_organization_selection)}
          <section class="content-card"><h1>Ειδοποιήσεις</h1>
            <p>Επίλεξε πρώτα οργανισμό.</p></section>
        {:else}
          {#key user.id+':'+role+':'+(role==='management'?$controller.organization?.organization_id:'')}
            <MobileNotificationActivity {controller} privateAllowed={canOpenPrivateChat(role)}
              onOpen={openActivity} onRefresh={()=>refreshNotificationBadge()}/>
            <MobileAppNotificationInbox {controller}
              scopeKey={notificationScope}
              onUnreadChange={acceptInboxCount}
              onOpen={openNotification}/>
            <MobileGroupUnreadActions {controller} onOpen={()=>openChatMode('groups')}/>
            <MobileMemberActions {controller} {role}
              onCalendar={childId=>openTab('calendar',childId)}
              onFinancials={()=>openTab('financials')}/>
            {#if canOpenPrivateChat(role)}
              <MobileGroupUnreadActions {controller} privateMode={true} onOpen={()=>openChatMode('private')}/>
              <MobileInvitationActions {controller} {role} onOpen={()=>openChatMode('private')}/>
            {/if}
          {/key}
        {/if}
      {:else if activeTab === 'chat' && role !== 'fan' && !composing}
        {#if role === 'management' && (!$controller.organization?.organization_id || $controller.organization.requires_organization_selection)}
          <section class="content-card" data-testid="chat-organization-required"><h1>Μηνύματα</h1><p>Επίλεξε οργανισμό για να δεις τις συνομιλίες.</p></section>
        {:else}
          {#if role==='parent'||role==='coach'||role==='management'}
            <div class="chat-mode-tabs" role="group" aria-label="Τύπος συνομιλίας">
              <button type="button" class:current={chatMode==='groups'}
                aria-pressed={chatMode==='groups'} onclick={()=>void openChatMode('groups')}>Ομάδες</button>
              <button type="button" class:current={chatMode==='private'}
                aria-pressed={chatMode==='private'} onclick={()=>void openChatMode('private')}>Ιδιωτικά</button>
            </div>
          {/if}
          {#key user.id+':'+role+':'+(role==='management'?$controller.organization?.organization_id:'')+':'+chatMode+':'+JSON.stringify([page.url.searchParams.get('organization_id'),page.url.searchParams.get('group'),page.url.searchParams.get('conversation')])}
            {#if chatMode==='private' && (role==='parent'||role==='coach'||role==='management')}
              <MobilePrivateChat {controller} actorId={user.id} {role} initialConversation={page.url.searchParams.get('conversation')} onReadConfirmed={()=>refreshNotificationBadge()}/>
            {:else}
              <MobileGroupChat {controller} actorId={user.id} {role} initialOrganization={page.url.searchParams.get('organization_id')} initialGroup={page.url.searchParams.get('group')} onReadConfirmed={()=>refreshNotificationBadge()}/>
            {/if}
          {/key}
        {/if}
      {:else if (activeTab === 'calendar' || activeTab === 'matches') && role !== 'fan' && !composing}
        {#if role === 'management' && (!$controller.organization?.organization_id || $controller.organization.requires_organization_selection)}
          <section class="content-card" data-testid="calendar-organization-required"><h1>Πρόγραμμα</h1><p>Επίλεξε οργανισμό για να δεις το πρόγραμμά του.</p></section>
        {:else}
          {#key `${user.id}:${role}:${activeTab}:${role === 'management' ? $controller.organization?.organization_id : ''}`}
            <MobileCalendar {role} matchController={controller} initialFilter={activeTab === 'matches' ? 'match' : 'all'} initialPlayerId={role === 'parent' ? page.url.searchParams.get('player_id') : null}
              calendar={$controller.calendar} status={$controller.calendarStatus} error={$controller.calendarError}
              loadingMore={$controller.calendarLoadingMore} busy={$controller.busy}
              responses={$controller.calendarResponses} responsesKey={$controller.calendarResponsesKey}
              responsesStatus={$controller.calendarResponsesStatus} responsesError={$controller.calendarResponsesError}
              responsesLoadingMore={$controller.calendarResponsesLoadingMore}
              onLoad={(month, playerId) => controller.loadCalendar(month, playerId)}
              onLoadMore={() => controller.loadMoreCalendar()}
              onRespond={(item, status) => controller.submitAvailability(item, status)}
              onLoadResponses={(item, append) => controller.loadCalendarResponses(item, append)}
              onCloseResponses={() => controller.clearCalendarResponses()} />
          {/key}
        {/if}
      {:else if activeTab === 'potm' && role === 'fan' && !composing}
        {#key user.id+':'+role}
          <MobilePotmBallot {controller}/>
        {/key}
      {:else if (publicDestination||role==='player'&&activeTab==='shop') && isPublicAppTab(activeTab) && !composing}
        <MobilePublicContent tab={activeTab} view={data.publicView}/>
      {:else if activeTab==='gamehub'&&role==='fan'&&!composing}
        <section class="content-card" data-testid="mobile-gamehub">
          <h1>Παιχνίδια</h1>
          <p>Εκπαίδευση και Football IQ μέσα στην εφαρμογή. Η πρόσβαση στο εκπαιδευτικό υλικό ελέγχεται από τη συνδρομή σου.</p>
          <button type="button" class="primary" onclick={()=>void openTab('traininghub')}>Training Hub</button>
          <button type="button" class="secondary" onclick={()=>void openTab('potm')}>Παίκτης του μήνα</button>
        </section>
      {:else if activeTab === 'more' && !composing}
        <section class="content-card more-workspace" aria-labelledby="more-title" data-testid="mobile-more-workspace"><h1 id="more-title">{TAB_NAMES.more}</h1>
          <nav class="more-links" aria-label="Ενότητες εφαρμογής">
            {#each allowedTabs(role).filter((tab) => !['home', 'more', 'profile'].includes(tab)) as tab (tab)}
              <button class="secondary" type="button" disabled={$controller.busy} onclick={() => void openTab(tab)}>{TAB_NAMES[tab]}</button>
            {/each}
          </nav>
          <div class="more-account-actions"><button class="secondary" type="button" disabled={$controller.busy} onclick={()=>void openProfile()}>Το προφίλ μου</button><button class="secondary" type="button" disabled={$controller.busy} onclick={logout}>Αποσύνδεση</button></div>
        </section>
        {#if publicClubBrand}
          <section class="content-card club-mobile-contact" aria-labelledby="mobile-club-contact-heading"
            data-testid="mobile-club-contact">
            <h2 id="mobile-club-contact-heading">{publicClubBrand.name} · Επικοινωνία</h2>
            {#if publicClubBrand.address}<p>{publicClubBrand.address}</p>{/if}
            <div class="club-mobile-contact-links">
              {#if publicClubBrand.email}
                <a href={'mailto:'+publicClubBrand.email} data-testid="mobile-club-email">{publicClubBrand.email}</a>
              {/if}
              {#if publicClubBrand.phone}
                <a href={'tel:'+publicClubBrand.phone} data-testid="mobile-club-phone">{publicClubBrand.phone}</a>
              {/if}
              {#each Object.entries(publicClubBrand.socialLinks) as [network,url] (network)}
                {#if url}<a href={url} target="_blank" rel="noopener noreferrer"
                  data-testid={'mobile-club-social-'+network}>{network}</a>{/if}
              {/each}
            </div>
          </section>
        {/if}
        {#key user.id+':'+role}
          <GuidedSetup
            steps={mobileGuide({...user,role})}
            scope={'mobile:'+user.id+':'+role}
            title="Οδηγός χρήσης εφαρμογής"
            onNavigate={async href=>{await goto(href);}}/>
        {/key}
        <section class="content-card os-install-card" aria-labelledby="os-install-title"
          data-testid="mobile-more-os-install">
          <h2 id="os-install-title">Η επίσημη εφαρμογή Lefteria FC</h2>
          <p>Εγκατέστησε την εφαρμογή στη συσκευή σου για πρόσβαση από την αρχική οθόνη.</p>
          <AppInstallButton />
        </section>
        <MobilePolls {controller} organization={$controller.organization?.organization_id === 'lefteria_fc_academy' ? 'lefteria_fc_academy' : 'lefteria_fc'} />

      {:else}
        <section class="content-card development" aria-labelledby="development-title" data-testid="under-developments">
          <p class="context">{ROLE_NAMES[role] + ($controller.organization?.organization_name ? ` · ${$controller.organization.organization_name}` : '')}</p>
          <h1 id="development-title">{composing ? 'Δημιουργία ανάρτησης' : TAB_NAMES[activeTab]}</h1>
          <p class="development-label">Under Developments</p>
          {#if composing}<button class="secondary" type="button" onclick={() => { composing = false; }}>Πίσω</button>{/if}
        </section>
      {/if}
    {/if}
  </MobileShell>
{:else if $controller.status === 'anonymous' && isGuestPublicTab(guestTab)}
  <MobileGuestHome activeTab={guestTab} brand={publicClubBrand} publicView={data.publicView}/>
{:else}
  <div class="app-status">
    {#if $controller.status === 'unavailable'}
      <p role="alert">{$controller.error}</p>
      <button class="secondary" type="button" disabled={$controller.busy} onclick={() => void controller.bootstrap()}>Δοκιμή ξανά</button>
      <button class="secondary" type="button" disabled={$controller.busy} onclick={logout}>Συνέχεια ως επισκέπτης</button>
    {:else}<p role="status">Έλεγχος σύνδεσης…</p>{/if}
  </div>
{/if}

<style>
  .content-card { margin:0 0 16px; padding:20px; border:1px solid #292b2c; border-radius:8px; background:linear-gradient(135deg,#17191a,#101112); }
  .content-card h1 { max-width:none; margin:0 0 14px; font-family:'Fira Sans Extra Condensed',sans-serif; font-size:28px; line-height:1.15; }
  .content-card p { color:#a6aaad; }
  .content-card .context { margin:0 0 8px; color:#ffca46; font-size:12px; }
  .development { margin-top:16px; min-height:180px; }
  .development-label { font-size:16px; }
  .error { margin:0 0 16px; padding:12px; border:1px solid #ef444455; border-radius:6px; background:#ef444411; color:#fca5a5!important; overflow-wrap:anywhere; }
  button { min-height:44px; padding:10px 16px; border:1px solid #383c3e; border-radius:6px; font:inherit; cursor:pointer; }
  .primary { margin:8px 8px 0 0; border-color:#f6bb38; background:#f6bb38; color:#080808; }
  .secondary { background:#151718; color:#ffca46; }
  button:disabled { opacity:.55; cursor:wait; }
  button:focus-visible { outline:2px solid #ffca46; outline-offset:3px; }
  .club-mobile-contact{display:grid;gap:10px}
  .club-mobile-contact h2{margin:0;font:750 20px/1.25 'Fira Sans Extra Condensed',sans-serif}
  .club-mobile-contact p{font-size:13px;margin:0}
  .club-mobile-contact-links{display:flex;flex-wrap:wrap;gap:8px}
  .club-mobile-contact-links a{display:inline-flex;align-items:center;min-height:40px;padding:8px 12px;
    border:1px solid #5b4929;border-radius:6px;color:#f3c45e;text-decoration:none;
    font-size:12px;overflow-wrap:anywhere}
  .club-mobile-contact-links a:focus-visible{outline:2px solid #f7c655;outline-offset:2px}
  .os-install-card{display:grid;gap:9px}
  .os-install-card h2{margin:0;font-size:20px}
  .os-install-card p{margin:0;font-size:13px}
  .os-install-card :global(.public-app-open){justify-self:start;min-height:44px;padding:10px 14px}
  .more-links { display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,210px),1fr)); gap:9px; }
  .more-links button { text-align:left; }
  .more-account-actions{display:flex;flex-wrap:wrap;gap:8px;margin-top:16px;padding-top:16px;border-top:1px solid #383c3e}
  .more-workspace{min-width:0}
  .app-status { display:grid; align-content:center; justify-items:center; gap:12px; min-height:100dvh; padding:24px; background:#080808; color:#fff; font-family:'Fira Sans',sans-serif; }
  .app-status p { max-width:32rem; text-align:center; }
  .fan-public-link{display:inline-flex;gap:14px;align-items:center;min-height:48px;padding:12px 18px;border:1px solid #f6bb38;border-radius:8px;background:linear-gradient(120deg,#ffda68,#f6bb38);color:#080808;font-weight:700;text-decoration:none}
  .fan-public-link:focus-visible{outline:2px solid #ffca46;outline-offset:3px}
  .chat-mode-tabs{display:grid;grid-template-columns:1fr 1fr;gap:8px;margin:12px 14px 0}
  .chat-mode-tabs button{min-height:44px;background:#202325;border:1px solid #525252;
    color:#f0e0bd;border-radius:10px;font-family:var(--lf-body);font-weight:700;cursor:pointer}
  .chat-mode-tabs button.current{background:#3b301e;border-color:var(--lf-gold);color:var(--lf-gold-light)}
  .chat-mode-tabs button:focus-visible{outline:2px solid var(--lf-gold);outline-offset:2px}
</style>
